using SMAEX.Evaluation;
using SMAEX.PowerShell;
using SMAEX.Snapshots;

namespace SMAEX.Tests;

internal static class Make
{
    public static Fact F(string area, string machine, string subject, string property, string value) => new(area, machine, subject, property, value);

    public static Snapshot Snap(params Fact[] facts) => new() { CollectedOn = "DC01", CollectedAt = "2026-12-17 10:00", Facts = facts.ToList() };
}

public class SnapshotTests
{
    [Fact]
    public void Parse_reads_a_snapshot_with_a_bom_and_case_insensitive_folders()
    {
        var json = "\uFEFF{\"format\":\"smae-x-snapshot\",\"version\":1,\"collectedOn\":\"DC01\",\"folders\":{\"DC01\":[\"C:\\\\Partages\"]},"
                   + "\"facts\":[{\"area\":\"file\",\"machine\":\"DC01\",\"subject\":\"C:\\\\Partages\",\"property\":\"exists\",\"value\":\"true\"},"
                   + "{\"area\":\"ad\",\"machine\":null,\"subject\":\"user:a\",\"property\":\"exists\",\"value\":\"true\"},"
                   + "{\"area\":\"ad\",\"machine\":\"\",\"subject\":\"user:b\",\"property\":\"exists\",\"value\":null}]}";
        var snapshot = Snapshot.Parse(json);
        Assert.Equal(2, snapshot.Facts.Count);
        Assert.Equal("", snapshot.Facts[1].Machine);
        Assert.Equal(@"C:\Partages", snapshot.Folders["dc01"][0]);
    }

    [Theory]
    [InlineData("{\"format\":\"autre\"}")]
    [InlineData("{\"format\":\"smae-x-snapshot\",\"version\":99}")]
    [InlineData("pas du json")]
    [InlineData("{\"format\":\"smae-x-snapshot\",\"version\":1,\"facts\":null}")]
    [InlineData("{\"format\":\"smae-x-snapshot\",\"version\":1,\"folders\":{\"SRV\":[],\"srv\":[]}}")]
    public void Parse_refuses_what_is_not_a_snapshot_it_can_read(string json) =>
        Assert.Throws<InvalidDataException>(() => Snapshot.Parse(json));

    [Fact]
    public void A_snapshot_round_trips_with_readable_paths()
    {
        var snapshot = Make.Snap(Make.F("file", "DC01", @"C:\Données\RH", "exists", "true"));
        var json = snapshot.Serialize();
        Assert.Contains(@"C:\\Données\\RH", json);
        Assert.Equal(snapshot.Facts, Snapshot.Parse(json).Facts);
    }
}

public class DiffTests
{
    private static readonly Snapshot Initial = Make.Snap(
        Make.F("ad", "", "user:jdupont", "exists", "true"),
        Make.F("ad", "", "user:jdupont", "location", "OU=Lyon"),
        Make.F("ad", "", "user:jdupont", "attr:description", "Comptable"),
        Make.F("ad", "", "user:old", "exists", "true"),
        Make.F("ad", "", "user:old", "location", "CN=Users"),
        Make.F("file", "DC01", @"C:\Partages\Vieux.txt", "exists", "true"),
        Make.F("ntfs", "DC01", @"C:\Partages\Vieux.txt", "owner", "BUILTIN\\Administrators"),
        Make.F("share", "DC01", "RH", "exists", "true"),
        Make.F("share", "DC01", "RH", "path", @"C:\Partages\RH"));

    private static readonly Snapshot Final = Make.Snap(
        Make.F("ad", "", "user:JDUPONT", "exists", "true"),
        Make.F("ad", "", "user:jdupont", "location", "OU=Paris"),
        Make.F("ad", "", "user:jdupont", "attr:description", "COMPTABLE"),
        Make.F("ad", "", "user:jdupont", "flag:ACCOUNTDISABLE", "true"),
        Make.F("ad", "", "group:GG-RH", "exists", "true"),
        Make.F("ad", "", "group:GG-RH", "member:user:jdupont", "true"),
        Make.F("share", "DC01", "RH", "exists", "true"),
        Make.F("share", "DC01", "RH", "path", @"C:\Partages\RH"));

