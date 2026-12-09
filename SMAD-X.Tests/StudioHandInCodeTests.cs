using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Studio;
using SMADX.Studio.ViewModels;
using SMAGX.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Studio montre le code de remise de chaque copie d'examen (SMAD-X, SMAR-X, SMAG-X) dans la liste des copies, à
/// comparer à la feuille d'émargement : le même code que l'outil a montré à l'apprenant, tiré du sceau. Pas de colonne
/// en entraînement.
/// </summary>
[Collection(StudioTextCollection.Name)]
public class StudioHandInCodeTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 9, 0, 0);
    private readonly LabService _labs = new();

    public StudioHandInCodeTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        StudioText.Instance.Culture = "fr-FR";
    }

    private sealed class Dialogs : IStudioDialogs
    {
        public Task<string?> OpenFileAsync(string title, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<string>> OpenFilesAsync(string title, string filterName, string pattern) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string?> PickFolderAsync(string title, string? startFolder = null) => Task.FromResult<string?>(null);
        public Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<RecipeRequest?> ChooseRecipeAsync() => Task.FromResult<RecipeRequest?>(null);
        public Task<SmarxRecipeRequest?> ChooseSmarxRecipeAsync() => Task.FromResult<SmarxRecipeRequest?>(null);
        public Task<SmagxLab?> ChooseSmagxScenarioAsync() => Task.FromResult<SmagxLab?>(null);
        public Task<UnsavedChoice> AskUnsavedAsync() => Task.FromResult(UnsavedChoice.Discard);
        public Task ShowFolderAsync(string folder) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) => Task.FromResult(true);
    }

    [Fact]
    public void Smadx_TheCodeColumn_ShowsTheCodeOfTheSeal_OnlyForAnExam()
    {
        foreach (var exam in new[] { true, false })
        {
            var lab = _labs.Parse(_labs.Serialize(_labs.BuiltInLabs().Single(l => l.Id == "05-hygiene-comptes")));
            lab.Exam = exam;
            var received = exam ? _labs.Parse(_labs.SerializeSubject(lab)) : lab;
            var session = LabSession.Begin(received, Now);
            var path = TempFile(LabSubmissionService.FileExtension);
            new LabSubmissionService().SaveFile(session.ToSubmission("Lou Martin", session.NewWorkingCopy(), [], Now.AddMinutes(20)), path);

            var vm = new StudioViewModel(new Dialogs(), () => Now);
            vm.Load(lab, null, "");
            vm.AddSubmissions([path]);
            var row = vm.Submissions.Single();
            Assert.Equal(exam, vm.ShowHandInCodes);
            Assert.Equal(exam, row.IsExam);
            Assert.Equal(exam ? HandInCode.From(new LabSubmissionService().LoadFile(path).Seal) : "", row.HandInCode);
        }
    }

    [Fact]
    public void Smarx_TheCodeColumn_ShowsTheCodeOfTheSeal_OnlyForAnExam()
    {
        foreach (var exam in new[] { true, false })
        {
            var lab = SmarxBuiltInLabs.SambaDiagnosis();
            lab.Exam = exam;
            var received = exam ? SmarxLabService.Parse(SmarxLabService.SerializeSubject(lab)) : lab;
            var path = TempFile(SmarxSubmission.FileExtension);
            File.WriteAllText(path, SmarxLabService.SerializeSubmission(new SmarxSubmission
            {
                Student = "Lou Martin", LabId = received.Id, SessionId = Guid.NewGuid(), StartedOn = Now, SavedAt = Now.AddMinutes(20),
                ElapsedMinutes = 20, Lab = received, Work = SmarxLabGrader.Clone(received.Start)
            }));

            var vm = new SmarxStudioViewModel(lab, null, new Dialogs(), _ => { }, "fr-FR");
            vm.AddSubmissions([path]);
            var row = vm.Submissions.Single();
            Assert.Equal(exam, vm.ShowHandInCodes);
            Assert.Equal(exam ? HandInCode.From(SmarxLabService.ParseSubmission(File.ReadAllText(path)).Seal) : "", row.HandInCode);
        }
    }

    [Fact]
    public void Smagx_TheCodeColumn_ShowsTheCodeOfTheSeal_OnlyForAnExam()
    {
        foreach (var exam in new[] { true, false })
        {
            var lab = SmagxBuiltInLabs.All().Single(l => l.Id == "publier");
            lab.Exam = exam;
            var received = exam ? SmagxLabService.Parse(SmagxLabService.SerializeSubject(lab)) : lab;
            var path = TempFile(SmagxSubmission.FileExtension);
            File.WriteAllText(path, SmagxLabService.SerializeSubmission(new SmagxSubmission
            {
                Student = "Lou Martin", LabId = received.Id, SessionId = Guid.NewGuid(), StartedOn = Now, SavedAt = Now.AddMinutes(20),
                ElapsedMinutes = 20, Lab = received, Work = new SmagxWork()
            }));

            var studio = new StudioViewModel(new Dialogs(), () => Now);
            studio.LoadSmagx(lab, null);
            studio.Smagx!.AddSubmissions([path]);
            var row = studio.Smagx.Submissions.Single();
            Assert.Equal(exam, studio.Smagx.ShowHandInCodes);
            Assert.Equal(exam ? HandInCode.From(SmagxLabService.ParseSubmission(File.ReadAllText(path)).Seal) : "", row.HandInCode);
        }
    }

    [Fact]
    public void ACopyWithoutASeal_ShowsADash()
    {
        var lab = SmarxBuiltInLabs.SambaDiagnosis();
        lab.Exam = true;
        var received = SmarxLabService.Parse(SmarxLabService.SerializeSubject(lab));
        var path = TempFile(SmarxSubmission.FileExtension);
        var json = SmarxLabService.SerializeSubmission(new SmarxSubmission
        {
            Student = "Lou Martin", LabId = received.Id, SessionId = Guid.NewGuid(), StartedOn = Now, SavedAt = Now.AddMinutes(20),
            Lab = received, Work = SmarxLabGrader.Clone(received.Start)
        });
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        node.Remove("Seal");
        File.WriteAllText(path, node.ToJsonString());

        var vm = new SmarxStudioViewModel(lab, null, new Dialogs(), _ => { }, "fr-FR");
        vm.AddSubmissions([path]);
        Assert.Equal("—", vm.Submissions.Single().HandInCode);
    }
}
