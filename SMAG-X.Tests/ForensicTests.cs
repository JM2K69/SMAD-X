using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Traces du travail lui-même, regardées par Studio sans rien bloquer : un commit porte l'heure réelle et son parent.
/// En examen, des commits datés hors de la séance ; entre deux copies faites hors binôme, des commits identiques ; et un
/// même identifiant d'élève sous deux noms, que l'export Moodle laisse de côté.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public class ForensicTests
{
    private const string Fr = "fr-FR";
    private static readonly DateTime Opened = new(2026, 12, 9, 9, 0, 0, DateTimeKind.Local);

    public ForensicTests() => SmagxText.Instance.SetLanguage(Fr);

    private static SmagxLab Lab(bool exam)
    {
        var lab = SmagxBuiltInLabs.All().Single(l => l.Id == "publier");
        lab.Exam = exam;
        return SmagxLabService.Parse(SmagxLabService.Serialize(lab));
    }

    /// <summary>Un poste qui fait un commit à chacune des heures données.</summary>
    private static SmagxWork Work(params DateTime[] commits)
    {
        var at = new DateTimeOffset(commits.FirstOrDefault(Opened));
        var ws = new Workstation("alice", "poste") { Interactive = false, Clock = () => at };
        var shell = new Shell(ws);
        foreach (var line in new[] { "git config --global user.name \"Alice Martin\"", "git config --global user.email alice@lycee.example", "mkdir projet", "cd projet", "git init -q" })
            Assert.Equal(0, shell.Run(line).ExitCode);
        for (var i = 0; i < commits.Length; i++)
        {
            at = new DateTimeOffset(commits[i]);
            Assert.Equal(0, shell.Run($"echo ligne{i} >> notes.txt").ExitCode);
            Assert.Equal(0, shell.Run("git add notes.txt").ExitCode);
            Assert.Equal(0, shell.Run($"git commit -q -m \"Étape {i}\"").ExitCode);
        }
        return SmagxWork.Capture(new Dictionary<string, Workstation> { ["alice"] = ws }, Array.Empty<IForge>());
    }

    private static string Save(string folder, SmagxLab lab, string student, SmagxWork work, string? id = null, string mode = "Here", DateTime? savedAt = null)
    {
        var copy = new SmagxSubmission
        {
            Student = student, StudentId = id, LabId = lab.Id, SessionId = Guid.NewGuid(), StartedOn = Opened,
            SavedAt = savedAt ?? Opened.AddMinutes(30), Mode = mode, Lab = lab, Work = work
        };
        var path = Path.Combine(folder, SmagxLabService.SubmissionFileName(lab.Id, student));
        File.WriteAllText(path, SmagxLabService.SerializeSubmission(copy));
        return path;
    }

    private static void InFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("smagx-forensic-").FullName;
        try { test(folder); }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Commits_DatedOutsideTheSitting_AreReported_InAnExam()
    {
        InFolder(folder =>
        {
            var lab = Lab(exam: true);
            // Le départ, préparé deux heures avant, puis le travail de l'élève pendant la séance : rien
            var fine = Save(folder, lab, "Lou", Work(Opened.AddHours(-2), Opened.AddMinutes(5), Opened.AddMinutes(20)));
            Assert.DoesNotContain(SmagxClassGrader.GradeAll(lab, [fine], Fr).Single().Issues, i => i.Message.Contains("hors de la séance"));

            // Un travail fait la veille, puis recopié
            var yesterday = Save(folder, lab, "Sam", Work(Opened.AddDays(-1), Opened.AddDays(-1).AddMinutes(3), Opened.AddMinutes(10)));
            var issue = Assert.Single(SmagxClassGrader.GradeAll(lab, [yesterday], Fr).Single().Issues, i => i.Message.Contains("hors de la séance"));
            Assert.Equal(LabIssueLevel.Warning, issue.Level);
            Assert.Equal("2 commit(s) daté(s) hors de la séance de travail de la copie (le premier le 08/12 09:00) : travail fait ailleurs puis recopié, ou heure du poste changée.", issue.Message);

            // Hors examen, rien n'est dit
            var practice = Lab(exam: false);
            var training = Save(folder, practice, "Kim", Work(Opened.AddDays(-1)));
            Assert.DoesNotContain(SmagxClassGrader.GradeAll(practice, [training], Fr).Single().Issues, i => i.Message.Contains("hors de la séance"));
        });
    }

    [Fact]
    public void IdenticalCommits_OutsideAPair_AreSharedWork()
    {
        InFolder(folder =>
        {
            var lab = Lab(exam: false);
            DateTime[] steps = [Opened.AddMinutes(4), Opened.AddMinutes(9)];
            var lou = Save(folder, lab, "Lou", Work(steps));
            var sam = Save(folder, lab, "Sam", Work(steps));
            var kim = Save(folder, lab, "Kim", Work(Opened.AddMinutes(4).AddSeconds(1), Opened.AddMinutes(9).AddSeconds(1)));
            var rows = SmagxClassGrader.GradeAll(lab, [lou, sam, kim], Fr);
            Assert.Contains(rows.Single(r => r.Student == "Lou").Issues, i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Travail commun avec la copie de Sam"));
            Assert.Contains(rows.Single(r => r.Student == "Sam").Issues, i => i.Message.StartsWith("Travail commun avec la copie de Lou"));
            // Kim a fait les mêmes étapes, une seconde plus tard : ses commits sont les siens
            Assert.DoesNotContain(rows.Single(r => r.Student == "Kim").Issues, i => i.Message.StartsWith("Travail commun"));

            // Un binôme (Serve/Join) partage ses commits : rien
            var serve = Save(folder, lab, "Ana", Work(steps), mode: "Serve");
            var join = Save(folder, lab, "Max", Work(steps), mode: "Join");
            Assert.All(SmagxClassGrader.GradeAll(lab, [serve, join], Fr), r => Assert.DoesNotContain(r.Issues, i => i.Message.StartsWith("Travail commun")));

            // Les commits du départ, préparés au même instant pour deux élèves, ne comptent pas
            var a = Save(folder, lab, "Léa", Work(Opened.AddHours(-2)));
            var b = Save(folder, lab, "Noé", Work(Opened.AddHours(-2)));
            Assert.All(SmagxClassGrader.GradeAll(lab, [a, b], Fr), r => Assert.DoesNotContain(r.Issues, i => i.Message.StartsWith("Travail commun")));
        });
    }

    [Fact]
    public void OneStudentId_UnderTwoNames_IsReported_AndLeftOutOfMoodle()
    {
        InFolder(folder =>
        {
            var lab = Lab(exam: false);
            var lou = Save(folder, lab, "Lou Martin", Work(Opened.AddMinutes(3)), id: "e1234");
            var sam = Save(folder, lab, "Sam Petit", Work(Opened.AddMinutes(6)), id: "E1234");
            var kim = Save(folder, lab, "Kim Durand", Work(Opened.AddMinutes(8)), id: "e5678");
            var rows = SmagxClassGrader.GradeAll(lab, [lou, sam, kim], Fr);
            Assert.Contains(rows.Single(r => r.Student == "Lou Martin").Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Même identifiant (e1234) que la copie de Sam Petit"));
            Assert.DoesNotContain(rows.Single(r => r.Student == "Kim Durand").Issues, i => i.Message.StartsWith("Même identifiant"));

            var csv = SmagxClassGrader.MoodleCsv(lab, rows, Fr);
            Assert.DoesNotContain("e1234", csv, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("e5678", csv);
        });
    }
}
