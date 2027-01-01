using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Tiering;

namespace SMADX.Services
{
    /// <summary>Domaine pseudonymisé, avec le nombre d'objets renommés et d'objets intégrés gardés.</summary>
    public sealed record PseudonymizationResult(ADRootDocument Document, int Renamed, int Kept);

    /// <summary>
    /// Pseudonymise l'export d'un vrai AD avant qu'il serve d'exemple ou d'exercice. L'export contient les noms des
    /// personnes, les descriptions telles qu'elles ont été saisies (téléphones, parfois des mots de passe), les noms du
    /// domaine, des sites et des serveurs : des données personnelles, et la carte d'attaque de l'organisation.
    ///
    /// Les noms, descriptions et DN des comptes, groupes, ordinateurs, OU, conteneurs, GPO, PSO, silos et sites sont
    /// remplacés par des pseudonymes, comme le nom du domaine, les noms d'hôtes des SPN, les sous-réseaux et les GUID
    /// propres au domaine. Chaque référence suit son objet (appartenances, délégations, propriétaires, GPO liées,
    /// administrateurs locaux, sessions, silos, sites) : l'audit et les chemins d'attaque ne changent pas. Les objets
    /// qu'AD crée lui-même (Administrator, krbtgt, Domain Admins, Builtin…), les mandataires bien connus (Everyone,
    /// SYSTEM…) et les objets des modèles de cloisonnement gardent leur nom. Les drapeaux, les permissions, les tiers et
    /// les dates restent.
    ///
    /// Les pseudonymes sont numérotés dans un ordre tiré au hasard à chaque pseudonymisation : ils ne se déduisent pas
    /// des vrais noms, et deux pseudonymisations du même fichier ne donnent pas les mêmes noms.
    /// </summary>
    public sealed partial class DomainPseudonymizer
    {
        /// <summary>Espaces de noms : une référence ne désigne que des objets de son espace (un groupe, pas une OU).</summary>
        private enum Kind { Principal, OrganizationalUnit, Container, Policy, Pso, Silo, Site, SiteLink, Host, External, Value, Subnet }

        // ─── Ce qui garde son nom ────────────────────────────────────────────────

        /// <summary>
        /// Mandataires bien connus absents de l'arbre, comptes et groupes intégrés tels que les nomme un Windows en
        /// français (l'import reprend le sAMAccountName, traduit), préfixes des comptes système, site et lien par défaut.
        /// </summary>
        private static readonly string[] WellKnownNames =
        [
            "Everyone", "Authenticated Users", "SYSTEM", "LOCAL SERVICE", "NETWORK SERVICE", "CREATOR OWNER", "CREATOR GROUP", "SELF",
            "Enterprise Domain Controllers", "Local account", "Local account and member of Administrators group", "INTERACTIVE",
            "NETWORK", "SERVICE", "BATCH", "ANONYMOUS LOGON", "This Organization", "Other Organization", "DefaultAccount",
            "WDAGUtilityAccount", "NT AUTHORITY", "BUILTIN", "NT SERVICE", "AUTORITE NT", "AUTORITÉ NT",
            "Tout le monde", "Utilisateurs authentifiés", "Système", "Compte local", "Compte local et membre du groupe Administrateurs",
            "Administrateur", "Invité", "Administrateurs", "Utilisateurs", "Invités", "Opérateurs de compte", "Opérateurs de serveur",
            "Opérateurs de sauvegarde", "Opérateurs d'impression", "Duplicateurs", "Admins du domaine", "Utilisateurs du domaine",
            "Invités du domaine", "Ordinateurs du domaine", "Contrôleurs de domaine", "Administrateurs du schéma",
            "Administrateurs de l'entreprise", "Éditeurs de certificats", "Propriétaires créateurs de la stratégie de groupe",
            "Contrôleurs de domaine en lecture seule", "Contrôleurs de domaine d'entreprise en lecture seule",
            "Contrôleurs de domaine clonables", "Utilisateurs protégés", "Administrateurs clés", "Administrateurs clés Enterprise",
            "Serveurs RAS et IAS", "Groupe de réplication dont le mot de passe RODC est autorisé",
            "Groupe de réplication dont le mot de passe RODC est refusé", "Utilisateurs du Bureau à distance",
            "Opérateurs de configuration réseau", "Utilisateurs de l'Analyseur de performances", "Utilisateurs du journal de performances",
            "Utilisateurs du modèle COM distribué", "Opérateurs de chiffrement", "Lecteurs des journaux d'événements",
            "Accès DCOM service de certificats", "Serveurs d'accès à distance RDS", "Serveurs RDS Endpoint", "Serveurs Gestion RDS",
            "Administrateurs Hyper-V", "Opérateurs d'assistance de contrôle d'accès", "Utilisateurs de gestion à distance",
            "Accès compatible pré-Windows 2000", "Générateurs d'approbations de forêt entrante", "Groupe d'accès d'autorisation Windows",
            "Serveurs de licences des services Terminal Server",
            "Default-First-Site-Name", "DEFAULTIPSITELINK"
        ];

