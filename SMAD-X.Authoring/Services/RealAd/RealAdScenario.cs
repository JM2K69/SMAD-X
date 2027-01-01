using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Labs;

namespace SMADX.Services.RealAd
{
    /// <summary>
    /// Un exercice du scénario : son domaine de départ tel que SMAD-X le donne, et le même domaine tel qu'un vrai AD le
    /// rendra une fois le script passé (dates du jour, ni session ni administrateur local hors du domaine, ni paramètre
    /// de GPO, ni silo).
    /// </summary>
    /// <param name="Lab">L'exercice, ses objets intégrés sous leur nom anglais : les scripts les retrouvent par leur SID.</param>
    public sealed record RealAdLab(LabDefinition Lab, ADObject Start, ADObject RealLike, IReadOnlyList<string> Gaps)
    {
        /// <summary>L'exercice tel que l'enseignant l'a écrit : celui du sujet et de la fiche de travail.</summary>
        public required LabDefinition Original { get; init; }
    }

    /// <summary>
    /// Un objet du vrai domaine que le script crée ou modifie. <see cref="RelativeDn"/> est son DN sans le suffixe du
    /// domaine (vide pour le domaine lui-même) : le script le complète par le DN du domaine où il tourne.
    /// </summary>
    public sealed class RealAdObject
    {
        public required string RelativeDn { get; init; }
        public required ADObjectType Type { get; init; }
        public required string Name { get; init; }
        /// <summary>Absent du domaine neuf : le script le crée.</summary>
        public required bool IsNew { get; init; }
        public required string ParentRelativeDn { get; init; }
        /// <summary>L'objet dans le premier exercice qui l'apporte (description, réglages de PSO).</summary>
        public required ADObject Source { get; init; }
        public string? Description { get; set; }
        public ADGroupScope? GroupScope { get; set; }
        public ADGroupCategory? GroupCategory { get; set; }
        public ADAccountFlags AddFlags { get; set; }
        public ADAccountFlags RemoveFlags { get; set; }
        public SortedSet<string> AddMemberOf { get; } = new(StringComparer.OrdinalIgnoreCase);
        public SortedSet<string> RemoveMemberOf { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>SPN avec {FQDN} et {DC} à la place du nom du domaine et du contrôleur de l'exercice.</summary>
        public List<string> AddSpns { get; } = new();
        public List<string> AllowedToDelegateTo { get; } = new();
        public bool SetAdminCount { get; set; }
        public string? Owner { get; set; }
        public List<string> AddGpoLinks { get; } = new();
        /// <summary>GPO dont le lien, ajouté ou déjà là, devient appliqué (« Enforced »).</summary>
        public List<string> EnforceGpoLinks { get; } = new();
        /// <summary>GPO dont le lien, ajouté ou déjà là, est désactivé.</summary>
        public List<string> DisableGpoLinks { get; } = new();
        /// <summary>État de la GPO ; null : tous les paramètres sont activés.</summary>
        public GpoStatus? GpoStatus { get; set; }
        /// <summary>Ordre des liens de l'exercice, du lien 1 au dernier, quand il n'est pas celui dans lequel ils s'ajoutent.</summary>
        public List<string>? GpoLinkOrder { get; set; }
        public bool BlockGpoInheritance { get; set; }
        /// <summary>Filtrage de sécurité de la GPO ; null : celui d'une GPO neuve.</summary>
        public List<string>? GpoAppliesTo { get; set; }
        public List<string> GpoReadableBy { get; } = new();
        public SortedDictionary<string, string> GpoSettings { get; } = new(StringComparer.Ordinal);
        public List<ADDelegation> AddDelegations { get; } = new();
        public List<string> PsoAppliesTo { get; } = new();
        /// <summary>Expiration du mot de passe LAPS, en jours à partir du lancement du script.</summary>
        public double? LapsDays { get; set; }
        public SortedSet<string> Labs { get; } = new(StringComparer.Ordinal);

        public bool HasChanges =>
            IsNew || AddFlags != 0 || RemoveFlags != 0 || AddMemberOf.Count > 0 || RemoveMemberOf.Count > 0 || AddSpns.Count > 0
            || AllowedToDelegateTo.Count > 0 || SetAdminCount || Owner != null || AddGpoLinks.Count > 0 || EnforceGpoLinks.Count > 0 || DisableGpoLinks.Count > 0 || GpoStatus != null || AddDelegations.Count > 0
            || GpoLinkOrder != null || BlockGpoInheritance || GpoAppliesTo != null || GpoReadableBy.Count > 0 || GpoSettings.Count > 0
            || PsoAppliesTo.Count > 0 || LapsDays != null;
    }

