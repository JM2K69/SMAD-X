using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using SMADX.Models;

namespace SMADX.Services.ScriptLabs
{
    /// <summary>
    /// Compose le domaine d'un exercice : son nom, et les objets déjà présents (OU, utilisateurs, groupes, ordinateurs). Le
    /// domaine reste cohérent : un groupe renommé l'est chez ses membres, un objet supprimé n'est plus cité nulle part.
    /// Les méthodes qui peuvent échouer rendent le message à afficher, ou null.
    /// </summary>
    public sealed partial class DomainComposer(ADRootDocument document, bool french)
    {
        /// <summary>Ce que l'on peut ajouter, dans l'ordre où on en a besoin.</summary>
        public static readonly IReadOnlyList<ADObjectType> Types = [ADObjectType.OrganizationalUnit, ADObjectType.User, ADObjectType.Group, ADObjectType.Computer];

        public ADRootDocument Document { get; } = document;
        private ADObject Root => Document.Domain;
        private string T(string fr, string en) => french ? fr : en;

        /// <summary>Un domaine neuf, tel que Windows Server le crée, sans rien d'autre.</summary>
        public static ADRootDocument Empty(string name) => new() { Domain = new ADDataService().CreateFreshDomainStructure(name, enableTiering: false) };

        [GeneratedRegex(@"^(?=.{4,64}$)[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$", RegexOptions.IgnoreCase)]
        private static partial Regex DomainName();

