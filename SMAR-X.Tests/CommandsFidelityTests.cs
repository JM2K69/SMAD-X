using System.Diagnostics;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Samples;
using SMARX.Services.Labs;
using SMARX.Services.Linux;
using SMARX.Services.Windows;

namespace SMARX.Tests;

/// <summary>
/// Les commandes que SMAR-X écrit mènent vraiment à l'état voulu, retraits compris : celles des notes du formateur depuis les
/// serveurs de départ, celles des éditeurs depuis n'importe quel état. Rejouées sur les serveurs simulés, puis avec le vrai
/// icacls (Windows) et les vrais chmod et setfacl (Linux) sur un dossier d'essai.
/// </summary>
public class CommandsFidelityTests
{
    private const string Fr = "fr-FR";

    /// <summary>Le texte des notes du formateur, rejoué ligne à ligne sur les serveurs de départ : on obtient les serveurs corrigés.</summary>
    [Theory]
    [MemberData(nameof(SmarxRecipeTests.Cases), MemberType = typeof(SmarxRecipeTests))]
    public void TrainerNotes_TakeTheStartToTheSolution(string id, SmarxPlatform platform, int org)
    {
        var created = SmarxRecipeTests.Create(id, platform, org);
        var work = SmarxLabGrader.Clone(created.Lab.Start);
        var notes = created.TeacherNotes[Fr].ReplaceLineEndings("\n");

        if (work.Windows.Count > 0)
        {
            CommandReplay.Windows(work.Windows[0], Block(notes, "powershell"));
            Assert.Equal(CommandReplay.State(created.Solution.Windows[0]), CommandReplay.State(work.Windows[0]));
        }
        if (work.Linux.Count > 0)
        {
            CommandReplay.Linux(work.Linux[0], Block(notes, "bash"));
            Assert.Equal(CommandReplay.State(created.Solution.Linux[0]), CommandReplay.State(work.Linux[0]));
        }
        Assert.All(SmarxLabGrader.Grade(created.Lab, work, null, Fr).Objectives, o => Assert.True(o.Passed, o.Objective.Title.Resolve(Fr)));
    }

