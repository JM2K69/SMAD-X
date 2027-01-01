using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SMADX.Models;

namespace SMADX.Services.RealAd
{
    /// <summary>
    /// Le domaine que le script de mise en place laisse, en fichier SMAD-X (.smad-x.json) : un domaine neuf auquel sont
    /// appliqués les mêmes changements, dans le même ordre. Les apprenants l'ouvrent dans SMAD-X pour préparer leur
    /// travail, comme s'ils avaient exporté le vrai domaine avec le script d'import : tous les exercices y sont réunis,
    /// sans tiers (une notion de SMAD-X), sans objectifs ni solution.
    /// </summary>
    public static class RealAdDomain
    {
        /// <summary>« atelier-boreal.local.smad-x.json ».</summary>
        public static string FileName(RealAdScenario scenario) => scenario.DomainName + ".smad-x.json";

        public static ADRootDocument Build(RealAdScenario scenario)
        {
            var data = new ADDataService();
            var domain = data.CreateFreshDomainStructure(scenario.DomainName, false, scenario.Version);
            domain.ServerVersion = scenario.Version;
            var suffix = RealAdScenario.DomainSuffix(domain.DistinguishedName);
            var byDn = RealAdScenario.Flatten(domain)
                .ToDictionary(o => RealAdScenario.Relative(o.DistinguishedName, suffix), StringComparer.OrdinalIgnoreCase);

            // Dans l'ordre du script : un objet est créé sous un parent déjà créé
            foreach (var change in scenario.Objects)
            {
                if (!byDn.TryGetValue(change.RelativeDn, out var target))
                {
                    if (!change.IsNew || !byDn.TryGetValue(change.ParentRelativeDn, out var parent)) continue;
                    target = New(change, scenario);
                    target.DistinguishedName = change.RelativeDn + "," + domain.DistinguishedName;
                    target.Parent = parent;
                    parent.Children.Add(target);
                    byDn[change.RelativeDn] = target;
                }
                Apply(target, change, scenario);
            }
            ApplyPolicy(domain, scenario.Policy);
            return new ADRootDocument { Domain = domain, SitesTopology = data.CreateFreshTopology(scenario.DomainName) };
        }

        /// <summary>Le domaine écrit comme SMAD-X l'enregistre : UTF-8 sans BOM.</summary>
        public static string Serialize(RealAdScenario scenario) =>
            JsonSerializer.Serialize(Build(scenario), ADDataService.SerializerOptions);

        public static void Save(RealAdScenario scenario, string path) =>
            File.WriteAllText(path, Serialize(scenario), new UTF8Encoding(false));

        /// <summary>
        /// Un objet que le script crée : son nom, son type et ce que le script en reprend (description courte, étendue
        /// d'un groupe, réglages d'une PSO). Comme dans un vrai domaine, il vient d'être créé : mot de passe du jour,
        /// jamais connecté ; une GPO neuve est vide, et seuls les Domain Admins administrent un ordinateur.
        /// </summary>
        private static ADObject New(RealAdObject change, RealAdScenario scenario)
        {
            var source = change.Source;
            var o = new ADObject
            {
                Name = change.Name,
                Type = change.Type,
                Description = change.Description ?? "",
                GroupScope = change.GroupScope,
                GroupCategory = change.GroupCategory,
                SiteName = source.SiteName,
                PwdLastSet = source.PwdLastSet != null ? scenario.Now : null,
                CreatedDate = scenario.Now,
                ModifiedDate = scenario.Now
            };
            if (change.Type == ADObjectType.Computer)
                o.LocalAdmins = new ObservableCollection<string>(["Domain Admins"]);
            if (change.Type == ADObjectType.PasswordSettingsObject)
            {
                o.PSOPrecedence = source.PSOPrecedence;
                o.PSOMinPasswordLength = source.PSOMinPasswordLength;
                o.PSOPasswordHistoryCount = source.PSOPasswordHistoryCount;
                o.PSOComplexityEnabled = source.PSOComplexityEnabled;
                o.PSOMaxPasswordAgeDays = source.PSOMaxPasswordAgeDays;
                o.PSOMinPasswordAgeDays = source.PSOMinPasswordAgeDays;
                o.PSOLockoutThreshold = source.PSOLockoutThreshold;
                o.PSOLockoutDurationMinutes = source.PSOLockoutDurationMinutes;
                o.PSOLockoutObservationWindowMinutes = source.PSOLockoutObservationWindowMinutes;
            }
            return o;
        }

