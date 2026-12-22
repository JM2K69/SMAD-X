using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMAEX.Evaluation;
using SMAEX.Faults;

namespace SMAEX.App.ViewModels;

/// <summary>Une panne du catalogue, à cocher : ce que lit l'apprenant, et la réparation.</summary>
public sealed partial class FaultRow(Fault fault, Action changed) : ObservableObject
{
    public Fault Fault { get; } = fault;
    [ObservableProperty] private bool _isChecked = true;
    partial void OnIsCheckedChanged(bool value) => changed();

    public string Title => Fault.TitleIn(SmaexText.Instance.French);
    public string Ticket => Fault.TicketIn(SmaexText.Instance.French);
    public string Repair => Fault.RepairIn(SmaexText.Instance.French);
}

public sealed record DrawLine(string Learner, string Faults);

/// <summary>
/// « Pannes » : une séance de gestion d'incidents. Les pannes au tirage, la classe, et le dossier qui en sort : un ticket
/// par apprenant, et pour l'enseignant le script qui met sa VM en panne et la correction Pester.
/// </summary>
public sealed partial class FaultsViewModel : ObservableObject
{
    private readonly IDialogs _dialogs;
    private readonly Func<DateTime> _clock;

    public FaultsViewModel(IDialogs dialogs, Func<DateTime>? clock = null, int? seed = null)
    {
        _dialogs = dialogs;
        _clock = clock ?? (() => DateTime.Now);
        _seed = seed ?? Random.Shared.Next(1, 10000);
        _title = Text["Faults.DefaultTitle"];
        Rows = FaultCatalog.All.Select(f => new FaultRow(f, Refresh)).ToList();
        Refresh();
    }

    public SmaexText Text => SmaexText.Instance;
    public IReadOnlyList<FaultRow> Rows { get; }

    [ObservableProperty] private string _title;
    [ObservableProperty] private string _learners = "";
    [ObservableProperty] private decimal? _perLearner = 2;
    [ObservableProperty] private decimal? _seed;
    [ObservableProperty] private IReadOnlyList<DrawLine> _draw = [];
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string? _status;
    [ObservableProperty] private bool _canWrite;
    [ObservableProperty] private string? _outputFolder;

    partial void OnLearnersChanged(string value) => Refresh();
    partial void OnPerLearnerChanged(decimal? value) => Refresh();
    partial void OnSeedChanged(decimal? value) => Refresh();

    public FaultSession Session() => new(
        string.IsNullOrWhiteSpace(Title) ? Text["Faults.DefaultTitle"] : Title.Trim(), Text.French,
        (Learners ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList(),
        Rows.Where(r => r.IsChecked).Select(r => r.Fault.Id).ToList(), (int)(PerLearner ?? 1), (int)(Seed ?? 1));

    private void Refresh()
    {
        if (Rows is null) return;
        var session = Session();
        var draw = session.Draw();
        Draw = draw.Select(d => new DrawLine(d.Learner, string.Join(", ", d.Faults.Select(f => f.TitleIn(Text.French))))).ToList();
        CanWrite = draw.Count > 0;
        var different = draw.Select(d => string.Join(",", d.Faults.Select(f => f.Id))).Distinct().Count();
        Summary = session.FaultIds.Count == 0 ? Text["Faults.NoFault"]
            : draw.Count == 0 ? Text["Faults.NoLearner"]
            : Text.T($"{draw.Count} apprenant(s), {different} tirage(s) différent(s), {draw[0].Faults.Count} panne(s) chacun",
                $"{draw.Count} learner(s), {different} different draw(s), {draw[0].Faults.Count} fault(s) each");
    }

    [RelayCommand]
    private async Task Write()
    {
        if (!CanWrite) return;
        if (await _dialogs.PickFolderAsync(Text["Faults.Folder"]) is not { } parent) return;
        var session = Session();
        var now = _clock();
        var folder = EvaluationPackage.FreeFolder(Path.Combine(parent, $"{(Text.French ? "pannes" : "faults")}-{EvaluationPackage.Slug(session.Title)}-{now:yyyyMMdd-HHmm}"));
        try
        {
            FaultPackage.Write(session, folder, now);
            OutputFolder = folder;
            Status = Text.T($"Écrit dans {folder}. Distribuez seulement « {FaultPackage.TicketsFolder(true)} ».", $"Written to {folder}. Hand out “{FaultPackage.TicketsFolder(false)}” only.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = Text.T($"Écriture impossible : {ex.Message}", $"Could not write: {ex.Message}");
        }
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (OutputFolder is null || !Directory.Exists(OutputFolder)) return;
        try { Process.Start(new ProcessStartInfo(OutputFolder) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