    /// <summary>Politique de mot de passe du domaine : seuls les réglages que les exercices changent.</summary>
    public sealed class RealAdDomainPolicy
    {
        public int? MinPasswordLength { get; set; }
        public int? PasswordHistoryCount { get; set; }
        public bool? ComplexityEnabled { get; set; }
        public int? MaxPasswordAgeDays { get; set; }
        public int? MinPasswordAgeDays { get; set; }
        public int? LockoutThreshold { get; set; }
        public int? LockoutDurationMinutes { get; set; }
        public int? LockoutObservationWindowMinutes { get; set; }
        public int? MachineAccountQuota { get; set; }

        public bool HasPasswordChanges =>
            MinPasswordLength != null || PasswordHistoryCount != null || ComplexityEnabled != null || MaxPasswordAgeDays != null
            || MinPasswordAgeDays != null || LockoutThreshold != null || LockoutDurationMinutes != null || LockoutObservationWindowMinutes != null;
    }

    /// <summary>
    /// Un ou plusieurs exercices de SMAD-X réunis dans un seul vrai domaine : ce que chacun ajoute à un domaine neuf
    /// (objets, appartenances, options des comptes, délégations, GPO, PSO), mis en commun. Un examen sur vrai AD tient
    /// ainsi sur une seule machine virtuelle, même quand chaque exercice se corrige en trois commandes. Le script de mise
    /// en place, la correction Pester et le blueprint HV-LAB partent de ce scénario.
    /// </summary>
    public sealed class RealAdScenario
    {
        /// <summary>Nom du contrôleur de domaine des exercices et du domaine neuf de SMAD-X.</summary>
        public const string LabDcName = "DC01";

        public required IReadOnlyList<RealAdLab> Labs { get; init; }
        public required WindowsServerVersion Version { get; init; }

        /// <summary>« 2022 » : l'année de <see cref="Version"/>, pour le blueprint et la notice.</summary>
        public string VersionYear => Year(Version);

        /// <summary>Le motif de base HV-LAB du contrôleur : toute base Windows Server de cette année, quelle que soit l'édition.</summary>
        public string BasePattern => $"WindowsServer{VersionYear}*";
        /// <summary>Le nom DNS du domaine du premier exercice : celui que le blueprint propose.</summary>
        public required string DomainName { get; init; }
        public required bool French { get; init; }
        public required DateTime Now { get; init; }
        /// <summary>Objets créés ou modifiés, les parents avant leurs enfants.</summary>
        public required IReadOnlyList<RealAdObject> Objects { get; init; }
        public required RealAdDomainPolicy Policy { get; init; }
        /// <summary>Conflits entre exercices et noms à adapter : le scénario a fait un choix, l'enseignant doit le savoir.</summary>
        public required IReadOnlyList<string> Warnings { get; init; }

        public string Culture => French ? "fr-FR" : "en-US";
        public bool NeedsLaps => Objects.Any(o => o.LapsDays != null || o.AddDelegations.Any(d => d.Effective == RightCategory.ReadLapsPassword));
        public bool NeedsKdsRootKey => Objects.Any(o => o.IsNew && o.Type == ADObjectType.GMSA);

        public string T(string fr, string en) => French ? fr : en;

