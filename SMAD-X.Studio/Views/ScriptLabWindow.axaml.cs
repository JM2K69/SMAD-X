using Avalonia.Controls;
using Avalonia.Interactivity;
using SMADX.Models;
using SMADX.Studio.ViewModels;

namespace SMADX.Studio.Views
{
    /// <summary>« Exercice de script PowerShell » : créer l'exercice, essayer son corrigé, écrire ses deux dossiers.</summary>
    public partial class ScriptLabWindow : Window
    {
        private bool _closeConfirmed;

        public ScriptLabWindow()
        {
            InitializeComponent();
            Closing += OnClosing;
        }

        /// <summary>Ouvre la fenêtre sur Studio ; l'exercice ouvert, s'il y en a un, peut prêter son domaine.</summary>
        public static void Open(Window owner, LabDefinition? openLab)
        {
            var window = new ScriptLabWindow();
            window.DataContext = new ScriptLabViewModel(new StudioDialogs(window), openLab);
            window.ShowDialog(owner);
        }

        /// <summary>Entrée dans le nom ajoute l'objet, et le curseur reste là pour le suivant.</summary>
        private void AddOnEnter(object? sender, Avalonia.Input.KeyEventArgs e)
        {
            if (e.Key != Avalonia.Input.Key.Enter || DataContext is not ScriptLabViewModel vm) return;
            vm.AddObjectCommand.Execute(null);
            e.Handled = true;
        }

        private void CloseWindow(object? sender, RoutedEventArgs e) => Close();

        private async void OnClosing(object? sender, WindowClosingEventArgs e)
        {
            if (_closeConfirmed || DataContext is not ScriptLabViewModel { HasChanges: true } vm) return;
            e.Cancel = true;
            if (!await vm.ConfirmCloseAsync()) return;
            _closeConfirmed = true;
            Close();
        }
    }
}
