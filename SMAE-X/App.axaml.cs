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
        // Une erreur imprévue est écrite dans le journal au lieu de fermer SMAE-X avec les cases cochées
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            ErrorReporter.Log("SMAE-X UI", e.Exception);
            e.Handled = true;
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
}