    private static string[] Block(string notes, string language)
    {
        var start = notes.IndexOf("```" + language + "\n", StringComparison.Ordinal);
        if (start < 0) return [];
        start = notes.IndexOf('\n', start) + 1;
        return notes[start..notes.IndexOf("```", start, StringComparison.Ordinal)].Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>La faute de la recette se corrige en retirant le droit : c'est ce que les notes oubliaient.</summary>
    [Fact]
    public void OpenFolder_IsClosedByTheNotes()
    {
        var lines = Block(SmarxRecipeTests.Create("SMX-OUVERT", SmarxPlatform.Windows).TeacherNotes[Fr].ReplaceLineEndings("\n"), "powershell");

        Assert.Contains(@"icacls ""D:\Partages\Compta"" /remove ""NT AUTHORITY\Authenticated Users""", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("New-SmbShare"));
    }

    /// <summary>« Commandes équivalentes » : appliquées à un objet au pire état possible, elles donnent l'état affiché.</summary>
    [Fact]
    public void EditorCommands_RecreateWhatIsShown_FromAnyState()
    {
        var windows = WindowsSamples.FileServer();
        var messy = Clone(windows).Windows[0];
        ForEach(messy.Root, n =>
        {
            n.Owner = "dave";
            n.InheritanceEnabled = !n.InheritanceEnabled;
            foreach (var scope in new[] { AceInheritance.None, AceInheritance.ThisFolderSubfoldersAndFiles })
            {
                n.Aces.Add(new NtfsAce { Trustee = WellKnown.Everyone, Rights = "F", Inheritance = scope });
                n.Aces.Add(new NtfsAce { Trustee = WellKnown.Administrators, Rights = "F", Inheritance = scope });
                n.Aces.Add(new NtfsAce { Type = AceType.Deny, Trustee = WellKnown.Users, Rights = "W", Inheritance = scope });
            }
        });
        messy.Root.InheritanceEnabled = windows.Root.InheritanceEnabled; // une racine n'hérite de rien
        foreach (var (node, path) in Paths(windows.Root, @"D:\", n => n.Children, n => n.Name, WindowsHost.Combine))
            CommandReplay.Windows(messy, WindowsListing.Commands(windows, node, path));
        Assert.Equal(CommandReplay.State(windows), CommandReplay.State(messy));

        var linux = LinuxSamples.FileServer();
        var broken = Clone(linux).Linux[0];
        foreach (var (node, _) in Paths(broken.Root, "/", n => n.Children, n => n.Name, LinuxHost.Combine))
        {
            (node.Owner, node.Group, node.Mode) = ("nobody", "nogroup", node.IsDirectory ? "2777" : "6777");
            node.Acl = new PosixAcl { Users = [AclEntry.Of("intrus", "rwx")], GroupObj = "rwx" };
            if (node.IsDirectory) node.DefaultAcl = new PosixDefaultAcl { Groups = [AclEntry.Of("intrus", "rwx")], Mask = "rwx" };
        }
        foreach (var (node, path) in Paths(linux.Root, "/", n => n.Children, n => n.Name, LinuxHost.Combine))
            CommandReplay.Linux(broken, LinuxScripts.Commands(node, path));
        Assert.Equal(CommandReplay.State(linux), CommandReplay.State(broken));
    }

    /// <summary>La fenêtre Modifier : une autorisation d'une autre portée, que /grant:r laisserait, disparaît.</summary>
    [Fact]
    public void SecurityTabCommand_ReplacesEveryScope()
    {
        var host = WindowsSamples.FileServer();
        var wanted = NtfsNode.Directory("a", WellKnown.Administrators, NtfsAce.Allow("dave", "RX"),
            new NtfsAce { Type = AceType.Deny, Trustee = "dave", Rights = "(WD)", Inheritance = AceInheritance.None });

        Assert.Equal(@"icacls ""D:\a"" /remove ""CORP\dave"" /grant ""CORP\dave:(OI)(CI)(RX)"" /deny ""CORP\dave:(WD)""",
            WindowsListing.TrusteeCommand(host, wanted, @"D:\a", "dave"));
        Assert.Equal(@"icacls ""D:\a"" /remove ""SRV-FIC\carol""", WindowsListing.TrusteeCommand(host, wanted, @"D:\a", "carol"));
    }

    // ─── Les vraies commandes ───

    private static readonly NtfsNode[] NtfsStates =
    [
        NtfsNode.Directory("a", WellKnown.Administrators),
        NtfsNode.Directory("a", WellKnown.Administrators, NtfsAce.Allow(WellKnown.AuthenticatedUsers, "M"), NtfsAce.Allow(WellKnown.Interactive, "RX")),
        NtfsNode.Directory("a", WellKnown.Administrators, NtfsAce.Allow(WellKnown.AuthenticatedUsers, "RX"), NtfsAce.Allow(WellKnown.Administrators, "F")).Protected(),
        NtfsNode.Directory("a", WellKnown.Administrators,
            new NtfsAce { Type = AceType.Deny, Trustee = WellKnown.AuthenticatedUsers, Rights = "(WD,AD)", Inheritance = AceInheritance.None },
            new NtfsAce { Trustee = WellKnown.AuthenticatedUsers, Rights = "RX", Inheritance = AceInheritance.None },
            NtfsAce.Allow(WellKnown.AuthenticatedUsers, "M"),
            // Sans (IO), Windows donne aussi les droits au propriétaire du dossier, en une ACE de plus
            new NtfsAce { Trustee = WellKnown.CreatorOwner, Rights = "F", Inheritance = AceInheritance.ThisFolderSubfoldersAndFiles | AceInheritance.InheritOnly }),
        NtfsNode.Directory("a", WellKnown.Administrators, NtfsAce.Allow(WellKnown.System, "F"), NtfsAce.Allow(WellKnown.Everyone, "R")).Protected()
    ];

    /// <summary>
    /// Le vrai icacls, d'un état à l'autre, dans les deux écritures. Le propriétaire n'est pas changé : il faudrait être
    /// administrateur. Les comptes sont des identités de Windows, présentes partout.
    /// </summary>
    [Fact]
    public void RealIcacls_ReachesEachState()
    {
        if (!OperatingSystem.IsWindows() || !Run("icacls", $"\"{Path.GetTempPath().TrimEnd('\\')}\" /findsid \"NT AUTHORITY\\Authenticated Users\"").Ok) return; // Windows en anglais seulement
        var host = new WindowsHost();
        var root = Directory.CreateTempSubdirectory("smarx-icacls-").FullName;
        var path = Path.Combine(root, "a");
        Directory.CreateDirectory(path);
        try
        {
            foreach (var from in NtfsStates)
            foreach (var to in NtfsStates)
            {
                Play(WindowsListing.Commands(host, from, path));
                Same(from);
                Play(WindowsListing.Changes(host, from, to, path));
                Same(to);
            }
        }
        finally
        {
            Run("icacls", $"\"{path}\" /reset");
            Directory.Delete(root, true);
        }

        void Play(IEnumerable<string> lines)
        {
            foreach (var line in lines.Where(l => !l.Contains("/setowner")))
                Assert.True(Run("icacls", line["icacls ".Length..]) is { Ok: true } r, line);
        }
        void Same(NtfsNode node)
        {
            var output = Run("icacls", $"\"{path}\"").Output.Replace(path, "").Split('\n').Select(l => l.Trim()).Where(l => l.Contains(":(")).ToList();
            Assert.Equal(!node.InheritanceEnabled, output.All(l => !l.Contains("(I)")));
            Assert.Equal(NtfsInheritance.Explicit(node).Select(a => $"{WindowsListing.Account(host, a.Trustee)}:{WindowsListing.Entry(a)}").Order(StringComparer.Ordinal),
                output.Where(l => !l.Contains("(I)")).Order(StringComparer.Ordinal));
        }
    }

    private static readonly LinuxNode[] LinuxStates =
    [
        Dir("0770"), Dir("2770"), Dir("3775"),
        Dir("2770", new PosixAcl { Users = [AclEntry.Of("daemon", "r-x")], GroupObj = "r-x", Groups = [AclEntry.Of("bin", "rwx")] }),
        Dir("0750", new PosixAcl { Users = [AclEntry.Of("sys", "rwx")], GroupObj = "rwx" }, new PosixDefaultAcl { Users = [AclEntry.Of("daemon", "rwx")], Mask = "rwx", Other = "---" }),
        Dir("0755", null, new PosixDefaultAcl { Groups = [AclEntry.Of("bin", "r-x")], GroupObj = "rwx", Mask = "r-x" }),
        Dir("2755", null, new PosixDefaultAcl { Other = "---" })
    ];

    private static LinuxNode Dir(string mode, PosixAcl? acl = null, PosixDefaultAcl? defaults = null)
    {
        var node = LinuxNode.Directory("a", "root", "root", mode);
        (node.Acl, node.DefaultAcl) = (acl, defaults);
        return node;
    }

    /// <summary>Les vrais chmod et setfacl, d'un état à l'autre, dans les deux écritures ; sans chown, réservé à root.</summary>
    [Fact]
    public void RealSetfacl_ReachesEachState()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/setfacl")) return;
        var root = Directory.CreateTempSubdirectory("smarx-acl-").FullName;
        var path = Path.Combine(root, "a");
        Directory.CreateDirectory(path);
        try
        {
            foreach (var from in LinuxStates)
            foreach (var to in LinuxStates)
            {
                Play(LinuxScripts.Commands(from, path));
                Same(from);
                Play(LinuxScripts.Changes(from, to, path));
                Same(to);
            }
        }
        finally { Directory.Delete(root, true); }

        void Play(IEnumerable<string> lines)
        {
            foreach (var line in lines.Where(l => !l.StartsWith("chown")))
            {
                var r = Run("/bin/sh", $"-c \"{line}\"");
                Assert.True(r.Ok, $"{line}\n{r.Output}");
            }
        }
        void Same(LinuxNode node)
        {
            Assert.Equal(node.Mode.TrimStart('0'), Run("/bin/sh", $"-c \"stat -c %a {path}\"").Output.Trim());
            string[] Acl(IEnumerable<string> lines) => [.. lines.Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).Order(StringComparer.Ordinal)];
            Assert.Equal(Acl(LinuxListing.Getfacl(node, path)), Acl(Run("/bin/sh", $"-c \"getfacl -cp {path}\"").Output.Split('\n')));
        }
    }

    private static (bool Ok, string Output) Run(string file, string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true })!;
        var error = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode == 0, output + error.Result);
    }

    private static SmarxDocument Clone(WindowsHost host) => SmarxLabGrader.Clone(new SmarxDocument { Windows = [host] });
    private static SmarxDocument Clone(LinuxHost host) => SmarxLabGrader.Clone(new SmarxDocument { Linux = [host] });

    private static void ForEach(NtfsNode node, Action<NtfsNode> act)
    {
        act(node);
        foreach (var c in node.Children) ForEach(c, act);
    }

    private static IEnumerable<(T Node, string Path)> Paths<T>(T node, string path, Func<T, List<T>> children, Func<T, string> name, Func<string, string, string> combine) =>
        children(node).SelectMany(c => Paths(c, combine(path, name(c)), children, name, combine)).Prepend((node, path));
}
