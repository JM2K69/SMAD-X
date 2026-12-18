using Avalonia.Controls;
using Avalonia.Interactivity;
using SMADX.Studio.ViewModels;

namespace SMADX.Studio.Views
{
    /// <summary>« Préparer un vrai domaine AD » : renvoie les exercices cochés, à réunir dans un même domaine.</summary>
    public partial class RealAdWindow : Window
    {
        public RealAdWindow() => InitializeComponent();

        private void Write(object? sender, RoutedEventArgs e)
        {
            if (DataContext is RealAdPickerViewModel { HasSelection: true } vm)
                Close(vm.Selected);
        }

        private void Cancel(object? sender, RoutedEventArgs e) => Close(null);
    }
}
