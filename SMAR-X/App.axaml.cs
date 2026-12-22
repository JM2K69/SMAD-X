using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using SMADX.Services;
using SMARX.ViewModels;
using SMARX.Views;

namespace SMARX
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
            // Le bouton qui copie une commande parle la langue de l'interface
            SMADX.Controls.CopyButton.French = () => SmarxText.Instance.Culture == "fr-FR";
            // Textes de l'interface : une ressource par clé ({DynamicResource Tester.Who}), réécrite à chaque changement
            // de langue. Une liaison par indexeur ({Binding [Clé]}) ne se rafraîchirait pas : Avalonia 12 ignore la
            // notification « Item » quand l'indexeur est hérité d'une classe de base, ici celui du Localizer du socle.
            ApplyTexts();
            SmarxText.Instance.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SmarxText.CurrentCulture)) ApplyTexts();
            };
        }

        private void ApplyTexts()
        {
            var text = SmarxText.Instance;
            foreach (var key in text.KeysOf("fr-FR"))
                Resources[key] = text[key];
        }

        public override void OnFrameworkInitializationCompleted()
        {
            InstallGlobalExceptionHandlers();
            ScreenFit.Install();
            // Trace des examens : registre des ouvertures sur ce poste, autres fenêtres de SMAD-X, SMAR-X ou SMAG-X repérées
            SMADX.Services.Labs.ExamTrailRecorder.Configure("SMAR-X");
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var viewModel = new MainWindowViewModel();
                var window = new MainWindow { DataContext = viewModel };
                viewModel.Dialogs = window;
                desktop.MainWindow = window;
                ErrorReporter.ErrorRaised += error => Dispatcher.UIThread.Post(() => ShowError(window, error));
                // Mise à jour de la suite : vérifiée une fois la fenêtre ouverte, jamais proposée pendant un examen
                SMADX.Services.SuiteUpdates.Busy = () => viewModel.IsExam;
                window.Opened += (_, _) => SMADX.Services.SuiteUpdates.StartupCheck(window);
            }
            base.OnFrameworkInitializationCompleted();
        }

        /// <summary>
        /// Comme SMAD-X : une erreur imprévue est écrite dans le journal et montrée, au lieu de fermer SMAR-X avec le travail
        /// en cours ou de passer inaperçue.
        /// </summary>
        private static void InstallGlobalExceptionHandlers()
        {
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                ErrorReporter.Report("SMAR-X UI", e.Exception);
            };
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                ErrorReporter.Log("SMAR-X tâche", e.Exception);
                e.SetObserved();
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex) ErrorReporter.Log("SMAR-X fatal", ex);
            };
        }

        private static bool _showingError;

        /// <summary>Une seule boîte d'erreur à la fois ; les suivantes restent dans le journal.</summary>
        private static async void ShowError(Window owner, ReportedError error)
        {
            if (_showingError || !owner.IsVisible) return;
            _showingError = true;
            try
            {
                var text = SmarxText.Instance;
                await ChoiceDialog.ShowAsync(owner, text.T("Erreur inattendue", "Unexpected error"),
                    text.T($"{error.Message}\n\nVotre travail est toujours là : enregistrez-le. Le détail est dans le journal : {error.LogFile}",
                           $"{error.Message}\n\nYour work is still there: save it. The details are in the log: {error.LogFile}"), "OK");
            }
            catch (Exception ex)
            {
                // Montrer une erreur ne doit pas en lever une autre
                ErrorReporter.Log("SMAR-X erreur", ex);
            }
            finally
            {
                _showingError = false;
            }
        }
    }
}
