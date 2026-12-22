using SMAEX.Evaluation;
using SMAEX.Snapshots;

namespace SMAEX.Tests;

/// <summary>La correction d'une classe à partir des instantanés : noms, « non lu », barème, décisions.</summary>
public class ClassTests
{
    private static Snapshot Vm(string domain, string netbios, string machine, params Fact[] facts)
    {
        var s = Make.Snap(facts);
        s.Domain = domain;
        s.NetBios = netbios;
        s.CollectedOn = machine;
        s.Folders = new(StringComparer.OrdinalIgnoreCase) { [machine] = [@"C:\Partages"] };
        s.AreasCollected = [.. Areas.All];
        return s;
    }

    private static EvalCheck Check(string area, string machine, string subject, string property, string? expected, double points = 1, string? question = null) =>
        new() { Area = area, Machine = machine, Subject = subject, Property = property, Expected = expected, Points = points, Question = question };

    private static EvaluationProject Project(params EvalCheck[] checks) => new()
    {
        Title = "TP", Final = Vm("atelier.local", "ATELIER", "DC01"), Checks = [.. checks],
    };

    private static readonly EvalCheck Share = Check("share", "DC01", "RH", @"access:ATELIER\GG-RH", "Allow:Change");

    [Fact]
    public void Another_domain_and_computer_name_do_not_cost_points()
    {
        var project = Project(Share,
            Check("ad", "", "domain", "attr:x", "OU=Lyon,DC=atelier,DC=local"),
            Check("file", "DC01", @"C:\Partages\LAB\a.txt", "exists", "true"));
        var vm = Vm("lab.camille.lan", "LAB", "SRV-CAMILLE",
            Make.F("share", "SRV-CAMILLE", "RH", @"access:LAB\GG-RH", "Allow:Change"),
            Make.F("ad", "", "domain", "attr:x", "OU=Lyon,DC=lab,DC=camille,DC=lan"),
            Make.F("file", "SRV-CAMILLE", @"C:\Partages\LAB\a.txt", "exists", "true"));
        Assert.All(ClassGrader.Grade(project, vm, "Camille").Checks, c => Assert.Equal(CheckState.Passed, c.State));
    }

    [Theory]
    [InlineData(@"\\SRV-CAMILLE\Perso$\alix", CheckState.Passed)]
    [InlineData(@"\\srv-camille.lab.camille.lan\Perso$\alix", CheckState.Passed)]
    [InlineData(@"\\SRV-CAMILLE2\Perso$\alix", CheckState.Failed)]
    public void A_network_path_on_the_learners_computer_is_the_same_work(string home, CheckState state)
    {
        var qualified = home.Contains(".lab.");
        var project = Project(Check("ad", "", "user:alix", "attr:homeDirectory", qualified ? @"\\DC01.atelier.local\Perso$\alix" : @"\\DC01\Perso$\alix"));
        var vm = Vm("lab.camille.lan", "LAB", "SRV-CAMILLE", Make.F("ad", "", "user:alix", "exists", "true"), Make.F("ad", "", "user:alix", "attr:homeDirectory", home));
        Assert.Equal(state, ClassGrader.Grade(project, vm, "Camille").Checks[0].State);
    }

    [Fact]
    public void A_group_of_another_domain_is_not_taken_for_the_learners()
    {
        var vm = Vm("lab.lan", "LAB", "DC01", Make.F("share", "DC01", "RH", @"access:MONLAB\GG-RH", "Allow:Change"),
            Make.F("share", "DC01", "RH", "exists", "true"));
        Assert.Equal(CheckState.Failed, ClassGrader.Grade(Project(Share), vm, "x").Checks[0].State);
    }

    [Theory]
    [InlineData("unreachable|DC01|WinRM", "file", @"C:\Partages\a.txt", CheckState.Unread)]
    [InlineData(@"list|DC01|C:\Partages\RH", "file", @"C:\Partages\RH\a.txt", CheckState.Unread)]
    [InlineData(@"list|DC01|C:\Partages\RH", "file", @"C:\Partages\RH2\a.txt", CheckState.Passed)]
    [InlineData(@"truncated|DC01|C:\Partages|5000", "ntfs", @"C:\Partages\a.txt", CheckState.Unread)]
    [InlineData("gpo|Autre|refusé", "file", @"C:\Partages\a.txt", CheckState.Passed)]
    [InlineData("gpo|Autre|refusé", "file", @"D:\Ailleurs\a.txt", CheckState.Unread)]
    public void What_was_not_read_is_neither_right_nor_wrong(string warning, string area, string path, CheckState state)
    {
        // La vérification dit « n'existe plus » : sans la nuance, un relevé raté donnerait les points
        var vm = Vm("atelier.local", "ATELIER", "DC01", Make.F("file", "DC01", @"C:\Partages", "exists", "true"));
        vm.Warnings.Add(warning);
        var outcome = Assert.Single(ClassGrader.Grade(Project(Check(area, "DC01", path, "exists", null)), vm, "x").Checks);
        Assert.Equal(state, outcome.State);
        Assert.Equal(state == CheckState.Unread, outcome.Reason is not null);
    }