    [Fact]
    public void Compare_finds_added_removed_and_modified_subjects_ignoring_case()
    {
        var changes = SnapshotDiff.Compare(Initial, Final);
        var user = Assert.Single(changes, c => c.Subject.Equals("user:jdupont", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(SubjectChangeKind.Modified, user.Kind);
        // La description ne diffère que par la casse : Pester (Should -Be) la tient pour égale
        Assert.Equal(["location", "flag:ACCOUNTDISABLE"], user.Properties.Select(p => p.Property));
        Assert.Equal("OU=Lyon", user.Properties[0].Before);
        Assert.Null(user.Properties[1].Before);

        var group = Assert.Single(changes, c => c.Subject == "group:GG-RH");
        Assert.Equal(SubjectChangeKind.Added, group.Kind);
        Assert.Equal("exists", group.Properties[0].Property);

        var old = Assert.Single(changes, c => c.Subject == "user:old");
        Assert.Equal(SubjectChangeKind.Removed, old.Kind);
        Assert.Equal([new PropertyChange("exists", "true", null)], old.Properties);

        Assert.DoesNotContain(changes, c => c.Area == "share");
    }

    [Fact]
    public void A_removed_file_is_said_once_by_the_files_area()
    {
        var changes = SnapshotDiff.Compare(Initial, Final);
        Assert.Single(changes, c => c.Area == "file" && c.Kind == SubjectChangeKind.Removed);
        Assert.DoesNotContain(changes, c => c.Area == "ntfs");
    }

    [Fact]
    public void Changes_come_in_area_order()
    {
        var changes = SnapshotDiff.Compare(Initial, Final);
        Assert.Equal(changes.OrderBy(c => Areas.Order(c.Area)).Select(c => c.Area), changes.Select(c => c.Area));
    }

    [Fact]
    public void Defaults_check_what_was_asked_and_leave_noise()
    {
        var added = new SubjectChange("ad", "", "user:new", SubjectChangeKind.Added,
        [
            new("exists", null, "true"), new("location", null, "OU=Lyon"), new("attr:givenName", null, "Jean"),
            new("flag:MUST_CHANGE_PASSWORD", null, "true"), new("flag:PASSWD_NOTREQD", null, "true"), new("cn", null, "Jean")
        ]);
        Assert.Equal([true, true, false, true, false, false], added.Properties.Select(p => EvalDefaults.IsChecked(added, p)));

        var file = new SubjectChange("file", "DC01", @"C:\a.txt", SubjectChangeKind.Modified,
            [new("sha256", "AA", "BB"), new("size", "1", "2")]);
        Assert.Equal([true, false], file.Properties.Select(p => EvalDefaults.IsChecked(file, p)));
    }
}

public class TextTests
{
    [Theory]
    [InlineData("A;0x1301BF;3", "(OI)(CI)(M)")]
    [InlineData("A;0x1200A9;0", "(RX)")]
    [InlineData("D;0x1F01FF;3", "(OI)(CI)(N)")]
    [InlineData("A;0x1F01FF;7", "(OI)(CI)(IO)(F)")]
    public void Ntfs_aces_read_like_icacls(string entry, string expected) =>
        Assert.Equal(expected, FactText.NtfsAce(entry, true));

    [Fact]
    public void Several_aces_of_one_account_are_joined() =>
        Assert.Equal("(OI)(CI)(M) + (RX)", FactText.Value("ntfs", "ace:ATELIER\\GG-RH", "A;0x1301BF;3|A;0x1200A9;0", true));

    [Fact]
    public void Ad_aces_are_explained()
    {
        Assert.Equal("Autoriser CreateChild, DeleteChild (user) — cet objet et ses descendants",
            FactText.AdAce("Allow;CreateChild, DeleteChild;user;*;All", true));
        Assert.Equal("Allow ExtendedRight (User-Force-Change-Password) — descendants, user objects",
            FactText.AdAce("Allow;ExtendedRight;User-Force-Change-Password;user;Descendents", false));
    }

    [Fact]
    public void Checks_read_as_sentences()
    {
        Assert.Equal("Utilisateur jdupont existe", FactText.Check("ad", "", "user:jdupont", "exists", "true", true));
        Assert.Equal("User old no longer exists", FactText.Check("ad", "", "user:old", "exists", null, false));
        Assert.Equal("Groupe GG-RH : Membre : Utilisateur jdupont", FactText.Check("ad", "", "group:GG-RH", "member:user:jdupont", "true", true));
        Assert.Equal("Utilisateur jdupont : Compte désactivé : non", FactText.Check("ad", "", "user:jdupont", "flag:ACCOUNTDISABLE", null, true));
        Assert.Equal(@"Partage \\DC01\RH : Dossier partagé = C:\Partages\RH", FactText.Check("share", "DC01", "RH", "path", @"C:\Partages\RH", true));
        Assert.Equal("OU Paris (OU=Paris,OU=Sites) : Emplacement = OU=Sites", FactText.Check("ad", "", "ou:OU=Paris,OU=Sites", "location", "OU=Sites", true));
        Assert.Equal("Allow: Full control", FactText.ShareAccess("Allow:Full", false));
    }

    [Fact]
    public void Values_are_put_in_words()
    {
        Assert.Equal("racine du domaine", FactText.Value("ad", "location", ".", true));
        Assert.Equal("Domaine local", FactText.Value("ad", "scope", "DomainLocal", true));
        Assert.Equal("activé, appliqué (enforced)", FactText.Value("ad", "gpoLink:GPO-Lecteurs", "enabled,enforced", true));
        Assert.Equal("1 234 octets", FactText.Value("file", "size", "1234", true).Replace('\u202F', ' ').Replace('\u00A0', ' '));
        Assert.Equal("non", FactText.Value("ad", "policy:complexity", "false", true));
        Assert.Equal("aucun", FactText.Value("ad", "attr:description", null, true));
    }
}

public class ScriptTests
{
    [Fact]
    public void Q_doubles_every_quote_windows_powershell_reads_as_one() =>
        Assert.Equal("'l''OU ‘‘a’’ ‚‚b‛‛'", SmaexScripts.Q("l'OU ‘a’ ‚b‛"));

    [Fact]
    public void The_library_is_embedded_and_shared_by_every_script()
    {
        var project = Sample.Project(french: true);
        Assert.Contains("function Get-SmaexAdFacts", SmaexScripts.Library);
        Assert.Contains(SmaexScripts.Library, SmaexScripts.Collector(true));
        Assert.Contains(SmaexScripts.Library, SmaexScripts.Tests(project, new DateTime(2026, 12, 17)));
    }

    [Fact]
    public void Tests_have_one_test_per_check_with_its_points()
    {
        var project = Sample.Project(french: true);
        var tests = SmaexScripts.Tests(project, new DateTime(2026, 12, 17));
        Assert.Contains("Describe 'Active Directory' -Tag 'area:ad' {", tests);
        Assert.Contains("It 'Utilisateur jdupont existe (1 pt)' -Tag 'area:ad', 'check:c1', 'points:1' {", tests);
        Assert.Contains("Read-SmaexCheck 'ad' '' 'user:jdupont' 'exists' | Should -Be 'true'", tests);
        Assert.Contains("Read-SmaexCheck 'ad' '' 'user:old' 'exists' | Should -BeNullOrEmpty", tests);
        Assert.Contains("'points:2.5'", tests);
        Assert.Contains("'DC01' = @('C:\\Partages')", tests);
    }

    [Fact]
    public void Scripts_speak_the_evaluation_language()
    {
        Assert.Contains("[string[]]$Dossiers", SmaexScripts.Collector(true));
        Assert.Contains("[string[]]$Folders", SmaexScripts.Collector(false));
        Assert.Contains("[switch]$InstallerPester", SmaexScripts.Runner(Sample.Project(french: true)));
        Assert.Contains("[switch]$InstallPester", SmaexScripts.Runner(Sample.Project(french: false)));
    }

    [Fact]
    public void Package_writes_the_scripts_with_a_bom_and_a_notice_listing_the_checks()
    {
        var folder = Path.Combine(Path.GetTempPath(), "smaex-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var project = Sample.Project(french: true);
            var paths = EvaluationPackage.Write(project, folder, new DateTime(2026, 12, 17, 10, 30, 0));
            Assert.Equal(["Evaluer.ps1", "Evaluation.Tests.ps1", "Collecter.ps1", "LISEZMOI.md", "tp-partages-lyon.smae-x-eval.json"],
                paths.Select(Path.GetFileName));
            Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(paths[1])[..3]);
            var notice = File.ReadAllText(paths[3]);
            Assert.Contains("| 1 | Active Directory | Utilisateur jdupont existe | 1 |", notice);
            Assert.Contains("Total : **4.5 points**", notice);
            Assert.Equal(project.Checks.Count, EvaluationProject.Load(paths[4]).Checks.Count);
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("TP Partages – Lyon", "tp-partages-lyon")]
    [InlineData("  Évaluation n°2 : GPO ", "evaluation-n-2-gpo")]
    [InlineData("", "evaluation")]
    public void Slug_makes_a_file_name(string title, string slug) => Assert.Equal(slug, EvaluationPackage.Slug(title));
}

internal static class Sample
{
    public static EvaluationProject Project(bool french)
    {
        var final = Make.Snap(Make.F("ad", "", "user:jdupont", "exists", "true"));
        final.Domain = "atelier.local";
        final.Folders["DC01"] = [@"C:\Partages"];
        return new EvaluationProject
        {
            Title = "TP Partages – Lyon",
            Language = french ? "fr" : "en",
            Initial = Make.Snap(Make.F("ad", "", "user:old", "exists", "true")),
            Final = final,
            Checks =
            [
                new EvalCheck { Area = "ad", Subject = "user:jdupont", Property = "exists", Expected = "true" },
                new EvalCheck { Area = "ad", Subject = "user:old", Property = "exists", Expected = null, Initial = "true" },
                new EvalCheck { Area = "share", Machine = "DC01", Subject = "RH", Property = "access:ATELIER\\GG-RH", Expected = "Allow:Change", Points = 2.5 },
            ]
        };
    }
}
