using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Studio;
using SMADX.Studio.ViewModels;
using SMADX.ViewModels;
using SMAGX.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMADX.Tests;

/// <summary>
/// Un examen qui reprend un exercice fourni (SMAD-X, SMAR-X) ou un scénario fourni (SMAG-X) : l'apprenant l'a en
/// entraînement, avec indices et « Vérifier ». Studio l'avertit à la création et à la validation, sans rien bloquer ;
/// changer le départ ou un objectif retire l'avertissement, et un exercice d'entraînement n'en a pas.
/// </summary>
[Collection(StudioTextCollection.Name)]
public class StudioBuiltInExamTests
{
    private static readonly DateTime Now = new(2026, 10, 22, 10, 0, 0);
    private readonly LabService _labs = new();

    public StudioBuiltInExamTests() => StudioText.Instance.Culture = "fr-FR";

    private sealed class Dialogs : IStudioDialogs
    {
        public string? Folder { get; set; }
        public SmagxLab? Scenario { get; set; }
        public Task<string?> OpenFileAsync(string title, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<string>> OpenFilesAsync(string title, string filterName, string pattern) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string?> PickFolderAsync(string title, string? startFolder = null) => Task.FromResult(Folder);
        public Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern) => Task.FromResult<string?>(null);
        public Task<RecipeRequest?> ChooseRecipeAsync() => Task.FromResult<RecipeRequest?>(null);
        public Task<SmarxRecipeRequest?> ChooseSmarxRecipeAsync() => Task.FromResult<SmarxRecipeRequest?>(null);
        public Task<SmagxLab?> ChooseSmagxScenarioAsync() => Task.FromResult(Scenario);
        public Task<UnsavedChoice> AskUnsavedAsync() => Task.FromResult(UnsavedChoice.Discard);
        public Task ShowFolderAsync(string folder) => Task.CompletedTask;
        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) => Task.FromResult(true);
    }

    private static IEnumerable<IssueItem> BuiltInWarnings(IEnumerable<IssueItem> issues) =>
        issues.Where(i => i.Issue.Level == LabIssueLevel.Warning && i.Issue.Message.StartsWith("Cet examen reprend"));

    /// <summary>L'exercice fourni, tel que Studio l'enregistre puis le relit, marqué examen, sous un autre nom.</summary>
    private LabDefinition SmadxExam(string id)
    {
        var lab = _labs.Parse(_labs.Serialize(_labs.BuiltInLab(id)!));
        lab.Exam = true;
        lab.Id = id + "-examen";
        lab.Title = LocalizedText.Of("Examen de décembre", "December exam");
        lab.Statement = LocalizedText.Of("# Examen", "# Exam");
        lab.DurationMinutes = 55;
        foreach (var o in lab.Objectives) { o.Points += 1; o.Hint = new LocalizedText(); }
        return lab;
    }

    // ─── SMAD-X ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task SmadxBuiltInLab_TurnedIntoAnExam_IsReported_InTheStatusBarAndTheValidation()
    {
        var vm = new StudioViewModel(new Dialogs(), () => Now);
        Assert.True(await vm.OpenBuiltInLabAsync("chemin-04-write-members"), vm.Status);

        // En entraînement, rien à signaler
        vm.ValidateCommand.Execute(null);
        Assert.Empty(BuiltInWarnings(vm.Issues));

        vm.IsExam = true;
        Assert.StartsWith("Cet examen reprend l'exercice fourni « ", vm.Status);
        Assert.Contains("(chemin-04-write-members)", vm.Status);
        Assert.Contains("dans SMAD-X, avec indices et Vérifier", vm.Status);

        vm.ValidateCommand.Execute(null);
        var warning = Assert.Single(BuiltInWarnings(vm.Issues));
        Assert.Contains("chemin-04-write-members", warning.Issue.Message);
        Assert.DoesNotContain(vm.Issues, i => i.Issue.Level == LabIssueLevel.Error); // un avertissement, pas une erreur

        // Un objectif changé : ce n'est plus l'exercice que l'apprenant a préparé
        vm.Objectives[0].Model.Check.Object = "GG-Comptabilite";
        vm.ValidateCommand.Execute(null);
        Assert.Empty(BuiltInWarnings(vm.Issues));
    }

    [Fact]
    public void SmadxExam_FromABuiltInLab_IsMatched_WhateverItsTitleTextsPointsAndDuration()
    {
        var exam = SmadxExam("03-delegation-support");
        var match = BuiltInExams.Match(exam);
        Assert.NotNull(match);
        Assert.Equal("03-delegation-support", match.Id);

        var warning = Assert.Single(BuiltInExams.Warnings(exam, "fr-FR"));
        Assert.Equal(LabIssueLevel.Warning, warning.Level);
        Assert.Equal($"Cet examen reprend l'exercice fourni « {match.Name("fr-FR")} » : l'apprenant l'a en entraînement dans SMAD-X, avec indices et Vérifier. Modifiez le départ ou les objectifs.",
            warning.Message);
        Assert.StartsWith("This exam repeats the built-in lab \"", Assert.Single(BuiltInExams.Warnings(exam, "en-US")).Message);

        // L'ordre des objectifs ne compte pas
        exam.Objectives.Reverse();
        Assert.Single(BuiltInExams.Warnings(exam, "fr-FR"));
    }

    [Fact]
    public void SmadxTrainingLab_FromABuiltInLab_HasNoWarning()
    {
        var lab = SmadxExam("03-delegation-support");
        lab.Exam = false;
        Assert.NotNull(BuiltInExams.Match(lab)); // le même exercice…
        Assert.Empty(BuiltInExams.Warnings(lab, "fr-FR")); // … mais en entraînement : rien à signaler
    }

    [Fact]
    public void SmadxExam_WithAnotherStart_OrAnotherObjective_HasNoWarning()
    {
        var start = SmadxExam("chemin-05-gpo");
        start.Start.Domain.Children.Add(new ADObject("j.nouveau", ADObjectType.User) { Tier = "Tier 2" });
        Assert.Null(BuiltInExams.Match(start));
        Assert.Empty(BuiltInExams.Warnings(start, "fr-FR"));

        var objective = SmadxExam("chemin-05-gpo");
        objective.Objectives.RemoveAt(0);
        Assert.Null(BuiltInExams.Match(objective));

        var check = SmadxExam("chemin-05-gpo");
        check.Objectives[0].Check.Type = LabCheckType.ObjectAbsent;
        Assert.Null(BuiltInExams.Match(check));
    }

    /// <summary>
    /// Le même exercice décalé dans le temps (toutes les dates et la date de référence), avec les identifiants d'une session
    /// d'apprenant : c'est toujours l'exercice fourni.
    /// </summary>
    [Fact]
    public void SmadxExam_ShiftedInTime_WithOtherObjectIds_IsStillMatched()
    {
        var exam = SmadxExam("decouverte-02-objets");
        exam.Start = _labs.PrepareStart(exam, exam.ReferenceDate.AddDays(45));
        exam.ReferenceDate = exam.ReferenceDate.AddDays(45);
        foreach (var o in LabDomainBuilder.Flatten(exam.Start.Domain)) o.Id = Guid.NewGuid();
        Assert.Equal("decouverte-02-objets", BuiltInExams.Match(exam)?.Id);
    }

    /// <summary>Chaque exercice fourni, passé en examen, est reconnu comme lui-même : aucun n'a l'empreinte d'un autre.</summary>
    [Fact]
    public void EveryBuiltInLab_HasItsOwnFingerprint()
    {
        var labs = _labs.BuiltInLabs();
        Assert.Equal(labs.Count, labs.Select(BuiltInExams.Fingerprint).Distinct().Count());
        foreach (var lab in labs.Take(3))
            Assert.Equal(lab.Id, BuiltInExams.Match(lab)?.Id);
    }

    [Fact]
    public void CommandLineValidate_ReportsAnExamFromABuiltInLab()
    {
        var folder = Path.Combine(Path.GetTempPath(), "smadx-builtin-exam-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "examen" + LabService.FileExtension);
            _labs.SaveFile(SmadxExam("03-delegation-support"), path);
            var output = new StringWriter();
            Cli.Run(["validate", path, "--lang", "fr"], output, new StringWriter());
            Assert.Contains("warning: Cet examen reprend l'exercice fourni « ", output.ToString());
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    // ─── SMAR-X ──────────────────────────────────────────────────────────────

    /// <summary>L'exercice fourni de SMAR-X, tel qu'un fichier le rend, marqué examen, sous un autre nom.</summary>
    private static SmarxLab SmarxExam()
    {
        var lab = SmarxLabService.Parse(SmarxLabService.Serialize(SmarxBuiltInLabs.LinuxTeamFolder()));
        lab.Exam = true;
        lab.Id = "examen-dossier";
        lab.Title = LocalizedText.Of("Examen", "Exam");
        return lab;
    }

    [Fact]
    public void SmarxExam_FromABuiltInLab_IsReported_UntilItsStartOrAnObjectiveChanges()
    {
        var studio = new StudioViewModel(new Dialogs(), () => Now);
        studio.LoadSmarx(SmarxExam(), null);
        studio.Smarx!.Validate();
        var warning = Assert.Single(BuiltInWarnings(studio.Smarx.Issues));
        Assert.Contains("(linux-dossier-equipe)", warning.Issue.Message);
        Assert.Contains("dans SMAR-X", warning.Issue.Message);

        var practice = SmarxExam();
        practice.Exam = false;
        Assert.Equal("linux-dossier-equipe", BuiltInExams.Match(practice)?.Id);
        Assert.Empty(BuiltInExams.Warnings(practice, "fr-FR"));

        var start = SmarxExam();
        start.Start.Linux[0].Users[0].Umask = "077";
        Assert.Empty(BuiltInExams.Warnings(start, "fr-FR"));

        var objective = SmarxExam();
        objective.Objectives.RemoveAt(objective.Objectives.Count - 1);
        Assert.Empty(BuiltInExams.Warnings(objective, "fr-FR"));
    }

    // ─── SMAG-X ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task SmagxExam_CreatedFromABuiltInScenario_IsReported_AtCreation()
    {
        var folder = Path.Combine(Path.GetTempPath(), "smadx-builtin-smagx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var picker = new SmagxScenarioPickerViewModel { IsExam = true };
            picker.Selected = picker.Scenarios.Single(s => s.Lab.Id == "publier");
            var studio = new StudioViewModel(new Dialogs { Folder = folder, Scenario = picker.Create() }, () => Now);
            await studio.NewSmagxFromScenarioCommand.ExecuteAsync(null);

            var smagx = studio.Smagx!;
            var warning = Assert.Single(BuiltInWarnings(smagx.Issues));
            Assert.StartsWith("Cet examen reprend le scénario fourni « ", warning.Issue.Message);
            Assert.Contains("(publier)", warning.Issue.Message);
            Assert.DoesNotContain(smagx.Issues, i => i.Issue.Level == LabIssueLevel.Error);

            // Le même scénario en entraînement : rien à signaler ; repassé en examen, la barre d'état le dit
            smagx.IsExam = false;
            smagx.Validate();
            Assert.Empty(BuiltInWarnings(smagx.Issues));
            smagx.IsExam = true;
            Assert.StartsWith("Cet examen reprend le scénario fourni", studio.Status);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void SmagxExam_WithAnotherSetup_OrAnotherObjective_HasNoWarning()
    {
        SmagxLab Exam()
        {
            var lab = SmagxLabService.Parse(SmagxLabService.Serialize(SmagxBuiltInLabs.Publish()));
            lab.Exam = true;
            lab.Id = "publier-examen";
            return lab;
        }

        var same = Exam();
        same.Setup = same.Setup.ReplaceLineEndings("\r\n"); // les fins de ligne d'une zone de texte ne comptent pas
        Assert.Equal("publier", BuiltInExams.Match(same)?.Id);

        var setup = Exam();
        setup.Setup = setup.Setup.Replace("Page des projets", "Page des réalisations");
        Assert.Null(BuiltInExams.Match(setup));
        Assert.Empty(BuiltInExams.Warnings(setup, "fr-FR"));

        var objective = Exam();
        objective.Objectives[^1].Check.Branch = "autre";
        Assert.Empty(BuiltInExams.Warnings(objective, "fr-FR"));
    }

    // ─── Le solveur hors de l'application des apprenants ──────────────────────

    /// <summary>LabSolver et LabRecipes sont dans SMAD-X.Authoring, que seuls Studio et les outils référencent.</summary>
    [Fact]
    public void SolverAndRecipes_AreNotShippedWithTheLearnersApplication()
    {
        Assert.Null(typeof(LabService).Assembly.GetType("SMADX.Services.Labs.LabSolver"));
        Assert.Null(typeof(LabService).Assembly.GetType("SMADX.Services.Labs.LabRecipes"));
        Assert.Equal("SMAD-X.Authoring", typeof(LabSolver).Assembly.GetName().Name);
        Assert.Equal("SMAD-X.Authoring", typeof(LabRecipes).Assembly.GetName().Name);
        Assert.DoesNotContain(typeof(MainWindowViewModel).Assembly.GetReferencedAssemblies(), a => a.Name == "SMAD-X.Authoring");
        Assert.DoesNotContain(typeof(LabService).Assembly.GetReferencedAssemblies(), a => a.Name == "SMAD-X.Authoring");
    }
}
