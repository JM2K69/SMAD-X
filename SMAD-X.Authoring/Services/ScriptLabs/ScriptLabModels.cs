using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services.ScriptLabs
{
    /// <summary>Un point de départ : un énoncé et son corrigé, qui marchent sur n'importe quel domaine.</summary>
    public sealed record ScriptLabModel(string Id, string Title, string Statement, string Solution);

    /// <summary>Les modèles d'exercices de script et le petit domaine d'exemple, avec ses pièges.</summary>
    public static partial class ScriptLabModels
    {
        /// <summary>
        /// Les modèles, avec leurs corrigés, sont hors de ce dépôt public (voir Directory.Build.props) : la liste est vide
        /// quand on compile sans eux, et l'assistant ne propose alors que d'écrire son propre énoncé.
        /// </summary>
        public static IReadOnlyList<ScriptLabModel> All(bool french)
        {
            var models = new List<ScriptLabModel>();
            AddModels(models, french);
            return models;
        }

        static partial void AddModels(List<ScriptLabModel> models, bool french);

        /// <summary>
        /// Une petite entreprise : trois services, une OU vide, des comptes désactivés dans deux OU, des descriptions
        /// absentes, deux noms qui se ressemblent, un groupe vide, trois postes dont un désactivé.
        /// </summary>
        public static ADRootDocument SampleDomain(bool french, string? fqdn = null)
        {
            string T(string fr, string en) => french ? fr : en;
            var domain = new ADDataService().CreateFreshDomainStructure(fqdn ?? T("tp-scripts.local", "script-lab.local"), enableTiering: false);

            ADObject Add(ADObject parent, ADObjectType type, string name, string description = "")
            {
                var o = new ADObject
                {
                    Name = name, Type = type, Description = description, Parent = parent,
                    DistinguishedName = $"{(type == ADObjectType.OrganizationalUnit ? "OU" : "CN")}={name},{parent.DistinguishedName}"
                };
                parent.Children.Add(o);
                return o;
            }
            void User(ADObject parent, string name, string description = "", bool enabled = true, string? group = null)
            {
                var user = Add(parent, ADObjectType.User, name, description);
                if (!enabled) user.AccountFlags = ADAccountFlags.AccountDisabled;
                user.MemberOf.Add("Domain Users");
                if (group != null) user.MemberOf.Add(group);
            }

            void Pc(ADObject parent, string name, bool enabled = true)
            {
                var pc = Add(parent, ADObjectType.Computer, name);
                if (!enabled) pc.AccountFlags = ADAccountFlags.AccountDisabled;
                pc.MemberOf.Add("Domain Computers");
            }

            var projects = T("GG_Projets", "GG_Projects");
            var accounting = Add(domain, ADObjectType.OrganizationalUnit, T("Comptabilite", "Accounting"));
            User(accounting, "alix.bernard", T("Cheffe comptable", "Head accountant"));
            User(accounting, "camille.roy");
            User(accounting, "remi.vidal", T("Parti en juin", "Left in June"), enabled: false);
            var sales = Add(domain, ADObjectType.OrganizationalUnit, T("Ventes", "Sales"));
            User(sales, "morgan.durand", T("Secteur nord", "North area"), group: projects);
            User(sales, "morgan.durant", T("Secteur sud", "South area"));
            User(sales, "sacha.morel");
            var workshop = Add(domain, ADObjectType.OrganizationalUnit, T("Atelier", "Workshop"));
            User(workshop, "dominique.petit", T("Découpe", "Cutting"), group: projects);
            User(workshop, "lou.garnier", enabled: false);
            User(workshop, "noa.perrin", enabled: false);
            Add(domain, ADObjectType.OrganizationalUnit, T("Stagiaires", "Interns"));
            foreach (var name in new[] { projects, "GG_Archives" })
            {
                var group = Add(domain.Children.First(o => o.Name == "Users"), ADObjectType.Group, name);
                group.GroupScope = ADGroupScope.Global;
                group.GroupCategory = ADGroupCategory.Security;
            }
            Pc(accounting, "PC-COMPTA-01");
            Pc(workshop, T("PC-ATELIER-01", "PC-SHOP-01"));
            Pc(workshop, T("PC-ATELIER-02", "PC-SHOP-02"), enabled: false);
            return new ADRootDocument { Domain = domain };
        }
    }
}
