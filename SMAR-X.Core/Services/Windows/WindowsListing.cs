using System;
using System.Collections.Generic;
using System.Linq;
using SMARX.Models;

namespace SMARX.Services.Windows
{
    /// <summary>Les autorisations telles que les montre icacls, et les commandes icacls qui les recréent.</summary>
    public static class WindowsListing
    {
        /// <summary>Nom complet d'une identité, comme icacls : « BUILTIN\Administrators », « NT AUTHORITY\SYSTEM », « SRV-FIC\carol », « CORP\G_RH ».</summary>
        public static string Account(WindowsHost host, string name) => name switch
        {
            WellKnown.Administrators or WellKnown.Users => "BUILTIN\\" + name,
            WellKnown.System or WellKnown.AuthenticatedUsers or WellKnown.Interactive or WellKnown.Network => "NT AUTHORITY\\" + name,
            WellKnown.Everyone or WellKnown.CreatorOwner or WellKnown.OwnerRights => name,
            _ => host.Qualified(name)
        };

        /// <summary>« (I)(OI)(CI)(M) », « (OI)(CI)(DENY)(WD,AD,WEA,WA) » : comme les affiche icacls (voir <see cref="Ntfs.DisplayAce"/>).</summary>
        public static string Entry(EffectiveAce ace) => Ntfs.DisplayAce(ace.Inherited, ace.Inheritance, ace.Type, ace.Mask);

        /// <summary>Sortie d'icacls pour un chemin : une ligne par ACE de la DACL effective.</summary>
        public static IReadOnlyList<string> Icacls(WindowsHost host, string path)
        {
            var lines = new List<string>();
            var dacl = NtfsInheritance.Dacl(host, path);
            for (var i = 0; i < dacl.Count; i++)
                lines.Add($"{(i == 0 ? path : new string(' ', path.Length))} {Account(host, dacl[i].Trustee)}:{Entry(dacl[i])}");
            return lines;
        }

        /// <summary>
        /// Commandes icacls qui donnent à un fichier ou un dossier existant son propriétaire, son héritage et ses ACE explicites,
        /// quels que soient ses droits d'avant : /reset efface les ACE explicites et réactive l'héritage, /grant et /deny posent
        /// celles d'ici, /inheritance:r vient en dernier, pour que l'administrateur garde la main jusqu'au bout. La racine d'un
        /// volume n'a pas de parent dont hériter : /reset la viderait.
        /// </summary>
        public static IReadOnlyList<string> Commands(WindowsHost host, NtfsNode node, string path)
        {
            var quoted = Quoted(path);
            var isRoot = WindowsHost.Parent(path) == null;
            var own = NtfsInheritance.Explicit(node);
            var trustees = own.Select(a => a.Trustee).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var lines = new List<string>();
            if (isRoot)
            {
                var others = UsualOnAVolume.Except(trustees, StringComparer.OrdinalIgnoreCase).Select(t => $"\"{Account(host, t)}\"").ToList();
                if (others.Count > 0) lines.Add($"icacls {quoted} /remove {string.Join(' ', others)}");
            }
            else lines.Add($"icacls {quoted} /reset");
            foreach (var trustee in trustees)
                lines.Add($"icacls {quoted}{(isRoot ? $" /remove \"{Account(host, trustee)}\"" : "")}{Given(host, own, trustee)}");
            lines.Add($"icacls {quoted} /setowner \"{Account(host, node.Owner)}\"");
            if (!isRoot && !node.InheritanceEnabled) lines.Add($"icacls {quoted} /inheritance:r");
            return lines;
        }

