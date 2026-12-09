using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Un élève rend une copie vide sous son nom, avec l'identifiant Moodle d'un camarade : Studio le signale, l'export
/// Moodle ne l'écrit pas, et le bilan du lot ne remplace pas la note du camarade.
/// </summary>
public class StudentIdsTests
{
    private static readonly DateTime Reference = new(2026, 12, 9, 9, 0, 0);
    private readonly LabService _labs = new();
    private readonly LabSubmissionService _submissions = new();

    public StudentIdsTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    private LabDefinition Lab() => _labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes");

    private string Submit(LabDefinition lab, string student, string? id, int minutes)
    {
        var session = LabSession.Begin(lab, Reference);
        var path = TempFile(LabSubmissionService.FileExtension);
        _submissions.SaveFile(session.ToSubmission(student, session.NewWorkingCopy(), [], Reference.AddMinutes(minutes), studentId: id), path);
        return path;
    }

    [Fact]
    public void SameIdUnderAnotherName_IsAnError_AndLeftOutOfMoodle()
    {
        var lab = Lab();
        var rows = SubmissionGrader.GradeAll(lab,
        [
            Submit(lab, "Bastien Durand", "b.durand", 30),
            Submit(lab, "Zoé", "B.Durand ", 45),       // la copie vide, enregistrée après, avec son identifiant
            Submit(lab, "Lou Martin", "l.martin", 20),
            Submit(lab, "Lou Martin", "l.martin", 40), // deux copies du même apprenant : la plus récente part dans Moodle
            Submit(lab, "Sam", null, 25),
        ], "fr-FR");

        var durand = rows.Single(r => r.Student == "Bastien Durand");
        Assert.Contains(durand.Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Même identifiant (b.durand) que la copie de Zoé, sous un autre nom"));
        Assert.Contains(rows.Single(r => r.Student == "Zoé").Issues, i => i.Message.StartsWith("Même identifiant (B.Durand) que la copie de Bastien Durand"));
        Assert.DoesNotContain(rows.Where(r => r.Student == "Lou Martin").SelectMany(r => r.Issues), i => i.Message.StartsWith("Même identifiant"));

        var moodle = SubmissionGrader.MoodleCsv(lab, rows, "fr-FR").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.DoesNotContain(moodle, l => l.Contains("durand", StringComparison.OrdinalIgnoreCase));
        Assert.Single(moodle, l => l.StartsWith("l.martin,"));
        Assert.Single(moodle, l => l.StartsWith(",Sam,"));

        var english = SubmissionGrader.GradeAll(lab, [Submit(lab, "Bastien Durand", "b.durand", 30), Submit(lab, "Zoé", "b.durand", 45)], "en-US");
        Assert.Contains(english[0].Issues, i => i.Message.StartsWith("Same ID (b.durand) as"));
    }

    [Fact]
    public void TheBatchSummary_DoesNotLetTheLatestCopyReplaceAClassmatesGrade()
    {
        var lab = Lab();
        var rows = SubmissionGrader.GradeAll(lab, [Submit(lab, "Bastien Durand", "b.durand", 30), Submit(lab, "Zoé", "b.durand", 45)], "fr-FR");
        var other = _labs.BuiltInLabs().First(l => l.Id != lab.Id);
        var otherRows = SubmissionGrader.GradeAll(other, [Submit(other, "B. Durand", "b.durand", 30)], "fr-FR");

        var csv = SubmissionBatch.Csv([new GradedBatchLab(lab, rows), new GradedBatchLab(other, otherRows)], "fr-FR");
        var line = Assert.Single(csv.Split('\n'), l => l.Contains("b.durand"));
        Assert.Contains($"{lab.Id} : même identifiant sous plusieurs noms (", line);
        Assert.Contains("à trancher dans Studio", line);
        // Entre deux exercices, un nom écrit autrement avec le même identifiant reste le même apprenant
        Assert.Contains(otherRows[0].Scaled(SubmissionGrader.DefaultScale).ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")), line);
    }
}
