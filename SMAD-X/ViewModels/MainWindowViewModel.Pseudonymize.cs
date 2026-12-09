using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using SMADX.Services;

namespace SMADX.ViewModels
{
    // Fichier > Pseudonymiser le domaine : l'export d'un vrai AD, avant d'en faire un exemple ou un exercice
    public partial class MainWindowViewModel
    {
        // Le menu se grise dès qu'un exercice ou un examen s'ouvre
        partial void OnIsLabModeChanged(bool value) => PseudonymizeDomainCommand.NotifyCanExecuteChanged();

        /// <summary>
        /// Remplace, après confirmation, les noms, descriptions et DN du domaine affiché par des pseudonymes (voir
        /// <see cref="DomainPseudonymizer"/>). Le domaine reste à enregistrer, sous un autre nom ; la pseudonymisation
        /// s'annule d'un seul coup. Jamais en mode exercice ni en examen : la copie de l'apprenant reste le domaine
        /// qu'il a travaillé.
        /// </summary>
        [RelayCommand(CanExecute = nameof(IsFreeMode))]
        private async Task PseudonymizeDomain()
        {
            if (RootObject == null || !IsFreeMode) return;
            if (!await _dialogs.ConfirmAsync(Loc["Dialog.Pseudonymize.Title"], Loc["Dialog.Pseudonymize.Confirm"],
                    Loc["Dialog.Pseudonymize.Accept"], Loc["Dialog.Pseudonymize.Cancel"]))
                return;

            var result = DomainPseudonymizer.Pseudonymize(CurrentDocument()!);
            Restore(JsonSerializer.Serialize(result.Document, ADDataService.SerializerOptions));
            RecordHistory();
            StatusMessage = string.Format(Loc["Status.Pseudonymized"], result.Renamed, result.Kept);
        }
    }
}
