using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SMADX.Services;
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

    public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined)
    {
        var picker = new ScenarioPickerWindow { DataContext = new ScenarioPickerViewModel(SmagxBuiltInLabs.Everything(), joined) };
        picker.Opened += (_, _) => picker.Select(pair: false, 0);
        return picker.ShowDialog<ScenarioChoice?>(owner);
    }

    public Task<UnsavedChoice> AskUnsavedAsync(string message)
    {
        var text = SmagxText.Instance;
        return ChoiceDialog.AskUnsavedAsync(owner, text.T("Travail non enregistré", "Unsaved work"), message,
            text.T("Enregistrer ma copie…", "Save my copy…"), text.T("Ne pas enregistrer", "Do not save"), text.T("Annuler", "Cancel"));
    }

    public async Task<bool> ConfirmAsync(string title, string message, string yes, string no) =>
        await ChoiceDialog.ShowAsync(owner, title, message, yes, no) == 0;

    public Task ShowMessageAsync(string title, string message) => ChoiceDialog.ShowAsync(owner, title, message, "OK");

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
