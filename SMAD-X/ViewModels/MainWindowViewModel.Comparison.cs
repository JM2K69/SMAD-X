using CommunityToolkit.Mvvm.Input;

namespace SMADX.ViewModels
{
    // Avant / après : point de référence et fenêtre de comparaison
    public partial class MainWindowViewModel
    {
        /// <summary>JSON du document au point de référence de la comparaison « avant / après ».</summary>
        private string? _baseline;

        /// <summary>Le point de référence est l'état du domaine à son ouverture.</summary>
        private void ResetBaseline() => _baseline = RootObject != null ? SerializeDocument() : null;

        /// <summary>Repose le point de référence sur l'état actuel, par exemple avant de commencer une correction.</summary>
        [RelayCommand(CanExecute = nameof(CanShowComparison))]
        private void MarkBaseline()
        {
            ResetBaseline();
            StatusMessage = Loc["Comparison.BaselineSet"];
        }

        [RelayCommand(CanExecute = nameof(CanShowComparison))]
        private void ShowComparison()
        {
            if (RootObject == null) return;
            RecordHistory();
            _dialogs.ShowComparison(new ComparisonViewModel(() => _baseline, () => RootObject));
        }

        /// <summary>Le domaine vient de changer : l'état a rejoint l'historique, ou en revient.</summary>
        public event System.Action? DomainChanged;

        /// <summary>Analyse > En PowerShell : les commandes de ce qui a été fait depuis le point de référence.</summary>
        [RelayCommand(CanExecute = nameof(CanShowPowerShell))]
        private void ShowPowerShell()
        {
            if (RootObject == null) return;
            RecordHistory();
            _dialogs.ShowPowerShell(new PowerShellViewModel(this, () => CanShowPowerShell ? _baseline : null, () => RootObject));
        }
    }
}