        /// <summary>
        /// Réunit les exercices dans un domaine. Les noms des objets restent ceux des exercices : un nom pris par deux
        /// objets différents (un compte d'un exercice, un groupe d'un autre) n'est créé qu'une fois et signalé.
        /// </summary>
        /// <param name="french">Langue des messages du scénario et des scripts.</param>
        public static RealAdScenario Build(IReadOnlyList<LabDefinition> labs, DateTime now, bool french)
        {
            if (labs.Count == 0) throw new ArgumentException("No lab.", nameof(labs));
            string Tr(string fr, string en) => french ? fr : en;
            var service = new LabService();
            var warnings = new List<string>();
            var objects = new Dictionary<string, RealAdObject>(StringComparer.OrdinalIgnoreCase);
            var order = new List<RealAdObject>();
            var byName = new Dictionary<string, RealAdObject>(StringComparer.OrdinalIgnoreCase);
            var policy = new RealAdDomainPolicy();
            var policyFrom = new Dictionary<string, string>();
            var realLabs = new List<RealAdLab>();
            var fillers = 0;

            var starts = labs.Select(l => (original: l, lab: WithEnglishNames(l, warnings, french)))
                .Select(l => (l.original, l.lab, start: service.PrepareStart(l.lab, now).Domain)).ToList();
            var versions = starts.Select(s => s.start.ServerVersion ?? WindowsServerProfile.DefaultVersion).Distinct().ToList();
            var version = versions.Max();
            if (versions.Count > 1)
                warnings.Add(Tr($"Les exercices partent de versions différentes de Windows Server ({string.Join(", ", versions.Select(Year))}) : le domaine sera en {Year(version)}.",
                                $"The labs start from different Windows Server versions ({string.Join(", ", versions.Select(Year))}): the domain will run {Year(version)}."));

            foreach (var (original, lab, start) in starts)
            {
                var labVersion = start.ServerVersion ?? WindowsServerProfile.DefaultVersion;
                var baseline = new ADDataService().CreateFreshDomainStructure(start.Name, false, labVersion);
                var suffix = DomainSuffix(start.DistinguishedName);
                var baselineByDn = Flatten(baseline).ToDictionary(o => Relative(o.DistinguishedName, suffix), StringComparer.OrdinalIgnoreCase);
                var startDns = new HashSet<string>(Flatten(start).Select(o => Relative(o.DistinguishedName, suffix)), StringComparer.OrdinalIgnoreCase);
                var fqdn = start.Name;
                var realLike = RealLike(service, lab, now, baseline, suffix);
                var involved = Involved(lab, realLike, now);

                foreach (var removed in baselineByDn.Where(kv => !startDns.Contains(kv.Key)).Select(kv => kv.Value))
                    warnings.Add(Tr($"{lab.Id} : « {removed.Name} » manque au départ de l'exercice ; le script ne supprime pas d'objet d'un domaine neuf.",
                                    $"{lab.Id}: « {removed.Name} » is missing from the lab's start; the script deletes no object of a new domain."));

                foreach (var o in Flatten(start))
                {
                    var rel = Relative(o.DistinguishedName, suffix);
                    baselineByDn.TryGetValue(rel, out var b);
                    // Le domaine : sa politique de mot de passe, puis ses délégations et ses GPO liées comme tout objet
                    if (o.Type == ADObjectType.Domain) MergePolicy(policy, policyFrom, o, b!, lab.Id, warnings, french);

                    if (!objects.TryGetValue(rel, out var target))
                    {
                        if (b == null && byName.TryGetValue(o.Name, out var other) && IsPrincipal(o.Type) && IsPrincipal(other.Type))
                        {
                            // Deux noms qui ne diffèrent que par la casse dans le même exercice : SMAD-X les confond aussi
                            if (other.Labs.Contains(lab.Id))
                                warnings.Add(Tr($"{lab.Id} : « {o.Name} » ({rel}) et « {other.Name} » ({other.RelativeDn}) ne diffèrent que par la casse ; un vrai AD n'en accepte qu'un, et SMAD-X les confond aussi : seul « {other.Name} » est créé, avec les droits et les membres des deux.",
                                                $"{lab.Id}: « {o.Name} » ({rel}) and « {other.Name} » ({other.RelativeDn}) differ only by case; a real AD accepts only one, and SMAD-X treats them as one too: only « {other.Name} » is created, with the rights and members of both."));
                            // Deux employés de remplissage du même nom : sans effet. Un objet de l'exercice : à savoir
                            else if (involved.Contains(o.Name))
                                warnings.Add(Tr($"{lab.Id} : « {o.Name} » ({rel}) porte le nom d'un objet d'un autre exercice ({other.RelativeDn}) ; seul le premier est créé, et cet exercice peut en être faussé.",
                                                $"{lab.Id}: « {o.Name} » ({rel}) has the name of another lab's object ({other.RelativeDn}); only the first one is created, and this lab may be skewed."));
                            else fillers++;
                            continue;
                        }
                        target = new RealAdObject
                        {
                            RelativeDn = rel,
                            Type = o.Type,
                            Name = o.Name,
                            IsNew = b == null,
                            ParentRelativeDn = o.Parent is { } p ? Relative(p.DistinguishedName, suffix) : "",
                            Source = o,
                            Description = b == null ? ShortDescription(o.Description) : null,
                            GroupScope = b == null ? o.GroupScope : null,
                            GroupCategory = b == null ? o.GroupCategory : null
                        };
                        objects[rel] = target;
                        order.Add(target);
                        if (IsPrincipal(o.Type) || o.Type is ADObjectType.Policy or ADObjectType.PasswordSettingsObject) byName.TryAdd(o.Name, target);
                    }
                    else if (target.Type != o.Type)
                    {
                        warnings.Add(Tr($"{lab.Id} : {rel} est un objet {o.Type} ici et {target.Type} dans un autre exercice ; il garde le second.",
                                        $"{lab.Id}: {rel} is a {o.Type} here and a {target.Type} in another lab; it stays a {target.Type}."));
                        continue;
                    }
                    target.Labs.Add(lab.Id);
                    MergeObject(target, o, b, fqdn, lab, now, warnings, french);
                }

                realLabs.Add(new RealAdLab(lab, start, realLike, []) { Original = original });
            }
            if (fillers > 0)
                warnings.Add(Tr($"{fillers} compte(s) sans rôle dans leur exercice portaient le nom d'un compte d'un autre exercice : un seul de chaque nom est créé.",
                                $"{fillers} account(s) with no part in their lab had the name of another lab's account: only one of each name is created."));

            // Les manques de chaque exercice : ce que le vrai domaine n'aura pas, et les objectifs qui n'y mesureront rien
            var withGaps = realLabs.Select(l => l with { Gaps = Gaps(l, now, french) }).ToList();

            return new RealAdScenario
            {
                Labs = withGaps,
                Version = version,
                DomainName = starts[0].start.Name,
                French = french,
                Now = now,
                Objects = order.Where(o => o.HasChanges).ToList(),
                Policy = policy,
                Warnings = warnings.Distinct().ToList()
            };
        }

