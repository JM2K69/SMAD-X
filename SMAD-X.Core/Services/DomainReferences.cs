using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services
{
    /// <summary>Ce que désigne un nom cité par le domaine.</summary>
    internal enum ReferenceTarget
    {
        Group,
        /// <summary>Un compte (utilisateur, ordinateur, gMSA) ou un groupe.</summary>
        Principal,
        Policy,
        /// <summary>L'ordinateur que nomme un site, par son nom DNS.</summary>
        DomainController,
        /// <summary>L'ordinateur qui porte un service, dans un SPN.</summary>
        ServiceHost
    }

    /// <summary>Nouveau nom d'un objet cité ; le même nom pour n'y rien changer, null pour retirer la référence.</summary>
    internal delegate string? ReferenceMap(ReferenceTarget target, string name);

    /// <summary>
    /// La liste des champs qui citent un objet par son nom, la seule de SMAD-X : renommer, supprimer et rendre leur nom
    /// anglais aux objets intégrés passent tous par elle. Le module PowerShell simulé (Update-Name) a la sienne, qu'un
    /// test compare à celle-ci.
    /// <para>
    /// Les SPN d'un compte n'y sont pas : ni l'audit ni les chemins n'en lisent la machine, et une machine renommée réécrit
    /// elle-même les siens. Un site cité par son nom n'est pas un objet du domaine.
    /// </para>
    /// </summary>
    internal static class DomainReferences
    {
        /// <param name="Name">« ADObject.Owner » : le champ du modèle.</param>
        /// <param name="Update">Objet ou site, nom DNS du domaine, noms voulus → nombre de références changées.</param>
        internal sealed record Field(string Name, Func<object, string, ReferenceMap, int> Update);

        public static IReadOnlyList<Field> Fields { get; } =
        [
            Names<ADObject>(nameof(ADObject.MemberOf), ReferenceTarget.Group, o => o.MemberOf),
            Names<ADObject>(nameof(ADObject.PSOAppliesTo), ReferenceTarget.Principal, o => o.PSOAppliesTo),
            Names<ADObject>(nameof(ADObject.LocalAdmins), ReferenceTarget.Principal, o => o.LocalAdmins),
            Names<ADObject>(nameof(ADObject.Sessions), ReferenceTarget.Principal, o => o.Sessions),
            GpoNames(nameof(ADObject.GpoAppliesTo), o => o.GpoAppliesTo),
            GpoNames(nameof(ADObject.GpoReadableBy), o => o.GpoReadableBy),
            GpoNames(nameof(ADObject.GpoDenyInteractiveLogon), o => o.GpoDenyInteractiveLogon),
            GpoNames(nameof(ADObject.GpoDenyRemoteInteractiveLogon), o => o.GpoDenyRemoteInteractiveLogon),
            GpoNames(nameof(ADObject.GpoLocalAdmins), o => o.GpoLocalAdmins),
            Of<ADObject>($"{nameof(ADObject)}.{nameof(ADObject.Owner)}", UpdateOwner),
            Of<ADObject>($"{nameof(ADDelegation)}.{nameof(ADDelegation.TrusteeName)}", UpdateTrustees),
            Of<ADObject>($"{nameof(ADObject)}.{nameof(ADObject.AllowedToDelegateTo)}",
                (o, domain, map) => MapAll(o.AllowedToDelegateTo, spn => MapServiceHost(spn, domain, map))),
            Of<ADObject>($"{nameof(ADAuthenticationSilo)}.{nameof(ADAuthenticationSilo.Members)}",
                (o, _, map) => (o.AuthenticationSilos ?? []).Sum(s => MapAll(s.Members, n => map(ReferenceTarget.Principal, n)))),
            Of<ADObject>($"{nameof(ADAuthenticationSilo)}.{nameof(ADAuthenticationSilo.Computers)}",
                (o, _, map) => (o.AuthenticationSilos ?? []).Sum(s => MapAll(s.Computers, n => map(ReferenceTarget.Principal, n)))),
            Names<ADObject>(nameof(ADObject.LinkedGPOs), ReferenceTarget.Policy, o => o.LinkedGPOs),
            Of<ADObject>($"{nameof(ADObject)}.{nameof(ADObject.EnforcedGPOs)}", UpdateEnforced),
            Of<ADObject>($"{nameof(ADObject)}.{nameof(ADObject.DisabledGPOs)}", UpdateDisabled),
            Names<ADSite>(nameof(ADSite.LinkedGPOs), ReferenceTarget.Policy, s => s.LinkedGPOs),
            Of<ADSite>($"{nameof(ADSite)}.{nameof(ADSite.EnforcedGPOs)}", UpdateEnforced),
            Of<ADSite>($"{nameof(ADSite)}.{nameof(ADSite.DisabledGPOs)}", UpdateDisabled),
            Of<ADSite>($"{nameof(ADSite)}.{nameof(ADSite.DomainControllers)}",
                (s, _, map) => MapAll(s.DomainControllers, dc => MapPart(dc, 0, dc.Split('.')[0].Length, n => map(ReferenceTarget.DomainController, n))))
        ];

        /// <summary>Passe toutes les références du domaine et de ses sites par <paramref name="map"/>. Renvoie le nombre de références changées.</summary>
        public static int Update(ADObject root, ADSitesTopology? sites, ReferenceMap map)
        {
            var holders = Flatten(root).Concat<object>(sites?.Sites ?? []).ToList();
            return holders.Sum(holder => Fields.Sum(field => field.Update(holder, root.Name, map)));
        }

        private static Field Of<T>(string name, Func<T, string, ReferenceMap, int> update) where T : class =>
            new(name, (holder, domain, map) => holder is T h ? update(h, domain, map) : 0);

        private static Field Names<T>(string property, ReferenceTarget target, Func<T, IList<string>?> names) where T : class =>
            Of<T>($"{typeof(T).Name}.{property}", (holder, _, map) => MapAll(names(holder), n => map(target, n)));

        /// <summary>Une GPO peut citer « DOMAINE\nom » : l'audit n'en lit que le nom.</summary>
        private static Field GpoNames(string property, Func<ADObject, IList<string>?> names) =>
            Of<ADObject>($"{nameof(ADObject)}.{property}", (o, _, map) => MapAll(names(o), n => MapAccountName(n, name => map(ReferenceTarget.Principal, name))));

        internal static string? MapAccountName(string text, Func<string, string?> map)
        {
            var start = text.LastIndexOf('\\') + 1;
            return MapPart(text, start, text.Length - start, map);
        }

        private static int UpdateOwner(ADObject o, string domain, ReferenceMap map)
        {
            if (o.Owner == null) return 0;
            var owner = map(ReferenceTarget.Principal, o.Owner);
            if (owner == o.Owner) return 0;
            o.Owner = owner;
            return 1;
        }

        private static int UpdateTrustees(ADObject o, string domain, ReferenceMap map)
        {
            var count = 0;
            foreach (var d in o.Delegations.ToList())
            {
                var trustee = map(ReferenceTarget.Principal, d.TrusteeName);
                if (trustee == d.TrusteeName) continue;
                if (trustee == null) o.Delegations.Remove(d);
                else d.TrusteeName = trustee;
                count++;
            }
            return count;
        }

        /// <summary>L'état « appliqué » suit son lien, déjà compté avec les GPO liées ; null quand il n'en reste pas.</summary>
        private static int UpdateEnforced(IGpoLinkHolder holder, string domain, ReferenceMap map)
        {
            if (MapAll(holder.EnforcedGPOs, n => map(ReferenceTarget.Policy, n)) > 0 && holder.EnforcedGPOs!.Count == 0)
                holder.EnforcedGPOs = null;
            return 0;
        }

        /// <summary>Comme l'état « appliqué », pour les liens désactivés.</summary>
        private static int UpdateDisabled(IGpoLinkHolder holder, string domain, ReferenceMap map)
        {
            if (MapAll(holder.DisabledGPOs, n => map(ReferenceTarget.Policy, n)) > 0 && holder.DisabledGPOs!.Count == 0)
                holder.DisabledGPOs = null;
            return 0;
        }

        /// <summary>« cifs/DC01.contoso.com:445 » : le nom de la machine, si elle est du domaine.</summary>
        internal static string? MapServiceHost(string spn, string domain, ReferenceMap map)
        {
            var start = spn.IndexOf('/') + 1;
            var end = spn.IndexOfAny([':', '/'], start);
            var host = end < 0 ? spn[start..] : spn[start..end];
            var length = host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase) ? host.Length - domain.Length - 1 : host.Length;
            return MapPart(spn, start, length, n => map(ReferenceTarget.ServiceHost, n));
        }

        private static string? MapPart(string text, int start, int length, Func<string, string?> map) =>
            map(text.Substring(start, length)) is { } mapped ? text[..start] + mapped + text[(start + length)..] : null;

        /// <summary>Change la liste sur place ; un nom qui s'y trouverait deux fois après un renommage n'y reste qu'une fois.</summary>
        private static int MapAll(IList<string>? names, Func<string, string?> map)
        {
            if (names == null) return 0;
            var mapped = names.Select(map).ToList();
            var count = 0;
            for (var i = names.Count - 1; i >= 0; i--)
            {
                if (mapped[i] == names[i]) continue;
                count++;
                if (mapped[i] is { } name && !mapped.Where((n, j) => j != i && string.Equals(n, name, StringComparison.OrdinalIgnoreCase)).Any())
                    names[i] = name;
                else
                {
                    names.RemoveAt(i);
                    mapped.RemoveAt(i);
                }
            }
            return count;
        }

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
