using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Views;

/// <summary>Le parcours des scénarios : rend le scénario choisi et où il se joue, ou null.</summary>
public partial class ScenarioPickerWindow : Window
{
    public ScenarioPickerWindow() => InitializeComponent();

    private ScenarioPickerViewModel? Vm => DataContext as ScenarioPickerViewModel;

    /// <summary>Choisit un scénario du parcours : seul (<paramref name="pair"/> faux) ou à deux, par sa place dans la liste.</summary>
    public void Select(bool pair, int index) => (pair ? PairList : SoloList).SelectedIndex = index;

    /// <summary>Choisit une étape du parcours de certification.</summary>
    public void SelectCertification(int index) => CertificationList.SelectedIndex = index;

    // Une seule sélection pour toutes les listes (seul, à deux, certification, fichiers)
    private void OnSelect(object? sender, SelectionChangedEventArgs e)
    {
        if (Vm is null || sender is not ListBox { SelectedItem: ScenarioCard card } list) return;
        Vm.Selected = card;
        foreach (var other in new[] { SoloList, PairList, CertificationList, FileList }.Where(l => l != list))
            other.SelectedItem = null;
    }

    // Un sujet distribué par le formateur : il rejoint la liste « Fichiers » et se joue comme les autres
    private async void OnOpenFile(object? sender, RoutedEventArgs e)
    {
        if (Vm is null) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(SmagxText.Instance["Scenario.FileType"]) { Patterns = ["*" + SmagxLab.FileExtension, "*" + SmagxSubmission.FileExtension] }]
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            var json = await reader.ReadToEndAsync();
            // Une copie enregistrée : elle se reprend tout de suite
            if (files[0].Name.EndsWith(SmagxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase))
            {
                var copy = SmagxLabService.ParseSubmission(json);
                Close(new ScenarioChoice(copy.Lab, ScenarioMode.Here, copy));
                return;
            }
            if (Vm.AddFile(SmagxLabService.Parse(json)) is { } card)
                FileList.SelectedItem = card;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            Vm.FileError = ex.Message;
        }
    }

    private void Choose(ScenarioMode mode)
    {
        if (Vm?.Selected is { } card) Close(new ScenarioChoice(card.Lab, mode));
    }

    private void OnHere(object? sender, RoutedEventArgs e) => Choose(ScenarioMode.Here);
    private void OnServe(object? sender, RoutedEventArgs e) => Choose(ScenarioMode.Serve);
    private void OnJoin(object? sender, RoutedEventArgs e) => Choose(ScenarioMode.Join);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
