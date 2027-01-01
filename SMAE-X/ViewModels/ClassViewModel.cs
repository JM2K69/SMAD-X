using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Services;
using SMADX.Services.Moodle;
using SMAEX.Evaluation;
using SMAEX.Snapshots;

namespace SMAEX.App.ViewModels;

/// <summary>Un apprenant de la classe : sa note, et le fichier d'où elle vient.</summary>
public sealed partial class LearnerRow(string path) : ObservableObject
{
    public string Path { get; } = path;
    public MoodleParticipant? Participant { get; } = MoodleParticipant.OfFile(path);
    [ObservableProperty] private LearnerResult _result = null!;
    [ObservableProperty] private string _gradeText = "";
    [ObservableProperty] private string _detail = "";
    /// <summary>Quelque chose à regarder : fichier illisible, vérifications non lues, même fichier qu'un autre.</summary>
    [ObservableProperty] private bool _needsAttention;

    public string Name => Result.Learner;
}

/// <summary>Une ligne du détail : le titre d'une question, ou une vérification.</summary>
public sealed record QuestionLine(string Title, string Points);

public sealed class CheckLine(CheckOutcome outcome, string label, string? detail, string decided)
{
    public CheckOutcome Outcome { get; } = outcome;
    public string Label { get; } = label;
    public string? Detail { get; } = detail;
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
    public string Decided { get; } = decided;
    public bool IsDecided => Outcome.Decided;
    public string Mark => Outcome.State switch { CheckState.Passed => "✔", CheckState.Failed => "✘", _ => "◐" };
    public bool Passed => Outcome.State == CheckState.Passed;
    public bool Failed => Outcome.State == CheckState.Failed;
    public bool Unread => Outcome.State == CheckState.Unread;
}

/// <summary>La réussite d'une vérification dans la classe.</summary>
public sealed record SuccessLine(string Label, double Percent, string Text);

/// <summary>
/// « Corriger une classe » : un instantané par apprenant, sa note, ce qui n'a pas pu être lu et que l'enseignant tranche,
/// la réussite de chaque vérification, et les sorties (tableau, comptes rendus, Moodle). Rien n'est écrit en ligne.
/// </summary>
public sealed partial class ClassViewModel : ObservableObject
{
    private readonly EvaluationProject _project;
    private readonly IDialogs _dialogs;
    private readonly Func<IDialogs, Task<SaveOutcome>>? _save;
    private readonly string _decisionsBefore;

    public ClassViewModel(EvaluationProject project, IDialogs dialogs, Func<IDialogs, Task<SaveOutcome>>? save = null)
    {
        _project = project;
        _dialogs = dialogs;
        _save = save;
        _decisionsBefore = MainWindowViewModel.Content(project.Decisions);
        Refresh();
    }

    public SmaexText Text => SmaexText.Instance;
    private bool French => _project.French;
    public string Title => _project.Title;

    public ObservableCollection<LearnerRow> Learners { get; } = [];
    [ObservableProperty] private LearnerRow? _selectedLearner;
    [ObservableProperty] private IReadOnlyList<object> _details = [];
    [ObservableProperty] private IReadOnlyList<SuccessLine> _success = [];
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _status;
    /// <summary>Le message dit un échec : il s'affiche en rouge.</summary>
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private decimal? _scale = 20;

    public bool HasLearners => Learners.Count > 0;
    public bool ShowEmpty => Learners.Count == 0;
    private double GradeScale => (double)(Scale is > 0 ? Scale.Value : 20);
    private List<LearnerResult> Results => Learners.Select(l => l.Result).ToList();

    private static string N(double value) => value.ToString("0.##", SmaexText.Instance.CurrentCulture);

    partial void OnStatusChanged(string? value) => StatusIsError = false;

    private void Fail(string message)
    {
        Status = message;
        StatusIsError = true;
    }

    /// <summary>Des décisions prises ici ne sont pas enregistrées.</summary>
    public bool HasChanges => _save is not null && MainWindowViewModel.Content(_project.Decisions) != _decisionsBefore;