        /// <summary>Le nom du domaine, et avec lui les DN, les noms d'hôtes et les descriptions qui le citent.</summary>
        public string? RenameDomain(string name)
        {
            name = name.Trim().ToLowerInvariant();
            if (!DomainName().IsMatch(name))
                return T($"« {name} » n'est pas un nom de domaine : écrivez-le comme lab.local, sans accent ni espace.", $"“{name}” is not a domain name: write it like lab.local, without accents or spaces.");
            var (old, oldDn) = (Root.Name, Dn(Root.Name));
            if (string.Equals(old, name, StringComparison.OrdinalIgnoreCase)) return null;

            var host = new Regex($@"(?<![\w-]){Regex.Escape(old)}(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            string Text(string? text) => string.IsNullOrEmpty(text) ? text ?? "" : host.Replace(text, name);
            string Path(string? dn) => dn != null && dn.EndsWith(oldDn, StringComparison.OrdinalIgnoreCase) ? dn[..^oldDn.Length] + Dn(name) : dn ?? "";
            void Each(ObservableCollection<string>? list) { for (var i = 0; i < (list?.Count ?? 0); i++) list![i] = Text(list[i]); }

            foreach (var o in HiddenDomain.Flatten(Root))
            {
                o.DistinguishedName = Path(o.DistinguishedName);
                o.Description = Text(o.Description);
                Each(o.ServicePrincipalNames);
                Each(o.AllowedToDelegateTo);
                foreach (var d in o.Delegations) d.TargetDN = Path(d.TargetDN);
            }
            foreach (var site in Document.SitesTopology?.Sites ?? Enumerable.Empty<ADSite>()) Each(site.DomainControllers);
            Root.Name = name;
            return null;
        }

        private static string Dn(string fqdn) => string.Join(",", fqdn.Split('.').Select(l => "DC=" + l));

        // ─── Les objets ──────────────────────────────────────────────────────────

        /// <summary>Les objets que l'enseignant a mis dans le domaine : ni ceux de Windows, ni les contrôleurs de domaine.</summary>
        public IReadOnlyList<ADObject> Objects() =>
            HiddenDomain.Flatten(Root).Where(o => Types.Contains(o.Type) && !DomainPseudonymizer.IsBuiltInName(o.Name) && !HiddenDomain.IsDomainController(o))
                .OrderBy(o => o.Type == ADObjectType.OrganizationalUnit ? 0 : 1).ToList();

        /// <summary>Où ranger un objet : la racine, les conteneurs Users et Computers, et les OU.</summary>
        public IReadOnlyList<ADObject> Places() =>
            HiddenDomain.Flatten(Root).Where(o => o == Root || o.Type == ADObjectType.OrganizationalUnit && o.Name != "Domain Controllers"
                                                  || o.Type == ADObjectType.Container && o.Parent == Root && o.Name is "Users" or "Computers").ToList();

        /// <summary>« Ventes / Paris » : le chemin d'un emplacement ; le nom du domaine pour la racine.</summary>
        public string PlaceLabel(ADObject place)
        {
            if (place == Root) return T("(racine du domaine)", "(root of the domain)");
            var names = new List<string>();
            for (var o = place; o != null && o != Root; o = o.Parent) names.Insert(0, o.Name);
            return string.Join(" / ", names);
        }

        /// <summary>L'emplacement habituel d'un objet neuf : la racine pour une OU, Computers pour un ordinateur, Users sinon.</summary>
        public ADObject DefaultPlace(ADObjectType type) =>
            type == ADObjectType.OrganizationalUnit ? Root
                : Root.Children.FirstOrDefault(o => o.Type == ADObjectType.Container && o.Name == (type == ADObjectType.Computer ? "Computers" : "Users")) ?? Root;

        public string? Add(ADObjectType type, string name, ADObject place, out ADObject? added)
        {
            added = null;
            name = name.Trim();
            if (Check(type, name, place, null) is { } error) return error;
            added = Create(type, name, place);
            return null;
        }

        private static ADObject Create(ADObjectType type, string name, ADObject place, string description = "")
        {
            var o = new ADObject { Name = name, Type = type, Description = description, Parent = place };
            if (type == ADObjectType.Group) (o.GroupScope, o.GroupCategory) = (ADGroupScope.Global, ADGroupCategory.Security);
            if (type == ADObjectType.User) o.MemberOf.Add(PrimaryGroups[0]);
            if (type == ADObjectType.Computer) o.MemberOf.Add(PrimaryGroups[1]);
            place.Children.Add(o);
            o.UpdateDistinguishedNameTree();
            return o;
        }

        /// <summary>Ajoute des comptes d'utilisateurs aux noms inventés, dont les premiers sont désactivés ou sans description.</summary>
        public string? AddAccounts(int count, int disabled, int undescribed, ADObject place, int seed, out IReadOnlyList<ADObject> added)
        {
            added = [];
            if (place.Type == ADObjectType.Container && place.Name == "Computers") return T("Rangez les comptes dans une OU ou dans Users.", "File the accounts in an OU or in Users.");
            var taken = HiddenDomain.Flatten(Root).Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = DomainPseudonymizer.InventedAccountNames(french, seed).Where(n => !taken.Contains(n)).Take(count).ToList();
            string[] jobs = french ? ["Accueil", "Achats", "Direction", "Logistique", "Production", "Support"] : ["Front desk", "Purchasing", "Management", "Logistics", "Production", "Support"];
            var list = new List<ADObject>();
            for (var i = 0; i < names.Count; i++)
            {
                // Les désactivés au début, les sans-description à la fin : les deux cas ne tombent sur les mêmes comptes que s'il le faut
                var user = Create(ADObjectType.User, names[i], place, i >= names.Count - undescribed ? "" : jobs[(i + seed) % jobs.Length]);
                if (i < disabled) user.AccountFlags = ADAccountFlags.AccountDisabled;
                list.Add(user);
            }
            added = list;
            return names.Count == count ? null : T($"{names.Count} comptes ajoutés : il n'y a plus de noms inventés.", $"{names.Count} accounts added: there are no invented names left.");
        }

        public string? Rename(ADObject o, string name)
        {
            name = name.Trim();
            return Check(o.Type, name, o.Parent!, o) ?? ADDomainEditor.Rename(Root, o, name, Document.SitesTopology, out _);
        }

        public string? Move(ADObject o, ADObject place)
        {
            if (o.Parent == place) return null;
            for (var p = place; p != null; p = p.Parent)
                if (p == o) return T($"« {o.Name} » ne peut pas aller dans elle-même.", $"“{o.Name}” cannot go into itself.");
            if (Check(o.Type, o.Name, place, o) is { } error) return error;
            o.Parent!.Children.Remove(o);
            o.Parent = place;
            place.Children.Add(o);
            o.UpdateDistinguishedNameTree();
            return null;
        }

        /// <summary>Retire l'objet et, pour une OU, ce qu'elle contient.</summary>
        public void Remove(ADObject o)
        {
            o.Parent!.Children.Remove(o);
            ADDomainEditor.RemoveReferences(Root, o, Document.SitesTopology);
        }

        // ─── Les groupes d'un compte ─────────────────────────────────────────────

        /// <summary>Le groupe principal, que tout compte a d'office : il ne s'affiche ni ne se retire.</summary>
        private static readonly string[] PrimaryGroups = ["Domain Users", "Domain Computers"];

        public static string GroupsText(ADObject o) => string.Join(", ", o.MemberOf.Where(g => !PrimaryGroups.Contains(g, StringComparer.OrdinalIgnoreCase)));

        /// <summary>Les groupes d'un compte, séparés par des virgules ; un groupe inconnu est refusé et rien ne change.</summary>
        public string? SetGroups(ADObject o, string text)
        {
            var groups = HiddenDomain.Flatten(Root).Where(g => g.Type == ADObjectType.Group).ToList();
            var chosen = new List<string>();
            foreach (var name in text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var group = groups.FirstOrDefault(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (group is null) return T($"Aucun groupe « {name} » dans ce domaine : ajoutez-le d'abord.", $"No group “{name}” in this domain: add it first.");
                if (group == o) return T("Un groupe n'est pas membre de lui-même.", "A group is not a member of itself.");
                if (!chosen.Contains(group.Name)) chosen.Add(group.Name);
            }
            var primary = o.MemberOf.Where(g => PrimaryGroups.Contains(g, StringComparer.OrdinalIgnoreCase)).ToList();
            o.MemberOf.Clear();
            foreach (var g in primary.Concat(chosen.Where(c => !primary.Contains(c, StringComparer.OrdinalIgnoreCase)))) o.MemberOf.Add(g);
            return null;
        }

        private string? Check(ADObjectType type, string name, ADObject place, ADObject? except)
        {
            if (name.Length == 0) return T("Donnez un nom à l'objet.", "Give the object a name.");
            if (!new ADValidationService().ValidateName(type, name, out var error)) return error;
            if (DomainPseudonymizer.IsBuiltInName(name)) return T($"« {name} » est un nom de Windows : prenez-en un autre.", $"“{name}” is a Windows name: choose another one.");
            if (type == ADObjectType.OrganizationalUnit && place.Type == ADObjectType.Container)
                return T("Une OU se place à la racine ou dans une autre OU, pas dans un conteneur.", "An OU goes at the root or in another OU, not in a container.");
            // Le nom d'ouverture de session est unique dans tout le domaine, pas seulement dans l'OU
            var twin = type == ADObjectType.OrganizationalUnit
                ? ADDomainEditor.HasSiblingConflict(place, type, name, except)
                : HiddenDomain.Flatten(Root).Any(o => o != except && o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA
                                                      && o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return twin ? T($"« {name} » existe déjà dans ce domaine.", $"“{name}” already exists in this domain.") : null;
        }
    }
}
