using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMARX.Tests;

/// <summary>
/// Intégrité des copies SMAR-X : contrôles d'examen du correcteur (communs avec SMAD-X et SMAG-X), copies piégées ou
/// abîmées corrigées à part, notes du formateur signées, identifiants des associations.
/// </summary>
public class SmarxIntegrityTests
{
    private const string Fr = "fr-FR";

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "smarx-integrity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>L'examen « Samba » (questions avec corrigé) : l'exemplaire du formateur.</summary>
    private static SmarxLab Trainer()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        lab.Exam = true;
        return SmarxLabService.Parse(SmarxLabService.Serialize(lab));
    }

    private static SmarxLab Subject(SmarxLab trainer) => SmarxLabService.Parse(SmarxLabService.SerializeSubject(trainer));

    /// <summary>Une copie enregistrée par SMAR-X (scellée), faite sur l'exercice reçu.</summary>
    private static string Copy(SmarxLab received, string student = "Camille Martin", string? folder = null, Action<SmarxSubmission>? change = null)
    {
        var submission = new SmarxSubmission
        {
            Student = student, LabId = received.Id, SessionId = Guid.NewGuid(), StartedOn = new DateTime(2026, 12, 9, 9, 0, 0),
            SavedAt = new DateTime(2026, 12, 9, 9, 15, 0), ElapsedMinutes = 15, Lab = received, Work = SmarxLabGrader.Clone(received.Start),
            Answers = { ["q1"] = new LabAnswer { Choices = ["a"] } }
        };
        change?.Invoke(submission);
        var path = Path.Combine(folder ?? TempDir(), SmarxLabService.SubmissionFileName(received.Id, student));
        File.WriteAllText(path, SmarxLabService.SerializeSubmission(submission));
        return path;
    }

    private static IReadOnlyList<LabIssue> Issues(SmarxLab trainer, string path) => SmarxClassGrader.GradeAll(trainer, [path], Fr).Single().Issues;

    // ─── Contrôles d'examen ──────────────────────────────────────────────────

    [Fact]
    public void ExamCopy_OnTheSubject_HasNoExamRemark()
    {
        var trainer = Trainer();
        var row = SmarxClassGrader.GradeAll(trainer, [Copy(Subject(trainer))], Fr).Single();
        Assert.NotNull(row.Result);
        Assert.DoesNotContain(row.Issues, i => i.Level == LabIssueLevel.Error);
    }

    [Fact]
    public void ExamCopy_MadeOutsideExamMode_OrWithOtherSettings_IsReported()
    {
        var trainer = Trainer();

        var practice = Subject(trainer);
        practice.Exam = false; // une ligne retirée du sujet : vérification et « Recommencer » reviennent
        Assert.Contains(Issues(trainer, Copy(practice)), i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Copie d'examen faite hors mode examen"));

        var withCheck = Subject(trainer);
        withCheck.ExamCheck = true;
        Assert.Contains(Issues(trainer, Copy(withCheck)), i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Les réglages d'examen de l'exercice reçu ne sont pas les vôtres"));
    }

    [Fact]
    public void ExamCopy_OnTheTrainerCopy_WithHints_OrTooLong_IsReported()
    {
        var trainer = Trainer();
        Assert.True(trainer.IsTrainerCopy);
        Assert.Contains(Issues(trainer, Copy(trainer)), i => i.Level == LabIssueLevel.Error && i.Message == "Copie faite sur votre exemplaire (indices ou corrigé) au lieu du sujet.");

        var subject = Subject(trainer);
        Assert.Contains(Issues(trainer, Copy(subject, change: s => s.HintsUsed = ["q1"])),
                        i => i.Level == LabIssueLevel.Error && i.Message == "Indices consultés pendant l'examen : q1.");
        Assert.Contains(Issues(trainer, Copy(subject, change: s => s.ElapsedMinutes = trainer.DurationMinutes + 15)),
                        i => i.Level == LabIssueLevel.Warning && i.Message == $"Temps dépassé : {trainer.DurationMinutes + 15} min pour {trainer.DurationMinutes} prévues.");

        // En entraînement, indices et temps ne sont pas des remarques
        var practice = SmarxBuiltInLabs.SambaDiagnosis();
        Assert.DoesNotContain(Issues(practice, Copy(practice, change: s => { s.HintsUsed = ["q1"]; s.ElapsedMinutes = 300; })),
                              i => i.Message.StartsWith("Indices consultés") || i.Message.StartsWith("Temps dépassé"));
    }

    // ─── Copies piégées ou abîmées ───────────────────────────────────────────

    [Fact]
    public void TrappedOrDamagedCopies_GetTheirOwnLine_AndTheOthersAreGraded()
    {
        var trainer = Trainer();
        var folder = TempDir();
        var good = Copy(Subject(trainer), folder: folder);
        var json = File.ReadAllText(good);
        string Write(string name, string content)
        {
            var path = Path.Combine(folder, name + SmarxSubmission.FileExtension);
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
            var path = Path.Combine(folder, name + SmarxSubmission.FileExtension);
            using (var stream = File.Create(path)) stream.SetLength(StrictJson.MaxFileBytes + 1);
            return path;
        }

        var bad = new[]
        {
            Write("double", new Regex("\"Student\"\\s*:").Replace(json, "\"Student\": \"Alex\", \"Student\":", 1)),
            Write("travail-null", Edit(n => n["Work"] = null)),
            Write("indices-null", Edit(n => n["HintsUsed"] = null)),
            Write("reponses-null", Edit(n => n["Answers"] = null)),
            Write("tableau", "[]"),
            Write("sceau-nombre", Edit(n => n["Seal"] = 1)),
            Huge("trop-gros"),
        };

        var rows = SmarxClassGrader.GradeAll(trainer, [good, .. bad], Fr);
        File.Delete(bad[^1]);
        Assert.Contains(rows[^1].Issues, i => i.Message.EndsWith("fichier trop volumineux (51 Mo, 50 Mo au plus)"));

        Assert.Equal(1 + bad.Length, rows.Count);
        Assert.NotNull(rows[0].Result);
        Assert.DoesNotContain(rows[0].Issues, i => i.Level == LabIssueLevel.Error);
        foreach (var (row, path) in rows.Skip(1).Zip(bad))
        {
            Assert.Null(row.Result);
            Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith($"Copie illisible : {Path.GetFileName(path)} : "));
        }
    }

    // ─── Notes du formateur signées ──────────────────────────────────────────

    [Fact]
    public void ForgedOrUnsignedMarks_DoNotCount_AndAreReported()
    {
        var trainer = SmarxBuiltInLabs.SambaDiagnosis();
        var path = Copy(trainer);
        var submission = SmarxLabService.ParseSubmission(File.ReadAllText(path));
        var key = MarksKey.FromBytes(RandomNumberGenerator.GetBytes(MarksKey.Length));
        SubmissionMarks Marks() => new()
        {
            LabId = submission.LabId, SessionId = submission.SessionId, Comment = "Très bien.",
            Questions = { ["q1"] = new QuestionMark { Points = 0.25, Answer = "a" } }
        };

        SmarxMarksService.Save(Marks(), path, key);
        var signed = SmarxClassGrader.GradeAll(trainer, [path], Fr, key).Single();
        Assert.Equal(0.25, signed.Result!.Questions.Single(q => q.Question.Id == "q1").EarnedPoints);
        Assert.Null(signed.UnsignedMarks);

        // Signées avec une autre clé : l'apprenant qui pose ses propres notes à côté de sa copie
        SmarxMarksService.Save(Marks(), path, MarksKey.FromBytes(RandomNumberGenerator.GetBytes(MarksKey.Length)));
        var forged = SmarxClassGrader.GradeAll(trainer, [path], Fr, key).Single();
        Assert.Null(forged.Marks);
        Assert.Equal("Très bien.", forged.UnsignedMarks!.Comment);
        Assert.False(forged.Result!.Questions.Single(q => q.Question.Id == "q1").Manual);
        Assert.Contains(forged.Issues, i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Notes à la main non signées"));
    }

    // ─── Identifiants des associations ───────────────────────────────────────

    [Fact]
    public void Validator_WarnsAboutAMatchingQuestionThatGivesAwayItsAnswerKey()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        LabQuestion Matching(string p1, string a, string p2, string b) => new()
        {
            Id = "q9", Kind = LabQuestionKind.Matching, Points = 1, Title = LocalizedText.Of("Associez.", "Match."),
            Prompts = [new() { Id = p1, Text = LocalizedText.Of("x", "x"), Match = a }, new() { Id = p2, Text = LocalizedText.Of("y", "y"), Match = b }],
            Choices = [new() { Id = a, Text = LocalizedText.Of("a", "a") }, new() { Id = b, Text = LocalizedText.Of("b", "b") }]
        };

        // Hors examen, le fichier distribué contient de toute façon le corrigé : pas d'avertissement
        lab.Questions.Add(Matching("p1", "a", "p2", "b"));
        Assert.DoesNotContain(SmarxLabValidator.Check(lab, null, Fr), i => i.Message == MatchingIds.GuessableWarning(Fr));

        lab.Exam = true;
        Assert.Contains(SmarxLabValidator.Check(lab, null, Fr), i => i.Level == LabIssueLevel.Warning && i.ObjectiveId == "q9" && i.Message == MatchingIds.GuessableWarning(Fr));

        lab.Questions[^1] = Matching("k7m2q", "h3x9w", "r4tz8", "b6n2e");
        Assert.DoesNotContain(SmarxLabValidator.Check(lab, null, Fr), i => i.Message == MatchingIds.GuessableWarning(Fr));
    }
}
