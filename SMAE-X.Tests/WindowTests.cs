using SMAEX.App;
using SMAEX.App.ViewModels;
using SMAEX.Evaluation;
using SMAEX.Snapshots;

namespace SMAEX.Tests;

/// <summary>Des dialogues sans fenêtre : les chemins à rendre sont donnés d'avance.</summary>
internal sealed class FakeDialogs : IDialogs
{
    public Queue<string?> Files { get; } = new();
    public string? Folder { get; set; }
    public Task<string?> OpenFileAsync(string title, string typeName, string[] patterns) => Task.FromResult(Files.Count > 0 ? Files.Dequeue() : null);
    public Task<string?> SaveFileAsync(string title, string suggestedName, string typeName, string[] patterns) => Task.FromResult(Files.Count > 0 ? Files.Dequeue() : null);
    public Task<string?> PickFolderAsync(string title) => Task.FromResult(Folder);
}

[Collection("SmaexText")]
public class WindowTests
{
    private static readonly Snapshot Initial = Make.Snap(
        Make.F("ad", "", "user:jdupont", "exists", "true"),
        Make.F("ad", "", "user:old", "exists", "true"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "exists", "true"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "sha256", "AA"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "size", "1"));

    private static readonly Snapshot Final = Make.Snap(
        Make.F("ad", "", "user:jdupont", "exists", "true"),
        Make.F("ad", "", "user:jdupont", "flag:ACCOUNTDISABLE", "true"),
        Make.F("ad", "", "group:GG-RH", "exists", "true"),
        Make.F("ad", "", "group:GG-RH", "cn", "GG-RH"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "exists", "true"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "sha256", "BB"),
        Make.F("file", "DC01", @"C:\Partages\a.txt", "size", "2"));

    private static MainWindowViewModel Loaded(FakeDialogs? dialogs = null)
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var vm = new MainWindowViewModel(dialogs ?? new FakeDialogs(), () => new DateTime(2026, 12, 17, 10, 30, 0))
        {
            Initial = Initial,
            Final = Final,
        };
        vm.Compare(null);
        return vm;
    }

    [Fact]
    public void Differences_come_ticked_except_the_noise()
    {
        var vm = Loaded();
        // jdupont désactivé, GG-RH créé (son CN reste décoché), old supprimé, a.txt modifié (sa taille reste décochée)
        Assert.Equal(4, vm.CheckedCount);
        Assert.Equal("4 vérifications · 4 points", vm.Summary);
        Assert.True(vm.CanGenerate);
        var group = vm.Rows.OfType<SubjectRow>().Single(s => s.Change.Subject == "group:GG-RH");
        Assert.Null(group.IsChecked);
        group.IsChecked = true;
        Assert.Equal(5, vm.CheckedCount);
    }

    [Fact]
    public void Filters_and_search_narrow_the_list()
    {
        var vm = Loaded();
        Assert.Equal(["Tout (4)", "AD (3)", "Fichiers (1)"], vm.Filters.Select(f => f.Label));
        vm.SelectedFilter = vm.Filters.Single(f => f.Area == "file");
        Assert.Single(vm.Rows.OfType<SubjectRow>());
        vm.SelectedFilter = vm.Filters[0];
        vm.Search = "désactivé";
        Assert.Equal("user:jdupont", Assert.Single(vm.Rows.OfType<SubjectRow>()).Change.Subject);
        vm.UncheckShownCommand.Execute(null);
        Assert.Equal(3, vm.CheckedCount);
    }

    [Fact]
    public void An_evaluation_saved_and_opened_again_keeps_its_checks_and_points()
    {
        var path = Path.Combine(Path.GetTempPath(), "smaex-tests", Guid.NewGuid().ToString("N") + EvaluationProject.Extension);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var dialogs = new FakeDialogs();
        var vm = Loaded(dialogs);
        vm.Title = "TP RH";
        var disabled = vm.Rows.OfType<PropertyRow>().Single(p => p.Change.Property == "flag:ACCOUNTDISABLE");
        disabled.Points = 3;
        vm.Rows.OfType<PropertyRow>().Single(p => p.Change.Property == "sha256").IsChecked = false;
        dialogs.Files.Enqueue(path);
        vm.SaveEvaluationCommand.Execute(null);

        var again = new MainWindowViewModel(dialogs);
        dialogs.Files.Enqueue(path);
        again.OpenEvaluationCommand.Execute(null);
        Assert.Equal("TP RH", again.Title);
        Assert.Equal(3, again.CheckedCount);
        Assert.Equal(3, again.Rows.OfType<PropertyRow>().Single(p => p.Change.Property == "flag:ACCOUNTDISABLE").Points);
        Assert.False(again.Rows.OfType<PropertyRow>().Single(p => p.Change.Property == "sha256").IsChecked);
        Assert.Equal(5, again.TotalPoints);
    }

    [Fact]
    public void Generate_writes_the_grading_folder()
    {
        var parent = Path.Combine(Path.GetTempPath(), "smaex-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(parent);
        var vm = Loaded(new FakeDialogs { Folder = parent });
        vm.Title = "TP RH";
        vm.GenerateCommand.Execute(null);
        Assert.Equal(Path.Combine(parent, "evaluation-tp-rh-20261217-1030"), vm.OutputFolder);
        Assert.True(File.Exists(Path.Combine(vm.OutputFolder!, "Evaluer.ps1")));
        vm.GenerateCommand.Execute(null);
        Assert.EndsWith("-1030-2", vm.OutputFolder);
    }

    [Fact]
    public void A_file_that_is_not_a_snapshot_is_refused_with_a_message()
    {
        var path = Path.Combine(Path.GetTempPath(), "smaex-tests", Guid.NewGuid().ToString("N") + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"format\":\"autre\"}");
        var dialogs = new FakeDialogs();
        dialogs.Files.Enqueue(path);
        SmaexText.Instance.SetLanguage("fr-FR");
        var vm = new MainWindowViewModel(dialogs);
        vm.ChooseInitialCommand.Execute(null);
        Assert.Null(vm.Initial);
        Assert.Contains("n'est pas un instantané SMAE-X lisible", vm.Status);
    }

    [Fact]
    public void Self_test_passes() => Assert.Equal(0, Program.SelfTest(TextWriter.Null));
}
