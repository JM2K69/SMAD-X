using SMADX.Models;
using SMADX.Services;
using SMADX.ViewModels;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// Le parcours de certification dans l'application : une étape jouée dans la fenêtre du projet comme le ferait l'élève,
/// les refus dits en clair, les questions vérifiées un nombre limité de fois, l'examen blanc et son résultat par domaine.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public sealed class CertificationViewTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("smagx-certif-").FullName;

    public CertificationViewTests() => SmagxText.Instance.SetLanguage("fr-FR");
    public void Dispose() => Directory.Delete(_folder, true);

    private async Task<(MainWindowViewModel Vm, UnsavedWorkTests.Dialogs Dialogs)> Open(string id)
    {
        var dialogs = new UnsavedWorkTests.Dialogs();
        var vm = new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, dialogs)
            { Recovery = new RecoveryStore(_folder, SmagxSubmission.FileExtension) };
        await vm.OpenScenarioAsync(SmagxBuiltInLabs.Certification().Single(l => l.Id == id), ScenarioMode.Here);
        return (vm, dialogs);
    }

    private static async Task Type(MainWindowViewModel vm, params string[] lines)
    {
        foreach (var line in lines)
        {
            vm.Current.Input = line;
            await vm.Current.RunAsync();
        }
    }

    private static Task InProject(MainWindowViewModel vm, UnsavedWorkTests.Dialogs dialogs, string project, Func<ForgeProjectViewModel, Task> what)
    {
        dialogs.InProject = what;
        Assert.True(vm.GitHubShown);
        return vm.OpenProjectCommand.ExecuteAsync(new ForgeProject(project, "", ""));
    }

    private static void Answer(LabQuestionItem item, bool right)
    {
        if (item.IsMatching)
            foreach (var (prompt, model) in item.Prompts.Zip(item.Question.Prompts!)) prompt.Selected = prompt.Options.First(o => o.Id == model.Match == right);
        else
            foreach (var (choice, model) in item.Choices.Zip(item.Question.Choices)) choice.IsSelected = item.IsMultipleChoice || right ? model.Correct == right : model == item.Question.Choices.First(c => !c.Correct);
    }

    [Fact]
    public void Collaborating_IsDoneEntirelyInTheProjectWindow() => UiThread.Run(async () =>
    {
        var (vm, dialogs) = await Open("certification-collaborer");
        using var _ = vm;
        await InProject(vm, dialogs, "classe/randonnee", async page =>
        {
            Assert.True(page.CanWork);
            Assert.Equal("Pull requests (1)", page.RequestsHeader);
            page.NewIssueCommand.Execute(null);
            await page.OpenIssueCommand.ExecuteAsync(null);
            Assert.True(page.HasWorkMessage); // un titre est demandé
            Assert.True(page.IsNewIssue);
            page.NewIssueTitle = "Lien contact cassé";
            await page.OpenIssueCommand.ExecuteAsync(null);
            Assert.False(page.HasWorkMessage, page.WorkMessage);
            Assert.Contains("Lien contact cassé", page.IssueHeading);
            Assert.Equal("alice", page.Issue!.Author);
        });
        await Type(vm, "git clone git@github.example:classe/randonnee.git", "cd randonnee", "git switch -c lien-contact");
        var ws = vm.Current.Workstation;
        ws.WriteText(ws.Resolve("index.html"), "<a href=\"contact.html\">Contact</a>\n");
        await Type(vm, "git commit -am \"Lien\"", "git push -u origin lien-contact");

        await InProject(vm, dialogs, "classe/randonnee", async page =>
        {
            var issue = page.Issues.Single();
            page.NewRequestCommand.Execute(null);
            Assert.Equal("main", page.NewRequestTarget);
            page.NewRequestSource = "lien-contact";
            page.NewRequestTitle = "Corriger le lien";
            page.NewRequestBody = $"Closes #{issue.Number}";
            await page.RefreshAsync(); // une commande entre-temps ne perd pas le brouillon
            Assert.Equal(("Corriger le lien", "lien-contact"), (page.NewRequestTitle, page.NewRequestSource));
            await page.OpenRequestCommand.ExecuteAsync(null);
            Assert.False(page.HasWorkMessage, page.WorkMessage);
            Assert.True(page.IsOwnRequest);
            Assert.False(page.CanJudge);
            Assert.True(page.HasRequestLinks);
            Assert.Contains("contact.html", page.RequestPatch);
            Assert.Equal(3, page.MergeChoices.Count);
            await page.MergeRequestCommand.ExecuteAsync(null);
            Assert.Equal(PullRequestState.Merged, page.Request!.State);
            Assert.Contains("lien-contact", page.DeleteBranchLabel);
            await page.DeleteBranchCommand.ExecuteAsync(null);
            Assert.DoesNotContain("lien-contact", page.Branches);

            page.SelectedRequest = page.Requests.Single(r => r.Title.StartsWith("Sortie"));
            Assert.True(page.CanJudge);
            await page.ApproveRequestCommand.ExecuteAsync(null);
            await page.MergeRequestCommand.ExecuteAsync(null);
            Assert.False(page.HasWorkMessage, page.WorkMessage);
        });
        await vm.CheckScenarioAsync();
        Assert.All(vm.Scenario!.Objectives, o => Assert.True(o.Passed, o.Title + " : " + o.Feedback));
        Assert.False(vm.Scenario.IsCompleted); // il reste les questions
        Assert.Equal("Certification, étape 4", vm.Scenario.StepLabel);
    });

    [Fact]
    public void AProtectedBranch_BlocksTheMerge_AndSaysWhy() => UiThread.Run(async () =>
    {
        var (vm, dialogs) = await Open("certification-securite-et-administration");
        using var _ = vm;
        await InProject(vm, dialogs, "classe/association", async page =>
        {
            page.BranchToProtect = "main";
            page.ApprovalsToRequire = 1;
            await page.ProtectCommand.ExecuteAsync(null);
            Assert.Equal("main", page.Protections.Single().Branch);
            page.SelectedRequest = page.Requests.Single();
            Assert.False(page.CanMerge);
            Assert.Contains("approbation", page.MergeText, StringComparison.OrdinalIgnoreCase);
            await page.ApproveRequestCommand.ExecuteAsync(null);
            Assert.True(page.CanMerge);
        });
        await Type(vm, "git clone git@github.example:classe/association.git", "cd association", "git commit --allow-empty -m \"Direct\"", "git push");
        Assert.Contains("GH006", vm.Current.Blocks[^1].Output);
    });

    [Fact]
    public void Questions_HaveTwoChecks_ThenAreLocked_AndRestartingGivesNoneBack() => UiThread.Run(async () =>
    {
        var (vm, dialogs) = await Open("certification-git-et-github");
        using var _ = vm;
        var scenario = vm.Scenario!;
        Assert.False(vm.HasUnsavedWork);
        Answer(scenario.Questions[0], true);
        Answer(scenario.Questions[1], false);
        Assert.True(vm.HasUnsavedWork);

        dialogs.Confirm = false;
        await vm.CheckQuestionsCommand.ExecuteAsync(null);
        Assert.Contains("4 questions n'ont pas de réponse", dialogs.Asked[^1]);
        Assert.Equal(0, scenario.QuestionChecksUsed);
        dialogs.Confirm = true;
        await vm.CheckQuestionsCommand.ExecuteAsync(null);
        Assert.Equal((1, true, false), (scenario.QuestionChecksUsed, scenario.Questions[0].Passed, scenario.Questions[1].Passed));
        // Une réponse juste est expliquée ; une fausse, encore modifiable, ne l'est pas
        Assert.True(scenario.Questions[0].IsExplanationVisible);
        Assert.False(scenario.Questions[1].IsExplanationVisible);

        await vm.RestartScenarioCommand.ExecuteAsync(null);
        scenario = vm.Scenario!;
        Assert.Equal(1, scenario.QuestionChecksUsed);
        Assert.True(scenario.Questions[0].Choices.Single(c => c.IsSelected).Id == scenario.Lab.Questions[0].Choices.Single(c => c.Correct).Id);

        await vm.CheckQuestionsCommand.ExecuteAsync(null);
        Assert.True(scenario.AnswersLocked);
        Assert.All(scenario.Questions, q => Assert.True(q.IsExplanationVisible && q.IsLocked));
        Assert.False(scenario.CanRunQuestionCheck);
        await vm.RestartScenarioCommand.ExecuteAsync(null);
        Assert.True(vm.Scenario!.AnswersLocked);

        // Une copie enregistrée puis reprise garde les réponses et les vérifications
        var stations = vm.Stations.ToDictionary(s => s.RoleId!, s => s.Workstation);
        var copy = SmagxLabService.ParseSubmission(SmagxLabService.SerializeSubmission(
            vm.Scenario.Copy("Alice", null, SmagxWork.Capture(stations, vm.ActiveForges), DateTime.Now)));
        Assert.Equal(2, copy.QuestionChecksUsed);
        Assert.True(await vm.ResumeAsync(copy));
        Assert.True(vm.Scenario!.AnswersLocked);
        Assert.Equal(true, vm.Scenario.Questions[0].Passed);
    });

    [Fact]
    public void MockExam_GivesOneCheck_AndAResultPerDomain() => UiThread.Run(async () =>
    {
        var (vm, _) = await Open("certification-examen-blanc");
        using var __ = vm;
        var scenario = vm.Scenario!;
        Assert.False(scenario.HasObjectives);
        Assert.False(scenario.CanCheckObjectives);
        Assert.False(scenario.HasTopics);
        foreach (var item in scenario.Questions) Answer(item, item.Question.Topic!["fr-FR"] != "Collaborer");
        // L'examen réel se passe en anglais : passer SMAG-X en anglais en cours de route garde les réponses
        vm.ToggleLanguageCommand.Execute(null);
        Assert.Contains("GitHub", vm.Scenario!.Questions[0].Question.Topic!["en-US"]);
        vm.ToggleLanguageCommand.Execute(null);
        await vm.CheckQuestionsCommand.ExecuteAsync(null);
        Assert.True(scenario.AnswersLocked);
        Assert.Equal(7, scenario.Topics.Count);
        Assert.Equal("0 / 6", scenario.Topics.Single(t => t.Topic == "Collaborer").Score);
        Assert.Equal("11 / 11", scenario.Topics[0].Score);
        Assert.Equal("34 / 40 points", scenario.ScoreLabel);
        Assert.False(scenario.IsCompleted);
    });

    [Fact]
    public void Picker_ShowsTheCertificationApart()
    {
        var picker = new ScenarioPickerViewModel(SmagxBuiltInLabs.Everything(), false);
        Assert.Equal(8, picker.Certification.Count);
        Assert.Equal(SmagxBuiltInLabs.All().Count, picker.Solo.Count + picker.Pair.Count);
        Assert.True(picker.HasCertification);
    }

    /// <summary>
    /// Les liaisons de la suite sont résolues à l'exécution : un transtypage « ((vm:Type)DataContext) » y échoue, et la page
    /// qui le porte reste vide (l'onglet Réglages du projet, dès qu'une branche était protégée).
    /// </summary>
    [Fact]
    public void Views_NeverCastInABinding()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, ".."));
        var views = new[] { "SMAD-X", "SMAR-X", "SMAG-X", "SMAE-X", "SMAD-X.Studio", "SMAD-X.UI" }.Select(p => Path.Combine(root, p)).Where(Directory.Exists)
            .SelectMany(p => Directory.EnumerateFiles(p, "*.axaml", SearchOption.AllDirectories)).Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)).ToList();
        Assert.NotEmpty(views);
        Assert.Empty(views.Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\(\(\w+:\w+\)")).Select(Path.GetFileName));
    }

    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
