using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SMADX.Models;

namespace SMADX.Services.Audit
{
    /// <summary>
    /// Vue indexée d'un domaine pour les règles d'audit : objets par nom, appartenance effective
    /// (imbrication des groupes suivie récursivement), comptes privilégiés, niveaux de tier.
    /// </summary>
    public sealed class AuditContext
    {
        private readonly Dictionary<string, ADObject> _groupsByName;
        private readonly Dictionary<ADObject, IReadOnlySet<ADObject>> _effectiveGroups = new();

        public ADObject Domain { get; }
        public IReadOnlyList<ADObject> Objects { get; }
        public DateTime Now { get; }

        /// <summary>Objets intégrés du domaine, reconnus à leur SID : noms de l'annuaire et noms anglais des règles.</summary>
        public BuiltInNames BuiltIn { get; }

        /// <summary>Groupes protégés par AdminSDHolder présents dans le domaine.</summary>
        public IReadOnlySet<ADObject> ProtectedGroups { get; }

        /// <summary>Comptes (utilisateurs, ordinateurs, gMSA) membres effectifs d'un groupe protégé.</summary>
        public IReadOnlySet<ADObject> PrivilegedAccounts { get; }

        public IReadOnlyList<ADObject> DomainControllers { get; }

        private GroupPolicyEffects? _policies;

        /// <summary>Effets des GPO sur les ordinateurs : refus d'ouverture de session, administrateurs locaux.</summary>
        public GroupPolicyEffects Policies => _policies ??= new GroupPolicyEffects(this);

        private AuthenticationSiloEffects? _silos;

        /// <summary>Effets des silos d'authentification : où un compte d'un silo appliqué peut ouvrir une session.</summary>
        public AuthenticationSiloEffects Silos => _silos ??= new AuthenticationSiloEffects(this);

        public AuditContext(ADObject domain, DateTime now)
        {
            Domain = domain;
            Now = now;
            Objects = Flatten(domain).ToList();
            BuiltIn = new BuiltInNames(Objects);
            _groupsByName = Objects.Where(o => o.Type == ADObjectType.Group)
                .GroupBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            ProtectedGroups = BuiltInSecurityDefaults.ProtectedGroups
                .Select(Group)
                .OfType<ADObject>()
                .ToHashSet();
            PrivilegedAccounts = Objects.Where(o => o.IsAccount && IsMemberOfAny(o, ProtectedGroups)).ToHashSet();
            DomainControllers = Objects.Where(IsDomainController).ToList();
        }

        public static bool IsDomainController(ADObject o) =>
            o.Type == ADObjectType.Computer && o.Parent is { Type: ADObjectType.OrganizationalUnit, Name: "Domain Controllers" };

        public static bool IsEnabled(ADObject o) => !o.AccountFlags.HasFlag(ADAccountFlags.AccountDisabled);

        public bool IsPrivileged(ADObject o) => PrivilegedAccounts.Contains(o);

        /// <summary>
        /// Mandataire qui contrôle déjà le domaine : un groupe protégé par AdminSDHolder ou qui le contrôle par sa fonction
        /// (DnsAdmins, Key Admins…), un compte ou un groupe qui en est membre, un contrôleur de domaine. Une permission
        /// dangereuse à son profit n'ouvre pas de nouveau chemin.
        /// </summary>
        public bool IsPrivilegedPrincipal(ADObject o) =>
            o.Type == ADObjectType.Group && (ProtectedGroups.Contains(o) || ControlsDomain(o))
            || (o.IsAccount || o.Type == ADObjectType.Group) && EffectiveGroups(o).Any(g => ProtectedGroups.Contains(g) || ControlsDomain(g))
            || IsDomainController(o);

        /// <summary>Le groupe contrôle-t-il le domaine par sa fonction (Domain Admins, DnsAdmins…) ?</summary>
        public bool ControlsDomain(ADObject group) =>
            group.Type == ADObjectType.Group && AttackPaths.AttackPathService.DomainControlGroups.Contains(BuiltIn.Of(group));

        /// <summary>Groupe du domaine : par son nom, ou par le nom anglais d'un groupe intégré, que son SID retrouve.</summary>
        public ADObject? Group(string name) => _groupsByName.GetValueOrDefault(BuiltIn.Local(name));

        /// <summary>
        /// Groupe principal d'un compte (primaryGroupID) : Domain Users pour un utilisateur, Domain Guests pour Guest,
        /// Domain Computers pour un ordinateur ou un gMSA. AD ne l'inscrit pas dans memberOf, et SMAD-X non plus. Null pour
        /// un groupe, et pour un contrôleur de domaine, reconnu à son OU.
        /// </summary>
        public ADObject? PrimaryGroup(ADObject account) => account.Type switch
        {
            ADObjectType.User => Group(string.Equals(BuiltIn.Of(account), "Guest", StringComparison.OrdinalIgnoreCase) ? "Domain Guests" : "Domain Users"),
            ADObjectType.Computer when IsDomainController(account) => null,
            ADObjectType.Computer or ADObjectType.GMSA => Group("Domain Computers"),
            _ => null
        };