        /// <summary>
        /// L'exercice avec les noms anglais des objets intégrés, dans son domaine et dans ses objectifs. Tiré de l'export d'un
        /// AD en français, il cite « Admins du domaine » : ce groupe serait créé à côté du vrai. Le script et la correction
        /// désignent un objet intégré par son nom anglais et le retrouvent par son SID, quelle que soit la langue du vrai domaine.
        /// </summary>
        private static LabDefinition WithEnglishNames(LabDefinition lab, List<string> warnings, bool french)
        {
            var options = ADDataService.SerializerOptions;
            var copy = JsonSerializer.Deserialize<LabDefinition>(JsonSerializer.Serialize(lab, options), options)!;
            var domain = copy.Start.Domain;
            ADDataService.RestoreParentReferences(domain, null);
            var before = Flatten(domain).Select(o => (Object: o, o.Name)).ToList();
            var renamed = BuiltInPrincipals.UseEnglishNames(domain);
            if (renamed.Count == 0) return lab;

            // Une OU peut porter le nom d'un groupe intégré (« Utilisateurs ») : une délégation vise l'OU, tout autre objectif le
            // premier objet de ce nom, et du type demandé, comme la correction de SMAD-X
            string? Map(string? name) => name != null ? renamed.GetValueOrDefault(name, name) : null;
            IEnumerable<ADObject> Named(string? name) =>
                before.Where(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)).Select(b => b.Object);
            foreach (var check in copy.Objectives.Select(o => o.Check))
            {
                if (Named(check.Object).FirstOrDefault(o => check.ObjectType is null || o.Type == check.ObjectType) is not { } target || IsPrincipal(target.Type))
                    check.Object = Map(check.Object);
                if (check.Type != LabCheckType.DelegationExists || Named(check.Target).All(o => IsPrincipal(o.Type)))
                    check.Target = Map(check.Target);
                check.Group = Map(check.Group);
                check.Trustee = Map(check.Trustee);
            }

            foreach (var (o, name) in before.Where(b => IsPrincipal(b.Object.Type) && b.Name != b.Object.Name))
                if (BuiltInPrincipals.NameOf(o.BuiltInSid) != o.Name)
                    warnings.Add(french
                        ? $"{lab.Id} : « {name} » porte le nom d'un objet intégré sans en être un ; il est créé sous le nom « {o.Name} »."
                        : $"{lab.Id}: « {name} » has the name of a built-in object without being one; it is created as « {o.Name} ».");
                else if (!BuiltInPrincipals.IsWindowsName(o.BuiltInSid, name))
                    warnings.Add(french
                        ? $"{lab.Id} : « {name} » est l'objet intégré {o.Name} ; le script le retrouve par son SID et ne le renomme pas : il garde le nom que Windows lui donne."
                        : $"{lab.Id}: « {name} » is the built-in object {o.Name}; the script finds it by its SID and does not rename it: it keeps the name Windows gives it.");
            return copy;
        }