    /// <summary>Peut-on fermer ? Seulement si les décisions prises ici sont enregistrées, ou laissées de côté en le sachant.</summary>
    public async Task<bool> ConfirmCloseAsync()
    {
        if (!HasChanges || _save is null) return true;
        switch (await _dialogs.AskUnsavedAsync(Text["Unsaved.Decisions"]))
        {
            case UnsavedChoice.Discard: return true;
            case UnsavedChoice.Cancel: return false;
        }
        var outcome = await _save(_dialogs);
        if (!outcome.Saved && outcome.Message is { } message) Fail(message);
        return outcome.Saved;
    }

    // ─── Les copies ──────────────────────────────────────────────────────

    [RelayCommand]
    private async Task AddSnapshots() =>
        Add(await _dialogs.OpenFilesAsync(Text["Class.Add"].TrimEnd('…'), Text["FileType.Snapshot"], ["*" + Snapshot.Extension, "*.json"]));

    [RelayCommand]
    private async Task AddFolder()
    {
        if (await _dialogs.PickFolderAsync(Text["Class.AddFolder"].TrimEnd('…')) is not { } folder) return;
        try { Add(Directory.GetFiles(folder, "*" + Snapshot.Extension, SearchOption.AllDirectories).Order(StringComparer.CurrentCultureIgnoreCase).ToList()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fail(ex.Message); }
    }

    [RelayCommand]
    private async Task AddMoodleZip()
    {
        var zip = await _dialogs.OpenFileAsync(Text["Class.AddZip"].TrimEnd('…'), "ZIP", ["*.zip"]);
        if (zip is null) return;
        // Les instantanés restent en mémoire : la copie extraite, avec les noms des élèves, ne reste pas sur le disque
        var temp = Path.Combine(Path.GetTempPath(), "SMAE-X", Guid.NewGuid().ToString("N"));
        try
        {
            var result = MoodleZip.Extract(zip, temp, name => name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
            Add(result.Files);
            if (result.Skipped.Count > 0)
                Status += Text.T($" {result.Skipped.Count} autre(s) fichier(s) du ZIP laissé(s) de côté.", $" {result.Skipped.Count} other file(s) of the ZIP left out.");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Fail(Text.T($"Ce ZIP ne se lit pas : {ex.Message}", $"This ZIP cannot be read: {ex.Message}"));
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>Ajoute des instantanés. Un apprenant n'a qu'une ligne : son relevé le plus récent remplace l'autre.</summary>
    internal void Add(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        var replaced = new List<string>();
        var unreadable = 0;
        foreach (var path in paths)
        {
            var row = new LearnerRow(path) { Result = ClassGrader.Grade(_project, path) };
            if (!row.Result.Graded) unreadable++;
            var same = Learners.FirstOrDefault(l => string.Equals(l.Name, row.Name, StringComparison.OrdinalIgnoreCase));
            if (same is null) { Learners.Add(row); continue; }
            if (same.Result.Fingerprint != row.Result.Fingerprint) replaced.Add(row.Name);
            if (!row.Result.Graded && same.Result.Graded) continue;
            if (string.CompareOrdinal(row.Result.Snapshot?.CollectedAt ?? "", same.Result.Snapshot?.CollectedAt ?? "") >= 0)
                Learners[Learners.IndexOf(same)] = row;
        }
        var sorted = Learners.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Learners.Clear();
        foreach (var l in sorted) Learners.Add(l);
        Status = Text.T($"{paths.Count - unreadable} instantané(s) lu(s).", $"{paths.Count - unreadable} snapshot(s) read.")
            + (unreadable == 0 ? "" : Text.T($" {unreadable} illisible(s) : la raison est sur sa ligne.", $" {unreadable} unreadable: the reason is on its line."))
            + (replaced.Count == 0 ? "" : Text.T($" Plusieurs relevés pour {string.Join(", ", replaced.Distinct())} : le plus récent est gardé.",
                $" Several snapshots for {string.Join(", ", replaced.Distinct())}: the most recent is kept."));
        Refresh();
        SelectedLearner = Learners.FirstOrDefault();
    }

    [RelayCommand]
    private void Remove()
    {
        if (SelectedLearner is not { } row) return;
        Learners.Remove(row);
        Refresh();
        SelectedLearner = Learners.FirstOrDefault();
    }

    // ─── Affichage ───────────────────────────────────────────────────────

    partial void OnScaleChanged(decimal? value) => Refresh();
    partial void OnSelectedLearnerChanged(LearnerRow? value) => ShowDetails();

    private void Refresh()
    {
        foreach (var l in Learners)
        {
            var twin = l.Result.Fingerprint.Length == 0 ? null : Learners.FirstOrDefault(o => o != l && o.Result.Fingerprint == l.Result.Fingerprint);
            l.GradeText = l.Result.Graded ? $"{N(l.Result.Grade(GradeScale))} / {N(GradeScale)}" : "–";
            var notes = new List<string>();
            if (l.Result.Error is { } error) notes.Add(error);
            if (l.Result.Unread > 0) notes.Add(Text.T($"{l.Result.Unread} non lue(s)", $"{l.Result.Unread} not read"));
            if (twin is not null) notes.Add(Text.T($"même fichier que {twin.Name}", $"same file as {twin.Name}"));
            l.NeedsAttention = notes.Count > 0;
            if (l.Result.Snapshot is { } s) notes.Add($"{s.CollectedOn} · {s.CollectedAt}");
            l.Detail = string.Join(" · ", notes);
        }
        var results = Results;
        var graded = results.Count(r => r.Graded);
        Summary = ClassGrader.Average(results, GradeScale) is not { } average ? "" : Text.T(
            $"{graded} copie(s) corrigée(s) sur {results.Count} · moyenne {N(average)} · médiane {N(ClassGrader.Median(results, GradeScale)!.Value)}",
            $"{graded} of {results.Count} graded · average {N(average)} · median {N(ClassGrader.Median(results, GradeScale)!.Value)}");
        Success = graded == 0 ? [] : _project.Checks.Select(c => (Check: c, Rate: ClassGrader.Success(results, c.Key))).OrderBy(c => c.Rate)
            .Select(c => new SuccessLine(Label(c.Check), c.Rate * 100, $"{Math.Round(c.Rate * 100)} %")).ToList();
        OnPropertyChanged(nameof(HasLearners));
        OnPropertyChanged(nameof(ShowEmpty));
        ShowDetails();
    }

    private string Label(EvalCheck c) => FactText.Check(c.Area, c.Machine, c.Subject, c.Property, c.Expected, French);

    private void ShowDetails()
    {
        if (SelectedLearner?.Result is not { } result) { Details = []; return; }
        var lines = new List<object>();
        foreach (var q in result.Questions)
        {
            lines.Add(new QuestionLine(q.Question?.Title ?? Text["Class.Others"], $"{N(q.Earned)} / {N(q.Max)}"));
            foreach (var c in result.Checks.Where(c => _project.QuestionOf(c.Check)?.Id == q.Question?.Id))
            {
                var detail = c.Reason ?? (c.State == CheckState.Failed
                    ? Text.T("relevé : ", "found: ") + FactText.Value(c.Check.Area, c.Check.Property, c.Actual, French) : null);
                lines.Add(new CheckLine(c, Label(c.Check), detail, Text["Class.Decided"]));
            }
        }
        Details = lines;
    }

    // ─── Les décisions de l'enseignant ───────────────────────────────────

    [RelayCommand] private void Accept(CheckLine line) => Decide(line, true);
    [RelayCommand] private void Refuse(CheckLine line) => Decide(line, false);
    [RelayCommand] private void Undecide(CheckLine line) => Decide(line, null);

    private void Decide(CheckLine line, bool? accepted)
    {
        if (SelectedLearner is not { Result.Snapshot: { } snapshot } row) return;
        var key = line.Outcome.Check.Key;
        _project.Decisions.RemoveAll(d => d.Check == key && string.Equals(d.Learner, row.Name, StringComparison.OrdinalIgnoreCase));
        if (accepted is { } value) _project.Decisions.Add(new EvalDecision { Learner = row.Name, Check = key, Accepted = value });
        row.Result = ClassGrader.Grade(_project, snapshot, row.Name, row.Result.File, row.Result.Fingerprint);
        Refresh();
    }

    // ─── Sorties ─────────────────────────────────────────────────────────

    private string Slug => EvaluationPackage.Slug(_project.Title);

    [RelayCommand]
    private Task ExportCsv() => Write(Text["Class.Csv"], Slug + ".csv", "CSV", "*.csv",
        path => File.WriteAllText(path, ClassGrader.Csv(_project, Results, GradeScale), new System.Text.UTF8Encoding(true)));

    [RelayCommand]
    private async Task ExportReports()
    {
        if (await _dialogs.PickFolderAsync(Text["Class.Reports"].TrimEnd('…')) is not { } parent) return;
        try
        {
            var folder = EvaluationPackage.FreeFolder(Path.Combine(parent, Text.T("comptes-rendus-", "reports-") + Slug));
            Directory.CreateDirectory(folder);
            var count = WriteReports(folder).Count;
            Status = Text.T($"{count} compte(s) rendu(s) écrit(s) dans {folder}", $"{count} report(s) written to {folder}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fail(ex.Message); }
    }

    private List<(LearnerRow Row, string File)> WriteReports(string folder)
    {
        var written = new List<(LearnerRow, string)>();
        foreach (var l in Learners.Where(l => l.Result.Graded))
        {
            var file = Path.Combine(folder, MoodleZip.Clean($"{l.Name} - {Slug}.pdf"));
            MarkdownPdf.Save(ClassGrader.Report(_project, l.Result, GradeScale), file);
            written.Add((l, file));
        }
        return written;
    }

    /// <summary>Le ZIP des comptes rendus, au nom que Moodle attend pour chaque participant.</summary>
    [RelayCommand]
    private Task ExportFeedback() => Write(Text["Class.Feedback"], Slug + "-feedback.zip", "ZIP", "*.zip", path =>
    {
        var temp = Path.Combine(Path.GetTempPath(), "SMAE-X", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            MoodleZip.WriteFeedback(path, WriteReports(temp).Where(r => r.Row.Participant is not null).Select(r => (r.Row.Participant!, r.File)));
        }
        finally { Directory.Delete(temp, recursive: true); }
    }, moodle: true);

    [RelayCommand]
    private async Task FillWorksheet()
    {
        if (!FromMoodle()) return;
        var source = await _dialogs.OpenFileAsync(Text["Class.Fill"].TrimEnd('…'), "CSV", ["*.csv"]);
        if (source is null) return;
        try
        {
            var result = MoodleWorksheet.Fill(File.ReadAllText(source), Grades());
            await Write(Text["Class.Fill"], Path.GetFileNameWithoutExtension(source) + Text.T("-notes.csv", "-grades.csv"), "CSV", "*.csv",
                path => MoodleWorksheet.Save(path, result));
            Status += Text.T($" · {result.Filled} note(s) portée(s), {result.WithoutGrade.Count} participant(s) sans copie",
                $" · {result.Filled} grade(s) filled in, {result.WithoutGrade.Count} participant(s) without a snapshot")
                + (result.NotInSheet.Count == 0 ? "" : Text.T($" ; absents de la feuille : {string.Join(", ", result.NotInSheet)}", $"; not in the worksheet: {string.Join(", ", result.NotInSheet)}"));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Fail(Text.T($"Ce n'est pas une feuille d'évaluation de Moodle : {ex.Message}", $"This is not a Moodle grading worksheet: {ex.Message}"));
        }
    }

    [RelayCommand]
    private Task CreateWorksheet() => Write(Text["Class.NewSheet"], Slug + "-moodle.csv", "CSV", "*.csv",
        path => MoodleWorksheet.Save(path, MoodleWorksheet.Create(Grades(), French)), moodle: true);

    private List<MoodleGrade> Grades() => Learners.Where(l => l.Participant is not null && l.Result.Graded)
        .Select(l => new MoodleGrade(l.Participant!.Id, l.Name, l.Result.Grade(GradeScale), GradeScale,
            string.Join("\n", l.Result.Questions.Select(q => $"{q.Question?.Title ?? Text["Class.Others"]} : {N(q.Earned)} / {N(q.Max)}")))).ToList();

    /// <summary>Les sorties Moodle ont besoin du numéro de participant, donc d'instantanés venus du ZIP des travaux remis.</summary>
    private bool FromMoodle()
    {
        if (Learners.Any(l => l.Participant is not null)) return true;
        Status = Text["Class.NoMoodle"];
        return false;
    }

    private async Task Write(string title, string name, string type, string pattern, Action<string> write, bool moodle = false)
    {
        if (moodle && !FromMoodle()) return;
        if (await _dialogs.SaveFileAsync(title.TrimEnd('…'), name, type, [pattern]) is not { } path) return;
        try
        {
            write(path);
            Status = Text.T($"Écrit : {path}", $"Written: {path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fail(ex.Message); }
    }
}
