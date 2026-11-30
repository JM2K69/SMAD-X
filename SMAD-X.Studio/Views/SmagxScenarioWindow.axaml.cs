using Avalonia.Controls;
using Avalonia.Interactivity;
using SMADX.Studio.ViewModels;

namespace SMADX.Studio.Views
{
    /// <summary>« Nouvel exercice ou examen SMAG-X » : renvoie une copie du scénario choisi, en exercice ou en examen.</summary>
    public partial class SmagxScenarioWindow : Window
    {
        public SmagxScenarioWindow() => InitializeComponent();

        private void Create(object? sender, RoutedEventArgs e)
        {
            if (DataContext is SmagxScenarioPickerViewModel vm)
                Close(vm.Create());
        }

        private void Cancel(object? sender, RoutedEventArgs e) => Close(null);
    }
}
