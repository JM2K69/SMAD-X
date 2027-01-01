using SMADX.Services;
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
    public Task<IReadOnlyList<string>> OpenFilesAsync(string title, string typeName, string[] patterns) => Task.FromResult<IReadOnlyList<string>>([]);
    /// <summary>Ce que l'enseignant fait dans « Corriger une classe » avant de la fermer.</summary>
    public Func<EvaluationProject, Func<IDialogs, Task<SaveOutcome>>, Task>? InClass { get; set; }
    public Task ShowClassAsync(EvaluationProject project, Func<IDialogs, Task<SaveOutcome>> save) => InClass?.Invoke(project, save) ?? Task.CompletedTask;
    /// <summary>La réponse à « non enregistré », et le nombre de fois où la question a été posée.</summary>
    public UnsavedChoice Answer { get; set; }
    public int Asked { get; private set; }
    public Task<UnsavedChoice> AskUnsavedAsync(string message)
    {
        Asked++;
        return Task.FromResult(Answer);
    }
    public Task ShowFaultsAsync() => Task.CompletedTask;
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

    /// <summary>Une fenêtre où les deux instantanés ont été choisis, comme à l'écran.</summary>
    private static async Task<(MainWindowViewModel Window, FakeDialogs Dialogs, string Folder)> Chosen(string title = "")
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var folder = Path.GetDirectoryName(Shell.Temp("x"))!;
        File.WriteAllText(Path.Combine(folder, "initial.json"), Initial.Serialize());
        File.WriteAllText(Path.Combine(folder, "final.json"), Final.Serialize());
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs) { Title = title };
        dialogs.Files.Enqueue(Path.Combine(folder, "initial.json"));
        await vm.ChooseInitialCommand.ExecuteAsync(null);
        dialogs.Files.Enqueue(Path.Combine(folder, "final.json"));
        await vm.ChooseFinalCommand.ExecuteAsync(null);
        return (vm, dialogs, folder);
    }

    private static PropertyRow Row(MainWindowViewModel vm, string subject, string property) =>
        vm.Rows.OfType<PropertyRow>().Single(p => p.Parent.Change.Subject == subject && p.Change.Property == property);

    [Fact]
    public async Task Closing_asks_about_unsaved_work_and_only_then()
    {
        var (vm, dialogs, folder) = await Chosen();
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(0, dialogs.Asked);

        var disabled = Row(vm, "user:jdupont", "flag:ACCOUNTDISABLE");
        disabled.Points = 3;
        dialogs.Answer = UnsavedChoice.Cancel;
        Assert.False(await vm.ConfirmCloseAsync());
        dialogs.Answer = UnsavedChoice.Discard;
        Assert.True(await vm.ConfirmCloseAsync());
        // Enregistrer, puis renoncer au choix du fichier : rien n'est enregistré, la fenêtre reste ouverte
        dialogs.Answer = UnsavedChoice.Save;
        Assert.False(await vm.ConfirmCloseAsync());
        var path = Path.Combine(folder, "a" + EvaluationProject.Extension);
        dialogs.Files.Enqueue(path);
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(3, EvaluationProject.Load(path).Checks.Single(c => c.Property == "flag:ACCOUNTDISABLE").Points);

        var asked = dialogs.Asked;
        vm.ToggleLanguageCommand.Execute(null); // la langue n'est pas un travail à enregistrer
        disabled.Points = 2;
        disabled.Points = 3;
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(asked, dialogs.Asked);
        vm.Title = "TP RH";
        Assert.True(vm.HasChanges);

        // Ouvrir une autre évaluation perdrait le même travail
        dialogs.Answer = UnsavedChoice.Cancel;
        dialogs.Files.Enqueue(path);
        await vm.OpenEvaluationCommand.ExecuteAsync(null);
        Assert.Equal("TP RH", vm.Title);
        dialogs.Answer = UnsavedChoice.Discard;
        dialogs.Files.Enqueue(path);
        await vm.OpenEvaluationCommand.ExecuteAsync(null);
        Assert.NotEqual("TP RH", vm.Title);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public async Task A_decision_changed_in_the_class_window_is_unsaved_work_even_with_the_same_count()
    {
        var (vm, dialogs, folder) = await Chosen();
        var path = Path.Combine(folder, "a" + EvaluationProject.Extension);
        var check = vm.BuildProject().Checks[0].Key;
        void Decide(EvaluationProject project, bool accepted)
        {
            project.Decisions.Clear();
            project.Decisions.Add(new EvalDecision { Learner = "Ada", Check = check, Accepted = accepted });
        }
        dialogs.InClass = (project, _) => { Decide(project, true); return Task.CompletedTask; };
        await vm.GradeClassCommand.ExecuteAsync(null);
        dialogs.Files.Enqueue(path);
        await vm.SaveEvaluationCommand.ExecuteAsync(null);
        Assert.False(vm.HasChanges);

        dialogs.InClass = (project, _) => { Decide(project, false); return Task.CompletedTask; };
        await vm.GradeClassCommand.ExecuteAsync(null);
        Assert.True(vm.HasChanges);
        Assert.Equal(vm.Text["Class.SaveReminder"], vm.Status);

        // Enregistrée depuis la fenêtre de la classe : plus rien à rappeler
        dialogs.InClass = async (project, save) =>
        {
            Decide(project, true);
            dialogs.Files.Enqueue(path);
            Assert.True((await save(dialogs)).Saved);
        };
        await vm.GradeClassCommand.ExecuteAsync(null);
        Assert.False(vm.HasChanges);
        Assert.Contains(path, vm.Status);
        Assert.True(Assert.Single(EvaluationProject.Load(path).Decisions).Accepted);
    }

    [Fact]
    public async Task Closing_the_class_window_asks_only_when_a_decision_was_taken()
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var project = Loaded().BuildProject();
        var file = Shell.Temp("Bob" + Snapshot.Extension);
        File.WriteAllText(file, Initial.Serialize());
        var dialogs = new FakeDialogs { Answer = UnsavedChoice.Cancel };
        var outcome = new SaveOutcome(false, "disque plein");
        var vm = new ClassViewModel(project, dialogs, _ => Task.FromResult(outcome));
        vm.Add([file]);
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(0, dialogs.Asked);

        vm.AcceptCommand.Execute(vm.Details.OfType<CheckLine>().First());
        Assert.False(await vm.ConfirmCloseAsync());
        dialogs.Answer = UnsavedChoice.Discard;
        Assert.True(await vm.ConfirmCloseAsync());
        dialogs.Answer = UnsavedChoice.Save;
        Assert.False(await vm.ConfirmCloseAsync());
        Assert.Equal(("disque plein", true), (vm.Status, vm.StatusIsError));
        outcome = new SaveOutcome(true, null);
        Assert.True(await vm.ConfirmCloseAsync());
        // Revenir au relevé annule la décision : plus rien à enregistrer
        var asked = dialogs.Asked;
        vm.UndecideCommand.Execute(vm.Details.OfType<CheckLine>().First(l => l.IsDecided));
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(asked, dialogs.Asked);
    }

    [Fact]
    public async Task A_failed_save_is_shown_and_the_evaluation_stays_unsaved()
    {
        var (vm, dialogs, folder) = await Chosen();
        vm.Title = "TP RH";
        var missing = Path.Combine(folder, "retiree", "a" + EvaluationProject.Extension);
        dialogs.Files.Enqueue(missing);
        await vm.SaveEvaluationCommand.ExecuteAsync(null);
        Assert.True(vm.StatusIsError);
        Assert.Contains("n'est pas enregistrée", vm.Status);
        Assert.True(vm.HasChanges);
        dialogs.Answer = UnsavedChoice.Save;
        dialogs.Files.Enqueue(missing);
        Assert.False(await vm.ConfirmCloseAsync());

        dialogs.Files.Enqueue(Path.Combine(folder, "retiree", "Collecter.ps1"));
        await vm.SaveCollectorCommand.ExecuteAsync(null);
        Assert.True(vm.StatusIsError);
        // Un fichier à la place du dossier où écrire la correction
        dialogs.Folder = Path.Combine(folder, "initial.json");
        await vm.GenerateCommand.ExecuteAsync(null);
        Assert.True(vm.StatusIsError);
        Assert.False(vm.HasOutputFolder);

        dialogs.Files.Enqueue(Path.Combine(folder, "a" + EvaluationProject.Extension));
        await vm.SaveEvaluationCommand.ExecuteAsync(null);
        Assert.False(vm.StatusIsError);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public void A_save_cut_short_leaves_the_previous_file()
    {
        var path = Shell.Temp("a" + EvaluationProject.Extension);
        var project = Loaded().BuildProject();
        project.Save(path);
        var before = File.ReadAllText(path);
        // Un dossier à la place du fichier temporaire : l'écriture échoue avant le remplacement
        Directory.CreateDirectory(path + ".tmp");
        project.Title = "Autre";
        Assert.ThrowsAny<Exception>(() => project.Save(path));
        Assert.Equal(before, File.ReadAllText(path));
        Directory.Delete(path + ".tmp");
        project.Save(path);
        Assert.Equal("Autre", EvaluationProject.Load(path).Title);
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    [Fact]
    public async Task A_new_snapshot_keeps_the_marking_of_what_it_finds_again()
    {
        var (vm, dialogs, folder) = await Chosen();
        Row(vm, "user:jdupont", "flag:ACCOUNTDISABLE").Points = 3;
        Row(vm, "user:old", "exists").IsChecked = false;
        var file = Row(vm, @"C:\Partages\a.txt", "sha256");
        vm.AssignQuestionCommand.Execute(file);
        Assert.True(Row(vm, "group:GG-RH", "exists").IsChecked);

        // Le nouvel état final n'a plus le groupe, a un compte de plus, et un autre contenu pour le fichier
        var next = Make.Snap([.. Final.Facts.Where(f => f.Subject != "group:GG-RH").Select(f => f.Property == "sha256" ? f with { Value = "CC" } : f),
            Make.F("ad", "", "user:neuf", "exists", "true")]);
        var path = Path.Combine(folder, "final2.json");
        File.WriteAllText(path, next.Serialize());
        dialogs.Files.Enqueue(path);
        await vm.ChooseFinalCommand.ExecuteAsync(null);

        Assert.Equal(3, Row(vm, "user:jdupont", "flag:ACCOUNTDISABLE").Points);
        Assert.False(Row(vm, "user:old", "exists").IsChecked);
        Assert.Equal(Assert.Single(vm.Questions), Row(vm, @"C:\Partages\a.txt", "sha256").Question);
        Assert.True(Row(vm, "user:neuf", "exists").IsChecked);
        Assert.StartsWith("2 vérification(s) gardée(s)", vm.Status);
        Assert.Contains("1 différence(s) ajoutée(s) : Utilisateur neuf", vm.Status);
        Assert.Contains("1 vérification(s) retirée(s) : Groupe GG-RH", vm.Status);
        Assert.Contains("1 valeur(s) attendue(s) changée(s) : ", vm.Status);
        Assert.True(vm.HasChanges);

        // Revenir au premier relevé retrouve aussi ce qui avait disparu
        dialogs.Files.Enqueue(Path.Combine(folder, "final.json"));
        await vm.ChooseFinalCommand.ExecuteAsync(null);
        Assert.True(Row(vm, "group:GG-RH", "exists").IsChecked);
        Assert.Equal(3, Row(vm, "user:jdupont", "flag:ACCOUNTDISABLE").Points);
    }

    [Fact]
    public async Task A_wrong_snapshot_first_does_not_freeze_the_boxes_nobody_touched()
    {
        var (vm, dialogs, folder) = await Chosen();
        Row(vm, "user:old", "exists").IsChecked = false;
        var right = Make.Snap([.. Initial.Facts, Make.F("ad", "", "user:x", "exists", "true"), Make.F("ad", "", "user:x", "description", "avant")]);
        var end = Make.Snap([.. Final.Facts, Make.F("ad", "", "user:x", "exists", "true"), Make.F("ad", "", "user:x", "description", "après")]);
        foreach (var (name, snapshot) in new[] { ("right", right), ("end", end) })
            File.WriteAllText(Path.Combine(folder, name + ".json"), snapshot.Serialize());
        dialogs.Files.Enqueue(Path.Combine(folder, "end.json"));
        await vm.ChooseFinalCommand.ExecuteAsync(null);
        Assert.False(Row(vm, "user:x", "description").IsChecked); // x semble créé : sa description n'est pas cochée d'office

        dialogs.Files.Enqueue(Path.Combine(folder, "right.json"));
        await vm.ChooseInitialCommand.ExecuteAsync(null);
        Assert.True(Row(vm, "user:x", "description").IsChecked); // x existait : sa description a été modifiée
        Assert.Contains("1 case(s) cochée(s) d'office : Utilisateur x", vm.Status);
        Assert.False(Row(vm, "user:old", "exists").IsChecked); // décochée à la main : gardée
    }

    [Fact]
    public async Task A_title_written_before_the_snapshots_is_work_to_save()
    {
        var (vm, _, _) = await Chosen("Mon titre");
        Assert.True(vm.HasChanges);
        Assert.False((await Chosen()).Window.HasChanges);
    }

    [Fact]
    public async Task Opening_the_file_just_saved_shows_what_was_saved()
    {
        var (vm, dialogs, folder) = await Chosen();
        var path = Path.Combine(folder, "m" + EvaluationProject.Extension);
        dialogs.Files.Enqueue(path);
        await vm.SaveEvaluationCommand.ExecuteAsync(null);
        vm.Title = "NOUVEAU";
        dialogs.Answer = UnsavedChoice.Save;
        dialogs.Files.Enqueue(path); // ouvrir
        dialogs.Files.Enqueue(path); // enregistrer
        await vm.OpenEvaluationCommand.ExecuteAsync(null);
        Assert.Equal("NOUVEAU", vm.Title);
        Assert.False(vm.HasChanges);
    }

    [Theory]
    [InlineData("\"facts\": null")]
    [InlineData("\"facts\": [], \"folders\": { \"SRV\": [], \"srv\": [] }")]
    [InlineData("\"facts\": [")]
    public async Task A_damaged_snapshot_has_its_line_and_the_class_is_graded(string damage)
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var zip = Shell.Temp("travaux.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            foreach (var (name, json) in new[] { ("Alice_1", Final.Serialize()), ("Bob_2", "{\"format\": \"smae-x-snapshot\", \"version\": 1, " + damage + "}"), ("Chloé_3", Final.Serialize()) })
            {
                using var w = new StreamWriter(archive.CreateEntry(name + "_assignsubmission_file_/vm.smae-x.json").Open());
                w.Write(json);
            }
        var dialogs = new FakeDialogs();
        var vm = new ClassViewModel(Loaded().BuildProject(), dialogs);
        dialogs.Files.Enqueue(zip);
        await vm.AddMoodleZipCommand.ExecuteAsync(null);
        Assert.Equal(["Alice", "Bob", "Chloé"], vm.Learners.Select(l => l.Name));
        Assert.Equal([true, false, true], vm.Learners.Select(l => l.Result.Graded));
        Assert.StartsWith("illisible : ", vm.Learners[1].Detail);
        Assert.Contains("2 instantané(s) lu(s). 1 illisible(s)", vm.Status);
    }

    [Fact]
    public void A_snapshot_too_large_is_refused_without_being_read()
    {
        var path = Shell.Temp("Bob" + Snapshot.Extension);
        using (var stream = File.Create(path)) stream.SetLength(SMADX.Services.Labs.StrictJson.MaxFileBytes + 1);
        Assert.StartsWith("illisible : fichier trop volumineux", ClassGrader.Grade(Loaded().BuildProject(), path).Error);
    }

    [Theory]
    [InlineData("\"checks\": null, \"questions\": null, \"decisions\": [null]", true)]
    [InlineData("\"initial\": null", false)]
    [InlineData("\"checks\": [{\"area\":\"ad\",\"subject\":\"user:a\",\"property\":\"exists\",\"points\":1e300}, {\"area\":\"ad\",\"subject\":\"user:a\",\"property\":\"exists\"}]", true)]
    [InlineData("\"questions\": [{\"id\":\"q1\",\"title\":\"A\",\"points\":1e300}, {\"id\":\"q1\",\"title\":\"B\"}]", true)]
    public void A_damaged_evaluation_opens_or_is_refused_with_a_message(string damage, bool opens)
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var path = Shell.Temp("a" + EvaluationProject.Extension);
        File.WriteAllText(path, "{\"format\": \"smae-x-evaluation\", \"version\": 2, " + damage + "}");
        var dialogs = new FakeDialogs();
        dialogs.Files.Enqueue(path);
        var vm = new MainWindowViewModel(dialogs);
        vm.OpenEvaluationCommand.Execute(null);
        Assert.Equal(opens, vm.HasComparison);
        Assert.Equal(!opens, vm.StatusIsError);
    }

    [Fact]
    public void An_unexpected_error_tells_what_to_do()
    {
        SmaexText.Instance.SetLanguage("fr-FR");
        var message = SMAEX.App.App.UnexpectedError(new InvalidOperationException("boum"));
        Assert.Contains("boum", message);
        Assert.Contains("enregistrez l'évaluation", message);
        Assert.Contains(ErrorReporter.CurrentLogFile, message);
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
        Assert.Contains("supprimez-en ces fichiers, corbeille comprise", File.ReadAllText(Path.Combine(vm.OutputFolder!, "LISEZMOI.md")));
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
    public void Checks_are_put_in_questions_and_come_back_with_the_evaluation()
    {
        var path = Path.Combine(Path.GetDirectoryName(Shell.Temp("x"))!, "bareme" + EvaluationProject.Extension);
        var dialogs = new FakeDialogs();
        var vm = Loaded(dialogs);
        var checks = vm.Rows.OfType<PropertyRow>().Where(p => p.IsChecked).ToList();
        vm.AssignQuestionCommand.Execute(checks[0]); // sans question, il s'en crée une
        vm.AssignQuestionCommand.Execute(checks[1]);
        var first = Assert.Single(vm.Questions);
        first.Points = 6;
        first.AllOrNothing = true;
        first.Title = "Comptes";
        Assert.Equal("Comptes", checks[0].QuestionText);
        Assert.Equal(8, vm.TotalPoints); // 6 + les deux vérifications hors question
        vm.AssignQuestionCommand.Execute(checks[1]);
        Assert.Null(checks[1].Question);
        Assert.Equal(9, vm.TotalPoints);

        dialogs.Files.Enqueue(path);
        vm.SaveEvaluationCommand.Execute(null);
        var again = new MainWindowViewModel(dialogs);
        dialogs.Files.Enqueue(path);
        again.OpenEvaluationCommand.Execute(null);
        Assert.Equal(("Comptes", true, 9.0), (again.Questions[0].Title, again.Questions[0].AllOrNothing, again.TotalPoints));
        again.RemoveQuestionCommand.Execute(again.Questions[0]);
        Assert.Equal(4, again.TotalPoints);
    }

    [Fact]
    public async Task A_class_is_graded_settled_and_sent_back_to_moodle()
    {
        var work = Path.GetDirectoryName(Shell.Temp("x"))!;
        var project = Loaded().BuildProject();
        var bob = Make.Snap([.. Initial.Facts]);
        bob.Warnings.Add(@"list|DC01|C:\Partages");
        var zip = Path.Combine(work, "travaux.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            foreach (var (name, snapshot) in new[] { ("Ada Lovelace_11", Final), ("Bob Morane_12", bob) })
            {
                snapshot.Folders = new(StringComparer.OrdinalIgnoreCase) { ["DC01"] = [@"C:\Partages"] };
                snapshot.AreasCollected = [.. Areas.All];
                using var w = new StreamWriter(archive.CreateEntry(name + "_assignsubmission_file_/vm.smae-x.json").Open());
                w.Write(snapshot.Serialize());
            }
        var dialogs = new FakeDialogs();
        var vm = new ClassViewModel(project, dialogs);
        dialogs.Files.Enqueue(zip);
        await vm.AddMoodleZipCommand.ExecuteAsync(null);
        Assert.Equal(["Ada Lovelace", "Bob Morane"], vm.Learners.Select(l => l.Name));
        Assert.Equal("20 / 20", vm.Learners[0].GradeText);
        Assert.Equal("0 / 20", vm.Learners[1].GradeText);

        vm.SelectedLearner = vm.Learners[1];
        vm.AcceptCommand.Execute(vm.Details.OfType<CheckLine>().First());
        Assert.Equal("5 / 20", vm.Learners[1].GradeText);
        Assert.Equal("Bob Morane", Assert.Single(project.Decisions).Learner);

        var sheet = Path.Combine(work, "Notes.csv");
        File.WriteAllText(sheet, "Identifiant,\"Nom complet\",Note,\"Note maximale\"\n\"Participant 12\",\"Bob Morane\",,\"10,00\"\n\"Participant 13\",\"Cléo Caine\",,\"10,00\"\n");
        var filled = Path.Combine(work, "Notes-notes.csv");
        dialogs.Files.Enqueue(sheet);
        dialogs.Files.Enqueue(filled);
        await vm.FillWorksheetCommand.ExecuteAsync(null);
        Assert.Contains("\"Participant 12\",\"Bob Morane\",2.50,", File.ReadAllText(filled));
        Assert.Contains("absents de la feuille : Ada Lovelace", vm.Status);

        var feedback = Path.Combine(work, "retours.zip");
        dialogs.Files.Enqueue(feedback);
        await vm.ExportFeedbackCommand.ExecuteAsync(null);
        using var written = System.IO.Compression.ZipFile.OpenRead(feedback);
        Assert.Equal(["Ada Lovelace_11_assignfeedback_file_Ada Lovelace - evaluation.pdf", "Bob Morane_12_assignfeedback_file_Bob Morane - evaluation.pdf"],
            written.Entries.Select(e => e.FullName));
    }

#if SMAX_PRIVATE
    [Fact]
    public async Task Faults_are_drawn_for_the_class_and_written()
    {
        var folder = Path.GetDirectoryName(Shell.Temp("x"))!;
        var vm = new FaultsViewModel(new FakeDialogs { Folder = folder }, () => new DateTime(2026, 12, 22, 9, 0, 0), seed: 42);
        Assert.False(vm.CanWrite);
        vm.Learners = "Ada Lovelace\r\n\n  Bob Morane \n";
        Assert.Equal(["Ada Lovelace", "Bob Morane"], vm.Draw.Select(d => d.Learner));
        Assert.NotEqual(vm.Draw[0].Faults, vm.Draw[1].Faults);
        await vm.WriteCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(vm.OutputFolder!, "Tickets a distribuer", "Bob Morane.md")), vm.Status);
        foreach (var row in vm.Rows) row.IsChecked = false;
        Assert.False(vm.CanWrite);
        Assert.Equal(vm.Text["Faults.NoFault"], vm.Summary);
    }
#endif

    [Fact]
    public void Self_test_passes() => Assert.Equal(0, Program.SelfTest(TextWriter.Null));
}
