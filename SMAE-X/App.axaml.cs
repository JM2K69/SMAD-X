using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SMADX.Services;
using SMAEX.App.ViewModels;
using SMAEX.App.Views;

namespace SMAEX.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // Textes de l'interface : une ressource par clé, réécrite à chaque changement de langue (comme SMAG-X)
        ApplyTexts();
        SmaexText.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SmaexText.CurrentCulture)) ApplyTexts();
        };
    }

    private void ApplyTexts()
    {
        var text = SmaexText.Instance;
        foreach (var key in text.KeysOf("fr-FR"))
            Resources[key] = text[key];
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ScreenFit.Install();
        // Une erreur imprévue est écrite dans le journal, et montrée, au lieu de fermer SMAE-X avec les cases cochées
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            ErrorReporter.Log("SMAE-X UI", e.Exception);
            e.Handled = true;
            _ = ShowErrorAsync(e.Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ErrorReporter.Log("SMAE-X tâche", e.Exception);
            e.SetObserved();
        };
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            window.DataContext = new MainWindowViewModel(new WindowDialogs(window));
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    private bool _showingError;

    /// <summary>Une seule boîte à la fois : une erreur qui se répète (au dessin, par exemple) ne les empile pas.</summary>
    private async Task ShowErrorAsync(Exception error)
    {
        if (_showingError || ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        var owner = desktop.Windows.LastOrDefault(w => w.IsActive) ?? desktop.Windows.LastOrDefault(w => w.IsVisible);
        if (owner is null) return;
        _showingError = true;
        try
        {
            var text = SmaexText.Instance;
            await ChoiceDialog.ShowAsync(owner, text["Error.Title"], UnexpectedError(error), "OK");
        }
        catch (Exception ex) { ErrorReporter.Log("SMAE-X UI", ex); }
        finally { _showingError = false; }
    }

    internal static string UnexpectedError(Exception error) => SmaexText.Instance.T(
        $"La dernière action n'est pas allée au bout : {error.Message}\n\nVotre travail est toujours ouvert : enregistrez l'évaluation. Le détail est dans {ErrorReporter.CurrentLogFile}",
        $"The last action did not finish: {error.Message}\n\nYour work is still open: save the evaluation. The details are in {ErrorReporter.CurrentLogFile}");
}
