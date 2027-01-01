using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SMADX.Services;
using SMAEX.App.ViewModels;

namespace SMAEX.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private bool _closeConfirmed;

    /// <summary>Ce qui n'est pas enregistré se demande avant de fermer.</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || e.Cancel || DataContext is not MainWindowViewModel { HasChanges: true } vm) return;
        // La réponse vient plus tard : on retient la fermeture, puis on la refait
        e.Cancel = true;
        if (!await vm.ConfirmCloseAsync()) return;
        _closeConfirmed = true;
        Close();
    }

    /// <summary>Écrire dans le titre d'une question la choisit : le clic, pris par la zone de texte, n'atteint pas la liste.</summary>
    private void OnQuestionFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is StyledElement { DataContext: QuestionRow question } && DataContext is MainWindowViewModel vm)
            vm.CurrentQuestion = question;
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ThemeService.Instance.ToggleTheme();
}
