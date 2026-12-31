using SMADX.Models;
using SMADX.Services;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>Ne plus perdre son travail dans SMAG-X : confirmation, copie de secours, copie rouverte avec sa forge.</summary>
public sealed class UnsavedWorkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("smagx-recovery-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    internal sealed class Dialogs : IDialogs
    {
        public UnsavedChoice Unsaved { get; set; } = UnsavedChoice.Cancel;
        public bool Confirm { get; set; } = true;
        public List<string> Asked { get; } = [];
        public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) => Task.FromResult<SmagxSettings?>(null);
        public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
        public Task CollaborateAsync(MainWindowViewModel vm) => Task.CompletedTask;
        public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
        public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
        public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(null);
        public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(null);
        public Func<ForgeProjectViewModel, Task>? InProject { get; set; }
        public Task ShowProjectAsync(ForgeProjectViewModel project) => InProject?.Invoke(project) ?? Task.CompletedTask;
        public Task<UnsavedChoice> AskUnsavedAsync(string message) { Asked.Add(message); return Task.FromResult(Unsaved); }
        public Task<bool> ConfirmAsync(string title, string message, string yes, string no) { Asked.Add(message); return Task.FromResult(Confirm); }
        public Task ShowMessageAsync(string title, string message) { Asked.Add(message); return Task.CompletedTask; }
    }

    private (MainWindowViewModel Vm, Dialogs Dialogs) Open()
    {
        var dialogs = new Dialogs();
        return (new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, dialogs)
            { Recovery = new RecoveryStore(_folder, SmagxSubmission.FileExtension) }, dialogs);
    }

    private static SmagxLab Lab(string id) => SmagxBuiltInLabs.All().Single(l => l.Id == id);

    private static async Task Type(MainWindowViewModel vm, params string[] lines)
    {
        foreach (var line in lines)
        {
            vm.Current.Input = line;
            await vm.Current.RunAsync();
        }
    }

    [Fact]
    public async Task ReadingIsNotWork_ChangingIs()
    {
        var (vm, dialogs) = Open();
        using var _ = vm;
        await vm.OpenScenarioAsync(Lab("trois-zones"), ScenarioMode.Here);
        await Type(vm, "git status", "cd ~", "cd projet", "git log");
        Assert.False(vm.HasUnsavedWork);

        await Type(vm, "git add .");
        Assert.True(vm.HasUnsavedWork);
        await vm.QuitScenarioCommand.ExecuteAsync(null);
        Assert.True(vm.InScenario); // annulé
        dialogs.Confirm = false;
        await vm.RestartScenarioCommand.ExecuteAsync(null);
        Assert.True(vm.HasUnsavedWork);
        Assert.Equal(2, dialogs.Asked.Count);
    }

    [Fact]
    public async Task ARecoveryCopy_BringsBackTheRepositories_TheForgeAndItsKeys()
    {
        var (vm, _) = Open();
        using var first = vm;
        await vm.OpenScenarioAsync(Lab("publier"), ScenarioMode.Here);
        var ws = vm.Current.Workstation;
        await Type(vm, "ssh-keygen -t ed25519 -N \"\" -f ~/.ssh/id_ed25519");
        Assert.Null(vm.ActiveForges[0].AddKey(ws.User, "poste", ws.ReadText(ws.Home + "/.ssh/id_ed25519.pub")));
        // Le serveur est déjà connu : la question sur son authenticité n'est pas le sujet de ce test
        ws.Ask = (_, _) => "yes";
        await Type(vm, "ssh -T git@gitlab.example", "git remote add origin git@gitlab.example:classe/portfolio.git", "git push -u origin main");
        Assert.Contains(vm.ActiveForges[0].Projects(), p => p.Path == "classe/portfolio" && p.Branches.Count == 1);
        vm.AutoSave();
        Assert.Single(Directory.GetFiles(_folder));

        var (again, dialogs) = Open();
        using var second = again;
        await again.OpenScenarioAsync(Lab("publier"), ScenarioMode.Here);
        Assert.Single(dialogs.Asked);
        Assert.Equal(vm.Scenario!.SessionId, again.Scenario!.SessionId);
        Assert.True(again.HasUnsavedWork);
        Assert.Contains(again.ActiveForges[0].Projects(), p => p.Path == "classe/portfolio" && p.Branches.Count == 1);

        // La forge reprise accepte la suite du travail, avec la clé enregistrée
        await Type(again, "git commit --allow-empty -m \"Suite\"", "git push");
        Assert.Contains("main -> main", again.Current.Blocks[^1].Output);
        await again.CheckScenarioAsync();
        Assert.True(again.Scenario.IsCompleted, string.Join("\n", again.Scenario.Objectives.Where(o => o.Passed != true).Select(o => o.Title + " : " + o.Feedback)));
    }

    [Fact]
    public async Task ACopy_IsResumed_ButNotAnAlteredOne_NorOneOfTwoSmagx()
    {
        var (vm, _) = Open();
        using var first = vm;
        await vm.OpenScenarioAsync(Lab("trois-zones"), ScenarioMode.Here);
        await Type(vm, "git add .", "git commit -m \"Tout\"");
        var stations = vm.Stations.ToDictionary(s => s.RoleId!, s => s.Workstation);
        var copy = vm.Scenario!.Copy("Alice", null, SmagxWork.Capture(stations, vm.ActiveForges), DateTime.Now);
        copy.ElapsedMinutes = 12;
        copy = SmagxLabService.ParseSubmission(SmagxLabService.SerializeSubmission(copy));

        var (again, dialogs) = Open();
        using var second = again;
        Assert.True(await again.ResumeAsync(copy));
        Assert.False(again.HasUnsavedWork);
        Assert.Equal((12, "Alice"), (again.Scenario!.ElapsedMinutes, again.Scenario.Student));
        await Type(again, "git log --oneline");
        Assert.Contains("Tout", again.Current.Blocks[^1].Output);
        Assert.Equal(stations.Values.Single().MachineId, again.Current.Workstation.MachineId);
        Assert.Empty(dialogs.Asked);

        copy.Mode = nameof(ScenarioMode.Serve);
        Assert.False(await again.ResumeAsync(copy));
        (copy.Mode, copy.SealCheck) = (nameof(ScenarioMode.Here), SubmissionSeal.Broken);
        Assert.False(await again.ResumeAsync(copy));
        Assert.Equal(2, dialogs.Asked.Count);
    }
}