    [Fact]
    public void An_area_left_out_of_the_collection_is_unread()
    {
        var vm = Vm("atelier.local", "ATELIER", "DC01");
        vm.AreasCollected = ["ad"];
        var result = ClassGrader.Grade(Project(Check("gpo", "", "GPO-A", "exists", "true")), vm, "x");
        Assert.Equal(1, result.Unread);
        Assert.Equal(0, result.Grade(20));
    }

    [Fact]
    public void Questions_share_their_points_or_give_all_or_nothing()
    {
        var project = Project(
            Check("ad", "", "user:a", "exists", "true", 1, "q1"), Check("ad", "", "user:b", "exists", "true", 3, "q1"),
            Check("ad", "", "user:a", "cn", "A", 1, "q2"), Check("ad", "", "user:b", "cn", "B", 1, "q2"),
            Check("ad", "", "user:a", "sn", "A", 2));
        project.Questions =
        [
            new() { Id = "q1", Title = "Comptes", Points = 8 }, new() { Id = "q2", Title = "Noms", Points = 4, AllOrNothing = true },
            new() { Id = "q3", Title = "Vide", Points = 50 }
        ];
        Assert.Equal(14, project.TotalPoints);
        var vm = Vm("atelier.local", "ATELIER", "DC01", Make.F("ad", "", "user:a", "exists", "true"),
            Make.F("ad", "", "user:a", "cn", "A"), Make.F("ad", "", "user:a", "sn", "A"));
        var result = ClassGrader.Grade(project, vm, "x");
        Assert.Equal([2, 0, 2], result.Questions.Select(q => q.Earned));
        Assert.Equal((4, 14, 5.71), (result.Earned, result.Max, result.Grade(20)));
    }

    [Fact]
    public void The_teacher_settles_one_check_of_one_learner()
    {
        var project = Project(Share);
        var vm = Vm("atelier.local", "ATELIER", "DC01");
        project.Decisions.Add(new EvalDecision { Learner = "Camille", Check = Share.Key, Accepted = true });
        Assert.Equal(20, ClassGrader.Grade(project, vm, "Camille").Grade(20));
        Assert.True(ClassGrader.Grade(project, vm, "Camille").Checks[0].Decided);
        Assert.Equal(0, ClassGrader.Grade(project, vm, "Dominique").Grade(20));
    }

    [Fact]
    public void An_evaluation_without_questions_stays_readable_by_an_older_version()
    {
        var project = Project(Share);
        Assert.Equal(1, EvaluationProject.Parse(project.Serialize()).Version);
        project.Questions.Add(new EvalQuestion { Id = "q1", Title = "Partages", Points = 3 });
        project.Checks[0].Question = "q1";
        var again = EvaluationProject.Parse(project.Serialize());
        Assert.Equal((2, 3), (again.Version, again.TotalPoints));
    }

    [Theory]
    [InlineData("Ada Lovelace_4512_assignsubmission_file_DC01-20261217.smae-x.json", "Ada Lovelace")]
    [InlineData("Participant_4512_assignsubmission_file_x.smae-x.json", "Participant 4512")]
    [InlineData("Camille-20261217-1030.smae-x.json", "Camille-20261217-1030")]
    public void Learner_names_come_from_moodle_or_the_file(string file, string name) => Assert.Equal(name, ClassGrader.LearnerName(null, file));

    [Fact]
    public void Csv_and_report_give_the_grade_without_formulas_nor_unread_files()
    {
        var project = Project(Share, Check("ad", "", "user:a", "exists", "true", 1.5));
        var good = ClassGrader.Grade(project, Vm("atelier.local", "ATELIER", "DC01", Make.F("share", "DC01", "RH", @"access:ATELIER\GG-RH", "Allow:Change")),
            "=cmd|x", "a.smae-x.json", "AAAA-BBBB-CCCC");
        var bad = new LearnerResult("Bob", "b.smae-x.json", "", [], [], "illisible");
        var csv = ClassGrader.Csv(project, [good, bad], 20).Split("\r\n");
        Assert.DoesNotContain(csv, l => l.StartsWith('='));
        Assert.Contains(";8;1;2,5;0;", csv[1]);
        Assert.StartsWith("Bob;;;", csv[2]);
        Assert.Equal(8, ClassGrader.Average([good, bad], 20));
        Assert.Equal(1, ClassGrader.Success([good, bad], Share.Key));
        var report = ClassGrader.Report(project, good, 20);
        Assert.Contains("8 / 20", report);
        Assert.Contains("✘ Utilisateur a existe", report);
    }
}
