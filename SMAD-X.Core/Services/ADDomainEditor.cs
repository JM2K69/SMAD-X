using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services
{
    /// <summary>
    /// Modifications du domaine qui gardent ses références cohérentes. AD relie les objets par SID et par DN ;
    /// SMAD-X les relie par nom (<see cref="DomainReferences"/>). Renommer un objet réécrit ces références et le
    /// supprimer les retire, comme le ferait l'annuaire.
    /// </summary>
    public static class ADDomainEditor
    {
        private static LocalizationService Loc => LocalizationService.Instance;

        private static string Rdn(ADObjectType type, string name) =>
            (type == ADObjectType.OrganizationalUnit ? "OU=" : "CN=") + name;

        /// <summary>Vrai si un autre enfant de <paramref name="parent"/> aurait le même DN.</summary>
        public static bool HasSiblingConflict(ADObject parent, ADObjectType type, string name, ADObject? except = null) =>
            parent.Children.Any(c => c != except && string.Equals(Rdn(c.Type, c.Name), Rdn(type, name), StringComparison.OrdinalIgnoreCase));

        /// <summary>Nom libre parmi les enfants de <paramref name="parent"/> : « NewOU », puis « NewOU 2 », « NewOU 3 »…</summary>
        public static string UniqueChildName(ADObject parent, ADObjectType type, string baseName, ADObject? except = null)
        {
            var name = baseName;
            for (var i = 2; HasSiblingConflict(parent, type, name, except); i++)
                name = $"{baseName} {i}";
            return name;
        }

        /// <summary>
        /// Renomme un objet : nom valide et libre parmi ses frères, DN de tout son sous-arbre recalculés,
        /// références par nom réécrites. Renvoie le message d'erreur, ou null si le renommage est fait.
        /// </summary>
        public static string? Rename(ADObject root, ADObject obj, string newName, ADSitesTopology? sites, out int references)
        {
            references = 0;
            newName = newName.Trim();
            if (!new ADValidationService().ValidateName(newName, out var error))
                return error;
            if (obj.Parent != null && HasSiblingConflict(obj.Parent, obj.Type, newName, obj))
                return string.Format(Loc["Validation.Name.Duplicate"], newName);

            var oldName = obj.Name;
            if (oldName == newName)
                return null;

            // Un objet intégré renommé reste ce qu'il est : son SID ne change pas
            if (IsPrincipal(obj.Type) && BuiltInPrincipals.SidOf(oldName) != null)
                BuiltInPrincipals.Identify(root);
            obj.Name = newName;
            obj.ModifiedDate = DateTime.Now;
            obj.UpdateDistinguishedNameTree();
            references = RewriteReferences(root, obj, oldName, newName, sites);
            return null;
        }

        /// <summary>
        /// Retire les références aux objets d'un sous-arbre supprimé, déjà retiré du domaine. Un nom encore porté par
        /// un autre objet du même genre est gardé. Renvoie le nombre de références retirées.
        /// </summary>
        public static int RemoveReferences(ADObject root, ADObject deleted, ADSitesTopology? sites)
        {
            var remaining = Flatten(root).ToList();
            var gone = Flatten(deleted).ToList();
            HashSet<string> Names(Func<ADObjectType, bool> kind) =>
                gone.Where(o => kind(o.Type)).Select(o => o.Name)
                    .Where(n => !remaining.Any(o => kind(o.Type) && Same(o.Name, n)))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var groups = Names(t => t == ADObjectType.Group);
            var principals = Names(IsPrincipal);
            var policies = Names(t => t == ADObjectType.Policy);
            var computers = Names(t => t == ADObjectType.Computer);

            return DomainReferences.Update(root, sites, (target, name) => target switch
            {
                ReferenceTarget.Group => groups.Contains(name),
                ReferenceTarget.Policy => policies.Contains(name),
                ReferenceTarget.DomainController => computers.Contains(name),
                // msDS-AllowedToDelegateTo est du texte : AD l'y laisse quand la machine disparaît
                ReferenceTarget.ServiceHost => false,
                // Une GPO qui ne visait que l'objet supprimé ne vise plus personne : la liste reste, vide
                _ => principals.Contains(name)
            } ? null : name);
        }

        private static int RewriteReferences(ADObject root, ADObject obj, string oldName, string newName, ADSitesTopology? sites)
        {
            // Un autre objet du même genre porte encore l'ancien nom : ses références restent les siennes
            var namesakes = Flatten(root).Where(o => o != obj && Same(o.Name, oldName)).ToList();
            var group = obj.Type == ADObjectType.Group && !namesakes.Any(o => o.Type == ADObjectType.Group);
            var principal = IsPrincipal(obj.Type) && !namesakes.Any(o => IsPrincipal(o.Type));
            var policy = obj.Type == ADObjectType.Policy && !namesakes.Any(o => o.Type == ADObjectType.Policy);
            var computer = obj.Type == ADObjectType.Computer && principal;

            return DomainReferences.Update(root, sites, (target, name) => Same(name, oldName) && target switch
            {
                ReferenceTarget.Group => group,
                ReferenceTarget.Policy => policy,
                ReferenceTarget.DomainController or ReferenceTarget.ServiceHost => computer,
                _ => principal
            } ? newName : name);
        }

        private static bool IsPrincipal(ADObjectType type) =>
            type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA;

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
