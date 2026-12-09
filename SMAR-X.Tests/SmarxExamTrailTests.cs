using System.Text.Json.Nodes;
using SMADX.Models;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;
using SMARX.ViewModels;

namespace SMARX.Tests;

/// <summary>
/// Trace d'examen des copies SMAR-X (commune avec SMAD-X et SMAG-X) : scellée dans la copie d'examen, absente en
/// entraînement, lue par le correcteur ; le code de remise s'affiche après l'enregistrement d'une copie d'examen.
/// </summary>
[Collection(InterfaceTests.Name)]
public class SmarxExamTrailTests
{
    private const string Fr = "fr-FR";
    private static readonly DateTime Reference = new(2026, 12, 9, 9, 0, 0);

    public SmarxExamTrailTests() => SmarxText.Instance.SetLanguage(Fr);

    /// <summary>L'examen « Samba » : l'exemplaire du formateur.</summary>
    private static SmarxLab Trainer()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        lab.Exam = true;
        return SmarxLabService.Parse(SmarxLabService.Serialize(lab));
    }

    private static SmarxLab Subject(SmarxLab trainer) => SmarxLabService.Parse(SmarxLabService.SerializeSubject(trainer));

    private static SmarxLabViewModel Window(SmarxLab lab, string student)
    {
        var work = SmarxLabGrader.Clone(lab.Start);
        return new SmarxLabViewModel(lab, () => work, () => { }) { StudentName = student };
    }

    private static string TempFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "smarx-trail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, "copie" + SmarxSubmission.FileExtension);
    }

    [Fact]
    public void TheExamKey_IsTheSameForTheTrainerCopyAndTheSubject_AndNamesTheTool()
    {
        var trainer = Trainer();
        Assert.Equal(SmarxLabService.ExamKey(trainer), SmarxLabService.ExamKey(Subject(trainer)));
        Assert.StartsWith($"SMAR-X|{trainer.Id}|", SmarxLabService.ExamKey(trainer));
        // Un autre départ, une autre clé
        var other = SmarxBuiltInLabs.LinuxTeamFolder();
        Assert.NotEqual(SmarxLabService.StartFingerprint(trainer), SmarxLabService.StartFingerprint(other));
    }

    [Fact]
    public void AnExamCopy_CarriesItsTrail_UnderTheSeal()
    {
        var vm = Window(Subject(Trainer()), "Lou Martin");
        Assert.NotNull(vm.Trail);
        var json = SmarxLabService.SerializeSubmission(vm.Submission(vm.StartedOn.AddMinutes(20)));
        var saved = SmarxLabService.ParseSubmission(json);
        Assert.Equal(SubmissionSeal.Valid, saved.SealCheck);
        Assert.Equal(["Lou Martin"], saved.Trail!.Names);
        var sitting = Assert.Single(saved.Trail.Sittings);
        Assert.Equal(vm.StartedOn, sitting.OpenedAt);
        Assert.Equal(vm.StartedOn.AddMinutes(20), sitting.SavedAt);
        Assert.Equal(20, saved.ElapsedMinutes);

        // Retirer la trace rompt le sceau
        var node = JsonNode.Parse(json)!.AsObject();
        node.Remove("Trail");
        Assert.Equal(SubmissionSeal.Broken, SmarxLabService.ParseSubmission(node.ToJsonString()).SealCheck);

        // Hors examen, pas de trace
        var training = Window(SmarxBuiltInLabs.SambaDiagnosis(), "Lou Martin");
        Assert.Null(training.Trail);
        Assert.Null(training.Submission().Trail);
        Assert.DoesNotContain("\"Trail\"", SmarxLabService.SerializeSubmission(training.Submission()));
    }

    [Fact]
    public void SettingTheClockBack_DoesNotShortenTheTime()
    {
        var vm = Window(Subject(Trainer()), "Lou Martin");
        // L'horloge du poste reculée d'une heure : la séance compte au moins le temps mesuré (ici, à peine entamé)
        Assert.InRange(vm.ElapsedMinutes(vm.StartedOn.AddHours(-1)), 0, 1);
        Assert.Equal(30, vm.ElapsedMinutes(vm.StartedOn.AddMinutes(30)));
    }

    [Fact]
    public void OneStudentId_UnderTwoNames_IsReported_AndLeftOutOfMoodle()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        string Save(string student, string id)
        {
            var path = TempFile();
            var submission = Window(lab, student).Submission();
            submission.StudentId = id;
            File.WriteAllText(path, SmarxLabService.SerializeSubmission(submission));
            return path;
        }
        var rows = SmarxClassGrader.GradeAll(lab, [Save("Lou Martin", "e1234"), Save("Sam Petit", " E1234 "), Save("Kim Durand", "e5678")], Fr);
        Assert.Contains(rows.Single(r => r.Student == "Sam Petit").Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Même identifiant (E1234) que la copie de Lou Martin"));
        Assert.DoesNotContain(rows.Single(r => r.Student == "Kim Durand").Issues, i => i.Message.StartsWith("Même identifiant"));

        var csv = SmarxClassGrader.MoodleCsv(lab, rows, Fr);
        Assert.DoesNotContain("1234", csv);
        Assert.Contains("e5678", csv);
    }

    [Fact]
    public void TheGrader_ReportsTheTrail_AndTheReportGivesTheHandInCode()
    {
        var trainer = Trainer();
        var vm = Window(Subject(trainer), "Lou Martin");
        var submission = vm.Submission(vm.StartedOn.AddMinutes(20));
        submission.Trail!.OtherInstances.Add(new TrailSighting { Tool = "SMAD-X", At = vm.StartedOn.AddMinutes(5) });
        var path = TempFile();
        File.WriteAllText(path, SmarxLabService.SerializeSubmission(submission));

        var row = SmarxClassGrader.GradeAll(trainer, [path], Fr).Single();
        Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Une autre fenêtre SMAD-X était ouverte pendant l'examen"));
        var code = HandInCode.From(submission.Seal)!;
        Assert.Contains($"- **Code de remise** : {code}\n", SmarxClassGrader.StudentReport(trainer, row, Fr));

        // Le même trajet hors examen : ni remarque de trace, ni code dans le compte rendu
        var practice = SmarxBuiltInLabs.SambaDiagnosis();
        var other = TempFile();
        File.WriteAllText(other, SmarxLabService.SerializeSubmission(Window(practice, "Sam Petit").Submission()));
        var trainingRow = SmarxClassGrader.GradeAll(practice, [other], Fr).Single();
        Assert.DoesNotContain(trainingRow.Issues, i => i.Message.StartsWith("Une autre fenêtre"));
        Assert.DoesNotContain("Code de remise", SmarxClassGrader.StudentReport(practice, trainingRow, Fr));
    }

    [Fact]
    public void TheExamWindow_ShowsTheHandInCode_OfTheLastSave()
    {
        var vm = Window(Subject(Trainer()), "Lou Martin");
        Assert.False(vm.HasHandInCode);
        var first = vm.Submission(vm.StartedOn.AddMinutes(10));
        var json = SmarxLabService.SerializeSubmission(first);
        vm.Saved("copie.smarx-submission.json", first);
        Assert.True(vm.HasHandInCode);
        Assert.Equal(HandInCode.From(SmarxLabService.ParseSubmission(json).Seal), vm.HandInCode);

        // Un nouvel enregistrement, un nouveau code : l'apprenant recopie le dernier
        var second = vm.Submission(vm.StartedOn.AddMinutes(25));
        SmarxLabService.SerializeSubmission(second);
        vm.Saved("copie.smarx-submission.json", second);
        Assert.Equal(HandInCode.From(second.Seal), vm.HandInCode);
        Assert.NotEqual(HandInCode.From(first.Seal), vm.HandInCode);

        // En entraînement, pas de code de remise
        var training = Window(SmarxBuiltInLabs.SambaDiagnosis(), "Lou Martin");
        var copy = training.Submission();
        SmarxLabService.SerializeSubmission(copy);
        training.Saved("copie.smarx-submission.json", copy);
        Assert.False(training.HasHandInCode);
    }
}
