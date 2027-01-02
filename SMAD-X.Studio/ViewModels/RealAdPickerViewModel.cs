using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using SMADX.Models;
using SMADX.Services.RealAd;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Un exercice de la liste « Préparer un vrai domaine AD » : coché, il est réuni aux autres dans le même domaine.</summary>
    public sealed partial class RealAdLabItem(LabDefinition lab, string culture, string series) : ObservableObject
    {
        public LabDefinition Lab { get; } = lab;
        public string Title { get; } = $"{lab.Id} · {lab.Title.Resolve(culture)}";
        public string Series { get; } = series;
        /// <summary>Les points que la correction sur vrai AD sait vérifier, sur ceux de l'exercice.</summary>
        public int CheckedPoints { get; } = Checked(lab, culture);
        /// <summary>Aucun objectif ne se vérifie sur un vrai domaine : l'exercice n'aurait pas de note, il ne se coche pas.</summary>
        public bool CanSelect => CheckedPoints > 0;
        public string Points => !CanSelect ? StudioText.Instance["RealAd.NoGrade"]
            : CheckedPoints == Lab.ObjectivePoints ? $"{Lab.ObjectivePoints} pts" : $"{CheckedPoints} / {Lab.ObjectivePoints} pts";
        public string? Why => !CanSelect ? StudioText.Instance["RealAd.NoGradeWhy"]
            : CheckedPoints == Lab.ObjectivePoints ? null : string.Format(StudioText.Instance["RealAd.PartialWhy"], Lab.ObjectivePoints - CheckedPoints);

        [ObservableProperty] private bool _isSelected;

        private static int Checked(LabDefinition lab, string culture)
        {
            try
            {
                var french = culture.StartsWith("fr", StringComparison.OrdinalIgnoreCase);
                return RealAdPester.Coverage(RealAdScenario.Build([lab], DateTime.Today, french))[0].CheckedPoints;
            }
            // Un exercice en cours d'écriture peut ne pas encore se préparer : l'écriture des fichiers dira pourquoi
            catch (Exception) { return lab.ObjectivePoints; }
        }
    }

    /// <summary>
    /// Fenêtre « Préparer un vrai domaine AD » : l'exercice ouvert et les exercices fournis, à cocher. Les exercices cochés
    /// sont réunis dans un seul domaine, pour qu'un examen tienne sur une machine virtuelle même quand chaque exercice se
    /// corrige en quelques commandes. Les scripts sont écrits dans la langue de l'interface.
    /// </summary>
    public sealed partial class RealAdPickerViewModel : ObservableObject
    {
        public RealAdPickerViewModel(LabDefinition? current, IReadOnlyList<LabDefinition> builtIn)
        {
            var text = StudioText.Instance;
            var culture = text.Culture;
            if (current != null)
            {
                var open = new RealAdLabItem(current, culture, text.T("exercice ouvert", "open lab"));
                open.IsSelected = open.CanSelect;
                Add(open);
            }
            foreach (var lab in builtIn
                         .Where(l => l.Language is null || string.Equals(l.Language, culture, StringComparison.OrdinalIgnoreCase))
                         .Where(l => current == null || l.Id != current.Id)
                         // Les chemins d'attaque d'abord : les examens sur vrai AD les réunissent le plus souvent
                         .OrderBy(l => l.Category switch { "attack-paths" => 0, null => 1, _ => 2 })
                         .ThenBy(l => l.Id, StringComparer.OrdinalIgnoreCase))
            {
                var series = lab.Category switch
                {
                    "group-policy" => text.T("stratégies de groupe", "Group Policy"),
                    "discovery" => text.T("découverte d'AD", "AD discovery"),
                    "attack-paths" => text.T("chemin d'attaque", "attack path"),
                    _ => text.T("exercice fourni", "built-in lab")
                };
                Add(new RealAdLabItem(lab, culture, series));
            }
        }

        public List<RealAdLabItem> Labs { get; } = new();

        public IReadOnlyList<LabDefinition> Selected => Labs.Where(l => l.IsSelected).Select(l => l.Lab).ToList();

        public bool HasSelection => Labs.Any(l => l.IsSelected);

        /// <summary>« 3 exercices, 24 points vérifiés sur 26 » : ce que le domaine réunira.</summary>
        public string Summary
        {
            get
            {
                var selected = Labs.Where(l => l.IsSelected).ToList();
                var text = StudioText.Instance;
                if (selected.Count == 0) return text["RealAd.None"];
                var (graded, all) = (selected.Sum(l => l.CheckedPoints), selected.Sum(l => l.Lab.ObjectivePoints));
                return string.Format(text[graded == all ? "RealAd.Summary" : "RealAd.SummaryPartial"], selected.Count, all, graded);
            }
        }

        private void Add(RealAdLabItem item)
        {
            item.PropertyChanged += Changed;
            Labs.Add(item);
        }

        private void Changed(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(RealAdLabItem.IsSelected)) return;
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(HasSelection));
        }
    }
}