        /// <summary>Ce que le script change sur l'objet : options, groupes, SPN, délégation Kerberos, droits, propriétaire.</summary>
        private static void Apply(ADObject target, RealAdObject change, RealAdScenario scenario)
        {
            target.AccountFlags = (target.AccountFlags | change.AddFlags) & ~change.RemoveFlags;
            foreach (var group in change.AddMemberOf) AddDistinct(target.MemberOf, group);
            foreach (var group in change.RemoveMemberOf)
                foreach (var existing in target.MemberOf.Where(g => g.Equals(group, StringComparison.OrdinalIgnoreCase)).ToList())
                    target.MemberOf.Remove(existing);
            foreach (var spn in change.AddSpns) AddDistinct(target.ServicePrincipalNames, Expand(spn, scenario));
            foreach (var spn in change.AllowedToDelegateTo) AddDistinct(target.AllowedToDelegateTo, Expand(spn, scenario));
            if (change.SetAdminCount) target.AdminCount = true;
            if (change.Owner != null) target.Owner = change.Owner;
            foreach (var gpo in change.AddGpoLinks) AddDistinct(target.LinkedGPOs, gpo);
            foreach (var gpo in change.EnforceGpoLinks) target.SetEnforced(gpo, true);
            foreach (var gpo in change.DisableGpoLinks) target.SetLinkDisabled(gpo, true);
            if (change.GpoStatus != null) target.GpoStatus = change.GpoStatus;
            if (change.GpoLinkOrder is { } linkOrder)
                target.LinkedGPOs = new ObservableCollection<string>(target.LinkedGPOs.OrderBy(g =>
                    linkOrder.FindIndex(x => x.Equals(g, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i : int.MaxValue));
            if (change.BlockGpoInheritance) target.BlockGpoInheritance = true;
            if (change.GpoAppliesTo is { } appliesTo) target.GpoAppliesTo = new ObservableCollection<string>(appliesTo);
            foreach (var reader in change.GpoReadableBy) AddDistinct(target.GpoReadableBy ??= new(), reader);
            foreach (var (id, value) in change.GpoSettings) (target.GpoSettings ??= new(StringComparer.Ordinal))[id] = value;
            foreach (var d in change.AddDelegations)
                if (!target.Delegations.Any(e => !e.IsInherited && e.TrusteeName.Equals(d.TrusteeName, StringComparison.OrdinalIgnoreCase)
                                                 && e.Effective == d.Effective && string.Equals(e.Right, d.Right, StringComparison.OrdinalIgnoreCase)))
                    target.Delegations.Add(new ADDelegation
                    {
                        TrusteeName = d.TrusteeName,
                        TrusteeType = d.TrusteeType,
                        TargetDN = target.DistinguishedName,
                        Right = d.Right,
                        RightCategory = d.RightCategory
                    });
            foreach (var subject in change.PsoAppliesTo) AddDistinct(target.PSOAppliesTo, subject);
            if (change.LapsDays is { } days) target.LapsPasswordExpiration = scenario.Now.AddDays(days);
        }

        private static void ApplyPolicy(ADObject domain, RealAdDomainPolicy policy)
        {
            if (policy.MinPasswordLength is { } length) domain.PSOMinPasswordLength = length;
            if (policy.PasswordHistoryCount is { } history) domain.PSOPasswordHistoryCount = history;
            if (policy.ComplexityEnabled is { } complexity) domain.PSOComplexityEnabled = complexity;
            if (policy.MaxPasswordAgeDays is { } maxAge) domain.PSOMaxPasswordAgeDays = maxAge;
            if (policy.MinPasswordAgeDays is { } minAge) domain.PSOMinPasswordAgeDays = minAge;
            if (policy.LockoutThreshold is { } threshold) domain.PSOLockoutThreshold = threshold;
            if (policy.LockoutDurationMinutes is { } duration) domain.PSOLockoutDurationMinutes = duration;
            if (policy.LockoutObservationWindowMinutes is { } window) domain.PSOLockoutObservationWindowMinutes = window;
            if (policy.MachineAccountQuota is { } quota) domain.MachineAccountQuota = quota;
        }

        /// <summary>{FQDN} et {DC} d'un SPN : le domaine réuni et son contrôleur, DC01 comme dans un domaine neuf de SMAD-X.</summary>
        private static string Expand(string spn, RealAdScenario scenario) =>
            spn.Replace("{DC}", RealAdScenario.LabDcName).Replace("{FQDN}", scenario.DomainName);

        private static void AddDistinct(ObservableCollection<string> list, string value)
        {
            if (!list.Contains(value, StringComparer.OrdinalIgnoreCase)) list.Add(value);
        }
    }
}
