using System.Text.RegularExpressions;
using SMARX.Models;
using SMARX.Services.Linux;

namespace SMARX.Tests;

/// <summary>
/// Applique à un serveur simulé les commandes que SMAR-X écrit, comme le feraient les vraies. Les effets d'icacls sont ceux
/// relevés sur un Windows 11 (voir <see cref="CommandsFidelityTests"/>) : /grant:r ne remplace que les autorisations de même
/// portée, /grant et /deny s'effacent l'un l'autre à portée égale, /remove retire toutes les ACE explicites du compte.
/// Une commande inconnue fait échouer le test.
/// </summary>
internal static partial class CommandReplay
{
    [GeneratedRegex("\"([^\"]*)\"|(\\S+)")]
    private static partial Regex Token();

    private static List<string> Split(string line) =>
        Token().Matches(line).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value.Trim('\'')).ToList();

    private static string Short(string account) => account[(account.LastIndexOf('\\') + 1)..];
    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public static void Windows(WindowsHost host, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var t = Split(line);
            string Arg(string name) => t[t.IndexOf(name) + 1];
            switch (t[0])
            {
                case "icacls": Icacls(host.Find(t[1]) ?? throw new InvalidOperationException($"{t[1]} n'existe pas : {line}"), t.Skip(2).ToList(), line); break;
                case "Add-ADGroupMember": Member(host, Arg("-Members"), Arg("-Identity"), true); break;
                case "Remove-ADGroupMember": Member(host, Arg("-Members"), Arg("-Identity"), false); break;
                case "net": Member(host, Short(t[3]), t[2], t[4] == "/add"); break;
                case "New-SmbShare":
                {
                    if (host.Share(Arg("-Name")) != null) throw new InvalidOperationException("Le partage existe déjà : " + line);
                    var share = new SmbShare { Name = Arg("-Name"), Path = Arg("-Path"), AccessBasedEnumeration = line.Contains("AccessBased") };
                    foreach (Match m in Regex.Matches(line, "-(Full|Change|Read)Access ((?:\"[^\"]+\",?)+)"))
                    foreach (Match a in Regex.Matches(m.Groups[2].Value, "\"([^\"]+)\""))
                        share.Permissions.Add(ShareAce.Allow(Short(a.Groups[1].Value), Right(m.Groups[1].Value)));
                    host.Shares.Add(share);
                    break;
                }
                case "Remove-SmbShare": host.Shares.RemoveAll(s => Same(s.Name, Arg("-Name"))); break;
                case "Set-SmbShare": host.Share(Arg("-Name"))!.AccessBasedEnumeration = Arg("-FolderEnumerationMode") == "AccessBased"; break;
                case "Revoke-SmbShareAccess": Access(AceType.Allow, null); break;
                case "Unblock-SmbShareAccess": Access(AceType.Deny, null); break;
                case "Grant-SmbShareAccess": Access(AceType.Allow, Right(Arg("-AccessRight"))); break;
                case "Block-SmbShareAccess": Access(AceType.Deny, ShareRight.FullControl); break;
                default: throw new InvalidOperationException("Commande inconnue : " + line);
            }

            void Access(AceType type, ShareRight? right)
            {
                var permissions = host.Share(Arg("-Name"))!.Permissions;
                var who = Short(Arg("-AccountName"));
                permissions.RemoveAll(a => a.Type == type && Same(a.Trustee, who));
                if (right is { } r) permissions.Add(new ShareAce { Type = type, Trustee = who, Right = r });
            }
        }
    }

    private static ShareRight Right(string text) => text == "Full" ? ShareRight.FullControl : Enum.Parse<ShareRight>(text);

    private static void Member(WindowsHost host, string member, string group, bool add)
    {
        var groups = host.User(member)?.Groups ?? host.Group(member)!.Groups;
        groups.RemoveAll(g => Same(g, group));
        if (add) groups.Add(group);
    }

    private static void Icacls(NtfsNode node, List<string> options, string line)
    {
        var option = "";
        foreach (var t in options)
        {
            if (t.StartsWith('/'))
            {
                option = t;
                if (t == "/reset") { node.Aces.Clear(); node.InheritanceEnabled = true; }
                else if (t == "/inheritance:r") node.InheritanceEnabled = false;
                else if (t == "/inheritance:e") node.InheritanceEnabled = true;
                continue;
            }
            switch (option)
            {
                case "/setowner": node.Owner = Short(t); break;
                case "/remove": node.Aces.RemoveAll(a => Same(a.Trustee, Short(t))); break;
                case "/grant" or "/grant:r" or "/deny": Give(node, t, option); break;
                default: throw new InvalidOperationException($"Option {option} inconnue : {line}");
            }
        }
    }

    private static void Give(NtfsNode node, string text, string option)
    {
        var colon = text.LastIndexOf(':');
        var trustee = Short(text[..colon]);
        var spec = text[(colon + 1)..];
        var scope = AceInheritance.None;
        foreach (var (code, flag) in new[] { ("(OI)", AceInheritance.ObjectInherit), ("(CI)", AceInheritance.ContainerInherit), ("(IO)", AceInheritance.InheritOnly), ("(NP)", AceInheritance.NoPropagate) })
        {
            if (!spec.StartsWith(code)) continue;
            spec = spec[code.Length..];
            scope |= flag;
        }
        var type = option == "/deny" ? AceType.Deny : AceType.Allow;
        var rights = Ntfs.Parse(spec.Trim('(', ')'));
        NtfsRights Take(AceType of)
        {
            var found = node.Aces.Where(a => a.Type == of && Same(a.Trustee, trustee) && a.Inheritance == scope).ToList();
            foreach (var a in found) node.Aces.Remove(a);
            return found.Aggregate((NtfsRights)0, (m, a) => m | Ntfs.Parse(a.Rights));
        }
        void Put(AceType of, NtfsRights mask)
        {
            if (mask != 0) node.Aces.Add(new NtfsAce { Type = of, Trustee = trustee, Rights = Ntfs.Format(mask), Inheritance = scope });
        }
        var opposite = type == AceType.Allow ? AceType.Deny : AceType.Allow;
        var before = Take(type);
        Put(type, option == "/grant:r" ? rights : before | rights);
        Put(opposite, Take(opposite) & ~rights);
    }

    public static void Linux(LinuxHost host, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var t = Split(line);
            if (t[0] == "usermod")
            {
                host.User(t[3])!.Groups = [.. t[2].Split(',', StringSplitOptions.RemoveEmptyEntries)];
                continue;
            }
            var node = host.Find(t[^1]) ?? throw new InvalidOperationException($"{t[^1]} n'existe pas : {line}");
            switch (t[0])
            {
                case "chown":
                    (node.Owner, node.Group) = (t[1].Split(':')[0], t[1].Split(':')[1]);
                    if (!node.IsDirectory) node.ModeBits &= ~0xC00;
                    break;
                case "chmod" when t[1].EndsWith("-s"):
                    if (t[1].Contains('u')) node.ModeBits &= ~0x800;
                    if (t[1].Contains('g')) node.ModeBits &= ~0x400;
                    break;
                case "chmod":
                    // Un mode de quatre chiffres laisse setuid et setgid à un dossier
                    node.ModeBits = Convert.ToInt32(t[1], 8) | (node.IsDirectory ? node.ModeBits & 0xC00 : 0);
                    break;
                case "setfacl": SetFacl(node, t.Skip(1).SkipLast(1).ToList(), line); break;
                default: throw new InvalidOperationException("Commande inconnue : " + line);
            }
        }
    }

    private static void SetFacl(LinuxNode node, List<string> options, string line)
    {
        void Group(Perm p) => node.ModeBits = (node.ModeBits & ~0x38) | ((int)p << 3);
        switch (string.Join(' ', options.Where(o => o.StartsWith('-'))))
        {
            case "-b" or "-b -k" or "-k":
                if (options.Contains("-b") && node.Acl is { } acl) { Group(Perms.Parse(acl.GroupObj)); node.Acl = null; }
                // Le pire cas pour la suite : -b emporte aussi l'ACL par défaut
                node.DefaultAcl = null;
                break;
            case "-x":
                foreach (var e in options[^1].Split(','))
                    (e[0] == 'u' ? node.Acl!.Users : node.Acl!.Groups).RemoveAll(x => x.Name == e[2..]);
                Group(node.Acl!.Users.Concat(node.Acl.Groups).Aggregate(Perms.Parse(node.Acl.GroupObj), (m, e) => m | Perms.Parse(e.Perm)));
                break;
            case "-m":
                node.Acl ??= new PosixAcl { GroupObj = Perms.Format(node.GroupPerm) };
                foreach (var e in options[^1].Split(',').Select(x => x.Split(':')))
                    if (e[0] == "m") Group(Perms.Parse(e[2]));
                    else if (e[1] == "") node.Acl.GroupObj = e[2];
                    else Set(e[0] == "u" ? node.Acl.Users : node.Acl.Groups, e);
                break;
            case "-d -m":
                node.DefaultAcl ??= new PosixDefaultAcl();
                foreach (var e in options[^1].Split(',').Select(x => x.Split(':')))
                    if (e[0] == "m") node.DefaultAcl.Mask = e[2];
                    else if (e[0] == "o") node.DefaultAcl.Other = e[2];
                    else if (e[1] != "") Set(e[0] == "u" ? node.DefaultAcl.Users : node.DefaultAcl.Groups, e);
                    else if (e[0] == "u") node.DefaultAcl.UserObj = e[2];
                    else node.DefaultAcl.GroupObj = e[2];
                break;
            default: throw new InvalidOperationException("Options inconnues : " + line);
        }

        static void Set(List<AclEntry> entries, string[] e)
        {
            entries.RemoveAll(x => x.Name == e[1]);
            entries.Add(AclEntry.Of(e[1], e[2]));
        }
    }

    /// <summary>Les droits d'un serveur Windows, en texte comparable : ce qu'un refus efface à portée égale ne compte pas.</summary>
    public static IReadOnlyList<string> State(WindowsHost host)
    {
        var lines = new List<string>();
        void Add(NtfsNode node, string path)
        {
            var aces = node.Aces.GroupBy(a => (Who: a.Trustee.ToLowerInvariant(), Scope: node.IsDirectory ? a.Inheritance : a.Inheritance & AceInheritance.InheritOnly)).SelectMany(g =>
            {
                NtfsRights Of(AceType type) => g.Where(a => a.Type == type).Aggregate((NtfsRights)0, (m, a) => m | Ntfs.Parse(a.Rights));
                var deny = Of(AceType.Deny);
                return new[] { ("-", deny), ("+", Of(AceType.Allow) & ~deny) }.Where(x => x.Item2 != 0).Select(x => $"{g.Key.Who} {g.Key.Scope} {x.Item1}{x.Item2}");
            });
            lines.Add($"{path} | {node.Owner} | {node.InheritanceEnabled} | {string.Join(" ; ", aces.Order(StringComparer.Ordinal))}");
            foreach (var c in node.Children) Add(c, WindowsHost.Combine(path, c.Name));
        }
        Add(host.Root, host.Root.Name + "\\");
        lines.AddRange(host.Shares.OrderBy(s => s.Name).Select(s =>
            $"{s.Name} {s.Path} {s.AccessBasedEnumeration} {string.Join(" ; ", s.Permissions.Select(a => $"{a.Type} {a.Trustee} {a.Right}").Order(StringComparer.Ordinal))}"));
        lines.AddRange(host.Users.Select(u => $"{u.Name} : {string.Join(",", u.Groups.Order(StringComparer.Ordinal))}"));
        lines.AddRange(host.Groups.Select(g => $"{g.Name} : {string.Join(",", g.Groups.Order(StringComparer.Ordinal))}"));
        return lines;
    }

    public static IReadOnlyList<string> State(LinuxHost host)
    {
        var lines = new List<string>();
        void Add(LinuxNode node, string path)
        {
            lines.Add($"{path} | {node.Mode.TrimStart('0')} {node.Owner} {node.Group} | {string.Join(" ", LinuxListing.Getfacl(node, path).Order(StringComparer.Ordinal))}");
            foreach (var c in node.Children) Add(c, LinuxHost.Combine(path, c.Name));
        }
        Add(host.Root, "/");
        lines.AddRange(host.Users.Select(u => $"{u.Name} : {string.Join(",", u.Groups.Order(StringComparer.Ordinal))}"));
        return lines;
    }
}
