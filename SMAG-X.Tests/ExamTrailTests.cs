using System.Text.Json.Nodes;
using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// Trace d'examen des copies SMAG-X (commune avec SMAD-X et SMAR-X) : scellée dans la copie d'examen, absente en
/// entraînement, lue par le correcteur ; le code de remise s'affiche après l'enregistrement d'une copie d'examen.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public class ExamTrailTests
{
    private const string Fr = "fr-FR";

    public ExamTrailTests() => SmagxText.Instance.SetLanguage(Fr);

    /// <summary>L'examen « publier » : l'exemplaire du formateur.</summary>
    private static SmagxLab Trainer()
    {
        var lab = SmagxBuiltInLabs.All().Single(l => l.Id == "publier");
        lab.Exam = true;
        return SmagxLabService.Parse(SmagxLabService.Serialize(lab));
    }

    private static SmagxLab Subject(SmagxLab trainer) => SmagxLabService.Parse(SmagxLabService.SerializeSubject(trainer));

    private static SmagxLab Practice() => SmagxLabService.Parse(SmagxLabService.Serialize(SmagxBuiltInLabs.All().Single(l => l.Id == "publier")));

    [Fact]
    public void TheExamKey_IsTheSameForTheTrainerCopyAndTheSubject_AndNamesTheTool()
    {
        var trainer = Trainer();
        Assert.Equal(SmagxLabService.ExamKey(trainer), SmagxLabService.ExamKey(Subject(trainer)));
        Assert.StartsWith("SMAG-X|publier|", SmagxLabService.ExamKey(trainer));
        // Un autre départ, une autre clé
        var other = SmagxBuiltInLabs.All().First(l => l.Setup != trainer.Setup);
        Assert.NotEqual(SmagxLabService.StartFingerprint(trainer), SmagxLabService.StartFingerprint(other));
    }

    [Fact]
    public void AnExamCopy_CarriesItsTrail_UnderTheSeal()
    {
        var scenario = new ScenarioViewModel(Subject(Trainer()), ScenarioMode.Here);
        scenario.Stop();
        Assert.NotNull(scenario.Trail);
        var json = SmagxLabService.SerializeSubmission(scenario.Copy("Alice Martin", null, new SmagxWork(), scenario.StartedOn.AddMinutes(20)));
        var saved = SmagxLabService.ParseSubmission(json);
        Assert.Equal(SubmissionSeal.Valid, saved.SealCheck);
        Assert.Equal(["Alice Martin"], saved.Trail!.Names);
        var sitting = Assert.Single(saved.Trail.Sittings);
        Assert.Equal(scenario.StartedOn, sitting.OpenedAt);
        Assert.Equal(scenario.StartedOn.AddMinutes(20), sitting.SavedAt);
        Assert.Equal(20, saved.ElapsedMinutes);

        // Retirer la trace rompt le sceau
        var node = JsonNode.Parse(json)!.AsObject();
        node.Remove("Trail");
        Assert.Equal(SubmissionSeal.Broken, SmagxLabService.ParseSubmission(node.ToJsonString()).SealCheck);

        // Hors examen, pas de trace
        var training = new ScenarioViewModel(Practice(), ScenarioMode.Here);
        training.Stop();
        Assert.Null(training.Trail);
        Assert.DoesNotContain("\"Trail\"", SmagxLabService.SerializeSubmission(training.Copy("Alice Martin", null, new SmagxWork(), DateTime.Now)));
    }

    [Fact]
    public void SettingTheClockBack_DoesNotShortenTheTime()
    {
        var scenario = new ScenarioViewModel(Subject(Trainer()), ScenarioMode.Here);
        scenario.Stop();
        // L'horloge du poste reculée d'une heure : la séance compte au moins le temps mesuré (ici, à peine entamé)
        Assert.InRange(scenario.Elapsed(scenario.StartedOn.AddHours(-1)), 0, 1);
        Assert.Equal(30, scenario.Elapsed(scenario.StartedOn.AddMinutes(30)));
    }

    [Fact]
    public void TheGrader_ReportsTheTrail()
    {
        var folder = Directory.CreateTempSubdirectory("smagx-trail-").FullName;
        try
        {
            var trainer = Trainer();
            var scenario = new ScenarioViewModel(Subject(trainer), ScenarioMode.Here);
            scenario.Stop();
            var copy = scenario.Copy("Alice Martin", null, new SmagxWork(), scenario.StartedOn.AddMinutes(20));
            copy.Trail!.OtherInstances.Add(new TrailSighting { Tool = "SMAR-X", At = scenario.StartedOn.AddMinutes(5) });
            var path = Path.Combine(folder, SmagxLabService.SubmissionFileName(trainer.Id, "Alice Martin"));
            File.WriteAllText(path, SmagxLabService.SerializeSubmission(copy));

            var row = SmagxClassGrader.GradeAll(trainer, [path], Fr).Single();
            Assert.Contains(row.Issues, i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Une autre fenêtre SMAR-X était ouverte pendant l'examen"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class CopyDialogs(string path) : IDialogs
    {
        public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) => Task.FromResult<SmagxSettings?>(null);
        public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
        public Task CollaborateAsync(MainWindowViewModel vm) => Task.CompletedTask;
        public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
        public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
        public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(("Alice Martin", null));
        public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(path);
        public Task ShowProjectAsync(ForgeProjectViewModel project) => Task.CompletedTask;
    }

    [Fact]
    public async Task TheExamPanel_ShowsTheHandInCode_OfTheLastSave()
    {
        var folder = Directory.CreateTempSubdirectory("smagx-trail-").FullName;
        try
        {
            var path = Path.Combine(folder, "copie" + SmagxSubmission.FileExtension);
            using var main = new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, new CopyDialogs(path));
            await main.StartScenarioAsync(Subject(Trainer()), ScenarioMode.Here);
            var scenario = main.Scenario!;
            Assert.False(scenario.HasHandInCode);

            await main.SaveCopyCommand.ExecuteAsync(null);
            Assert.True(scenario.HasHandInCode);
            var saved = SmagxLabService.ParseSubmission(File.ReadAllText(path));
            Assert.Equal(HandInCode.From(saved.Seal), scenario.HandInCode);
            Assert.Equal(["Alice Martin"], saved.Trail!.Names);

            // En entraînement, pas de code de remise
            using var practice = new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, new CopyDialogs(path));
            await practice.StartScenarioAsync(Practice(), ScenarioMode.Here);
            await practice.SaveCopyCommand.ExecuteAsync(null);
            var training = practice.Scenario!;
            Assert.Contains("Copie enregistrée", training.CopyStatus);
            Assert.False(training.HasHandInCode);
            scenario.Stop();
            training.Stop();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