        /// <summary>Les noms qu'un exercice met en jeu : ses objectifs, les constats et les chemins d'attaque de son départ.</summary>
        private static HashSet<string> Involved(LabDefinition lab, ADObject domain, DateTime now)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in lab.Objectives.Select(o => o.Check))
                foreach (var n in new[] { c.Object, c.Group, c.Trustee, c.Target, c.Container, c.Computer }.OfType<string>()) names.Add(n);
            names.UnionWith(new ADSecurityAuditService().Run(domain, now).Findings.Select(f => f.Object.Name));
            foreach (var path in new AttackPathService(domain, now).PathsToDomainControl())
                names.UnionWith(new[] { path.Start }.Concat(path.Steps.Select(s => s.To)).Select(n => n.Object?.Name).OfType<string>());
            return names;
        }

        /// <summary>
        /// La description d'un objet pour l'AD : la première ligne de sa fiche SMAD-X, sans la mise en forme Markdown,
        /// 200 caractères au plus (l'attribut description en accepte 1024, sur une ligne).
        /// </summary>
        public static string? ShortDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return null;
            var line = description.Replace("\r", "").Split('\n').Select(l => l.Trim().TrimStart('#', '>', '-', '*', ' ').Replace("**", "").Trim())
                .FirstOrDefault(l => l.Length > 0);
            if (line is null) return null;
            return line.Length > 200 ? line[..197].TrimEnd() + "…" : line;
        }

        private static string Year(WindowsServerVersion version) => version.ToString().Replace("Server", "");

        private static bool IsPrincipal(ADObjectType type) => type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA;

        public static IEnumerable<ADObject> Flatten(ADObject root)
        {
            yield return root;
            foreach (var child in root.Children)
                foreach (var o in Flatten(child)) yield return o;
        }

        /// <summary>Le suffixe DC=…,DC=… d'un DN.</summary>
        public static string DomainSuffix(string dn)
        {
            var index = dn.IndexOf("DC=", StringComparison.OrdinalIgnoreCase);
            return index < 0 ? dn : dn[index..];
        }

        public static string Relative(string dn, string suffix)
        {
            if (string.Equals(dn, suffix, StringComparison.OrdinalIgnoreCase)) return "";
            return dn.EndsWith("," + suffix, StringComparison.OrdinalIgnoreCase) ? dn[..^(suffix.Length + 1)] : dn;
        }

        private static bool IsDefaultOwner(string? owner) =>
            string.IsNullOrWhiteSpace(owner) || owner is "Domain Admins" or "Administrators" or "SYSTEM" or "Enterprise Admins";

        private static string DelegationKey(ADDelegation d) => $"{d.TrusteeName}|{d.Effective}|{d.Right}".ToLowerInvariant();

        private static void MergeObject(RealAdObject target, ADObject o, ADObject? b, string fqdn, LabDefinition lab, DateTime now,
                                        List<string> warnings, bool french)
        {
            string Tr(string fr, string en) => french ? fr : en;
            var add = o.AccountFlags & ~(b?.AccountFlags ?? 0);
            var remove = (b?.AccountFlags ?? 0) & ~o.AccountFlags;
            if ((add & target.RemoveFlags) != 0 || (remove & target.AddFlags) != 0)
                warnings.Add(Tr($"{lab.Id} : les options de « {o.Name} » contredisent celles d'un autre exercice ({add | remove}) ; celles qui l'activent l'emportent.",
                                $"{lab.Id}: the options of « {o.Name} » contradict another lab's ({add | remove}); the ones that turn them on win."));
            target.AddFlags |= add;
            target.RemoveFlags = (target.RemoveFlags | remove) & ~target.AddFlags;

            foreach (var g in o.MemberOf.Except(b?.MemberOf ?? [], StringComparer.OrdinalIgnoreCase)) target.AddMemberOf.Add(g);
            if (b != null)
                foreach (var g in b.MemberOf.Except(o.MemberOf, StringComparer.OrdinalIgnoreCase))
                    if (!target.AddMemberOf.Contains(g)) target.RemoveMemberOf.Add(g);
            target.RemoveMemberOf.ExceptWith(target.AddMemberOf);

            foreach (var spn in o.ServicePrincipalNames.Except(b?.ServicePrincipalNames ?? [], StringComparer.OrdinalIgnoreCase))
                AddDistinct(target.AddSpns, Tokenize(spn, fqdn));
            foreach (var spn in o.AllowedToDelegateTo.Except(b?.AllowedToDelegateTo ?? [], StringComparer.OrdinalIgnoreCase))
                AddDistinct(target.AllowedToDelegateTo, Tokenize(spn, fqdn));
            if (o.AdminCount && b?.AdminCount != true) target.SetAdminCount = true;

            if (!string.Equals(o.Owner, b?.Owner, StringComparison.OrdinalIgnoreCase) && !(b == null && IsDefaultOwner(o.Owner)) && !string.IsNullOrWhiteSpace(o.Owner))
            {
                if (target.Owner != null && !string.Equals(target.Owner, o.Owner, StringComparison.OrdinalIgnoreCase))
                    warnings.Add(Tr($"{lab.Id} : « {o.Name} » a pour propriétaire {o.Owner} ici et {target.Owner} dans un autre exercice ; il garde {target.Owner}.",
                                    $"{lab.Id}: « {o.Name} » is owned by {o.Owner} here and by {target.Owner} in another lab; it stays {target.Owner}'s."));
                else target.Owner = o.Owner;
            }

            foreach (var gpo in o.LinkedGPOs.Except(b?.LinkedGPOs ?? [], StringComparer.OrdinalIgnoreCase)) AddDistinct(target.AddGpoLinks, gpo);
            foreach (var gpo in o.Enforced().Except(b?.Enforced() ?? [], StringComparer.OrdinalIgnoreCase)) AddDistinct(target.EnforceGpoLinks, gpo);
            foreach (var gpo in o.DisabledLinks().Except(b?.DisabledLinks() ?? [], StringComparer.OrdinalIgnoreCase)) AddDistinct(target.DisableGpoLinks, gpo);
            if (o.GpoStatus != b?.GpoStatus) target.GpoStatus ??= o.GpoStatus;

            var added = (b?.LinkedGPOs ?? []).Concat(o.LinkedGPOs.Except(b?.LinkedGPOs ?? [], StringComparer.OrdinalIgnoreCase));
            if (!o.LinkedGPOs.SequenceEqual(added.Where(g => o.LinkedGPOs.Contains(g, StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase))
                target.GpoLinkOrder ??= o.LinkedGPOs.ToList();
            target.BlockGpoInheritance |= o.BlockGpoInheritance && b?.BlockGpoInheritance != true;
            if (o.GpoAppliesTo is { } appliesTo && b?.GpoAppliesTo == null) target.GpoAppliesTo = (target.GpoAppliesTo ?? []).Union(appliesTo, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var reader in (o.GpoReadableBy ?? []).Except(b?.GpoReadableBy ?? [], StringComparer.OrdinalIgnoreCase)) AddDistinct(target.GpoReadableBy, reader);
            foreach (var (id, value) in o.GpoSettings ?? [])
                if (b?.GpoSettings?.GetValueOrDefault(id) != value && !target.GpoSettings.TryAdd(id, value) && target.GpoSettings[id] != value)
                    warnings.Add(Tr($"{lab.Id} : la GPO « {o.Name} » règle {id} autrement dans un autre exercice ; elle garde « {target.GpoSettings[id]} ».",
                                    $"{lab.Id}: the GPO « {o.Name} » sets {id} differently in another lab; it keeps « {target.GpoSettings[id]} »."));

            var baseKeys = new HashSet<string>((b?.Delegations ?? []).Where(d => !d.IsInherited).Select(DelegationKey));
            var known = new HashSet<string>(target.AddDelegations.Select(DelegationKey));
            foreach (var d in o.Delegations.Where(d => !d.IsInherited && !baseKeys.Contains(DelegationKey(d))))
                if (known.Add(DelegationKey(d))) target.AddDelegations.Add(d);

            foreach (var subject in o.PSOAppliesTo.Except(b?.PSOAppliesTo ?? [], StringComparer.OrdinalIgnoreCase)) AddDistinct(target.PsoAppliesTo, subject);

            if (o.LapsPasswordExpiration is { } laps && b?.LapsPasswordExpiration == null)
                target.LapsDays ??= Math.Round((laps - now).TotalDays, 2);
        }

        private static void AddDistinct(List<string> list, string value)
        {
            if (!list.Contains(value, StringComparer.OrdinalIgnoreCase)) list.Add(value);
        }

        /// <summary>
        /// Un SPN sans le nom du domaine de l'exercice ni celui de son contrôleur : {FQDN} et {DC}, que le script remplace
        /// par ceux du domaine où il tourne.
        /// </summary>
        public static string Tokenize(string spn, string fqdn)
        {
            var parts = spn.Split('/');
            if (parts.Length < 2) return spn;
            var hostAndPort = parts[1].Split(':');
            var host = hostAndPort[0];
            if (host.Equals(LabDcName, StringComparison.OrdinalIgnoreCase)) host = "{DC}";
            else if (host.Equals($"{LabDcName}.{fqdn}", StringComparison.OrdinalIgnoreCase)) host = "{DC}.{FQDN}";
            else if (host.Equals(fqdn, StringComparison.OrdinalIgnoreCase)) host = "{FQDN}";
            else if (host.EndsWith("." + fqdn, StringComparison.OrdinalIgnoreCase)) host = host[..^(fqdn.Length + 1)] + ".{FQDN}";
            hostAndPort[0] = host;
            parts[1] = string.Join(":", hostAndPort);
            for (var i = 2; i < parts.Length; i++)
                if (parts[i].Equals(fqdn, StringComparison.OrdinalIgnoreCase)) parts[i] = "{FQDN}";
            return string.Join("/", parts);
        }

        private static void MergePolicy(RealAdDomainPolicy policy, Dictionary<string, string> from, ADObject o, ADObject b, string labId,
                                        List<string> warnings, bool french)
        {
            void Set<TValue>(string name, TValue? value, TValue? fresh, Func<TValue?> get, Action<TValue?> set) where TValue : struct
            {
                if (Nullable.Equals(value, fresh) || value == null) return;
                var current = get();
                if (current != null && !Nullable.Equals(current, value))
                {
                    warnings.Add(french
                        ? $"{labId} : {name} vaut {value} ici et {current} dans {from[name]} ; le domaine garde {current}."
                        : $"{labId}: {name} is {value} here and {current} in {from[name]}; the domain keeps {current}.");
                    return;
                }
                set(value);
                from.TryAdd(name, labId);
            }
            Set("MinPasswordLength", o.PSOMinPasswordLength, b.PSOMinPasswordLength, () => policy.MinPasswordLength, v => policy.MinPasswordLength = v);
            Set("PasswordHistoryCount", o.PSOPasswordHistoryCount, b.PSOPasswordHistoryCount, () => policy.PasswordHistoryCount, v => policy.PasswordHistoryCount = v);
            Set("ComplexityEnabled", o.PSOComplexityEnabled, b.PSOComplexityEnabled, () => policy.ComplexityEnabled, v => policy.ComplexityEnabled = v);
            Set("MaxPasswordAge", o.PSOMaxPasswordAgeDays, b.PSOMaxPasswordAgeDays, () => policy.MaxPasswordAgeDays, v => policy.MaxPasswordAgeDays = v);
            Set("MinPasswordAge", o.PSOMinPasswordAgeDays, b.PSOMinPasswordAgeDays, () => policy.MinPasswordAgeDays, v => policy.MinPasswordAgeDays = v);
            Set("LockoutThreshold", o.PSOLockoutThreshold, b.PSOLockoutThreshold, () => policy.LockoutThreshold, v => policy.LockoutThreshold = v);
            Set("LockoutDuration", o.PSOLockoutDurationMinutes, b.PSOLockoutDurationMinutes, () => policy.LockoutDurationMinutes, v => policy.LockoutDurationMinutes = v);
            Set("LockoutObservationWindow", o.PSOLockoutObservationWindowMinutes, b.PSOLockoutObservationWindowMinutes, () => policy.LockoutObservationWindowMinutes, v => policy.LockoutObservationWindowMinutes = v);
            Set("ms-DS-MachineAccountQuota", o.MachineAccountQuota, b.MachineAccountQuota, () => policy.MachineAccountQuota, v => policy.MachineAccountQuota = v);
        }

        /// <summary>
        /// Le départ de l'exercice tel qu'un vrai domaine le rendra après le script : mots de passe et connexions du
        /// jour, aucune session, les administrateurs locaux que l'import lit (Domain Admins), ni paramètre de GPO ni silo.
        /// </summary>
        private static ADObject RealLike(LabService service, LabDefinition lab, DateTime now, ADObject baseline, string suffix)
        {
            var domain = service.PrepareStart(lab, now).Domain;
            var baselineByDn = Flatten(baseline).ToDictionary(o => Relative(o.DistinguishedName, suffix), StringComparer.OrdinalIgnoreCase);
            domain.AuthenticationSilos = null;
            foreach (var o in Flatten(domain))
            {
                baselineByDn.TryGetValue(Relative(o.DistinguishedName, suffix), out var b);
                if (o.IsAccount)
                {
                    if (o.PwdLastSet != null) o.PwdLastSet = now;
                    o.LastLogonTimestamp = null;
                    o.CreatedDate = now;
                }
                if (o.Type == ADObjectType.Computer)
                {
                    o.Sessions = null;
                    if (b == null || !string.Equals(o.Name, LabDcName, StringComparison.OrdinalIgnoreCase))
                        o.LocalAdmins = new ObservableCollection<string>(["Domain Admins"]);
                    else o.LocalAdmins = b.LocalAdmins is { } admins ? new ObservableCollection<string>(admins) : null;
                }
                if (o.Type == ADObjectType.Policy)
                {
                    o.GpoDenyInteractiveLogon = b?.GpoDenyInteractiveLogon;
                    o.GpoDenyRemoteInteractiveLogon = b?.GpoDenyRemoteInteractiveLogon;
                    o.GpoLocalAdmins = b?.GpoLocalAdmins;
                    o.GpoReplaceLocalAdmins = b?.GpoReplaceLocalAdmins ?? false;
                    o.GpoComputerFilter = b?.GpoComputerFilter;
                    o.GpoWmiQuery = b?.GpoWmiQuery;
                }
            }
            return domain;
        }

        /// <summary>
        /// Ce que le vrai domaine n'aura pas : constats et chemins d'attaque du départ qui n'y apparaîtront pas, et
        /// objectifs déjà atteints sans rien faire (ils ne mesurent rien dans le vrai domaine).
        /// </summary>
        private static List<string> Gaps(RealAdLab lab, DateTime now, bool french)
        {
            string Tr(string fr, string en) => french ? fr : en;
            var gaps = new List<string>();
            var audit = new ADSecurityAuditService();
            var startFindings = audit.Run(lab.Start, now).Findings.Select(f => (f.Rule.Id, f.Object.Name)).ToHashSet();
            var realFindings = audit.Run(lab.RealLike, now).Findings.Select(f => (f.Rule.Id, f.Object.Name)).ToHashSet();
            foreach (var (rule, name) in startFindings.Except(realFindings).OrderBy(x => x.Id).ThenBy(x => x.Name))
                gaps.Add(Tr($"Constat {rule} sur « {name} » : absent du vrai domaine ({Cause(rule, french)}).",
                            $"Finding {rule} on « {name} »: missing from the real domain ({Cause(rule, french)})."));
            foreach (var (rule, name) in realFindings.Except(startFindings).OrderBy(x => x.Id).ThenBy(x => x.Name))
                gaps.Add(Tr($"Constat {rule} sur « {name} » : en plus dans le vrai domaine.",
                            $"Finding {rule} on « {name} »: extra in the real domain."));

            var startPaths = new AttackPathService(lab.Start, now).PathsOutsideTier0().Select(p => NodeLabel(p.Start, french)).ToHashSet();
            var realPaths = new AttackPathService(lab.RealLike, now).PathsOutsideTier0().Select(p => NodeLabel(p.Start, french)).ToHashSet();
            foreach (var source in startPaths.Except(realPaths).Order())
                gaps.Add(Tr($"Chemin d'attaque depuis « {source} » : absent du vrai domaine (sessions et administrateurs locaux ne sont pas dans l'AD).",
                            $"Attack path from « {source} »: missing from the real domain (sessions and local administrators are not in AD)."));

            var result = new LabGrader().Grade(lab.Lab, lab.Start, lab.RealLike, now);
            foreach (var objective in result.Objectives.Where(o => o.Passed && !o.Objective.Guard))
            {
                // Déjà atteint au départ dans SMAD-X aussi : rien ne change (un objectif « garder » par exemple)
                var atStart = new LabGrader().Grade(lab.Lab, lab.Start, lab.Start, now).Objectives.First(o => o.Objective.Id == objective.Objective.Id);
                if (atStart.Passed) continue;
                gaps.Add(Tr($"Objectif « {objective.Objective.Title.Resolve("fr-FR")} » : déjà atteint dans le vrai domaine, il ne mesure rien.",
                            $"Objective « {objective.Objective.Title.Resolve("en-US")} »: already met in the real domain, it measures nothing."));
            }
            return gaps;
        }

        /// <summary>Pourquoi un constat du départ manque au vrai domaine : les dates ne se reculent pas, le reste n'est pas dans l'AD.</summary>
        /// <summary>
        /// Le nom d'une source de chemin dans la langue du scénario : « N'importe quel utilisateur du domaine » vient des
        /// textes de SMAD-X, dont la langue est celle de l'interface de SMAD-X, pas forcément celle de Studio.
        /// </summary>
        public static string NodeLabel(AttackNode node, bool french) =>
            string.Equals(node.Id, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase)
                ? SMADX.Services.LocalizationService.Instance.Translate("AttackPath.AnyUser", french ? "fr-FR" : "en-US")
                : node.Label;

        private static string Cause(string ruleId, bool french) => ruleId switch
        {
            "KRB-05" or "PWD-04" or "PWD-05" or "PWD-06" or "PWD-07" or "ACC-02" =>
                french ? "un script ne recule pas une date : mot de passe ou connexion du jour" : "a script cannot move a date back: today's password or logon",
            _ when ruleId.StartsWith("TIER-", StringComparison.Ordinal) =>
                french ? "sessions, administrateurs locaux et ouvertures de session refusées par GPO ne sont pas reproduits" : "sessions, local administrators and logons denied by GPO are not reproduced",
            _ => french ? "sessions, administrateurs locaux, ouvertures de session refusées par GPO ou silos" : "sessions, local administrators, logons denied by GPO or silos"
        };

        // ─── Noms de compte ──────────────────────────────────────────────

        private static readonly Regex InvalidSam = new(@"[""/\\\[\]:;|=,+*?<>@]", RegexOptions.Compiled);

        /// <summary>
        /// Le sAMAccountName d'un objet : son nom, que l'import relit tel quel, quand il est valide ; sinon un nom
        /// approché (signalé). 20 caractères au plus pour un utilisateur, 15 pour un ordinateur ou un gMSA (sans le $).
        /// </summary>
        public static string SamAccountName(RealAdObject o, out bool changed)
        {
            var max = o.Type switch { ADObjectType.User => 20, ADObjectType.Computer or ADObjectType.GMSA => 15, _ => 256 };
            var name = InvalidSam.Replace(o.Name, "_").Trim().TrimEnd('.');
            if (name.Length > max) name = name[..max];
            changed = !string.Equals(name, o.Name, StringComparison.Ordinal);
            return name;
        }

        public static string InvariantNumber(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
