using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using SMARX.Services;
using SMARX.Services.Labs;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SMADX.Services;
using SMARX.Models;
using SMARX.ViewModels;

namespace SMARX.Views
{
    public partial class MainWindow : Window, ISmarxDialogs
    {
        private static readonly FilePickerFileType SmarxFiles = new("SMAR-X") { Patterns = ["*" + SmarxDocument.FileExtension] };
        private static readonly FilePickerFileType LabFiles = new(SmarxText.Instance.T("Exercice ou copie SMAR-X", "SMAR-X lab or copy")) { Patterns = ["*" + SmarxLab.FileExtension, "*" + SmarxSubmission.FileExtension] };
        private SmarxLabWindow? _labWindow;
        private readonly DispatcherTimer _autoSave = new() { Interval = TimeSpan.FromMinutes(1) };
        private bool _closeConfirmed;

        public MainWindow()
        {
            InitializeComponent();
            Closing += OnClosing;
            _autoSave.Tick += (_, _) => ViewModel?.AutoSave();
            Opened += (_, _) => _autoSave.Start();
            Closed += (_, _) => _autoSave.Stop();
        }

        /// <summary>Fermeture : une copie de secours de l'exercice d'abord, puis la question s'il reste du travail non enregistré.</summary>
        private async void OnClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_closeConfirmed || ViewModel is not { HasUnsavedWork: true } vm) return;
            e.Cancel = true;
            vm.AutoSave();
            if (!await vm.ConfirmDiscardAsync()) return;
            _closeConfirmed = true;
            Close();
        }

        // ─── Les questions du modèle de vue ──────────────────────────────────────

        // Au-dessus de la fenêtre de l'exercice quand elle est devant : la question ne doit pas s'ouvrir derrière
        private Window Front => _labWindow is { IsActive: true } lab ? lab : this;

        public Task<UnsavedChoice> AskUnsavedAsync(string message)
        {
            var text = SmarxText.Instance;
            return ChoiceDialog.AskUnsavedAsync(Front, text.T("Travail non enregistré", "Unsaved work"), message,
                text.T("Enregistrer…", "Save…"), text.T("Ne pas enregistrer", "Do not save"), text.T("Annuler", "Cancel"));
        }

        public async Task<bool> ConfirmAsync(string title, string message, string yes, string no) =>
            await ChoiceDialog.ShowAsync(Front, title, message, yes, no) == 0;

        public Task ShowMessageAsync(string title, string message) => ChoiceDialog.ShowAsync(Front, title, message, "OK");

        /// <summary>La copie de l'exercice en cours, ou les serveurs en mode libre. Sans nom, la fenêtre de l'exercice le demande.</summary>
        public async Task<bool> SaveWorkAsync()
        {
            if (ViewModel is not { } vm) return false;
            if (vm.Lab == null) return await SaveServersAsync();
            ShowLabWindow();
            if (vm.Lab.HasStudentName) return await _labWindow!.SaveCopyAsync();
            await ShowMessageAsync(SmarxText.Instance["Lab.Save"], SmarxText.Instance["Lab.NeedName"]);
            return false;
        }

        private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

        private async void OnOpen(object? sender, RoutedEventArgs e)
        {
            if (ViewModel == null || !await ViewModel.ConfirmDiscardAsync()) return;
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [SmarxFiles], AllowMultiple = false });
            if (files.Count == 0) return;
            try
            {
                await using var stream = await files[0].OpenReadAsync();
                using var reader = new StreamReader(stream);
                ViewModel.Load(SmarxDocument.Parse(await reader.ReadToEndAsync()));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or FormatException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Ouverture", ex);
                var text = SmarxText.Instance;
                await ChoiceDialog.ShowAsync(this, text.T("Ouverture impossible", "Could not open"),
                    text.T($"« {files[0].Name} » n'a pas pu être ouvert : {ex.Message}", $"\"{files[0].Name}\" could not be opened: {ex.Message}"), "OK");
            }
        }

        private async void OnSave(object? sender, RoutedEventArgs e) => await SaveServersAsync();

        private async Task<bool> SaveServersAsync()
        {
            if (ViewModel is not { } vm) return false;
            var name = await DocumentWriter.SaveAsync(this,
                new FilePickerSaveOptions { FileTypeChoices = [SmarxFiles], SuggestedFileName = vm.SuggestedFileName },
                () => vm.ToDocument().Serialize(),
                SmarxText.Instance.T("Votre travail n'est pas enregistré.", "Your work is not saved."));
            // En exercice, c'est la copie qui met le travail à l'abri, pas ce fichier
            if (name != null && vm.IsFreeMode) vm.MarkSaved();
            return name != null;
        }

        private void OnToggleTheme(object? sender, RoutedEventArgs e) => ThemeService.Instance.ToggleTheme();

        /// <summary>
        /// Le menu des exercices : ceux fournis, un fichier d'exercice, quitter l'exercice en cours. Pendant un examen,
        /// seulement « Afficher l'exercice en cours » : l'examen se termine en enregistrant sa copie.
        /// </summary>
        private void OnLabs(object? sender, RoutedEventArgs e)
        {
            if (sender is not Button button || ViewModel == null) return;
            var text = SmarxText.Instance;
            var flyout = new MenuFlyout();
            if (ViewModel.IsExam)
                flyout.Items.Add(new MenuItem { Header = text["Lab.ExamInProgress"], IsEnabled = false });
            else
            {
                SMARX.Models.SmarxSystem? group = null;
                foreach (var lab in ViewModel.BuiltInLabs)
                {
                    // Un titre par système, puis chaque exercice avec son niveau et sa durée
                    var system = lab.Start.Windows.Count > 0 ? SMARX.Models.SmarxSystem.Windows : SMARX.Models.SmarxSystem.Linux;
                    if (system != group)
                        flyout.Items.Add(new MenuItem { Header = system.ToString(), IsEnabled = false });
                    group = system;
                    var item = new MenuItem { Header = $"{lab.Title.Resolve(text.Culture)}  ·  {SmarxLabViewModel.Level(lab)}, {lab.DurationMinutes} min" };
                    item.Click += async (_, _) => await OpenLab(lab);
                    flyout.Items.Add(item);
                }
                flyout.Items.Add(new Separator());
                var open = new MenuItem { Header = text["Lab.OpenFile"] };
                open.Click += OnOpenLabFile;
                flyout.Items.Add(open);
            }
            if (ViewModel.HasLab)
            {
                var show = new MenuItem { Header = text["Lab.Show"] };
                show.Click += (_, _) => ShowLabWindow();
                flyout.Items.Add(show);
            }
            if (ViewModel.CanLeaveLab)
            {
                var leave = new MenuItem { Header = text["Lab.Leave"] };
                leave.Click += async (_, _) =>
                {
                    await ViewModel.LeaveLabCommand.ExecuteAsync(null);
                    if (!ViewModel.HasLab) _labWindow?.Close();
                };
                flyout.Items.Add(leave);
            }
            flyout.ShowAt(button);
        }

        private async void OnOpenLabFile(object? sender, RoutedEventArgs e)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [LabFiles], AllowMultiple = false });
            if (files.Count == 0) return;
            var text = SmarxText.Instance;
            try
            {
                await using var stream = await files[0].OpenReadAsync();
                using var reader = new StreamReader(stream);
                var json = await reader.ReadToEndAsync();
                if (files[0].Name.EndsWith(SmarxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase))
                {
                    if (ViewModel != null && await ViewModel.ResumeAsync(SmarxLabService.ParseSubmission(json))) NewLabWindow();
                    return;
                }
                var lab = SmarxLabService.Parse(json);
                // L'exemplaire du formateur d'un examen contient le corrigé ou les vérifications : on distribue le sujet
                if (lab.IsTrainerCopy || lab.ChecksExposed)
                {
                    await ChoiceDialog.ShowAsync(this, text["Lab.TrainerCopy.Title"], text["Lab.TrainerCopy"], "OK");
                    return;
                }
                await OpenLab(lab);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                await ChoiceDialog.ShowAsync(this, text["Lab.OpenFile"], ex.Message, "OK");
            }
        }

        private async Task OpenLab(SmarxLab lab)
        {
            if (ViewModel != null && await ViewModel.OpenLabAsync(lab)) NewLabWindow();
        }

        private void NewLabWindow()
        {
            _labWindow?.Close();
            _labWindow = null;
            ShowLabWindow();
        }

        private void ShowLabWindow()
        {
            if (ViewModel?.Lab == null) return;
            if (_labWindow == null)
            {
                _labWindow = new SmarxLabWindow { DataContext = ViewModel.Lab };
                _labWindow.Closed += (_, _) => _labWindow = null;
                _labWindow.Show(this);
            }
            else
                _labWindow.Activate();
        }

        private void OnGlossary(object? sender, RoutedEventArgs e) => GlossaryWindow.Show(this, ViewModel?.IsWindows == true ? 0 : 1);
    }
}
