using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SMADX.Services;
using SMAEX.App.ViewModels;
using SMAEX.Evaluation;

namespace SMAEX.App.Views;

public sealed class WindowDialogs(Window owner) : IDialogs
{
    public async Task<string?> OpenFileAsync(string title, string typeName, string[] patterns)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(typeName) { Patterns = patterns }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<IReadOnlyList<string>> OpenFilesAsync(string title, string typeName, string[] patterns)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter = [new FilePickerFileType(typeName) { Patterns = patterns }],
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public Task ShowClassAsync(EvaluationProject project, Func<IDialogs, Task<SaveOutcome>> save)
    {
        var window = new ClassWindow();
        window.DataContext = new ClassViewModel(project, new WindowDialogs(window), save);
        return window.ShowDialog(owner);
    }

    public Task<UnsavedChoice> AskUnsavedAsync(string message)
    {
        var text = SmaexText.Instance;
        return ChoiceDialog.AskUnsavedAsync(owner, text["Unsaved.Title"], message, text["Unsaved.Save"], text["Unsaved.Discard"], text["Unsaved.Cancel"]);
    }

    public Task ShowFaultsAsync()
    {
#if SMAX_PRIVATE
        var window = new FaultsWindow();
        window.DataContext = new FaultsViewModel(new WindowDialogs(window));
        return window.ShowDialog(owner);
#else
        return Task.CompletedTask;
#endif
    }

    public async Task<string?> SaveFileAsync(string title, string suggestedName, string typeName, string[] patterns)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = patterns }],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
