using SMADX.Services;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;
using SMARX.ViewModels;

namespace SMARX.Tests;

/// <summary>Ne plus perdre son travail : confirmation avant d'effacer, copie de secours, reprise d'une copie enregistrée.</summary>
[Collection(InterfaceTests.Name)]
public sealed class UnsavedWorkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("smarx-recovery-").FullName;

    public void Dispose()
    {
        CommandVisibility.Instance.Shown = true;
        Directory.Delete(_folder, true);
    }

    private sealed class Dialogs : ISmarxDialogs
    {
        public UnsavedChoice Unsaved { get; set; } = UnsavedChoice.Cancel;
        public bool Confirm { get; set; } = true;
        public List<string> Asked { get; } = [];
        public Task<UnsavedChoice> AskUnsavedAsync(string message) { Asked.Add(message); return Task.FromResult(Unsaved); }
        public Task<bool> SaveWorkAsync() => Task.FromResult(false);
        public Task<bool> ConfirmAsync(string title, string message, string yes, string no) { Asked.Add(message); return Task.FromResult(Confirm); }
        public Task ShowMessageAsync(string title, string message) { Asked.Add(message); return Task.CompletedTask; }
    }

    private (MainWindowViewModel Vm, Dialogs Dialogs) Open()
    {
        SmarxText.Instance.SetLanguage("fr-FR");
        var dialogs = new Dialogs();
        return (new MainWindowViewModel { Dialogs = dialogs, Recovery = new RecoveryStore(_folder, SmarxSubmission.FileExtension) }, dialogs);
    }

    // Une modification du serveur Linux, comme en ferait l'éditeur de droits
    private static void Work(MainWindowViewModel vm) => vm.Linux.Host.Root.Mode = "0701";

    private static SmarxLab Lab(bool exam = false)
    {
        var lab = SmarxBuiltInLabs.All().First(l => l.Start.Linux.Count > 0);
        lab = SmarxLabService.Parse(SmarxLabService.Serialize(lab));
        lab.Exam = exam;
        return exam ? SmarxLabService.Parse(SmarxLabService.SerializeSubject(lab)) : lab;
    }

    [Fact]
    public async Task NothingIsAsked_UntilTheWorkChanges()
    {
        var (vm, dialogs) = Open();
        Assert.False(vm.HasUnsavedWork);
        Assert.True(await vm.ConfirmDiscardAsync());
        Assert.True(await vm.OpenLabAsync(Lab()));
        Assert.False(vm.HasUnsavedWork);
        Assert.Empty(dialogs.Asked);

        Work(vm);
        Assert.True(vm.HasUnsavedWork);
        Assert.False(await vm.ConfirmDiscardAsync());
        await vm.LeaveLabCommand.ExecuteAsync(null);
        Assert.True(vm.HasLab); // annulé : l'exercice et le travail restent
        Assert.True(vm.HasUnsavedWork);
        Assert.Equal(2, dialogs.Asked.Count);
    }

    [Fact]
    public async Task Restart_AsksFirst_AndKeepsTheWorkWhenRefused()
    {
        var (vm, dialogs) = Open();
        await vm.OpenLabAsync(Lab());
        Work(vm);
        dialogs.Confirm = false;
        await vm.Lab!.RestartCommand.ExecuteAsync(null);
        Assert.True(vm.HasUnsavedWork);
        dialogs.Confirm = true;
        await vm.Lab.RestartCommand.ExecuteAsync(null);
        Assert.False(vm.HasUnsavedWork);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARecoveryCopy_BringsTheWorkBack(bool exam)
    {
        var (vm, _) = Open();
        await vm.OpenLabAsync(Lab(exam));
        vm.AutoSave();
        Assert.Empty(Directory.GetFiles(_folder)); // rien n'a changé
        Work(vm);
        vm.Lab!.StudentName = "Camille";
        vm.AutoSave();
        var mode = vm.Linux.Host.Root.Mode;
        var session = vm.Lab.SessionId;

        var (again, dialogs) = Open();
        Assert.True(await again.OpenLabAsync(Lab(exam)));
        Assert.Contains("Camille", Assert.Single(dialogs.Asked));
        Assert.Equal(mode, again.Linux.Host.Root.Mode);
        Assert.Equal((session, "Camille"), (again.Lab!.SessionId, again.Lab.StudentName));
        Assert.True(again.HasUnsavedWork); // repris, mais pas encore dans la copie de l'apprenant
        if (exam) Assert.Equal("Camille", again.Lab.Submission().Trail!.Sittings[^1].RecoveredFrom);

        // La copie enregistrée, la copie de secours disparaît
        again.Lab.Saved("copie", again.Lab.Submission());
        Assert.False(again.HasUnsavedWork);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public async Task ARecoveryCopy_ChangedByHand_IsNotOffered()
    {
        var (vm, _) = Open();
        await vm.OpenLabAsync(Lab());
        Work(vm);
        vm.AutoSave();
        var file = Assert.Single(Directory.GetFiles(_folder));
        File.WriteAllText(file, File.ReadAllText(file).Replace("\"ElapsedMinutes\": 0", "\"ElapsedMinutes\": 1"));
        Assert.NotEqual(SMADX.Models.SubmissionSeal.Valid, SmarxLabService.ParseSubmission(File.ReadAllText(file)).SealCheck);

        var (again, dialogs) = Open();
        await again.OpenLabAsync(Lab());
        Assert.Empty(dialogs.Asked);
        Assert.False(again.HasUnsavedWork);
    }

    [Fact]
    public async Task ASavedCopy_IsResumed_WithItsTimeHintsAndChecks()
    {
        var (vm, _) = Open();
        await vm.OpenLabAsync(Lab());
        Work(vm);
        vm.Lab!.StudentName = "Alex";
        vm.Lab.Objectives[0].ToggleHintCommand.Execute(null);
        var copy = vm.Lab.Submission();
        (copy.ElapsedMinutes, copy.QuestionChecksUsed) = (17, 1);
        copy = SmarxLabService.ParseSubmission(SmarxLabService.SerializeSubmission(copy));

        var (again, _) = Open();
        Assert.True(await again.ResumeAsync(copy));
        Assert.False(again.HasUnsavedWork);
        Assert.Equal(vm.Linux.Host.Root.Mode, again.Linux.Host.Root.Mode);
        Assert.Equal((17, 1), (again.Lab!.ElapsedMinutes(DateTime.Now), again.Lab.QuestionChecksUsed));
        Assert.Equal([again.Lab.Objectives[0].Id], again.Lab.HintsUsed);
        Assert.Equal(copy.StartedOn, again.Lab.Submission().StartedOn);

        // Retouchée hors de SMAR-X : refusée, avec une explication
        copy.SealCheck = SMADX.Models.SubmissionSeal.Broken;
        var (other, dialogs) = Open();
        Assert.False(await other.ResumeAsync(copy));
        Assert.False(other.HasLab);
        Assert.Single(dialogs.Asked);
    }

    [Fact]
    public async Task AnExam_HidesTheEquivalentCommands_UnlessTheTrainerAllowsThem()
    {
        var (vm, _) = Open();
        await vm.OpenLabAsync(Lab());
        Assert.True(CommandVisibility.Instance.Shown);
        await vm.OpenLabAsync(Lab(exam: true));
        Assert.True(CommandVisibility.Instance.Hidden);

        var (other, _) = Open();
        var allowed = Lab(exam: true);
        allowed.ExamCommands = true;
        await other.OpenLabAsync(SmarxLabService.Parse(SmarxLabService.Serialize(allowed)));
        Assert.True(CommandVisibility.Instance.Shown);
    }
}
