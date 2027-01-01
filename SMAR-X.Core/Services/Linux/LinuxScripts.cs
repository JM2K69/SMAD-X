using System;
using System.Collections.Generic;
using System.Linq;
using SMARX.Models;

namespace SMARX.Services.Linux
{
    /// <summary>
    /// Scripts shell qui recréent un serveur simulé sur une vraie machine Linux (Debian : useradd, setfacl du
    /// paquet acl) et qui y tentent une opération sous l'identité d'un compte. L'arborescence est placée sous
    /// <c>prefix</c> (« /w ») : « / » du serveur simulé devient ce dossier.
    /// </summary>
    public static class LinuxScripts
    {
        /// <summary>Groupes, comptes, puis dossiers et fichiers avec propriétaire, mode, ACL et ACL par défaut.</summary>
        public static IReadOnlyList<string> Setup(LinuxHost host, string prefix)
        {
            var lines = new List<string>();
            foreach (var g in host.Groups.Where(g => g.Name != "root"))
                lines.Add($"getent group {g.Name} >/dev/null || groupadd -g {g.Gid} {g.Name}");
            foreach (var u in host.Users.Where(u => !u.IsRoot))
            {
                var groups = u.Groups.Count > 0 ? $" -G {string.Join(',', u.Groups)}" : "";
                lines.Add($"id -u {u.Name} >/dev/null 2>&1 || useradd -M -u {u.Uid} -g {u.PrimaryGroup}{groups} {u.Name}");
            }
            lines.Add($"rm -rf {Quote(prefix)}/* && mkdir -p {Quote(prefix)}");
            Add(lines, host.Root, prefix, prefix);
            return lines;
        }

        private static void Add(List<string> lines, LinuxNode node, string path, string prefix)
        {
            if (path != prefix)
                lines.Add(node.IsDirectory ? $"mkdir {Quote(path)}" : $"printf '#!/bin/sh\\nexit 0\\n' > {Quote(path)}");
            lines.AddRange(Commands(node, path));
            foreach (var child in node.Children)
                Add(lines, child, path + "/" + child.Name, prefix);
        }

        /// <summary>
        /// Commandes qui donnent à un fichier existant son propriétaire, son mode et ses ACL, quels que soient ceux d'avant.
        /// chown d'abord : il efface setuid et setgid ; setfacl -b et -k ensuite, avant chmod, qui règle alors le groupe et non
        /// le masque ; l'ACL en dernier : son masque devient les droits du groupe du mode.
        /// </summary>
        public static IReadOnlyList<string> Commands(LinuxNode node, string path)
        {
            var p = Quote(path);
            var lines = new List<string>
            {
                $"chown {node.Owner}:{node.Group} {p}",
                $"setfacl {(node.IsDirectory ? "-b -k" : "-b")} {p}",
                $"chmod {node.Mode} {p}"
            };
            // chmod laisse à un dossier ses bits spéciaux quand le mode n'a que quatre chiffres ; setuid n'y a aucun effet sous Linux
            if (node is { IsDirectory: true, SetGid: false }) lines.Add($"chmod g-s {p}");
            if (node.Acl is { } acl) lines.Add(Modify(acl, node, p));
            if (node.DefaultAcl is { } d) lines.Add(ModifyDefault(d, p));
            return lines;
        }

        /// <summary>
        /// Les seules commandes qui mènent de <paramref name="before"/> à <paramref name="node"/>, retraits compris : setfacl -b
        /// ou -x pour l'ACL, -k pour l'ACL par défaut, chmod u-s ou g-s pour les bits spéciaux d'un dossier.
        /// </summary>
        public static IReadOnlyList<string> Changes(LinuxNode before, LinuxNode node, string path)
        {
            var p = Quote(path);
            var lines = new List<string>();
            var chown = before.Owner != node.Owner || before.Group != node.Group;
            if (chown) lines.Add($"chown {node.Owner}:{node.Group} {p}");

            var (acl, defaults) = (Text(node.Acl), Text(node.DefaultAcl));
            var dropsAcl = before.Acl != null && node.Acl == null;
            // Une ACL par défaut qui change se réécrit en entier ; -b l'efface aussi, avec l'ACL
            var dropsDefault = before.DefaultAcl != null && Text(before.DefaultAcl) != defaults;
            if (dropsAcl || dropsDefault)
                lines.Add($"setfacl {(dropsAcl ? "-b" : "")}{(dropsAcl && dropsDefault ? " " : "")}{(dropsDefault ? "-k" : "")} {p}");
            if (before.Acl is { } old && node.Acl is { } now)
            {
                var gone = old.Users.Where(e => now.Users.All(n => n.Name != e.Name)).Select(e => $"u:{e.Name}")
                    .Concat(old.Groups.Where(e => now.Groups.All(n => n.Name != e.Name)).Select(e => $"g:{e.Name}")).ToList();
                if (gone.Count > 0) lines.Add($"setfacl -x {string.Join(',', gone)} {p}");
            }

            // Sur un fichier, chown a effacé setuid et setgid ; setfacl -b a rendu au mode les droits de group::
            if (before.ModeBits != node.ModeBits || dropsAcl || (chown && !node.IsDirectory && (node.SetUid || node.SetGid)))
            {
                lines.Add($"chmod {node.Mode} {p}");
                var left = (before.SetUid && !node.SetUid ? "u" : "") + (before.SetGid && !node.SetGid ? "g" : "");
                if (node.IsDirectory && left != "") lines.Add($"chmod {left}-s {p}");
            }
            if (node.Acl != null && (acl != Text(before.Acl) || before.GroupPerm != node.GroupPerm)) lines.Add(Modify(node.Acl, node, p));
            if (node.DefaultAcl != null && (defaults != Text(before.DefaultAcl) || dropsAcl)) lines.Add(ModifyDefault(node.DefaultAcl, p));
            return lines;
        }

