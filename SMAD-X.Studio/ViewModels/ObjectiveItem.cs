using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Linq;
using SMADX.Models;
using SMADX.Services.Audit;
using SMADX.Services.Labs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Un objectif en cours d'édition : ses textes dans la langue éditée et les champs de sa vérification.</summary>
    public sealed partial class ObjectiveItem : ObservableObject
    {
        private readonly Func<string> _culture;

        public ObjectiveItem(LabObjective model, Func<string> culture)
        {
            Model = model;
            _culture = culture;
        }

        public LabObjective Model { get; }
        private LabCheck Check => Model.Check;

        public string Id => Model.Id;

        public string Title
        {
            get => Model.Title.GetValueOrDefault(_culture()) ?? "";
            set { Model.Title[_culture()] = value; OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); }
        }

        public string Hint
        {
            get => Model.Hint.GetValueOrDefault(_culture()) ?? "";
            set { Model.Hint[_culture()] = value; OnPropertyChanged(); }
        }

        public int Points
        {
            get => Model.Points;
            set { Model.Points = Math.Max(0, value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); }
        }

        /// <summary>Garde : 0 point ; violée, elle annule les objectifs qui concernaient l'objet protégé.</summary>
        public bool IsGuard
        {
            get => Model.Guard;
            set
            {
                Model.Guard = value;
                if (value) Model.Points = 0;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Points));
                OnPropertyChanged(nameof(Summary));
                OnPropertyChanged(nameof(IsScored));
                OnPropertyChanged(nameof(CanBePartial));
            }
        }

        public bool IsScored => !Model.Guard;

        /// <summary>Crédit partiel : la part du chemin parcouru (constats levés, score gagné) rapporte la part des points.</summary>
        public bool IsPartial
        {
            get => Model.Partial;
            set { Model.Partial = value; OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); }
        }

        public bool CanBePartial => !Model.Guard && LabAuthoring.CanBePartial(Check);

        public LabCheckType CheckType
        {
            get => Check.Type;
            set
            {
                Check.Type = value;
                OnPropertyChanged();
                Changed();
                foreach (var name in new[] { nameof(ShowObject), nameof(ShowObjectType), nameof(ShowGroup), nameof(ShowRule), nameof(ShowSeverity),
                                             nameof(ShowScore), nameof(ShowFlag), nameof(ShowTier), nameof(ShowTrustee), nameof(ShowTarget),
                                             nameof(ShowRight), nameof(ShowAnyUserHint), nameof(ShowContainer), nameof(ShowContainerEffective),
                                             nameof(ShowScope), nameof(ShowCategory), nameof(ShowAppliesTo), nameof(ShowPolicyTarget), nameof(ShowSetting), nameof(ShowCreateHint), nameof(CanBeGuard), nameof(CanBePartial) })
                    OnPropertyChanged(name);
            }
        }

        // Champs de la vérification ; une chaîne vide efface le champ
        public string Object { get => Check.Object ?? ""; set { Check.Object = Empty(value); Changed(); } }
        public ADObjectType? ObjectType { get => Check.ObjectType; set { Check.ObjectType = value; Changed(); } }
        public string Group { get => Check.Group ?? ""; set { Check.Group = Empty(value); Changed(); } }
        public bool Effective { get => Check.Effective; set { Check.Effective = value; Changed(); } }
        public string RuleId { get => Check.RuleId ?? ""; set { Check.RuleId = Empty(value); Changed(); } }
        public AuditSeverity? Severity { get => Check.Severity; set { Check.Severity = value; Changed(); } }
        public int Score { get => Check.Score ?? 100; set { Check.Score = value; Changed(); } }
        public ADAccountFlags? Flag { get => Check.Flag; set { Check.Flag = value; Changed(); } }
        public string Tier { get => Check.Tier ?? ""; set { Check.Tier = Empty(value); Changed(); } }
        public string Trustee { get => Check.Trustee ?? ""; set { Check.Trustee = Empty(value); Changed(); } }
        public string Target { get => Check.Target ?? ""; set { Check.Target = Empty(value); Changed(); } }
        public RightCategory? RightCategory { get => Check.RightCategory; set { Check.RightCategory = value; Changed(); } }
        public string Container { get => Check.Container ?? ""; set { Check.Container = Empty(value); Changed(); } }
        public ADGroupScope? Scope { get => Check.Scope; set { Check.Scope = value; Changed(); } }
        public ADGroupCategory? Category { get => Check.Category; set { Check.Category = value; Changed(); } }

        public string Computer { get => Check.Computer ?? ""; set { Check.Computer = Empty(value); Changed(); } }

        /// <summary>
        /// Paramètres de GPO à choisir, par leur nom ; la valeur se choisit ensuite, ou se saisit. Une seule liste par langue
        /// pour tous les objectifs : une liste propre à chacun pousserait l'ancien choix dans l'objectif sélectionné ensuite.
        /// </summary>
        public IReadOnlyList<Choice<string>> SettingChoices
        {
            get
            {
                var culture = _culture();
                if (!SettingLists.TryGetValue(culture, out var list))
                    SettingLists[culture] = list = GpoSettings.All.Select(s => new Choice<string>(s.Id, s.Name.Resolve(culture))).ToList();
                return list;
            }
        }

        private static readonly Dictionary<string, IReadOnlyList<Choice<string>>> SettingLists = new();

        public Choice<string>? Setting
        {
            get => SettingChoices.FirstOrDefault(c => c.Value == Check.Setting);
            set
            {
                if (value == null || value.Value == Check.Setting) return;
                Check.Setting = value.Value;
                Check.Value = GpoSettings.Find(value.Value)?.Choices.FirstOrDefault();
                OnPropertyChanged(nameof(SettingValues));
                OnPropertyChanged(nameof(SettingValue));
                OnPropertyChanged();
                Changed();
            }
        }

        /// <summary>Valeurs proposées ; un nombre ou un texte se saisit. Vide : non configuré.</summary>
        public IReadOnlyList<string> SettingValues => GpoSettings.Find(Check.Setting ?? "")?.Choices ?? [];
        public string SettingValue { get => Check.Value ?? ""; set { Check.Value = Empty(value); OnPropertyChanged(); Changed(); } }

        public bool ShowObject => CheckType is LabCheckType.RuleClear or LabCheckType.NoAttackPath or LabCheckType.ObjectExists or LabCheckType.ObjectAbsent
            or LabCheckType.MemberOf or LabCheckType.NotMemberOf or LabCheckType.HasFlag or LabCheckType.NotHasFlag or LabCheckType.TierIs or LabCheckType.NotModified
            or LabCheckType.InContainer or LabCheckType.GroupScopeIs or LabCheckType.GroupCategoryIs or LabCheckType.GpoLinked or LabCheckType.PsoAppliesTo
            or LabCheckType.GpoApplies or LabCheckType.GpoNotApplies;
        /// <summary>Pour qui se calcule la stratégie résultante : un ordinateur, ou un utilisateur et son ordinateur.</summary>
        public bool ShowPolicyTarget => CheckType is LabCheckType.GpoApplies or LabCheckType.GpoNotApplies or LabCheckType.ResultantSetting;
        public bool ShowSetting => CheckType == LabCheckType.ResultantSetting;
        public bool ShowObjectType => CheckType is LabCheckType.ObjectExists or LabCheckType.ObjectAbsent or LabCheckType.NotModified or LabCheckType.InContainer;
        public bool ShowGroup => CheckType is LabCheckType.MemberOf or LabCheckType.NotMemberOf;
        public bool ShowRule => CheckType == LabCheckType.RuleClear;
        public bool ShowSeverity => CheckType == LabCheckType.NoFindingAtOrAbove;
        public bool ShowScore => CheckType == LabCheckType.ScoreAtLeast;
        public bool ShowFlag => CheckType is LabCheckType.HasFlag or LabCheckType.NotHasFlag;
        public bool ShowTier => CheckType == LabCheckType.TierIs;
        public bool ShowTrustee => CheckType is LabCheckType.DelegationExists or LabCheckType.DelegationOnly;
        public bool ShowTarget => CheckType == LabCheckType.DelegationExists;
        public bool ShowRight => CheckType == LabCheckType.DelegationExists;
        public bool ShowAnyUserHint => CheckType == LabCheckType.NoAttackPath;
        public bool ShowContainer => CheckType is LabCheckType.InContainer or LabCheckType.GpoLinked;
        public bool ShowContainerEffective => CheckType == LabCheckType.InContainer;
        public bool ShowScope => CheckType == LabCheckType.GroupScopeIs;
        public bool ShowCategory => CheckType == LabCheckType.GroupCategoryIs;
        /// <summary>L'utilisateur ou le groupe auquel la PSO s'applique (le champ Cible de la vérification).</summary>
        public bool ShowAppliesTo => CheckType == LabCheckType.PsoAppliesTo;
        /// <summary>Vérifications qui peuvent nommer un objet à créer par l'apprenant (une OU, un groupe, une GPO…).</summary>
        public bool ShowCreateHint => CheckType is LabCheckType.ObjectExists or LabCheckType.MemberOf or LabCheckType.InContainer
            or LabCheckType.GroupScopeIs or LabCheckType.GroupCategoryIs or LabCheckType.GpoLinked or LabCheckType.PsoAppliesTo;
        public bool CanBeGuard => LabAuthoring.CanBeGuard(Check);

        /// <summary>Ligne de la liste : points (ou « garde »), titre et vérification lisible.</summary>
        public string Summary => Model.Guard ? $"{Model.Id} · 🛡 · {Title}" : $"{Model.Id} · {Points} pt{(Model.Partial ? " ◐" : "")} · {Title}";
        public string Description => LabAuthoring.Describe(Check, _culture());

        /// <summary>Après un changement de langue d'édition.</summary>
        public void Refresh()
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Hint));
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(Id));
        }

        private void Changed()
        {
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(CanBeGuard));
            OnPropertyChanged(nameof(CanBePartial));
        }

        private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Objectif proposé, à cocher pour l'ajouter.</summary>
    public sealed partial class SuggestionItem : ObservableObject
    {
        public SuggestionItem(LabObjectiveSuggestion suggestion, string culture)
        {
            Suggestion = suggestion;
            _isSelected = suggestion.Recommended;
            Title = suggestion.Objective.Title.Resolve(culture);
            Reason = suggestion.Reason.Resolve(culture);
            Detail = LabAuthoring.Describe(suggestion.Objective.Check, culture);
            IsGuard = suggestion.Objective.Guard;
        }

        public LabObjectiveSuggestion Suggestion { get; }
        public string Title { get; }
        public string Reason { get; }
        public string Detail { get; }
        public bool IsGuard { get; }

        [ObservableProperty]
        private bool _isSelected;
    }

    /// <summary>Résultat de la validation, avec son pictogramme.</summary>
    public sealed record IssueItem(LabIssue Issue)
    {
        public string Icon => Issue.Level switch { LabIssueLevel.Error => "✗", LabIssueLevel.Warning => "⚠", _ => "✓" };
        public string Color => Issue.Level switch { LabIssueLevel.Error => "#E74C3C", LabIssueLevel.Warning => "#F39C12", _ => "#27AE60" };
        public string Text => Issue.ObjectiveId is { } id ? $"{id} · {Issue.Message}" : Issue.Message;
    }

    /// <summary>Choix d'une liste déroulante : valeur et libellé.</summary>
    public sealed record Choice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }
}
