using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Intégrité des copies SMAG-X à la correction : une copie piégée ou abîmée a sa ligne sans arrêter les autres, les
/// notes du formateur ne comptent que signées par sa clé, et le contrôle d'examen commun repère un examen rouvert
/// hors mode examen.
/// </summary>
public class IntegrityTests
{
    private const string Fr = "fr-FR";
    private static readonly DateTimeOffset Start = new(2026, 12, 9, 8, 0, 0, TimeSpan.FromHours(1));

    private static Workstation Station(SmagxRole role, IEnumerable<IForge> forges)
    {
        var ws = new Workstation(role.Login ?? "alice", "poste")
        {
            FullName = role.Name ?? "Alice Martin", Email = role.Email ?? "alice@lycee.example",
            Interactive = false, Ask = (_, _) => "yes", Random = new Random(3)
        };
        ws.Network.AddRange(forges);
        ws.EnsureDirectory(ws.Home + "/projet");
        ws.Cwd = ws.Home + "/projet";
        return ws;
    }

    /// <summary>L'examen « publier » (l'exemplaire du formateur) et une copie scellée faite sur son sujet, au départ.</summary>
    private static (SmagxLab Trainer, string Copy) ExamAndCopy(string folder, Action<SmagxLab>? received = null)
    {
        var trainer = SmagxBuiltInLabs.All().Single(l => l.Id == "publier");
        trainer.Exam = true;
        var subject = SmagxLabService.Parse(SmagxLabService.SerializeSubject(trainer));
        received?.Invoke(subject);
        List<SMAGX.Forge.Forge> forges = [new("gitlab.example"), new("github.example", ForgeKind.GitHub)];
        var stations = subject.Roles.ToDictionary(r => r.Id, r => Station(r, forges));
        Assert.Empty(SmagxLabSetup.Apply(subject, stations, forges, Start));
        var path = Path.Combine(folder, SmagxLabService.SubmissionFileName(subject.Id, "Alice Martin"));
        File.WriteAllText(path, SmagxLabService.SerializeSubmission(new SmagxSubmission
        {
            Student = "Alice Martin", LabId = subject.Id, SessionId = Guid.NewGuid(), StartedOn = new DateTime(2026, 12, 9, 9, 0, 0),
            SavedAt = new DateTime(2026, 12, 9, 9, 20, 0), ElapsedMinutes = 20, Lab = subject, Work = SmagxWork.Capture(stations, forges)
        }));
        return (trainer, path);
    }

    [Fact]
    public void TrappedOrDamagedCopies_GetTheirOwnLine_AndTheOthersAreGraded()
    {
        var folder = Directory.CreateTempSubdirectory("smagx-integrity-").FullName;
        try
        {
            var (trainer, good) = ExamAndCopy(folder);
            var json = File.ReadAllText(good);
            string Write(string name, string content)
            {
                var path = Path.Combine(folder, name + SmagxSubmission.FileExtension);
                File.WriteAllText(path, content);
                return path;
            }
            string Edit(Action<JsonObject> change)
            {
                var node = JsonNode.Parse(json)!.AsObject();
                change(node);
                return node.ToJsonString();
            }
            // Plus de 50 Mo : refusée sans être lue (le fichier est réservé sur le disque, pas écrit)
            string Huge(string name)
            {
                var path = Path.Combine(folder, name + SmagxSubmission.FileExtension);
                using (var stream = File.Create(path)) stream.SetLength(StrictJson.MaxFileBytes + 1);
                return path;
            }
            var bad = new[]
            {
                Write("double", new Regex("\"Student\"\\s*:").Replace(json, "\"Student\": \"Bob\", \"Student\":", 1)),
                Write("travail-null", Edit(n => n["Work"] = null)),
                Write("indices-null", Edit(n => n["HintsUsed"] = null)),
                Write("tableau", "[]"),
                Huge("trop-gros"),
            };

            var rows = SmagxClassGrader.GradeAll(trainer, [good, .. bad], Fr);

            Assert.Equal(6, rows.Count);
            Assert.Contains(rows[^1].Issues, i => i.Message.EndsWith("fichier trop volumineux (51 Mo, 50 Mo au plus)"));
            Assert.NotNull(rows[0].Result);
            Assert.DoesNotContain(rows[0].Issues, i => i.Level == LabIssueLevel.Error);
            foreach (var (row, path) in rows.Skip(1).Zip(bad))
            {
                Assert.Null(row.Result);
                Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith($"Copie illisible : {Path.GetFileName(path)} : "));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Marks_CountOnlySigned_AndAnExamReopenedOutsideExamMode_IsReported()
    {
        var folder = Directory.CreateTempSubdirectory("smagx-integrity-").FullName;
        try
        {
            var (trainer, path) = ExamAndCopy(folder);
            var submission = SmagxLabService.ParseSubmission(File.ReadAllText(path));
            var key = MarksKey.FromBytes(RandomNumberGenerator.GetBytes(MarksKey.Length));
            SubmissionMarks Marks() => new() { LabId = submission.LabId, SessionId = submission.SessionId, Comment = "Bien publié." };

            SmagxMarksService.Save(Marks(), path, key);
            var signed = SmagxClassGrader.GradeAll(trainer, [path], Fr, key).Single();
            Assert.Equal("Bien publié.", signed.Marks!.Comment);
            Assert.Null(signed.UnsignedMarks);

            SmagxMarksService.Save(Marks(), path, MarksKey.FromBytes(RandomNumberGenerator.GetBytes(MarksKey.Length)));
            var forged = SmagxClassGrader.GradeAll(trainer, [path], Fr, key).Single();
            Assert.Null(forged.Marks);
            Assert.NotNull(forged.UnsignedMarks);
            Assert.Contains(forged.Issues, i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Notes à la main non signées"));

            // L'élève a retiré « Exam » du sujet pour retrouver la vérification
            var (_, reopened) = ExamAndCopy(Directory.CreateDirectory(Path.Combine(folder, "rouvert")).FullName, s => s.Exam = false);
            Assert.Contains(SmagxClassGrader.GradeAll(trainer, [reopened], Fr).Single().Issues,
                            i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Copie d'examen faite hors mode examen"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
