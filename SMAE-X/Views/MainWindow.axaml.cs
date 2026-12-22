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

    /// <summary>Écrire dans le titre d'une question la choisit : le clic, pris par la zone de texte, n'atteint pas la liste.</summary>
    private void OnQuestionFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is StyledElement { DataContext: QuestionRow question } && DataContext is MainWindowViewModel vm)
            vm.CurrentQuestion = question;
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ThemeService.Instance.ToggleTheme();
}
