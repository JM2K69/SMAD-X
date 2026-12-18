using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMAEX.Evaluation;
using SMAEX.PowerShell;
using SMAEX.Snapshots;

namespace SMAEX.App.ViewModels;

/// <summary>Les fenêtres de choix de fichier et de dossier ; les tests les remplacent.</summary>
public interface IDialogs
{
    Task<string?> OpenFileAsync(string title, string typeName, string[] patterns);
    Task<string?> SaveFileAsync(string title, string suggestedName, string typeName, string[] patterns);
    Task<string?> PickFolderAsync(string title);
}

/// <summary>
/// La fenêtre de SMAE-X : deux instantanés, leurs différences à cocher (avec des points), et l'évaluation qui en sort :
/// enregistrée pour la rouvrir, ou écrite en tests Pester à lancer sur la VM de chaque apprenant.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IDialogs _dialogs;
    private readonly Func<DateTime> _clock;
    private List<SubjectRow> _subjects = [];

    public MainWindowViewModel(IDialogs dialogs, Func<DateTime>? clock = null)
    {
        _dialogs = dialogs;
        _clock = clock ?? (() => DateTime.Now);
        Filters.Add(new AreaFilter(null));
        _selectedFilter = Filters[0];
        Relabel();
    }

    public SmaexText Text => SmaexText.Instance;
    private bool French => Text.French;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(InitialText), nameof(HasComparison), nameof(ShowEmpty))]
    private Snapshot? _initial;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(FinalText), nameof(HasComparison), nameof(ShowEmpty))]
    private Snapshot? _final;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private AreaFilter? _selectedFilter;
    [ObservableProperty] private string? _status;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasOutputFolder))] private string? _outputFolder;
    [ObservableProperty] private ObservableCollection<object> _rows = [];

    public ObservableCollection<AreaFilter> Filters { get; } = [];
    public ObservableCollection<string> Warnings { get; } = [];

    public bool HasComparison => Initial is not null && Final is not null;
    public bool ShowEmpty => !HasComparison;
    public bool NoDifference => HasComparison && _subjects.Count == 0;
    public bool HasWarnings => Warnings.Count > 0;
    public bool HasOutputFolder => OutputFolder is not null;

    public string InitialText => Describe(Initial);
    public string FinalText => Describe(Final);

    private IEnumerable<PropertyRow> AllProperties => _subjects.SelectMany(s => s.Properties);

    public int CheckedCount => AllProperties.Count(p => p.IsChecked);
    public double TotalPoints => AllProperties.Where(p => p.IsChecked).Sum(p => (double)(p.Points ?? 0));

    public string Summary => Text.T(
        $"{CheckedCount} vérification{(CheckedCount > 1 ? "s" : "")} · {TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} point{(TotalPoints > 1 ? "s" : "")}",
        $"{CheckedCount} check{(CheckedCount > 1 ? "s" : "")} · {TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} point{(TotalPoints > 1 ? "s" : "")}");

    public bool CanGenerate => HasComparison && CheckedCount > 0;

    private string Describe(Snapshot? s)
    {
        if (s is null) return Text["Snap.None"];
        var areas = string.Join(", ", s.AreasCollected.Select(a => FactText.AreaShort(a, French)));
        var facts = s.Facts.Count.ToString("N0", Text.CurrentCulture);
        var domain = string.IsNullOrEmpty(s.Domain) ? "" : $" · {s.Domain}";
        return Text.T($"{s.CollectedOn} · {s.CollectedAt}{domain} · {facts} faits · {areas}",
            $"{s.CollectedOn} · {s.CollectedAt}{domain} · {facts} facts · {areas}");
    }

    // ─── Instantanés ─────────────────────────────────────────────────────

    [RelayCommand]
    private Task ChooseInitial() => ChooseSnapshot(initial: true);

    [RelayCommand]
    private Task ChooseFinal() => ChooseSnapshot(initial: false);

    private async Task ChooseSnapshot(bool initial)
    {
        var path = await _dialogs.OpenFileAsync(Text[initial ? "Dialog.Initial" : "Dialog.Final"], Text["FileType.Snapshot"], ["*.smae-x.json", "*.json"]);
        if (path is null) return;
        try
        {
            var snapshot = Snapshot.Load(path);
            if (initial) Initial = snapshot; else Final = snapshot;
            Status = null;
            Compare(null);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Status = Text.T($"« {Path.GetFileName(path)} » n'est pas un instantané SMAE-X lisible : {ex.Message}",
                $"“{Path.GetFileName(path)}” is not a readable SMAE-X snapshot: {ex.Message}");
        }
    }

    /// <summary>Compare les deux instantanés ; les vérifications d'une évaluation rouverte remplacent les cases cochées d'avance.</summary>
    internal void Compare(IReadOnlyList<EvalCheck>? checks)
    {
        RefreshWarnings();
        if (Initial is null || Final is null)
        {
            _subjects = [];
            Refresh();
            return;
        }

        _subjects = SnapshotDiff.Compare(Initial, Final).Select(c => new SubjectRow(c)).ToList();
        var restored = checks?.ToDictionary(c => c.Key);
        foreach (var subject in _subjects)
        {
            foreach (var p in subject.Properties)
            {
                if (restored is null) p.IsChecked = EvalDefaults.IsChecked(subject.Change, p.Change);
                else if (restored.TryGetValue(p.Key, out var check))
                {
                    p.IsChecked = true;
                    p.Points = (decimal)check.Points;
                }
                p.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(PropertyRow.IsChecked) or nameof(PropertyRow.Points)) CountsChanged();
                };
            }
        }
        Filters.Clear();
        Filters.Add(new AreaFilter(null));
        foreach (var area in Areas.All.Where(a => _subjects.Any(s => s.Change.Area == a)))
            Filters.Add(new AreaFilter(area));
        SelectedFilter = Filters[0];
        Relabel();
        Refresh();
        OutputFolder = null;
    }

    /// <summary>Les avertissements des deux relevés, dans la langue de l'interface.</summary>
    private void RefreshWarnings()
    {
        Warnings.Clear();
        foreach (var w in (Initial?.Warnings ?? []).Select(w => Text.T("Initial : ", "Initial: ") + FactText.Warning(w, French))
                     .Concat((Final?.Warnings ?? []).Select(w => Text.T("Final : ", "Final: ") + FactText.Warning(w, French))))
            Warnings.Add(w);
        OnPropertyChanged(nameof(HasWarnings));
    }

    private void CountsChanged()
    {
        OnPropertyChanged(nameof(CheckedCount));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanGenerate));
    }

    partial void OnSearchChanged(string value) => Refresh();

    partial void OnSelectedFilterChanged(AreaFilter? value) => Refresh();

    /// <summary>Les lignes affichées : les sujets du domaine choisi qui contiennent le texte cherché, chacun suivi de ses propriétés.</summary>
    private void Refresh()
    {
        var area = SelectedFilter?.Area;
        var search = Search.Trim();
        var rows = new List<object>();
        foreach (var s in _subjects.Where(s => (area is null || s.Change.Area == area) && s.Matches(search)))
        {
            rows.Add(s);
            rows.AddRange(s.Properties);
        }
        Rows = new ObservableCollection<object>(rows);
        OnPropertyChanged(nameof(NoDifference));
        CountsChanged();
    }

    private void Relabel()
    {
        foreach (var s in _subjects) s.Relabel(French);
        foreach (var f in Filters)
        {
            var count = f.Area is null ? _subjects.Count : _subjects.Count(s => s.Change.Area == f.Area);
            var name = f.Area is null ? Text["Filter.All"] : FactText.AreaShort(f.Area, French);
            f.Label = _subjects.Count == 0 ? name : $"{name} ({count})";
        }
        OnPropertyChanged(nameof(InitialText));
        OnPropertyChanged(nameof(FinalText));
        CountsChanged();
    }

    [RelayCommand]
    private void CheckShown() => SetShown(true);

    [RelayCommand]
    private void UncheckShown() => SetShown(false);

    private void SetShown(bool value)
    {
        foreach (var p in Rows.OfType<PropertyRow>()) p.IsChecked = value;
    }

    // ─── Évaluation ──────────────────────────────────────────────────────

    /// <summary>L'évaluation telle que cochée : les instantanés, et une vérification par propriété cochée.</summary>
    public EvaluationProject BuildProject() => new()
    {
        Title = string.IsNullOrWhiteSpace(Title) ? Text.T("Évaluation", "Evaluation") : Title.Trim(),
        Language = French ? "fr" : "en",
        Initial = Initial ?? new Snapshot(),
        Final = Final ?? new Snapshot(),
        Checks = _subjects.SelectMany(s => s.Properties.Where(p => p.IsChecked)
            .Select(p => EvalDefaults.CheckFor(s.Change, p.Change, (double)(p.Points ?? 0)))).ToList(),
    };

    [RelayCommand]
    private async Task OpenEvaluation()
    {
        var path = await _dialogs.OpenFileAsync(Text["Button.OpenEval"].TrimEnd('…'), Text["FileType.Eval"], ["*" + EvaluationProject.Extension]);
        if (path is null) return;
        try
        {
            var project = EvaluationProject.Load(path);
            Title = project.Title;
            Initial = project.Initial;
            Final = project.Final;
            Compare(project.Checks);
            Status = null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Status = Text.T($"« {Path.GetFileName(path)} » n'est pas une évaluation SMAE-X lisible : {ex.Message}",
                $"“{Path.GetFileName(path)}” is not a readable SMAE-X evaluation: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SaveEvaluation()
    {
        if (!HasComparison) return;
        var project = BuildProject();
        var path = await _dialogs.SaveFileAsync(Text["Button.SaveEval"].TrimEnd('…'), EvaluationPackage.ProjectFileName(project),
            Text["FileType.Eval"], ["*" + EvaluationProject.Extension]);
        if (path is null) return;
        project.Save(path);
        Status = Text.T($"Évaluation enregistrée : {path}", $"Evaluation saved: {path}");
    }

    [RelayCommand]
    private async Task Generate()
    {
        if (!CanGenerate) return;
        var parent = await _dialogs.PickFolderAsync(Text["Dialog.Folder"]);
        if (parent is null) return;
        var project = BuildProject();
        var now = _clock();
        var folder = EvaluationPackage.FreeFolder(Path.Combine(parent, EvaluationPackage.FolderName(project, now)));
        EvaluationPackage.Write(project, folder, now);
        OutputFolder = folder;
        Status = Text.T($"Correction écrite dans {folder} : {project.Checks.Count} vérifications, {project.TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} points.",
            $"Grading written to {folder}: {project.Checks.Count} checks, {project.TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} points.");
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (OutputFolder is null || !Directory.Exists(OutputFolder)) return;
        try { Process.Start(new ProcessStartInfo(OutputFolder) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    [RelayCommand]
    private async Task SaveCollector()
    {
        var name = SmaexScripts.CollectorFileName(French);
        var path = await _dialogs.SaveFileAsync(Text["Button.Collector"].TrimEnd('…'), name, Text["FileType.Script"], ["*.ps1"]);
        if (path is null) return;
        // UTF-8 avec BOM : Windows PowerShell 5.1 lit alors bien les accents
        File.WriteAllText(path, SmaexScripts.Collector(French).Replace("\n", "\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Status = Text.T($"Script de collecte enregistré : {path}", $"Collection script saved: {path}");
    }

    [RelayCommand]
    private void ToggleLanguage()
    {
        Text.SetLanguage(French ? "en-US" : "fr-FR");
        Relabel();
        RefreshWarnings();
    }
}
