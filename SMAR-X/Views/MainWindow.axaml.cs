using System;
using System.IO;
using Avalonia.Controls;
using SMARX.Services;
using SMARX.Services.Labs;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SMADX.Services;
using SMARX.Models;
using SMARX.ViewModels;

namespace SMARX.Views
{
    public partial class MainWindow : Window
    {
        private static readonly FilePickerFileType SmarxFiles = new("SMAR-X") { Patterns = ["*" + SmarxDocument.FileExtension] };
        private static readonly FilePickerFileType LabFiles = new(SmarxText.Instance.T("Exercice SMAR-X", "SMAR-X lab")) { Patterns = ["*" + SmarxLab.FileExtension] };
        private SmarxLabWindow? _labWindow;

        public MainWindow()
        {
            InitializeComponent();
        }

        private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

        private async void OnOpen(object? sender, RoutedEventArgs e)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [SmarxFiles], AllowMultiple = false });
            if (files.Count == 0 || ViewModel == null) return;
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

        private async void OnSave(object? sender, RoutedEventArgs e)
        {
            if (ViewModel is not { } vm) return;
            await DocumentWriter.SaveAsync(this,
                new FilePickerSaveOptions { FileTypeChoices = [SmarxFiles], SuggestedFileName = vm.SuggestedFileName },
                () => vm.ToDocument().Serialize(),
                SmarxText.Instance.T("Votre travail n'est pas enregistré.", "Your work is not saved."));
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
                foreach (var lab in ViewModel.BuiltInLabs)
                {
                    var item = new MenuItem { Header = lab.Title.Resolve(text.Culture) };
                    item.Click += (_, _) => OpenLab(lab);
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
                leave.Click += (_, _) =>
                {
                    _labWindow?.Close();
                    ViewModel.LeaveLabCommand.Execute(null);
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
                var lab = SmarxLabService.Parse(await reader.ReadToEndAsync());
                // L'exemplaire du formateur d'un examen contient le corrigé ou les vérifications : on distribue le sujet
                if (lab.IsTrainerCopy || lab.ChecksExposed)
                {
                    await ChoiceDialog.ShowAsync(this, text["Lab.TrainerCopy.Title"], text["Lab.TrainerCopy"], "OK");
                    return;
                }
                OpenLab(lab);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                await ChoiceDialog.ShowAsync(this, text["Lab.OpenFile"], ex.Message, "OK");
            }
        }

        private void OpenLab(SmarxLab lab)
        {
            if (ViewModel == null || !ViewModel.OpenLab(lab)) return;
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