        /// <summary>
        /// Noms à garder : ceux des objets qu'AD crée à la promotion (comptes, groupes, conteneurs, GPO par défaut, quelle
        /// que soit la version), les noms bien connus ci-dessus et ceux des modèles de cloisonnement. Ils ne disent rien de
        /// l'organisation, et l'audit, les chemins d'attaque et la conformité aux modèles en reconnaissent beaucoup par leur nom.
        /// </summary>
        private static readonly Lazy<HashSet<string>> KeptNames = new(() =>
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Keep(IEnumerable<string?> values)
            {
                foreach (var value in values)
                    if (!string.IsNullOrWhiteSpace(value)) names.Add(Normalize(value));
            }
            foreach (var profile in WindowsServerProfile.All)
                Keep(Flatten(new ADDataService().CreateFreshDomainStructure("defaults.local", false, profile.Version))
                    .Where(o => o.Type is not (ADObjectType.Domain or ADObjectType.Computer)).Select(o => o.Name));
            foreach (var model in TierModelCatalog.All)
            {
                Keep(model.OrganizationalUnits.SelectMany(o => o.Path.Split('/')));
                Keep(model.Groups.SelectMany(g => g.MemberOf.Append(g.Name)));
                Keep(model.Accounts.SelectMany(a => a.MemberOf.Append(a.Name)));
                Keep(model.GroupPolicies.SelectMany(g => (g.DenyInteractiveLogon ?? []).Concat(g.DenyRemoteInteractiveLogon ?? [])
                    .Concat(g.LocalAdmins ?? []).Append(g.Name)));
                Keep(model.Delegations.Select(d => d.Trustee));
                Keep(model.DefaultMembers.SelectMany(m => m.Members.Append(m.Group)));
            }
            Keep(AttackPathService.DomainControlGroups);
            Keep(AttackPathService.AnyUserTrustees);
            Keep(BuiltInSecurityDefaults.ProtectedGroups);
            Keep(WellKnownNames);
            return names;
        });

        /// <summary>Libellés DNS sans rapport avec l'organisation : SPN de krbtgt, zones et enregistrements d'AD.</summary>
        private static readonly HashSet<string> KeptHostLabels = new(StringComparer.OrdinalIgnoreCase)
        {
            "changepw", "localhost", "_msdcs", "_sites", "_tcp", "_udp", "_ldap", "_kerberos", "gc", "ForestDnsZones", "DomainDnsZones"
        };

        /// <summary>GUID identiques dans tous les domaines : les deux GPO par défaut, le service de réplication des SPN des DC.</summary>
        private static readonly HashSet<Guid> KeptGuids =
        [
            new("31B2F340-016D-11D2-945F-00C04FB984F9"),
            new("6AC1786C-016F-11D2-945F-00C04FB984F9"),
            new("E3514235-4B06-11D1-AB04-00C04FC2DCD2")
        ];

        private static readonly string[] FirstNamesFr =
            ["camille", "lucas", "chloe", "hugo", "manon", "louis", "ines", "jules", "lea", "nathan", "sarah", "theo",
             "emma", "paul", "zoe", "gabriel", "alice", "arthur", "jade", "louise", "noah", "lina", "adam", "rose"];
        private static readonly string[] LastNamesFr =
            ["martin", "bernard", "thomas", "robert", "richard", "durand", "leroy", "simon", "laurent", "michel", "garcia", "fournier",
             "rousseau", "blanc", "henry", "lemaire", "morel", "girard", "andre", "mercier", "dupuis", "lambert", "bonnet", "francois"];
        private static readonly string[] FirstNamesEn =
            ["olivia", "liam", "emma", "noah", "ava", "james", "sophia", "henry", "mia", "jack", "grace", "leo",
             "ella", "ethan", "chloe", "oscar", "amelia", "lucas", "isla", "harry", "lily", "george", "ruby", "theo"];
        private static readonly string[] LastNamesEn =
            ["smith", "jones", "williams", "brown", "taylor", "davies", "evans", "thomas", "roberts", "johnson", "lewis", "walker",
             "hall", "clarke", "young", "king", "wright", "green", "baker", "wood", "harris", "scott", "turner", "hill"];

        [GeneratedRegex(@"^krbtgt_\d+$", RegexOptions.IgnoreCase)]
        private static partial Regex RodcKrbtgt();

