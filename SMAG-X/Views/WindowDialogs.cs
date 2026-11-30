using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Views;

/// <summary>Les fenêtres que l'application ouvre au-dessus de la fenêtre principale.</summary>
public sealed class WindowDialogs(Window owner) : IDialogs
{
    public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) =>
        new IdentityWindow(current, takenLogins, another).ShowDialog<SmagxSettings?>(owner);

    public Task<string?> EditAsync(string text) =>
        new EditorWindow(text).ShowDialog<string?>(owner);

    public Task CollaborateAsync(MainWindowViewModel vm) =>
        new CollaborateWindow { DataContext = vm }.ShowDialog(owner);

    public Task ManageKeysAsync(KeysViewModel keys) =>
        new KeysWindow { DataContext = keys }.ShowDialog(owner);

    // Pas modale : on garde le dépôt distant sous les yeux pendant qu'on tape dans le terminal
    public Task ShowProjectAsync(ForgeProjectViewModel project)
    {
        var closed = new TaskCompletionSource();
        var window = new ForgeProjectWindow { DataContext = project };
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show(owner);
        return closed.Task;
    }

    public Task<(SmagxLab Lab, ScenarioMode Mode)?> ChooseScenarioAsync(bool joined)
    {
        var picker = new ScenarioPickerWindow { DataContext = new ScenarioPickerViewModel(SmagxBuiltInLabs.All(), joined) };
        picker.Opened += (_, _) => picker.Select(pair: false, 0);
        return picker.ShowDialog<(SmagxLab Lab, ScenarioMode Mode)?>(owner);
    }

    public Task<(string Name, string? Id)?> AskStudentAsync(string name) =>
        new CopyWindow(name).ShowDialog<(string Name, string? Id)?>(owner);

    public async Task<string?> SaveCopyFileAsync(string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedFileName = suggestedName,
            FileTypeChoices = [new FilePickerFileType(SmagxText.Instance["Copy.FileType"]) { Patterns = ["*" + SmagxSubmission.FileExtension] }]
        });
        return file?.TryGetLocalPath();
    }
}
