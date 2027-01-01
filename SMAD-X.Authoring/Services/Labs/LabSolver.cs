using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services.Audit;
using SMADX.Services.Tiering;
using static SMADX.Services.Audit.AuditContext;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Solution proposée par Studio : le domaine corrigé (aux dates du départ), le nombre de corrections faites et les
    /// règles d'audit qui restent en échec ; les objectifs non atteints se lisent dans la validation.
    /// </summary>
    public sealed record ProposedSolution(ADRootDocument Solution, int Fixes, IReadOnlyList<string> RemainingRules);

    /// <summary>
    /// Propose une solution à n'importe quel exercice : chaque constat de l'audit du domaine de départ reçoit la
    /// correction que décrit la fiche de sa règle, sans rien supprimer (on désactive, on retire une appartenance ou une
    /// délégation, on renouvelle un mot de passe).
    /// <para>
    /// Les corrections se font une à une, la plus grave d'abord, et un groupe avant ses membres : couper l'imbrication
    /// d'un groupe corrige tous ceux qui en héritent. L'audit est refait après chacune, car une correction en appelle
    /// parfois une autre (sorti d'un groupe protégé, le compte garde adminCount). Une correction qui ferait tomber une
    /// garde de l'exercice (l'appartenance ou la délégation légitime qu'il faut garder) est annulée. Ce que l'audit ne
    /// voit pas, ou ce qu'une garde interdit de corriger ainsi, reste au formateur, à faire dans SMAD-X.
    /// </para>
    /// </summary>
    public static class LabSolver
    {
        private const int MaxFixes = 300;

        public static ProposedSolution Propose(LabDefinition lab)
        {
            var options = ADDataService.SerializerOptions;
            ADRootDocument Copy(ADRootDocument source)
            {
                var copy = JsonSerializer.Deserialize<ADRootDocument>(JsonSerializer.Serialize(source, options), options)!;
                ADDataService.RestoreParentReferences(copy.Domain, null);
                return copy;
            }
            var document = Copy(lab.Start);
            // Aux dates du départ : la solution se décale ensuite comme lui (voir LabService.PrepareSolution)
            var now = lab.ReferenceDate;
            var start = Copy(lab.Start).Domain;
            var guards = new LabDefinition { Id = lab.Id, ReferenceDate = lab.ReferenceDate, Start = lab.Start, Objectives = lab.Objectives.Where(o => o.Guard).ToList() };
            bool GuardBroken(ADObject current) =>
                guards.Objectives.Count > 0 && new LabGrader().Grade(guards, start, current, now).Objectives.Any(o => !o.Passed);

            var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fixes = 0;
            while (fixes < MaxFixes)
            {
                var context = new AuditContext(document.Domain, now);
                var candidates = new ADSecurityAuditService().Run(document.Domain, now).Findings
                    .Where(f => !rejected.Contains(Key(f)))
                    // D'abord ce qui rend tout le monde privilégié : les constats qui en découlent n'ont alors plus à être corrigés
                    .OrderBy(f => f.Rule.Id == "PRIV-06" ? 0 : 1)
                    .ThenBy(f => f.Severity)
                    .ThenBy(f => f.Object.Type == ADObjectType.Group ? 0 : 1);
                var applied = false;
                foreach (var finding in candidates)
                {
                    var before = JsonSerializer.Serialize(document, options);
                    if (!Fix(finding, context, document.Domain, now))
                    {
                        rejected.Add(Key(finding));
                        continue;
                    }
                    if (GuardBroken(document.Domain))
                    {
                        // Cette correction ferait tomber une garde : on revient en arrière
                        document = JsonSerializer.Deserialize<ADRootDocument>(before, options)!;
                        ADDataService.RestoreParentReferences(document.Domain, null);
                        rejected.Add(Key(finding));
                        continue;
                    }
                    fixes++;
                    applied = true;
                    break;
                }
                if (!applied) break;
            }

            // Les objets que l'exercice demande de créer (une OU, un groupe, un compte), comme l'apprenant les crée dans SMAD-X
            fixes += CreateMissing(lab.Objectives.Where(o => !o.Guard).Select(o => o.Check).ToList(), document.Domain, now);

            // Puis ce que demandent les objectifs et que l'audit ne corrige pas : une délégation à donner, une appartenance, une option
            foreach (var objective in lab.Objectives.Where(o => !o.Guard))
            {
                var before = JsonSerializer.Serialize(document, options);
                if (!Satisfy(objective.Check, document.Domain, now, lab.Objectives.Select(o => o.Check).ToList())) continue;
                if (GuardBroken(document.Domain))
                {
                    document = JsonSerializer.Deserialize<ADRootDocument>(before, options)!;
                    ADDataService.RestoreParentReferences(document.Domain, null);
                    continue;
                }
                fixes++;
            }
            var remaining = new ADSecurityAuditService().Run(document.Domain, now).FailedRules.Select(r => r.Id).ToList();
            return new ProposedSolution(document, fixes, remaining);
        }

        /// <summary>
        /// Crée les objets que nomment les objectifs et que le domaine n'a pas encore, avec leur type : l'objet d'un
        /// « existe » ou d'un « se trouve dans » qui précise son type, l'OU ou le conteneur visé, le groupe d'une appartenance,
        /// d'une étendue ou d'un type, la GPO et la PSO. Chacun est créé comme dans SMAD-X (étendue et type par défaut,
        /// tier de son conteneur ; une PSO forte et prioritaire sur les autres, comme l'apprenant la règle), dans le
        /// conteneur où un objectif le range s'il existe déjà, sinon à sa place par défaut
        /// (Users, Computers, Policies…). Les OU d'abord, les parents avant les enfants ; un objectif « se trouve dans » range
        /// ensuite ce qui n'est pas à sa place. Rend le nombre d'objets créés.
        /// </summary>
        private static int CreateMissing(IReadOnlyList<LabCheck> checks, ADObject domain, DateTime now)
        {
            var objects = LabDomainBuilder.Flatten(domain).ToList();
            bool Exists(string name) => objects.Any(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)
                                                         || string.Equals(o.DistinguishedName, name, StringComparison.OrdinalIgnoreCase));

            // Le type de chaque nom à créer, et le conteneur où un objectif le range
            var wanted = new List<(string Name, ADObjectType Type)>();
            var placeOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Want(string? name, ADObjectType? type)
            {
                if (string.IsNullOrWhiteSpace(name) || type is null || name.Contains('=') || Exists(name)) return;
                if (wanted.All(w => !string.Equals(w.Name, name, StringComparison.OrdinalIgnoreCase))) wanted.Add((name, type.Value));
            }
            foreach (var c in checks)
                switch (c.Type)
                {
                    case LabCheckType.ObjectExists:
                        Want(c.Object, c.ObjectType);
                        break;
                    case LabCheckType.InContainer:
                        Want(c.Container, ADObjectType.OrganizationalUnit);
                        Want(c.Object, c.ObjectType);
                        if (c.Object != null && c.Container != null) placeOf.TryAdd(c.Object, c.Container);
                        break;
                    case LabCheckType.MemberOf:
                        Want(c.Group, ADObjectType.Group);
                        Want(c.Object, c.ObjectType);
                        break;
                    case LabCheckType.GroupScopeIs or LabCheckType.GroupCategoryIs:
                        Want(c.Object, ADObjectType.Group);
                        break;
                    case LabCheckType.GpoApplies:
                        Want(c.Object, ADObjectType.Policy);
                        break;
                    case LabCheckType.GpoLinked:
                        Want(c.Object, ADObjectType.Policy);
                        Want(c.Container, ADObjectType.OrganizationalUnit);
                        break;
                    case LabCheckType.PsoAppliesTo:
                        Want(c.Object, ADObjectType.PasswordSettingsObject);
                        break;
                }
            // Un nom vu d'abord sans type (le conteneur d'un objet) prend le type que précise un « existe »
            foreach (var c in checks.Where(c => c.Type == LabCheckType.ObjectExists && c.Object != null && c.ObjectType != null))
            {
                var i = wanted.FindIndex(w => string.Equals(w.Name, c.Object, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) wanted[i] = (wanted[i].Name, c.ObjectType!.Value);
            }

            ADObject? Child(ADObject parent, string name) => parent.Children.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
            ADObject DefaultPlace(ADObjectType type) => type switch
            {
                ADObjectType.User or ADObjectType.Group => Child(domain, "Users"),
                ADObjectType.Computer => Child(domain, "Computers"),
                ADObjectType.GMSA => Child(domain, "Managed Service Accounts"),
                ADObjectType.Policy => Child(domain, "System") is { } system ? Child(system, "Policies") : null,
                ADObjectType.PasswordSettingsObject => Child(domain, "System") is { } system ? Child(system, "Password Settings Container") : null,
                _ => null
            } ?? domain;

            var created = 0;
            // Les OU et conteneurs d'abord, un parent avant ses enfants : on crée ce dont le conteneur voulu existe
            var pending = wanted.OrderBy(w => w.Type is ADObjectType.OrganizationalUnit or ADObjectType.Container ? 0 : 1).ToList();
            while (pending.Count > 0)
            {
                var progress = false;
                foreach (var (name, type) in pending.ToList())
                {
                    ADObject? parent = DefaultPlace(type);
                    if (placeOf.TryGetValue(name, out var place))
                    {
                        var targets = LabGrader.FindContainers(objects, place);
                        var waiting = targets.Count == 0 && pending.Any(p => string.Equals(p.Name, place, StringComparison.OrdinalIgnoreCase));
                        if (waiting) continue;
                        if (targets.Count > 0) parent = targets[0];
                    }
                    var o = new ADObject(name, type)
                    {
                        Parent = parent,
                        Tier = type is ADObjectType.Policy or ADObjectType.PasswordSettingsObject ? null : parent.Tier,
                        CreatedDate = now,
                        ModifiedDate = now
                    };
                    // Une PSO se règle comme le ferait l'apprenant : forte, et prioritaire sur celles qui existent déjà
                    if (type == ADObjectType.PasswordSettingsObject)
                    {
                        var precedences = objects.Where(x => x.Type == ADObjectType.PasswordSettingsObject && x.PSOPrecedence != null).Select(x => x.PSOPrecedence!.Value);
                        o.PSOPrecedence = Math.Max(1, precedences.DefaultIfEmpty(11).Min() - 1);
                        o.PSOComplexityEnabled = true;
                        o.PSOPasswordHistoryCount = 24;
                        Strengthen(o);
                    }
                    parent.Children.Add(o);
                    o.UpdateDistinguishedName();
                    objects.Add(o);
                    pending.Remove((name, type));
                    created++;
                    progress = true;
                }
                // Des conteneurs qui s'attendent l'un l'autre : le premier est créé à sa place par défaut
                if (!progress)
                    placeOf.Remove(pending[0].Name);
            }
            return created;
        }

        /// <summary>Atteint directement un objectif déclaratif ; faux s'il est déjà atteint ou ne se fait pas ainsi.</summary>
        private static bool Satisfy(LabCheck check, ADObject domain, DateTime now, IReadOnlyList<LabCheck> all)
        {
            var c = new AuditContext(domain, now);
            ADObject? Find(string? name, ADObjectType? type = null) => name == null ? null
                : c.Objects.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase) && (type is null || o.Type == type));
            var o = Find(check.Object, check.ObjectType);
            switch (check.Type)
            {
                case LabCheckType.DelegationExists when Find(check.Target) is { } target && c.Principal(check.Trustee!) is { } trustee && check.RightCategory is { } category:
                    if (target.Delegations.Any(d => !d.IsInherited && d.RightCategory == category && string.Equals(d.TrusteeName, trustee.Name, StringComparison.OrdinalIgnoreCase)))
                        return false;
                    LabDomainBuilder.Delegate(target, trustee.Name, trustee.Type switch { ADObjectType.Group => TrusteeType.Group, ADObjectType.Computer => TrusteeType.Computer, _ => TrusteeType.User },
                        RightName(category), category, target.Tier ?? string.Empty);
                    return true;
                case LabCheckType.DelegationOnly:
                    var allowed = check.AllowedCategories ?? [];
                    var extra = c.Objects.SelectMany(x => x.Delegations.Where(d => !d.IsInherited && !allowed.Contains(d.RightCategory)
                                                                                   && string.Equals(d.TrusteeName, check.Trustee, StringComparison.OrdinalIgnoreCase)).Select(d => (x, d))).ToList();
                    foreach (var (x, d) in extra) x.Delegations.Remove(d);
                    return extra.Count > 0;
                case LabCheckType.MemberOf when o != null && c.Group(check.Group!) is { } group:
                    if (check.Effective ? c.EffectiveGroups(o).Contains(group) : o.MemberOf.Contains(group.Name, StringComparer.OrdinalIgnoreCase)) return false;
                    o.MemberOf.Add(group.Name);
                    return true;
                case LabCheckType.NotMemberOf when o != null:
                    var direct = o.MemberOf.FirstOrDefault(g => string.Equals(g, check.Group, StringComparison.OrdinalIgnoreCase));
                    return direct != null && o.MemberOf.Remove(direct);
                case LabCheckType.HasFlag when o != null && check.Flag is { } flag:
                    return SetFlag(o, flag);
                case LabCheckType.NotHasFlag when o != null && check.Flag is { } flag:
                    return ClearFlag(o, flag);
                case LabCheckType.TierIs when o != null && check.Tier != null && o.Tier != check.Tier:
                    o.Tier = check.Tier;
                    return true;
                // L'objectif demande que l'objet disparaisse : c'est la seule suppression que fait Studio
                case LabCheckType.ObjectAbsent when o?.Parent != null:
                    return o.Parent.Children.Remove(o);
                // Découverte : l'objet va dans l'OU, le groupe change d'étendue ou de type, la GPO se lie, la PSO s'applique
                // (ce qui manquait a été créé avant, voir CreateMissing)
                case LabCheckType.InContainer when o != null && LabGrader.FindContainers(c.Objects, check.Container) is [var container, ..]:
                    // Ni déjà atteint, ni une OU qu'on mettrait dans elle-même ou sous l'une de ses OU
                    for (var above = container; above != null; above = above.Parent)
                        if (above == o) return false;
                    if (LabGrader.IsMet(check, domain, now) || o.Parent == null) return false;
                    TierMigrationService.Move(o, container);
                    return true;
                case LabCheckType.GroupScopeIs when Find(check.Object, ADObjectType.Group) is { } g && check.Scope is { } scope:
                    if ((g.GroupScope ?? ADGroupScope.Global) == scope) return false;
                    g.GroupScope = scope;
                    return true;
                case LabCheckType.GroupCategoryIs when Find(check.Object, ADObjectType.Group) is { } g && check.Category is { } groupCategory:
                    if ((g.GroupCategory ?? ADGroupCategory.Security) == groupCategory) return false;
                    g.GroupCategory = groupCategory;
                    return true;
                case LabCheckType.GpoLinked when Find(check.Object, ADObjectType.Policy) is { } gpo && LabGrader.FindContainers(c.Objects, check.Container) is [var linkTo, ..] containers:
                    if (containers.Any(x => x.IsLinkActive(gpo.Name))) return false;
                    (containers.FirstOrDefault(x => x.IsLinkDisabled(gpo.Name)) ?? linkTo).LinkActive(gpo.Name);
                    return true;
                case LabCheckType.PsoAppliesTo when Find(check.Object, ADObjectType.PasswordSettingsObject) is { } pso && Find(check.Target) is { } appliesTo:
                    if (pso.PSOAppliesTo.Contains(appliesTo.Name, StringComparer.OrdinalIgnoreCase)) return false;
                    pso.PSOAppliesTo.Add(appliesTo.Name);
                    return true;
                case LabCheckType.GpoApplies or LabCheckType.GpoNotApplies or LabCheckType.ResultantSetting when !LabGrader.IsMet(check, domain, now):
                    return SatisfyPolicy(check, domain, now, all);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Stratégie résultante : lève un à un les refus qui empêchent la GPO de s'appliquer (lien, filtrage, lecture, filtre
        /// WMI, héritage bloqué), ou fait passer devant celle qui donne la valeur attendue. Faux si l'objectif reste manqué :
        /// le formateur le fait alors dans SMAD-X.
        /// </summary>
        private static bool SatisfyPolicy(LabCheck check, ADObject domain, DateTime now, IReadOnlyList<LabCheck> all)
        {
            var c = new AuditContext(domain, now);
            ADObject? Find(string? name, ADObjectType type) => c.Objects.FirstOrDefault(o => o.Type == type && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
            var user = Find(check.Target, ADObjectType.User);
            if (Find(user == null ? check.Target : check.Computer, ADObjectType.Computer) is not { } computer) return false;
            var target = user ?? computer;
            List<GpoLinkResult> Links(ADObject gpo)
            {
                var report = new AuditContext(domain, now).Policies.Resultant(computer, user);
                return (user != null ? report.UserLinks : report.ComputerLinks).Where(l => l.Gpo == gpo).ToList();
            }

            void MakeApply(ADObject gpo)
            {
                for (var i = 0; i < 6; i++)
                {
                    var links = Links(gpo);
                    if (links.Any(l => l.Applies)) return;
                    if (links.Count == 0)
                    {
                        for (var holder = target.Parent; holder != null; holder = holder.Parent)
                            if (holder.Type is ADObjectType.OrganizationalUnit or ADObjectType.Domain)
                            {
                                holder.LinkedGPOs.Add(gpo.Name);
                                break;
                            }
                        continue;
                    }
                    switch (links[0].Refusal)
                    {
                        case GpoRefusal.InheritanceBlocked:
                            links[0].Holder.SetEnforced(gpo.Name, true);
                            break;
                        case GpoRefusal.LinkDisabled:
                            links[0].Holder.SetLinkDisabled(gpo.Name, false);
                            break;
                        case GpoRefusal.GpoDisabled:
                            gpo.GpoStatus = null;
                            break;
                        case GpoRefusal.SecurityFiltering:
                            gpo.GpoAppliesTo!.Add(target.Name);
                            break;
                        case GpoRefusal.ComputerCannotRead:
                            (gpo.GpoReadableBy ??= new()).Add(c.BuiltIn.Local("Domain Computers"));
                            break;
                        case GpoRefusal.WmiFilter:
                            gpo.GpoComputerFilter = null;
                            gpo.GpoWmiQuery = null;
                            break;
                    }
                }
            }

            void MakeNotApply(ADObject gpo)
            {
                // Un autre objectif veut cette GPO pour quelqu'un d'autre : c'est le filtrage de sécurité qui les sépare
                var wanted = all.Where(x => x.Type == LabCheckType.GpoApplies && string.Equals(x.Object, gpo.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(x => Find(x.Target, ADObjectType.User) ?? Find(x.Target, ADObjectType.Computer)).OfType<ADObject>().Where(x => x != target).ToList();
                if (wanted.Count > 0)
                {
                    gpo.GpoAppliesTo = new(wanted.Select(w => w.MemberOf.FirstOrDefault(g => c.EffectiveGroups(target).All(x => !string.Equals(x.Name, g, StringComparison.OrdinalIgnoreCase))) ?? w.Name).Distinct(StringComparer.OrdinalIgnoreCase));
                    if (wanted.Any(w => w.Type == ADObjectType.User) && gpo.GpoReadableBy == null) gpo.GpoReadableBy = [c.BuiltIn.Local("Domain Computers")];
                    return;
                }
                foreach (var link in Links(gpo).Where(l => l.Applies))
                    if (!link.Enforced && target.Parent is { Type: ADObjectType.OrganizationalUnit } ou && link.Holder != ou) ou.BlockGpoInheritance = true;
                    else link.Holder.Unlink(gpo.Name);
            }

            switch (check.Type)
            {
                case LabCheckType.GpoApplies when Find(check.Object, ADObjectType.Policy) is { } gpo:
                    MakeApply(gpo);
                    break;
                case LabCheckType.GpoNotApplies when Find(check.Object, ADObjectType.Policy) is { } gpo:
                    MakeNotApply(gpo);
                    break;
                case LabCheckType.ResultantSetting when check.Setting is { } setting:
                    ADObject? Winner() => new AuditContext(domain, now).Policies.Resultant(computer, user).Setting(setting)?.Winner;
                    if (check.Value == null)
                    {
                        if (Winner() is { } unwanted) MakeNotApply(unwanted);
                        break;
                    }
                    var carrier = c.Objects.FirstOrDefault(o => o.Type == ADObjectType.Policy && string.Equals(o.GpoSettings?.GetValueOrDefault(setting), check.Value, StringComparison.OrdinalIgnoreCase));
                    if (carrier == null)
                    {
                        // Aucune GPO ne donne la valeur : celle qui l'emporte change d'avis, sinon une GPO déjà appliquée la reçoit
                        var report = c.Policies.Resultant(computer, user);
                        var editable = Winner() ?? (GpoSettings.Find(setting)?.Side == GpoSettingSide.User ? report.UserLinks : report.ComputerLinks)
                            .FirstOrDefault(l => l.Applies && !l.Gpo.Name.StartsWith("Default Domain", StringComparison.OrdinalIgnoreCase))?.Gpo;
                        if (editable != null) (editable.GpoSettings ??= new(StringComparer.Ordinal))[setting] = check.Value;
                        break;
                    }
                    MakeApply(carrier);
                    // Battue par une GPO de la même OU : l'ordre des liens suffit
                    while (Winner() is { } rival && rival != carrier && Links(carrier).FirstOrDefault(l => l.Applies)?.Holder is { } holder
                           && holder.LinkedGPOs.IndexOf(rival.Name) is >= 0 and var above && above < holder.LinkedGPOs.IndexOf(carrier.Name) && holder.MoveLink(carrier.Name, true)) { }
                    if (Winner() != carrier && Links(carrier).FirstOrDefault(l => l.Applies) is { } losing) losing.Holder.SetEnforced(carrier.Name, true);
                    break;
            }
            return LabGrader.IsMet(check, domain, now);
        }

        /// <summary>Nom du droit d'une délégation, comme l'import les nomme.</summary>
        private static string RightName(RightCategory category) => ADDelegation.DefaultRight(category);

        private static string Key(AuditFinding finding) => $"{finding.Rule.Id}|{finding.Object.DistinguishedName}|{finding.Detail}";

        /// <summary>Applique la correction du constat ; faux si elle ne change rien.</summary>
        private static bool Fix(AuditFinding finding, AuditContext c, ADObject domain, DateTime now)
        {
            var o = finding.Object;
            switch (finding.Rule.Id)
            {
                // Un compte de service n'a pas à être privilégié ; le service passe à un gMSA
                case "KRB-01":
                    var removed = RemoveMemberships(o, g => c.ProtectedGroups.Contains(g) || c.IsMemberOfAny(g, c.ProtectedGroups), c);
                    o.AdminCount = false;
                    return MoveToGmsa(o, c, now) || removed;
                case "KRB-02":
                    return MoveToGmsa(o, c, now);
                case "KRB-03" or "KRB-04":
                    return ClearFlag(o, ADAccountFlags.DontRequirePreauth);
                case "KRB-05" or "PWD-04":
                    return Renew(o, now.AddDays(-1));
                case "DLG-01":
                    return ClearFlag(o, ADAccountFlags.TrustedForDelegation);
                case "DLG-02":
                    return ClearFlag(o, ADAccountFlags.TrustedToAuthForDelegation) | RemoveDelegationToDc(o, c);
                case "DLG-03":
                    return RemoveDelegationToDc(o, c);
                case "DLG-04":
                    return SetFlag(o, ADAccountFlags.NotDelegated);
                case "PWD-01" or "PWD-02":
                    return ClearFlag(o, ADAccountFlags.PasswordNeverExpires);
                case "PWD-03":
                    Renew(o, now.AddDays(-1));
                    return ClearFlag(o, ADAccountFlags.PasswordNotRequired);
                case "PWD-05":
                    return Renew(o, now.AddDays(-5));
                case "PWD-07":
                    return Renew(o, now.AddDays(-10));
                // Hors d'usage : désactivé, il sera supprimé après une période d'observation
                case "PWD-06" or "ACC-01" or "ACC-02":
                    return SetFlag(o, ADAccountFlags.AccountDisabled);
                case "PWD-08":
                    if (domain.PSOMinPasswordLength >= 12) return false;
                    domain.PSOMinPasswordLength = 12;
                    return true;
                case "PWD-09":
                    return Strengthen(c.EffectivePasswordPolicy(o));
                case "ACC-03":
                    if (domain.MachineAccountQuota is 0) return false;
                    domain.MachineAccountQuota = 0;
                    return true;
                case "PRIV-01":
                    if (o.AdminCount) return false;
                    o.AdminCount = true;
                    return true;
                case "PRIV-02":
                    if (!o.AdminCount) return false;
                    o.AdminCount = false;
                    return true;
                // Groupes qui doivent rester vides : leurs membres en sortent (les droits utiles passent par délégation)
                case "PRIV-03":
                    var emptied = false;
                    foreach (var member in c.DirectMembers(o).ToList())
                        emptied |= member.MemberOf.Remove(o.Name);
                    return emptied;
                case "PRIV-04":
                    return o.MemberOf.Remove("DnsAdmins");
                case "PRIV-05":
                    var tier0 = TierZero();
                    if (o.Tier == tier0) return false;
                    o.Tier = tier0;
                    return true;
                // Domain Users, Domain Computers… sortent du groupe qui leur donne le domaine, même s'il le fait par imbrication
                case "PRIV-06":
                    return RemoveMemberships(o, g => c.ProtectedGroups.Contains(g) || c.ControlsDomain(g) || AuditRules.PrivilegedGroupsOf(c, g).Count > 0, c);
                case "ACL-01":
                    o.Owner = c.BuiltIn.Local("Domain Admins");
                    return true;
                // La première permission d'un chemin de contrôle : le propriétaire redevient Domain Admins, ou l'ACE est retirée
                case "ACL-02" when finding.Args is [_, _, _, AttackPaths.AttackEdgeKind kind, string from, ..]:
                    if (kind == AttackPaths.AttackEdgeKind.Owner)
                    {
                        if (string.Equals(o.Owner, c.BuiltIn.Local("Domain Admins"), StringComparison.OrdinalIgnoreCase)) return false;
                        o.Owner = c.BuiltIn.Local("Domain Admins");
                        return true;
                    }
                    return RemoveDelegations(o, d => AuditRules.ControlRights.Contains(d.Effective)
                        && (from.Length == 0 ? AttackPaths.AttackPathService.AnyUserTrustees.Contains(c.BuiltIn.English(d.TrusteeName)) : string.Equals(d.TrusteeName, from, StringComparison.OrdinalIgnoreCase)));
                case "ACL-03" when finding.Args is [string trusteeName, string right, ..]:
                    return RemoveDelegations(o, d => string.Equals(d.TrusteeName, trusteeName, StringComparison.OrdinalIgnoreCase) && string.Equals(d.Right, right, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(d.TrusteeName, trusteeName, StringComparison.OrdinalIgnoreCase) && d.Right.StartsWith("DS-Replication-Get-Changes", StringComparison.OrdinalIgnoreCase) && right.StartsWith("DS-Replication", StringComparison.OrdinalIgnoreCase));
                // Une session d'administrateur sur une machine moins sensible : elle se ferme
                case "TIER-04" when finding.Args is [string machine, ..]:
                    return RemoveAll(c.Objects.FirstOrDefault(m => m.Type == ADObjectType.Computer && m.Name == machine)?.Sessions, s => string.Equals(s, o.Name, StringComparison.OrdinalIgnoreCase)) > 0;
                case "LAPS-01":
                    if (o.LapsPasswordExpiration != null) return false;
                    o.LapsPasswordExpiration = now.AddDays(LabDomainBuilder.LapsRenewalDays - 1);
                    return true;
                // Une appartenance qui fait monter de tier : on la retire
                case "TIER-01":
                    var tier = TierLevel(o);
                    return RemoveMemberships(o, g => TierLevel(g) < tier || c.EffectiveGroups(g).Any(h => TierLevel(h) < tier), c);
                // Une GPO d'un tier inférieur liée plus haut : on la délie de là
                case "TIER-02":
                    var unlinked = false;
                    foreach (var container in c.Objects.Where(x => x.Type is ADObjectType.OrganizationalUnit or ADObjectType.Domain && TierLevel(x) < TierLevel(o)))
                        unlinked |= container.Unlink(o.Name);
                    return unlinked;
                // Une délégation confiée à un tier inférieur, ou un administrateur local d'un tier inférieur : on la retire
                case "TIER-03":
                    var target = TierLevel(o);
                    bool Lower(string name) => c.Principal(name) is { } trustee && TierLevel(trustee) > target;
                    var removedAdmins = RemoveAll(o.LocalAdmins, Lower);
                    return RemoveDelegations(o, d => AuditRules.ControlRights.Contains(d.Effective) && Lower(d.TrusteeName)) || removedAdmins > 0;
                // Le modèle de cloisonnement du domaine : ce qui en manque est rétabli (comme en rejouant son déploiement),
                // et chaque objet va dans l'OU de son rôle et de son tier (Tier 0 pour un objet privilégié)
                case "TIER-05" when TierModelCatalog.Find(domain.TierModel) is { } model:
                    return TierModelService.Apply(domain, model, now, registerTiers: false).Total > 0;
                case "TIER-06" or "TIER-07" or "TIER-08" when TierModelCatalog.Find(domain.TierModel) is { } model:
                    return TierMigrationService.Place(domain, model, o, now);
                // Un compte privilégié hors d'un silo appliqué : il y entre (le sien, sinon le premier silo appliqué), son silo
                // passe en mode « appliquer », et il rejoint Protected Users pour que NTLM ne contourne pas la stratégie
                case "TIER-09" when domain.AuthenticationSilos is { Count: > 0 } silos:
                    var silo = c.Silos.SiloOf(o) ?? silos.FirstOrDefault(s => s.Enforced) ?? silos[0];
                    if (c.Silos.SiloOf(o) == null) silo.Members.Add(o.Name);
                    silo.Enforced = true;
                    if (!c.Silos.KerberosOnly(o) && c.Group("Protected Users") is { } protectedUsers) o.MemberOf.Add(protectedUsers.Name);
                    return true;
                // Une boucle d'imbrication : on retire une appartenance de la boucle
                case "GRP-01":
                    var back = o.MemberOf.FirstOrDefault(name => c.Group(name) is { } g && c.EffectiveGroups(g).Contains(o));
                    return back != null && o.MemberOf.Remove(back);
                default:
                    return false;
            }
        }

        private static bool ClearFlag(ADObject o, ADAccountFlags flag)
        {
            if (!o.AccountFlags.HasFlag(flag)) return false;
            o.AccountFlags &= ~flag;
            return true;
        }

        private static bool SetFlag(ADObject o, ADAccountFlags flag)
        {
            if (o.AccountFlags.HasFlag(flag)) return false;
            o.AccountFlags |= flag;
            return true;
        }

        private static bool Renew(ADObject o, DateTime date)
        {
            if (o.PwdLastSet >= date) return false;
            o.PwdLastSet = date;
            return true;
        }

        /// <summary>Retire les appartenances directes qui répondent au critère ; vrai si l'une a été retirée.</summary>
        private static bool RemoveMemberships(ADObject o, Func<ADObject, bool> matches, AuditContext c)
        {
            var groups = o.MemberOf.Where(name => c.Group(name) is { } g && matches(g)).ToList();
            foreach (var name in groups) o.MemberOf.Remove(name);
            return groups.Count > 0;
        }

        /// <summary>Retire d'une liste (administrateurs locaux, sessions) les noms qui répondent au critère ; renvoie leur nombre.</summary>
        private static int RemoveAll(System.Collections.ObjectModel.ObservableCollection<string>? names, Func<string, bool> matches)
        {
            if (names == null) return 0;
            var removed = names.Where(matches).ToList();
            foreach (var name in removed) names.Remove(name);
            return removed.Count;
        }

        /// <summary>Retire les délégations directes de l'objet qui répondent au critère ; vrai si l'une a été retirée.</summary>
        private static bool RemoveDelegations(ADObject o, Func<ADDelegation, bool> matches)
        {
            var removed = o.Delegations.Where(d => !d.IsInherited && matches(d)).ToList();
            foreach (var d in removed) o.Delegations.Remove(d);
            return removed.Count > 0;
        }

        private static bool RemoveDelegationToDc(ADObject o, AuditContext c)
        {
            var dcs = c.DomainControllers.Select(dc => dc.Name).ToList();
            var toDc = o.AllowedToDelegateTo.Where(spn => dcs.Any(dc => spn.Contains(dc, StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var spn in toDc) o.AllowedToDelegateTo.Remove(spn);
            return toDc.Count > 0;
        }

        /// <summary>Politique d'au moins 12 caractères, renouvelée au moins tous les ans.</summary>
        private static bool Strengthen(ADObject policy)
        {
            var changed = false;
            if (policy.PSOMinPasswordLength is not >= 12) { policy.PSOMinPasswordLength = 12; changed = true; }
            if (policy.PSOMaxPasswordAgeDays is 0 or > AuditRules.PrivilegedPasswordRenewalMaxDays) { policy.PSOMaxPasswordAgeDays = 365; changed = true; }
            return changed;
        }

        /// <summary>
        /// Migration vers un gMSA : le service et ses SPN passent à un compte de service géré, l'ancien compte est
        /// désactivé (il sera supprimé quand l'application aura été vérifiée).
        /// </summary>
        private static bool MoveToGmsa(ADObject account, AuditContext c, DateTime now)
        {
            if (account.ServicePrincipalNames.Count == 0 || account.Parent == null) return false;
            var gmsa = new ADObject("gmsa-" + account.Name, ADObjectType.GMSA)
            {
                Tier = account.Tier, Owner = c.BuiltIn.Local("Domain Admins"), Description = account.Description,
                PwdLastSet = now.AddDays(-1), LastLogonTimestamp = now, CreatedDate = now.AddDays(-2), ModifiedDate = now.AddDays(-1)
            };
            gmsa.Parent = account.Parent;
            account.Parent.Children.Add(gmsa);
            gmsa.UpdateDistinguishedNameTree();
            foreach (var spn in account.ServicePrincipalNames)
                gmsa.ServicePrincipalNames.Add(spn);
            account.ServicePrincipalNames.Clear();
            account.AccountFlags |= ADAccountFlags.AccountDisabled;
            return true;
        }

        private static string TierZero() =>
            TierConfigurationService.Instance.Tiers.FirstOrDefault(t => t.Level == 0)?.Name ?? "Tier 0";
    }
}
