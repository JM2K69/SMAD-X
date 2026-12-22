using CommunityToolkit.Mvvm.ComponentModel;

namespace SMARX.ViewModels
{
    /// <summary>
    /// Les commandes équivalentes (chmod, icacls, PowerShell…) que SMAR-X écrit à partir des cases cochées : montrées
    /// partout, sauf pendant un examen dont le formateur ne les a pas autorisées. Elles répondraient à la place de
    /// l'apprenant. L'aide-mémoire reste ouvert : il donne la syntaxe, pas la réponse.
    /// </summary>
    public sealed partial class CommandVisibility : ObservableObject
    {
        public static CommandVisibility Instance { get; } = new();

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Hidden))]
        private bool _shown = true;

        public bool Hidden => !Shown;
    }
}
