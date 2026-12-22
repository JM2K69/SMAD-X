using System;
using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using SMADX.Models;
using SMADX.Services;

namespace SMADX.ViewModels
{
    /// <summary>
    /// Fenêtre « En PowerShell » : la commande de chaque changement fait depuis le point de référence. Elle se met à jour
    /// après chaque action. Rien n'est exécuté.
    /// </summary>
    public sealed partial class PowerShellViewModel : ViewModelBase, IDisposable
    {
        private readonly MainWindowViewModel _main;
        private readonly Func<string?> _getBaseline;
        private readonly Func<ADObject?> _getCurrent;

        private static LocalizationService Loc => LocalizationService.Instance;

        /// <param name="getBaseline">JSON du point de référence ; null quand l'outil est fermé.</param>
        public PowerShellViewModel(MainWindowViewModel main, Func<string?> getBaseline, Func<ADObject?> getCurrent)
        {
            _main = main;
            _getBaseline = getBaseline;
            _getCurrent = getCurrent;
            _main.DomainChanged += Refresh;
            Refresh();
        }

        public ObservableCollection<PowerShellCommand> Commands { get; } = new();
        public ObservableCollection<string> Without { get; } = new();

        /// <summary>Toutes les commandes, avec leur explication en commentaire : ce que copie « Tout copier ».</summary>
        [ObservableProperty] private string _script = string.Empty;
        [ObservableProperty] private string _count = string.Empty;
        [ObservableProperty] private bool _hasCommands;
        [ObservableProperty] private bool _hasWithout;
        [ObservableProperty] private bool _isEmpty = true;

        public void Refresh()
        {
            Commands.Clear();
            Without.Clear();
            Script = string.Empty;
            if (_getBaseline() is { } json && _getCurrent() is { } current)
            {
                var baseline = JsonSerializer.Deserialize<ADRootDocument>(json, ADDataService.SerializerOptions)!.Domain;
                ADDataService.RestoreParentReferences(baseline, null);
                var translation = PowerShellCommands.Translate(baseline, current, Loc.CurrentCulture.Name);
                foreach (var command in translation.Commands) Commands.Add(command);
                foreach (var text in translation.WithoutCommand) Without.Add(text);
                Script = translation.Script;
            }
            HasCommands = Commands.Count > 0;
            HasWithout = Without.Count > 0;
            IsEmpty = !HasCommands && !HasWithout;
            Count = string.Format(Loc["PowerShell.Count"], Commands.Count);
        }

        public void Dispose() => _main.DomainChanged -= Refresh;
    }
}
