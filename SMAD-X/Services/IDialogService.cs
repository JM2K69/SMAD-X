using System.Threading.Tasks;
using SMADX.Models;
using SMADX.ViewModels;

namespace SMADX.Services
{
    /// <summary>Filtre d'un sélecteur de fichiers, ex. ("Fichier SMAD-X", "*.smad-x.json").</summary>
    public sealed record FileFilter(string Name, params string[] Patterns);

    /// <summary>Résultat de la boîte « Nouveau domaine » ; TierModel désigne un modèle de cloisonnement à appliquer.</summary>
    public sealed record NewDomainRequest(string DomainName, bool EnableTiering,
        WindowsServerVersion Version = WindowsServerProfile.DefaultVersion, string? TierModel = null);

    /// <summary>
    /// Fenêtres et sélecteurs de fichiers demandés par les ViewModels.
    /// Les ViewModels ne connaissent ainsi aucune vue Avalonia, et les tests
    /// peuvent fournir une implémentation qui répond sans afficher de fenêtre.
    /// </summary>
    public interface IDialogService
    {
        /// <summary>Chemin choisi, ou null si l'utilisateur annule.</summary>
        Task<string?> PickSaveFileAsync(string title, string suggestedFileName, string defaultExtension, params FileFilter[] filters);

        /// <summary>Chemin choisi, ou null si l'utilisateur annule.</summary>
        Task<string?> PickOpenFileAsync(string title, params FileFilter[] filters);

        /// <summary>Nom et options du domaine à créer, ou null si l'utilisateur annule.</summary>
        Task<NewDomainRequest?> ShowNewDomainAsync();

        /// <summary>Modèle de cloisonnement à appliquer au domaine affiché (identifiant), ou null si l'utilisateur annule.</summary>
        Task<string?> ShowTierModelAsync(string? current);

        Task ShowRelationsAsync(RelationsViewModel viewModel);

        /// <summary>Fenêtre non modale : l'utilisateur peut garder le graphe ouvert en travaillant.</summary>
        void ShowGraph(GraphViewModel viewModel);

        /// <summary>Fenêtre non modale : l'apprenant corrige dans la fenêtre principale puis relance l'audit.</summary>
        void ShowAudit(AuditViewModel viewModel);

        /// <summary>Fenêtre non modale : l'apprenant travaille dans la fenêtre principale et vérifie quand il veut.</summary>
        void ShowLab(LabViewModel viewModel);

        /// <summary>Fenêtre non modale « avant / après », actualisable pendant le travail.</summary>
        void ShowComparison(ComparisonViewModel viewModel);
        void ShowResultantPolicy(ResultantPolicyViewModel viewModel);

        /// <summary>Fenêtre non modale « En PowerShell », qui suit le travail.</summary>
        void ShowPowerShell(PowerShellViewModel viewModel);

        /// <summary>Fenêtre non modale « Simuler un cloisonnement ».</summary>
        void ShowTierImpact(TierImpactViewModel viewModel);

        /// <summary>Silos d'authentification du domaine (modale) ; true si l'on valide les modifications.</summary>
        Task<bool> ShowAuthenticationSilosAsync(AuthenticationSilosViewModel viewModel);

        /// <summary>Fenêtre non modale des chemins d'attaque vers le contrôle du domaine.</summary>
        void ShowAttackPaths(AttackPathsViewModel viewModel);

        Task ShowTierConfigurationAsync();

        Task ShowTimelineAsync();

        /// <summary>
        /// Fenêtre non modale des délégations du domaine affiché (<paramref name="getRoot"/>, relu quand on y revient) :
        /// une seule à la fois. Chaque délégation ajoutée ou retirée appelle <paramref name="changed"/>.
        /// </summary>
        void ShowDelegations(System.Func<ADObject?> getRoot, System.Action changed);

        Task ShowSitesAsync(ADSitesTopology? topology);

        /// <summary>Dossier ou fichier exporté, ou null si l'utilisateur annule.</summary>
        Task<string?> ShowExportReportAsync(ADRootDocument document);

        Task ShowAboutAsync();


        Task ShowShortcutsAsync();

        /// <summary>
        /// Avant de fermer, des modifications ne sont pas enregistrées : enregistrer (le domaine, ou la copie
        /// en mode exercice), ne pas enregistrer ou annuler.
        /// </summary>
        Task<UnsavedChoice> AskUnsavedAsync(bool submission);

        /// <summary>La même question avant de remplacer le domaine affiché, sans fermer.</summary>
        Task<UnsavedChoice> AskBeforeReplacingAsync(bool submission) => AskUnsavedAsync(submission);

        /// <summary>Question oui / non ; vrai pour la première réponse.</summary>
        Task<bool> ConfirmAsync(string title, string message, string yes, string no);

        /// <summary>Message à lire, avec un seul bouton.</summary>
        Task ShowMessageAsync(string title, string message);
    }
}
