using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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
            // Trace des examens : registre des ouvertures sur ce poste, autres fenêtres de SMAD-X, SMAR-X ou SMAG-X repérées
            SMADX.Services.Labs.ExamTrailRecorder.Configure("SMAR-X");
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var viewModel = new MainWindowViewModel();
                var window = new MainWindow { DataContext = viewModel };
                desktop.MainWindow = window;
                // Mise à jour de la suite : vérifiée une fois la fenêtre ouverte, jamais proposée pendant un examen
                SMADX.Services.SuiteUpdates.Busy = () => viewModel.IsExam;
                window.Opened += (_, _) => SMADX.Services.SuiteUpdates.StartupCheck(window);
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
