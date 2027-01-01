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
        /// Compte ou groupe qui a déjà ce nom d'ouverture de session (sAMAccountName), unique dans tout le domaine et pas
        /// seulement dans l'OU. Celui d'un ordinateur ou d'un gMSA finit par « $ » : il peut s'appeler comme un utilisateur.
        /// </summary>
        public static ADObject? AccountNameOwner(ADObject root, ADObjectType type, string name, ADObject? except = null) =>
            !IsPrincipal(type) ? null
            : Flatten(root).FirstOrDefault(o => o != except && IsPrincipal(o.Type) && Same(SamAccountName(o.Type, o.Name), SamAccountName(type, name)));

        private static string SamAccountName(ADObjectType type, string name) => type is ADObjectType.Computer or ADObjectType.GMSA ? name + "$" : name;

        /// <summary>
        /// Ce nom peut-il être donné à un objet de ce type placé sous <paramref name="parent"/> ? Le message d'erreur, sinon.
        /// </summary>
        public static string? CheckName(ADObject root, ADObject? parent, ADObjectType type, string name, ADObject? except = null)
        {
            if (!new ADValidationService().ValidateName(type, name, out var error)) return error;
            if (parent != null && HasSiblingConflict(parent, type, name, except)) return string.Format(Loc["Validation.Name.Duplicate"], name);
            return AccountNameOwner(root, type, name, except) is { } owner
                ? string.Format(Loc["Validation.Name.AccountTaken"], name, owner.Parent?.Name ?? root.Name)
                : null;
        }

        /// <summary>
        /// Nom libre, tiré de <paramref name="baseName"/>, pour un objet placé sous <paramref name="parent"/>. Pour un compte ou
        /// un groupe, libre dans tout le domaine et assez court : « PC-001 » puis « PC-002 », « alice » puis « alice-2 ».
        /// </summary>
        public static string FreeName(ADObject root, ADObject parent, ADObjectType type, string baseName, ADObject? except = null)
        {
            if (!IsPrincipal(type)) return UniqueChildName(parent, type, baseName, except);
            var max = ADValidationService.MaxNameLength(type);
            var name = baseName.Length <= max ? baseName : baseName[..max].TrimEnd(' ', '-', '.', '(');
            var taken = Flatten(root).Where(o => o != except && IsPrincipal(o.Type)).Select(o => SamAccountName(o.Type, o.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool Free(string n) => !taken.Contains(SamAccountName(type, n)) && !HasSiblingConflict(parent, type, n, except);
            if (Free(name)) return name;

            var digits = name.Length - name.TrimEnd("0123456789".ToCharArray()).Length;
            var numbered = digits is > 0 and < 9 && digits < name.Length;
            var stem = numbered ? name[..^digits] : name + (type == ADObjectType.Group ? " " : "-");
            for (var i = numbered ? int.Parse(name[^digits..]) + 1 : 2; ; i++)
            {
                var number = numbered ? i.ToString().PadLeft(digits, '0') : i.ToString();
                var candidate = stem.Length + number.Length <= max ? stem + number : stem[..(max - number.Length - 1)].TrimEnd('-', ' ') + "-" + number;
                if (Free(candidate)) return candidate;
            }
        }

        /// <summary>
        /// Comptes et groupes dont AD refuserait le nom : nom d'ouverture de session déjà pris, ou trop long. SMAD-X les
        /// acceptait avant la 0.27 : à l'ouverture d'un ancien fichier, il les signale sans rien changer.
        /// </summary>
        public static IReadOnlyList<ADObject> RefusedNames(ADObject root)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return Flatten(root).Where(o => IsPrincipal(o.Type))
                .Where(o => !seen.Add(SamAccountName(o.Type, o.Name)) | o.Name.Length > ADValidationService.MaxNameLength(o.Type)).ToList();
        }

        /// <summary>
        /// Renomme un objet : nom valide et libre (parmi ses frères, et dans tout le domaine pour un compte ou un groupe), DN de tout son sous-arbre recalculés,
        /// références par nom réécrites. Renvoie le message d'erreur, ou null si le renommage est fait.
        /// </summary>
        public static string? Rename(ADObject root, ADObject obj, string newName, ADSitesTopology? sites, out int references)
        {
            references = 0;
            newName = newName.Trim();
            var oldName = obj.Name;
            if (oldName == newName)
                return null;
            if (CheckName(root, obj.Parent, obj.Type, newName, obj) is { } error)
                return error;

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
