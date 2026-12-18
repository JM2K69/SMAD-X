using Avalonia.Controls;
using Avalonia.Interactivity;
using SMADX.Services;

namespace SMAEX.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnToggleTheme(object? sender, RoutedEventArgs e) => ThemeService.Instance.ToggleTheme();
}