        /// <summary>
        /// Le compte est-il dans un groupe protégé par une appartenance inscrite, sans passer par son groupe principal ? SDProp
        /// ne suit que celles-là : il ne protège pas un compte qui n'est privilégié que par Domain Users.
        /// </summary>
        public bool IsPrivilegedByMembership(ADObject account) =>
            DirectGroups(account).Where(g => g != PrimaryGroup(account))
                .Any(g => ProtectedGroups.Contains(g) || EffectiveGroups(g).Overlaps(ProtectedGroups));

        /// <summary>
        /// Groupes dont l'objet est membre, directement, par son groupe principal ou par imbrication (sans boucle infinie).
        /// </summary>
        public IReadOnlySet<ADObject> EffectiveGroups(ADObject obj)
        {
            if (_effectiveGroups.TryGetValue(obj, out var cached))
                return cached;

            var result = new HashSet<ADObject>();
            var pending = new Stack<ADObject>(DirectGroups(obj));
            if (PrimaryGroup(obj) is { } primary) pending.Push(primary);
            while (pending.Count > 0)
            {
                var group = pending.Pop();
                if (group == obj || !result.Add(group)) continue;
                foreach (var parent in DirectGroups(group))
                    pending.Push(parent);
            }
            return _effectiveGroups[obj] = result;
        }

        public bool IsMemberOfAny(ADObject obj, IEnumerable<ADObject> groups) => EffectiveGroups(obj).Overlaps(groups);

        /// <summary>Membres directs d'un groupe (objets dont MemberOf le cite).</summary>
        public IEnumerable<ADObject> DirectMembers(ADObject group) =>
            Objects.Where(o => o.MemberOf.Contains(group.Name, StringComparer.OrdinalIgnoreCase));

        private IEnumerable<ADObject> DirectGroups(ADObject obj) =>
            obj.MemberOf.Select(name => _groupsByName.GetValueOrDefault(name)).OfType<ADObject>();

        /// <summary>
        /// Niveau du tier de l'objet (0 = le plus sensible), d'après la configuration des tiers,
        /// ou le nombre dans « Tier N ». Null si l'objet n'a pas de tier.
        /// </summary>
        public static int? TierLevel(ADObject o)
        {
            if (string.IsNullOrWhiteSpace(o.Tier)) return null;
            var configured = TierConfigurationService.Instance.Tiers.FirstOrDefault(t => t.Name == o.Tier);
            if (configured != null) return configured.Level;
            var match = Regex.Match(o.Tier, @"\d+");
            return match.Success ? int.Parse(match.Value) : null;
        }

        /// <summary>Objet dont le DN est donné, ou null.</summary>
        public ADObject? ByDistinguishedName(string dn) =>
            Objects.FirstOrDefault(o => string.Equals(o.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase));

        /// <summary>Compte ou groupe portant ce nom (SAMAccountName dans le simulateur).</summary>
        public ADObject? Principal(string name) =>
            Objects.FirstOrDefault(o => (o.IsAccount || o.Type == ADObjectType.Group) && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Politique de mot de passe effective d'un compte, comme AD la calcule (msDS-ResultantPSO) : le PSO de plus
        /// petite priorité appliqué au compte lui-même, sinon à l'un de ses groupes globaux de sécurité (Domain Users, son
        /// groupe principal, compris : vérifié sur un domaine 2022), sinon la politique du domaine.
        /// </summary>
        public ADObject EffectivePasswordPolicy(ADObject account)
        {
            var psos = Objects.Where(o => o.Type == ADObjectType.PasswordSettingsObject).ToList();
            var direct = psos.Where(p => p.PSOAppliesTo.Contains(account.Name, StringComparer.OrdinalIgnoreCase)).ToList();
            var groups = EffectiveGroups(account).Where(ReceivesPso).Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var candidates = direct.Count > 0 ? direct : psos.Where(p => p.PSOAppliesTo.Any(groups.Contains)).ToList();
            return candidates.OrderBy(p => p.PSOPrecedence ?? int.MaxValue).FirstOrDefault() ?? Domain;
        }

        /// <summary>
        /// Un PSO lié à ce groupe s'applique-t-il à ses membres ? Seulement si c'est un groupe global de sécurité : AD accepte
        /// le lien vers un groupe de domaine local, universel ou de distribution, mais n'en tient pas compte.
        /// </summary>
        public static bool ReceivesPso(ADObject group) =>
            group.Type == ADObjectType.Group && group.GroupScope is null or ADGroupScope.Global && group.GroupCategory != ADGroupCategory.Distribution;

        /// <summary>Âge en jours d'une date (null si inconnue).</summary>
        public int? AgeInDays(DateTime? date) => date is { } d ? (int)(Now - d).TotalDays : null;

        private static IEnumerable<ADObject> Flatten(ADObject root) =>
            new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