        [GeneratedRegex(@"^S-1-5-21-\d+-\d+-\d+(?<rid>-\d+)?$", RegexOptions.IgnoreCase)]
        private static partial Regex DomainSid();

        /// <summary>DN d'une GPO dans un vrai AD : son GUID, là où SMAD-X la nomme par son nom.</summary>
        [GeneratedRegex(@"^CN=\{[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\},", RegexOptions.IgnoreCase)]
        private static partial Regex GuidRdn();

        [GeneratedRegex(@"[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}", RegexOptions.IgnoreCase)]
        private static partial Regex GuidText();

        [GeneratedRegex(@"""[^""]*""|'[^']*'")]
        private static partial Regex QuotedLiteral();

        // ─── Origine du domaine ──────────────────────────────────────────────────

        /// <summary>
        /// Le domaine vient-il de l'export d'un vrai AD ? Le script d'import date l'export (<see cref="ADObject.ExportedAt"/>) ;
        /// un export plus ancien se reconnaît à ses GPO, que l'annuaire nomme par leur GUID (CN={31B2F340-…}), là où
        /// SMAD-X les nomme par leur nom.
        /// </summary>
        public static bool IsRealExport(ADObject? domain) =>
            domain != null && (domain.ExportedAt != null
                               || Flatten(domain).Any(o => o.Type == ADObjectType.Policy && GuidRdn().IsMatch(o.DistinguishedName ?? string.Empty)));

        /// <summary>Export d'un vrai AD pas encore pseudonymisé : à pseudonymiser avant de le partager.</summary>
        public static bool NeedsPseudonymization(ADObject? domain) => domain is { Pseudonymized: false } && IsRealExport(domain);

        /// <summary>
        /// Copie pseudonymisée du document ; l'original ne change pas. Les pseudonymes sont dans la langue donnée (celle de
        /// SMAD-X par défaut) ; <paramref name="seed"/> fixe l'ordre tiré au hasard, pour les tests.
        /// </summary>
        public static PseudonymizationResult Pseudonymize(ADRootDocument document, string? culture = null, int? seed = null) =>
            Run(document, culture, seed, null, null);

        /// <summary>
        /// Le même domaine sous d'autres noms, pour essayer un script ailleurs que sur celui de l'énoncé : les noms de
        /// <paramref name="keep"/> et les descriptions restent. Ce n'est pas une protection : la copie n'est pas marquée
        /// comme pseudonymisée.
        /// </summary>
        public static ADRootDocument RenameAll(ADRootDocument document, IEnumerable<string> keep, string culture, int seed)
        {
            var kept = new HashSet<string>(keep.Select(Normalize), StringComparer.OrdinalIgnoreCase);
            var french = !culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            var name = french ? "filiale.local" : "branch.local";
            if (string.Equals(document.Domain.Name, name, StringComparison.OrdinalIgnoreCase)) name = french ? "siege.local" : "head-office.local";
            var copy = Run(document, culture, seed, kept, name).Document;
            copy.Domain.Pseudonymized = document.Domain.Pseudonymized;
            return copy;
        }

        /// <summary>Des identifiants inventés (prenom.nom), tous différents, dans un ordre que fixe <paramref name="seed"/>.</summary>
        public static IReadOnlyList<string> InventedAccountNames(bool french, int seed)
        {
            var (first, last) = french ? (FirstNamesFr, LastNamesFr) : (FirstNamesEn, LastNamesEn);
            var names = first.SelectMany(f => last.Select(l => $"{f}.{l}")).ToArray();
            new Random(seed).Shuffle(names);
            return names;
        }

        /// <summary>Un nom que SMAD-X ne change jamais : un compte, un groupe ou un conteneur intégré, un mandataire bien connu.</summary>
        public static bool IsBuiltInName(string? name) => IsWellKnown(name);

        private static PseudonymizationResult Run(ADRootDocument document, string? culture, int? seed, IReadOnlySet<string>? keep, string? fqdn)
        {
            var options = ADDataService.SerializerOptions;
            var copy = JsonSerializer.Deserialize<ADRootDocument>(JsonSerializer.Serialize(document, options), options)!;
            ADDataService.RestoreParentReferences(copy.Domain, null);
            var french = !(culture ?? LocalizationService.Instance.CurrentCulture.Name).StartsWith("en", StringComparison.OrdinalIgnoreCase);
            var pseudonymizer = new DomainPseudonymizer(copy.Domain, french, new Random(seed ?? RandomNumberGenerator.GetInt32(int.MaxValue)), keep, fqdn);
            pseudonymizer.Run(copy);
            return new PseudonymizationResult(copy, pseudonymizer._renamed, pseudonymizer._kept);
        }

        // ─── Une pseudonymisation ────────────────────────────────────────────────

        private readonly Random _random;
        private readonly bool _french;
        private readonly Dictionary<Kind, Dictionary<string, string>> _maps = new();
        private readonly Dictionary<string, int> _counters = new();
        private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>DN d'origine → nouveau DN, pour les délégations et les références par DN.</summary>
        private readonly Dictionary<string, string> _dns = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<Guid, Guid> _guids = new();
        private readonly Dictionary<string, string> _sids = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _defaultDescriptions;
        private readonly string _oldFqdn, _newFqdn, _oldNetBios, _newNetBios;
        private List<string>? _userNames;
        private int _renamed, _kept;
        /// <summary>Noms à garder en plus des noms intégrés (<see cref="RenameAll"/>) ; null : une vraie pseudonymisation.</summary>
        private readonly IReadOnlySet<string>? _keep;

        private DomainPseudonymizer(ADObject domain, bool french, Random random, IReadOnlySet<string>? keep, string? fqdn)
        {
            _keep = keep;
            _french = french;
            _random = random;
            foreach (var kind in Enum.GetValues<Kind>())
                _maps[kind] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _oldFqdn = domain.Name ?? string.Empty;
            _oldNetBios = BuiltInSecurityDefaults.NetBiosName(_oldFqdn);
            _newFqdn = fqdn ?? T("entreprise.local", "company.local");
            _newNetBios = BuiltInSecurityDefaults.NetBiosName(_newFqdn);
            _defaultDescriptions = DefaultDescriptions();
        }

        private string T(string french, string english) => _french ? french : english;

        private void Run(ADRootDocument document)
        {
            var domain = document.Domain;
            var objects = Flatten(domain).ToList();

            // Objet intégré qui n'a pas un nom de Windows connu ici (renommé, ou d'une autre langue) : son nom anglais. Un
            // nom choisi par l'organisation ne doit pas rester, et l'objet doit se lire pour ce qu'il est
            var names = objects.Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var o in objects.Where(o => !IsKept(o.Name)))
                if (BuiltInPrincipals.NameOf(o.BuiltInSid) is { } english && !names.Contains(english))
                    _maps[Kind.Principal].TryAdd(o.Name, _keep == null ? english : o.Name);

            // Pseudonymes des objets, par catégorie, puis ceux des sites, de leurs liens et des silos
            foreach (var category in objects.Where(o => o != domain && !IsKept(o.Name)).GroupBy(Category))
                Allocate(KindOf(category.First()), category.Key, category.Select(o => o.Name));
            Allocate(Kind.Silo, nameof(Kind.Silo), domain.AuthenticationSilos?.Select(s => s.Name) ?? []);
            if (document.SitesTopology is { } topology)
            {
                Allocate(Kind.Site, nameof(Kind.Site), topology.Sites.Select(s => s.Name));
                Allocate(Kind.SiteLink, nameof(Kind.SiteLink), topology.SiteLinks.Select(l => l.Name));
            }

            Rename(domain, null);
            foreach (var o in objects)
                MapReferences(o);
            if (document.SitesTopology is { } sites)
                MapSites(sites);
            domain.Pseudonymized = true;
        }

        /// <summary>Pseudonymes d'une catégorie, numérotés dans un ordre tiré au hasard : le numéro ne dit rien du vrai nom.</summary>
        private void Allocate(Kind kind, string category, IEnumerable<string> names)
        {
            var list = names.Where(n => !IsKept(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Shuffle(list);
            foreach (var name in list)
                if (!_maps[kind].ContainsKey(name))
                    _maps[kind][name] = Next(category);
        }

        private static string Category(ADObject o) => o.Type switch
        {
            ADObjectType.Computer when AuditContext.IsDomainController(o) => "DomainController",
            ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA => o.Type.ToString(),
            _ => KindOf(o).ToString()
        };

        /// <summary>Comptes, groupes, ordinateurs et gMSA partagent un espace : une appartenance ou une ACE les cite par leur seul nom.</summary>
        private static Kind KindOf(ADObject o) => o.Type switch
        {
            ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA => Kind.Principal,
            ADObjectType.OrganizationalUnit => Kind.OrganizationalUnit,
            ADObjectType.Policy => Kind.Policy,
            ADObjectType.PasswordSettingsObject => Kind.Pso,
            _ => Kind.Container
        };

        /// <summary>Prochain pseudonyme libre de la catégorie : ni intégré, ni déjà donné.</summary>
        private string Next(string category)
        {
            while (true)
            {
                var n = _counters[category] = _counters.GetValueOrDefault(category) + 1;
                var candidate = category switch
                {
                    "User" => UserName(n),
                    "Group" => T($"Groupe-{n:000}", $"Group-{n:000}"),
                    "DomainController" => $"DC-{n:00}",
                    "Computer" => T($"ORDI-{n:000}", $"COMP-{n:000}"),
                    "GMSA" => $"gmsa-{n:000}",
                    nameof(Kind.OrganizationalUnit) => $"OU-{n:000}",
                    nameof(Kind.Policy) => $"GPO-{n:000}",
                    nameof(Kind.Pso) => $"PSO-{n:000}",
                    nameof(Kind.Silo) => $"Silo-{n:00}",
                    nameof(Kind.Site) => $"Site-{n:00}",
                    nameof(Kind.SiteLink) => T($"Lien-{n:00}", $"Link-{n:00}"),
                    nameof(Kind.Host) => T($"hote-{n:000}", $"host-{n:000}"),
                    nameof(Kind.External) => T($"Externe-{n:000}", $"External-{n:000}"),
                    nameof(Kind.Value) => T($"valeur-{n:00}", $"value-{n:00}"),
                    _ => T($"Conteneur-{n:000}", $"Container-{n:000}")
                };
                if (!IsKept(candidate) && _used.Add(candidate)) return candidate;
            }
        }

        /// <summary>Identifiant réaliste (prenom.nom), tiré d'une liste mélangée ; au-delà, suivi d'un numéro.</summary>
        private string UserName(int n)
        {
            if (_userNames == null)
            {
                var (first, last) = _french ? (FirstNamesFr, LastNamesFr) : (FirstNamesEn, LastNamesEn);
                _userNames = first.SelectMany(f => last.Select(l => $"{f}.{l}")).ToList();
                Shuffle(_userNames);
            }
            var round = (n - 1) / _userNames.Count;
            var name = _userNames[(n - 1) % _userNames.Count];
            return round == 0 ? name : $"{name}{round + 1}";
        }

        private void Shuffle<T>(IList<T> list)
        {
            for (var i = list.Count - 1; i > 0; i--)
            {
                var j = _random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        // ─── Noms, descriptions et DN ────────────────────────────────────────────

        /// <summary>
        /// Renomme l'objet et ses descendants, et refait leur DN depuis l'arbre : le RDN d'un compte (CN=Jean Dupont)
        /// devient son pseudonyme. Un objet intégré garde son nom et reçoit la description de SMAD-X (l'administrateur a pu
        /// réécrire la sienne) ; les autres n'ont plus de description.
        /// </summary>
        private void Rename(ADObject o, string? parentDn)
        {
            var oldDn = o.DistinguishedName ?? string.Empty;
            string newDn;
            if (o.Type == ADObjectType.Domain)
            {
                _renamed++;
                o.Name = _newFqdn;
                o.Description = string.Format(LocalizationService.Instance["Desc.Domain"], _newFqdn);
                newDn = DomainDn(_newFqdn);
            }
            else
            {
                if (IsKept(o.Name))
                {
                    _kept++;
                    if (_keep == null) o.Description = _defaultDescriptions.GetValueOrDefault(DescriptionKey(o), string.Empty);
                }
                else
                {
                    _renamed++;
                    o.Name = _maps[KindOf(o)][o.Name];
                    if (_keep == null) o.Description = string.Empty;
                }
                // Une GPO garde la forme de son RDN : son GUID entre accolades
                var (type, value) = FirstRdn(oldDn);
                var rdn = $"{(type is null or "" || type.Equals("DC", StringComparison.OrdinalIgnoreCase) ? DefaultRdnType(o) : type)}="
                          + (value != null && IsGuidText(value) ? MapGuid(value) : EscapeRdn(o.Name));
                newDn = parentDn == null ? rdn : $"{rdn},{parentDn}";
            }
            if (oldDn.Length > 0)
                _dns.TryAdd(oldDn, newDn);
            o.DistinguishedName = newDn;
            foreach (var child in o.Children)
                Rename(child, newDn);
        }

        private static string DefaultRdnType(ADObject o) => o.Type == ADObjectType.OrganizationalUnit ? "OU" : "CN";

        private static string DomainDn(string fqdn) => string.Join(",", fqdn.Split('.').Select(label => "DC=" + label));

        /// <summary>Descriptions des objets d'un domaine neuf, dans la langue de SMAD-X.</summary>
        private static Dictionary<string, string> DefaultDescriptions()
        {
            var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in WindowsServerProfile.All)
                foreach (var o in Flatten(new ADDataService().CreateFreshDomainStructure("defaults.local", false, profile.Version)))
                    descriptions.TryAdd(DescriptionKey(o), o.Description);
            return descriptions;
        }

        private static string DescriptionKey(ADObject o) => $"{o.Type}|{o.Name}";

        // ─── Références ──────────────────────────────────────────────────────────

        private void MapReferences(ADObject o)
        {
            MapAll(o.MemberOf, MapPrincipal);
            MapAll(o.LinkedGPOs, MapPolicy);
            MapAll(o.EnforcedGPOs, MapPolicy);
            MapAll(o.DisabledGPOs, MapPolicy);
            MapAll(o.PSOAppliesTo, MapPrincipal);
            if (o.SiteName != null) o.SiteName = MapName(Kind.Site, o.SiteName);
            foreach (var delegation in o.Delegations)
            {
                delegation.TrusteeName = MapPrincipal(delegation.TrusteeName);
                delegation.TargetDN = MapDn(delegation.TargetDN);
            }
            MapAll(o.ServicePrincipalNames, MapSpn);
            MapAll(o.AllowedToDelegateTo, MapSpn);
            if (o.Owner != null) o.Owner = MapPrincipal(o.Owner);
            MapAll(o.GpoDenyInteractiveLogon, MapPrincipal);
            MapAll(o.GpoDenyRemoteInteractiveLogon, MapPrincipal);
            MapAll(o.GpoLocalAdmins, MapPrincipal);
            MapAll(o.GpoAppliesTo, MapPrincipal);
            MapAll(o.GpoReadableBy, MapPrincipal);
            // Le chemin d'un fichier nomme souvent un serveur ou l'établissement
            foreach (var id in o.GpoSettings?.Keys.Where(id => GpoSettings.Find(id) is not { Kind: not GpoSettingKind.Text }).ToList() ?? [])
                o.GpoSettings![id] = MapName(Kind.Value, o.GpoSettings[id]);
            MapAll(o.LocalAdmins, MapPrincipal);
            MapAll(o.Sessions, MapPrincipal);
            // Les valeurs comparées par un filtre WMI (un préfixe de nom de machine…) ; ProductType, un nombre, reste
            if (o.GpoWmiQuery != null)
                o.GpoWmiQuery = QuotedLiteral().Replace(o.GpoWmiQuery,
                    m => m.Value.Any(char.IsLetter) ? m.Value[0] + MapName(Kind.Value, m.Value[1..^1]) + m.Value[0] : m.Value);
            foreach (var silo in o.AuthenticationSilos ?? [])
            {
                silo.Name = MapName(Kind.Silo, silo.Name);
                silo.Description = string.Empty;
                MapAll(silo.Members, MapPrincipal);
                MapAll(silo.Computers, MapPrincipal);
            }
        }

        private void MapSites(ADSitesTopology topology)
        {
            foreach (var site in topology.Sites)
            {
                site.Name = MapName(Kind.Site, site.Name);
                site.Description = site.Location = string.Empty;
                MapAll(site.DomainControllers, MapDnsName);
                MapAll(site.LinkedGPOs, MapPolicy);
                MapAll(site.EnforcedGPOs, MapPolicy);
                MapAll(site.DisabledGPOs, MapPolicy);
                foreach (var subnet in site.Subnets)
                {
                    subnet.Cidr = MapSubnet(subnet.Cidr);
                    subnet.SiteName = MapName(Kind.Site, subnet.SiteName);
                    subnet.Description = subnet.Location = string.Empty;
                }
            }
            foreach (var link in topology.SiteLinks)
            {
                link.Name = MapName(Kind.SiteLink, link.Name);
                link.Description = string.Empty;
                MapAll(link.SiteNames, name => MapName(Kind.Site, name));
            }
        }

        private static void MapAll(IList<string>? values, Func<string, string> map)
        {
            if (values == null) return;
            for (var i = 0; i < values.Count; i++)
                values[i] = map(values[i]);
        }

        /// <summary>Pseudonyme d'un nom de l'espace ; un nom absent de l'arbre (objet supprimé, autre domaine) en reçoit un aussi.</summary>
        private string MapName(Kind kind, string name)
        {
            if (string.IsNullOrEmpty(name) || IsKept(name)) return name;
            var map = _maps[kind];
            if (!map.TryGetValue(name, out var mapped))
                map[name] = mapped = Next(kind.ToString());
            return mapped;
        }

        /// <summary>
        /// Compte ou groupe cité par son nom, comme l'arbre le nomme ; un ordinateur ou un gMSA par son sAMAccountName (NOM$),
        /// un mandataire d'un autre domaine (DOMAINE\nom, nom@domaine) ou par son SID quand l'import n'a pas pu le résoudre.
        /// </summary>
        private string MapPrincipal(string name)
        {
            if (string.IsNullOrEmpty(name) || IsKept(name)) return name;
            if (_maps[Kind.Principal].TryGetValue(name, out var mapped)) return mapped;
            if (name.EndsWith('$')) return MapPrincipal(name[..^1]) + "$";
            var backslash = name.LastIndexOf('\\');
            if (backslash > 0)
            {
                var prefix = name[..backslash];
                var domain = IsKept(prefix) ? prefix : string.Equals(prefix, _oldNetBios, StringComparison.OrdinalIgnoreCase) ? _newNetBios : MapDnsName(prefix);
                return $"{domain}\\{MapPrincipal(name[(backslash + 1)..])}";
            }
            var at = name.LastIndexOf('@');
            if (at > 0) return $"{MapPrincipal(name[..at])}@{MapDnsName(name[(at + 1)..])}";
            if (DomainSid().Match(name) is { Success: true } sid) return MapSid(sid);
            return MapName(Kind.External, name);
        }

        /// <summary>SID d'un compte du domaine : le RID reste, l'identifiant du domaine devient un identifiant fictif.</summary>
        private string MapSid(Match sid)
        {
            var rid = sid.Groups["rid"].Value;
            var domainPart = sid.Value[..^rid.Length];
            if (!_sids.TryGetValue(domainPart, out var fake))
                _sids[domainPart] = fake = $"S-1-5-21-{1000000000 + _sids.Count}-{2000000000 + _sids.Count}-{3000000000L + _sids.Count}";
            return fake + rid;
        }

        /// <summary>GPO liée : par son nom, ou par son DN quand l'import n'a pas trouvé la GPO.</summary>
        private string MapPolicy(string name) =>
            name.Contains('=') && name.Contains(',') ? MapDn(name) : MapName(Kind.Policy, name);

        /// <summary>
        /// DN cité par une délégation ou un lien : celui d'un objet de l'arbre, ou d'un objet sous un objet connu ; sinon,
        /// chaque composant est remplacé.
        /// </summary>
        private string MapDn(string dn)
        {
            if (string.IsNullOrEmpty(dn)) return dn;
            if (_dns.TryGetValue(dn, out var known)) return known;
            var rdns = SplitDn(dn);
            for (var i = 1; i < rdns.Count; i++)
                if (_dns.TryGetValue(string.Join(",", rdns.Skip(i)), out var parent))
                    return string.Join(",", rdns.Take(i).Select(MapRdn).Append(parent));
            var tail = rdns.Count;
            while (tail > 0 && rdns[tail - 1].TrimStart().StartsWith("DC=", StringComparison.OrdinalIgnoreCase))
                tail--;
            var dnsName = string.Join(".", rdns.Skip(tail).Select(r => r.Trim()[3..]));
            var head = rdns.Take(tail).Select(MapRdn);
            return string.Join(",", dnsName.Length == 0 ? head : head.Append(DomainDn(MapDnsName(dnsName))));
        }

        private string MapRdn(string rdn)
        {
            var equals = rdn.IndexOf('=');
            if (equals <= 0) return rdn;
            var value = rdn[(equals + 1)..];
            var plain = Unescape(value);
            if (IsGuidText(plain)) return rdn[..(equals + 1)] + MapGuid(plain);
            return IsKept(plain) ? rdn : rdn[..(equals + 1)] + EscapeRdn(MapName(Kind.External, plain));
        }

        /// <summary>SPN (service/hôte[:port][/nom]) : la classe de service reste, l'hôte et le nom suivent leur objet.</summary>
        private string MapSpn(string spn)
        {
            var slash = spn.IndexOf('/');
            if (slash <= 0) return spn;
            var parts = spn[(slash + 1)..].Split('/');
            var host = parts[0];
            var colon = host.IndexOf(':');
            var port = colon < 0 ? string.Empty
                : host[(colon + 1)..].All(char.IsDigit) ? host[colon..] : ":" + MapName(Kind.Value, host[(colon + 1)..]);
            parts[0] = MapDnsName(colon < 0 ? host : host[..colon]) + port;
            for (var i = 1; i < parts.Length; i++)
                parts[i] = MapDnsName(parts[i]);
            // La classe de service de la réplication DFS porte le GUID du domaine (Dfsr-12F9A27C-…)
            return GuidText().Replace(spn[..(slash + 1)], m => MapGuid(m.Value)) + string.Join('/', parts);
        }

        /// <summary>Nom DNS ou NetBIOS : le domaine devient le domaine pseudonymisé, un ordinateur son pseudonyme.</summary>
        private string MapDnsName(string name)
        {
            if (name.Length == 0 || IsKept(name)) return name;
            if (_oldFqdn.Length > 0)
            {
                if (string.Equals(name, _oldFqdn, StringComparison.OrdinalIgnoreCase)) return _newFqdn;
                if (name.EndsWith("." + _oldFqdn, StringComparison.OrdinalIgnoreCase))
                    return string.Join('.', name[..^(_oldFqdn.Length + 1)].Split('.').Select(MapHostLabel)) + "." + _newFqdn;
            }
            // Un nom d'un autre domaine (ou une adresse) devient un seul nom d'hôte
            return name.Contains('.') && !IsGuidText(name) ? MapName(Kind.Host, name) : MapHostLabel(name);
        }

        private string MapHostLabel(string label)
        {
            if (label.Length == 0 || KeptHostLabels.Contains(label)) return label;
            if (IsGuidText(label)) return MapGuid(label);
            if (_maps[Kind.Principal].TryGetValue(label, out var computer)) return computer;
            if (string.Equals(label, _oldNetBios, StringComparison.OrdinalIgnoreCase)) return _newNetBios;
            return MapName(Kind.Host, label);
        }

        /// <summary>GUID propre au domaine (GPO, agent de réplication d'un DC) : un autre, tiré au hasard, sous la même forme.</summary>
        private string MapGuid(string text)
        {
            if (!Guid.TryParse(text, out var guid) || KeptGuids.Contains(guid)) return text;
            if (!_guids.TryGetValue(guid, out var mapped))
            {
                var bytes = new byte[16];
                _random.NextBytes(bytes);
                _guids[guid] = mapped = new Guid(bytes);
            }
            var result = mapped.ToString(text.StartsWith('{') ? "B" : "D");
            return text.Any(char.IsAsciiLetterUpper) ? result.ToUpperInvariant() : result;
        }

        /// <summary>
        /// Sous-réseau remplacé par un bloc privé de même taille, 10.0.0.0/8 en IPv4 ou fd00::/8 en IPv6 : les adresses d'un
        /// établissement, souvent publiques, le désignent.
        /// </summary>
        private string MapSubnet(string cidr)
        {
            var map = _maps[Kind.Subnet];
            if (map.TryGetValue(cidr, out var known)) return known;
            var n = map.Count + 1;
            var slash = cidr.IndexOf('/');
            if (slash <= 0 || !IPAddress.TryParse(cidr[..slash], out var address) || !int.TryParse(cidr[(slash + 1)..], out var prefix))
                return map[cidr] = $"10.{n % 256}.0.0/16";
            if (address.AddressFamily == AddressFamily.InterNetworkV6)
                return map[cidr] = $"fd{n % 256:x2}::/{Math.Max(prefix, 16)}";
            prefix = Math.Clamp(prefix, 8, 32);
            var step = prefix < 16 ? 1 << (16 - prefix) : 1;
            return map[cidr] = $"10.{n * step % 256}.0.0/{prefix}";
        }

        // ─── Outils ──────────────────────────────────────────────────────────────

        private bool IsKept(string? name) => IsWellKnown(name) || _keep != null && _keep.Contains(Normalize(name!));

        private static bool IsWellKnown(string? name) =>
            string.IsNullOrWhiteSpace(name) || KeptNames.Value.Contains(Normalize(name)) || RodcKrbtgt().IsMatch(name)
            // SID bien connu (S-1-5-32-544, S-1-1-0…) : seuls ceux d'un domaine (S-1-5-21-…) le désignent
            || name.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase);

        private static string Normalize(string name) => name.Trim().Replace('’', '\'');

        private static bool IsGuidText(string text) =>
            Guid.TryParseExact(text, "B", out _) || Guid.TryParseExact(text, "D", out _);

        /// <summary>Premier RDN d'un DN : son type (CN, OU) et sa valeur, échappée comme dans le DN.</summary>
        private static (string? Type, string? Value) FirstRdn(string dn)
        {
            if (dn.Length == 0) return (null, null);
            var first = SplitDn(dn)[0];
            var equals = first.IndexOf('=');
            return equals > 0 ? (first[..equals].Trim(), first[(equals + 1)..]) : (null, null);
        }

        /// <summary>Composants d'un DN, découpés aux virgules non échappées.</summary>
        private static List<string> SplitDn(string dn)
        {
            var parts = new List<string>();
            var start = 0;
            for (var i = 0; i < dn.Length; i++)
            {
                if (dn[i] == '\\') i++;
                else if (dn[i] == ',')
                {
                    parts.Add(dn[start..i]);
                    start = i + 1;
                }
            }
            parts.Add(dn[start..]);
            return parts;
        }

        private static string EscapeRdn(string value)
        {
            var escaped = new StringBuilder();
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (",+\"\\<>;=".Contains(c) || i == 0 && c is '#' or ' ' || i == value.Length - 1 && c == ' ')
                    escaped.Append('\\');
                escaped.Append(c);
            }
            return escaped.ToString();
        }

        private static string Unescape(string value)
        {
            var plain = new StringBuilder();
            for (var i = 0; i < value.Length; i++)
            {
                if (value[i] == '\\' && i + 1 < value.Length) i++;
                plain.Append(value[i]);
            }
            return plain.ToString();
        }

        private static IEnumerable<ADObject> Flatten(ADObject root) =>
            new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
