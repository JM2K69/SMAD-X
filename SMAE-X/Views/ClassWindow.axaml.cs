using Avalonia.Controls;
using SMAEX.App.ViewModels;

namespace SMAEX.App.Views;

public partial class ClassWindow : Window
{
    public ClassWindow() => InitializeComponent();

    private bool _closeConfirmed;

    /// <summary>Ce qui n'est pas enregistré se demande avant de fermer.</summary>
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || e.Cancel || DataContext is not ClassViewModel { HasChanges: true } vm) return;
        // La réponse vient plus tard : on retient la fermeture, puis on la refait
        e.Cancel = true;
        if (!await vm.ConfirmCloseAsync()) return;
        _closeConfirmed = true;
        Close();
    }
}
