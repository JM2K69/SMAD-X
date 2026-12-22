using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SMADX.Services;
using SMAGX.ViewModels;

namespace SMAGX.Views;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _autoSave = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _closeConfirmed;

    /// <summary>Fermeture : une copie de secours du scénario d'abord, puis la question s'il reste du travail non enregistré.</summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || DataContext is not MainWindowViewModel { HasUnsavedWork: true } vm) return;
        e.Cancel = true;
        vm.AutoSave();
        if (!await vm.ConfirmDiscardAsync()) return;
        _closeConfirmed = true;
        Close();
    }

    public MainWindow()
    {
        InitializeComponent();
        // Au premier lancement, l'élève choisit son identité avant de commencer
        Opened += async (_, _) =>
        {
            if (DataContext is MainWindowViewModel { HasIdentity: false } vm) await vm.AskIdentityAsync();
        };
        Closing += OnClosing;
        _autoSave.Tick += (_, _) => (DataContext as MainWindowViewModel)?.AutoSave();
        Opened += (_, _) => _autoSave.Start();
        Closed += (_, _) => _autoSave.Stop();
        // Le serveur de la forge s'arrête avec la fenêtre
        Closed += (_, _) => (DataContext as MainWindowViewModel)?.Dispose();
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ThemeService.Instance.ToggleTheme();
}
