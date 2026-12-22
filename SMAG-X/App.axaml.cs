using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SMADX.Services;
using SMAGX.ViewModels;
using SMAGX.Views;

namespace SMAGX;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SMADX.Controls.CopyButton.French = () => SmagxText.Instance.French;
        // Textes de l'interface : une ressource par clé, réécrite à chaque changement de langue (comme SMAR-X : une
        // liaison par indexeur hérité du Localizer ne se rafraîchirait pas sous Avalonia 12)
        ApplyTexts();
        SmagxText.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SmagxText.CurrentCulture)) ApplyTexts();
        };
    }

    private void ApplyTexts()
    {
        var text = SmagxText.Instance;
        foreach (var key in text.KeysOf("fr-FR"))
            Resources[key] = text[key];
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Comme SMAD-X : une erreur imprévue (une forge piégée, par exemple) est écrite dans le journal au lieu de fermer
        // SMAG-X avec le travail en cours
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            ErrorReporter.Log("SMAG-X UI", e.Exception);
            e.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            ErrorReporter.Log("SMAG-X tâche", e.Exception);
            e.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ErrorReporter.Log("SMAG-X fatal", ex);
        };
        ScreenFit.Install();
        // Trace des examens : registre des ouvertures sur ce poste, autres fenêtres de SMAD-X, SMAR-X ou SMAG-X repérées
        SMADX.Services.Labs.ExamTrailRecorder.Configure("SMAG-X");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(SmagxSettings.Load(), new WindowDialogs(window));
            window.DataContext = viewModel;
            desktop.MainWindow = window;
            // Mise à jour de la suite : vérifiée une fois la fenêtre ouverte, jamais proposée pendant un examen
            SuiteUpdates.Busy = () => viewModel.InExam;
            window.Opened += (_, _) => SuiteUpdates.StartupCheck(window);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