        /// <summary>
        /// Les seules commandes icacls qui mènent de <paramref name="before"/> à <paramref name="node"/> : les comptes dont les ACE
        /// explicites changent, ceux qui n'en ont plus (/remove), le propriétaire et l'héritage s'ils diffèrent.
        /// </summary>
        public static IReadOnlyList<string> Changes(WindowsHost host, NtfsNode before, NtfsNode node, string path)
        {
            var quoted = Quoted(path);
            var (old, own) = (NtfsInheritance.Explicit(before), NtfsInheritance.Explicit(node));
            var lines = new List<string>();
            if (node.InheritanceEnabled && !before.InheritanceEnabled) lines.Add($"icacls {quoted} /inheritance:e");
            foreach (var trustee in own.Select(a => a.Trustee).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var had = old.Where(a => Same(a.Trustee, trustee)).ToList();
                var has = own.Where(a => Same(a.Trustee, trustee)).ToList();
                if (had.ToHashSet().SetEquals(has)) continue;
                // /grant:r suffit quand une seule autorisation en remplace une autre de même portée : il laisse celles d'une autre portée
                var replaces = had is [{ Type: AceType.Allow } x] && has is [{ Type: AceType.Allow } y] && x.Inheritance == y.Inheritance;
                lines.Add(replaces ? $"icacls {quoted} /grant:r {Grant(host, has[0])}"
                    : $"icacls {quoted}{(had.Count > 0 ? $" /remove \"{Account(host, trustee)}\"" : "")}{Given(host, own, trustee)}");
            }
            var gone = old.Select(a => a.Trustee).Distinct(StringComparer.OrdinalIgnoreCase).Where(t => !own.Any(a => Same(a.Trustee, t))).ToList();
            lines.AddRange(gone.Select(t => $"icacls {quoted} /remove \"{Account(host, t)}\""));
            if (!Same(before.Owner, node.Owner)) lines.Add($"icacls {quoted} /setowner \"{Account(host, node.Owner)}\"");
            if (!node.InheritanceEnabled && before.InheritanceEnabled) lines.Add($"icacls {quoted} /inheritance:r");
            return lines;
        }

        /// <summary>Les comptes que Windows met d'habitude sur un volume neuf, et Tout le monde.</summary>
        private static readonly string[] UsualOnAVolume =
            [WellKnown.Everyone, WellKnown.Users, WellKnown.AuthenticatedUsers, WellKnown.CreatorOwner, WellKnown.Administrators, WellKnown.System];

        /// <summary>« "D:\Partages" » ; une racine s'écrit sans guillemets, car dans « "D:\" » la barre protégerait le guillemet.</summary>
        private static string Quoted(string path) => path.EndsWith('\\') ? path : $"\"{path}\"";

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// « /grant "X:(OI)(CI)(M)" /deny "X:(W)" » : ce que les ACE explicites donnent et refusent à un compte. Le refus en
        /// dernier : un /grant de même portée qui le suivrait l'effacerait.
        /// </summary>
        private static string Given(WindowsHost host, IEnumerable<EffectiveAce> aces, string trustee)
        {
            string Option(AceType type, string option)
            {
                var some = aces.Where(a => a.Type == type && Same(a.Trustee, trustee)).Select(a => Grant(host, a)).ToList();
                return some.Count == 0 ? "" : $" {option} {string.Join(' ', some)}";
            }
            return Option(AceType.Allow, "/grant") + Option(AceType.Deny, "/deny");
        }

        /// <summary>« "SRV-FIC\dave:(OI)(CI)(M)" » : le compte et ce qu'une ACE explicite lui donne, pour /grant ou /deny.</summary>
        private static string Grant(WindowsHost host, EffectiveAce ace)
        {
            var flags = (ace.Inheritance.HasFlag(AceInheritance.ObjectInherit) ? "(OI)" : "")
                        + (ace.Inheritance.HasFlag(AceInheritance.ContainerInherit) ? "(CI)" : "")
                        + (ace.Inheritance.HasFlag(AceInheritance.InheritOnly) ? "(IO)" : "")
                        + (ace.Inheritance.HasFlag(AceInheritance.NoPropagate) ? "(NP)" : "");
            var rights = Ntfs.Format(ace.Mask);
            return $"\"{Account(host, ace.Trustee)}:{flags}{(rights.StartsWith('(') ? rights : $"({rights})")}\"";
        }

        /// <summary>
        /// Ce que fait la fenêtre Modifier de l'onglet Sécurité pour un compte, en une commande : ses ACE explicites retirées
        /// (/remove), puis celles d'ici posées (/grant, /deny). /grant:r ne remplacerait que celles de même portée.
        /// </summary>
        public static string TrusteeCommand(WindowsHost host, NtfsNode node, string path, string trustee) =>
            $"icacls {Quoted(path)} /remove \"{Account(host, trustee)}\"{Given(host, NtfsInheritance.Explicit(node), trustee)}";
    }
}