        private static string? Text(PosixAcl? acl) => acl == null ? null : string.Join(',', Entries(acl.Users, acl.GroupObj, acl.Groups));

        private static string? Text(PosixDefaultAcl? d) => d == null ? null : ModifyDefault(d, "");

        private static IEnumerable<string> Entries(List<AclEntry> users, string groupObj, List<AclEntry> groups) =>
            users.Select(e => $"u:{e.Name}:{Perms.Format(Perms.Parse(e.Perm))}")
                .Append($"g::{Perms.Format(Perms.Parse(groupObj))}")
                .Concat(groups.Select(e => $"g:{e.Name}:{Perms.Format(Perms.Parse(e.Perm))}"));

        private static string Modify(PosixAcl acl, LinuxNode node, string path) =>
            $"setfacl -m {string.Join(',', Entries(acl.Users, acl.GroupObj, acl.Groups).Append($"m::{Perms.Format(node.GroupPerm)}"))} {path}";

        private static string ModifyDefault(PosixDefaultAcl d, string path)
        {
            var entries = Entries(d.Users, d.GroupObj, d.Groups).Prepend($"u::{Perms.Format(Perms.Parse(d.UserObj))}")
                .Concat(d.Users.Count > 0 || d.Groups.Count > 0 || d.Mask != null ? [$"m::{Perms.Format(d.Mask is { } m ? Perms.Parse(m) : LinuxCreation.UnionMask(d))}"] : [])
                .Append($"o::{Perms.Format(Perms.Parse(d.Other))}");
            return $"setfacl -d -m {string.Join(',', entries)} {path}";
        }

        /// <summary>Commande qui tente l'opération sous l'identité du compte ; elle réussit si et seulement si l'accès est autorisé.</summary>
        public static string Probe(LinuxHost host, LinuxUser user, string path, LinuxOperation operation, string prefix)
        {
            var node = host.Find(path) ?? throw new ArgumentException($"{path} n'existe pas.", nameof(path));
            var p = Quote(prefix + (path == "/" ? "" : path));
            var command = operation switch
            {
                LinuxOperation.Read => $"cat -- {p}",
                // Ouvrir en écriture sans O_CREAT : avec O_CREAT (« >> »), fs.protected_regular refuse aussi le fichier d'un
                // autre compte dans un dossier sticky ouvert à tous, même à root, ce qui n'est pas une question de droits
                LinuxOperation.Write => $"dd if=/dev/null of={p} conv=notrunc,nocreat status=none",
                // access(X_OK) : la même vérification que l'exécution, sans dépendre du contenu du fichier
                LinuxOperation.Execute => $"test -x {p}",
                LinuxOperation.ExecuteScript => p,
                LinuxOperation.List => $"ls -f -- {p}",
                LinuxOperation.Enter => $"cd -- {p}",
                LinuxOperation.Create => $"mkdir -- {p}/.probe && rmdir -- {p}/.probe",
                LinuxOperation.Delete => node.IsDirectory ? $"rmdir -- {p}" : $"rm -f -- {p}",
                LinuxOperation.ChangePermissions => $"chmod {node.Mode} -- {p}",
                LinuxOperation.ChangeOwner => $"chown {(node.Owner == "root" ? host.Users.First(u => !u.IsRoot).Name : "root")} -- {p}",
                LinuxOperation.ChangeGroup => $"chgrp {user.PrimaryGroup} -- {p}",
                _ => throw new ArgumentOutOfRangeException(nameof(operation))
            };
            return user.IsRoot ? $"sh -c {Quote(command)}" : $"runuser -u {user.Name} -- sh -c {Quote(command)}";
        }

        /// <summary>L'opération modifie le serveur : il faut le recréer avant la suivante.</summary>
        public static bool Changes(LinuxOperation operation) =>
            operation is LinuxOperation.Delete or LinuxOperation.ChangePermissions or LinuxOperation.ChangeOwner or LinuxOperation.ChangeGroup;

        /// <summary>Argument shell : tel quel s'il n'a que des caractères sans danger (« /srv/compta »), sinon entre apostrophes.</summary>
        public static string Quote(string text) =>
            text.Length > 0 && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '_' or '-')
                ? text
                : "'" + text.Replace("'", "'\\''") + "'";
    }
}
