using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services.Labs;
using SMADX.Services.ScriptLabs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Un emplacement du domaine (racine, conteneur, OU) ; son libellé suit l'OU quand on la renomme.</summary>
    public sealed partial class ScriptPlace(ADObject target, string label) : ObservableObject
    {
        public ADObject Target { get; } = target;
        [ObservableProperty] private string _label = label;
        public override string ToString() => Label;
    }

    /// <summary>Un type d'objet à ajouter, dans la langue de Studio.</summary>
    public sealed record ScriptObjectType(ADObjectType Type, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>
    /// Un objet déjà présent dans le domaine de l'énoncé, modifié sur sa ligne. Une valeur refusée (nom déjà pris, groupe
    /// inconnu) reprend l'ancienne, et la fenêtre dit pourquoi.
    /// </summary>
    public sealed class ScriptObjectRow(ADObject target, ScriptLabViewModel owner) : ObservableObject
    {
        public ADObject Target { get; } = target;
        public ScriptLabViewModel Owner { get; } = owner;
        public string Kind => ScriptLabViewModel.TypeLabel(Target.Type);
        public bool IsAccount => Target.Type is ADObjectType.User or ADObjectType.Computer;
        public bool HasGroups => Target.Type != ADObjectType.OrganizationalUnit;

        public string Name
        {
            get => Target.Name;
            set => Owner.Change(() => Owner.Composer.Rename(Target, value ?? ""), this, nameof(Name), Target.Name == value);
        }

        public ScriptPlace? Place
        {
            get => Owner.Places.FirstOrDefault(p => p.Target == Target.Parent);
            // La liste déroulante rend null quand ses choix changent : ce n'est pas un déplacement
            set { if (value != null) Owner.Change(() => Owner.Composer.Move(Target, value.Target), this, nameof(Place), Target.Parent == value.Target); }
        }

        public string Description
        {
            get => Target.Description;
            set => Owner.Change(() => { Target.Description = value ?? ""; return null; }, this, nameof(Description), Target.Description == (value ?? ""));
        }

        public string Groups
        {
            get => DomainComposer.GroupsText(Target);
            set => Owner.Change(() => Owner.Composer.SetGroups(Target, value ?? ""), this, nameof(Groups), Groups == (value ?? ""));
        }

        public bool IsActive
        {
            get => !Target.AccountFlags.HasFlag(ADAccountFlags.AccountDisabled);
            set => Owner.Change(() =>
            {
                Target.AccountFlags = value ? Target.AccountFlags & ~ADAccountFlags.AccountDisabled : Target.AccountFlags | ADAccountFlags.AccountDisabled;
                return null;
            }, this, nameof(IsActive), IsActive == value);
        }

        /// <summary>Un autre objet a changé (un groupe renommé, une OU supprimée) : la ligne se relit.</summary>
        internal void Refresh() => OnPropertyChanged(string.Empty);
        internal void Refresh(string property) => OnPropertyChanged(property);
    }

    // Le domaine de l'énoncé : son nom et les objets déjà présents, choisis par l'enseignant
    public sealed partial class ScriptLabViewModel
    {
        private int _added;
        /// <summary>Des objets ont été modifiés à la main : les remplacer demande confirmation.</summary>
        private bool _objectsEdited;

        internal DomainComposer Composer { get; private set; }
        private ADRootDocument Domain => Composer.Document;

        public ObservableCollection<ScriptObjectRow> Objects { get; } = [];
        public ObservableCollection<ScriptPlace> Places { get; } = [];
        public IReadOnlyList<ScriptObjectType> ObjectTypes { get; } = DomainComposer.Types.Select(t => new ScriptObjectType(t, TypeLabel(t))).ToList();

        [ObservableProperty] private ScriptObjectRow? _selectedObject;
        [ObservableProperty] private ScriptObjectType _newType;
        [ObservableProperty] private string _newName = "";
        [ObservableProperty] private ScriptPlace? _newPlace;
        [ObservableProperty] private decimal _accountCount = 5;
        [ObservableProperty] private decimal _disabledCount = 1;
        [ObservableProperty] private decimal _undescribedCount = 1;
        [ObservableProperty] private ScriptPlace? _accountPlace;

        public bool HasNoObjects => Objects.Count == 0;
        public string ObjectSummary => string.Format(Text["Script.ObjectSummary"],
            Objects.Count(o => o.Target.Type == ADObjectType.OrganizationalUnit), Objects.Count(o => o.Target.Type == ADObjectType.User),
            Objects.Count(o => o.Target is { Type: ADObjectType.User } u && u.AccountFlags.HasFlag(ADAccountFlags.AccountDisabled)),
            Objects.Count(o => o.Target.Type == ADObjectType.Group), Objects.Count(o => o.Target.Type == ADObjectType.Computer));

        internal static string TypeLabel(ADObjectType type) => StudioText.Instance[$"Script.Type.{type}"];

        public string DomainName
        {
            get => Domain.Domain.Name;
            set
            {
                if (Domain.Domain.Name == value) return;
                Report(Composer.RenameDomain(value ?? ""));
                OnPropertyChanged();
                OnPropertyChanged(nameof(HiddenLabel));
            }
        }

        partial void OnNewTypeChanged(ScriptObjectType value) => NewPlace = PlaceOf(Composer.DefaultPlace(value.Type));

        private ScriptPlace? PlaceOf(ADObject target) => Places.FirstOrDefault(p => p.Target == target);

        /// <summary>Un autre domaine : ses emplacements et ses objets remplacent ceux de l'écran.</summary>
        [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Composer))]
        private void SetDomain(ADRootDocument document)
        {
            Composer = new DomainComposer(document, Text.French);
            _objectsEdited = false;
            Objects.Clear();
            Places.Clear();
            foreach (var place in Composer.Places()) Places.Add(new ScriptPlace(place, Composer.PlaceLabel(place)));
            foreach (var o in Composer.Objects()) Objects.Add(new ScriptObjectRow(o, this));
            NewPlace = PlaceOf(Composer.DefaultPlace(NewType?.Type ?? ADObjectType.OrganizationalUnit));
            AccountPlace = Places.FirstOrDefault(p => p.Target.Type == ADObjectType.OrganizationalUnit) ?? PlaceOf(Composer.DefaultPlace(ADObjectType.User));
            OnPropertyChanged(nameof(DomainName));
            DomainChanged();
        }

        /// <summary>Une modification d'une ligne : refusée, elle reprend sa valeur ; acceptée, les autres lignes suivent.</summary>
        internal void Change(Func<string?> change, ScriptObjectRow row, string property, bool same)
        {
            if (same) return;
            var error = change();
            Report(error);
            _objectsEdited |= error is null;
            if (error is null && property is nameof(ScriptObjectRow.Name) or nameof(ScriptObjectRow.Place))
            {
                foreach (var place in Places) place.Label = Composer.PlaceLabel(place.Target);
                if (row.Target.Type is ADObjectType.Group) foreach (var other in Objects.Where(o => o != row)) other.Refresh(nameof(ScriptObjectRow.Groups));
            }
            row.Refresh(property);
            DomainChanged();
        }

        private void Report(string? error)
        {
            Edited();
            Status = error ?? "";
        }

        private void DomainChanged()
        {
            OnPropertyChanged(nameof(HasNoObjects));
            OnPropertyChanged(nameof(ObjectSummary));
            OnPropertyChanged(nameof(HiddenLabel));
        }

        [RelayCommand]
        private void AddObject()
        {
            var error = Composer.Add(NewType.Type, NewName, (NewPlace ?? Places[0]).Target, out var added);
            Report(error);
            if (added is null) return;
            Show([added]);
            NewName = "";
        }

        [RelayCommand]
        private void AddAccounts()
        {
            var error = Composer.AddAccounts((int)AccountCount, (int)DisabledCount, (int)UndescribedCount, (AccountPlace ?? Places[0]).Target, _seed + ++_added, out var added);
            Report(error);
            Show(added);
        }

        private void Show(IReadOnlyList<ADObject> added)
        {
            foreach (var o in added)
            {
                if (o.Type == ADObjectType.OrganizationalUnit)
                {
                    var place = new ScriptPlace(o, Composer.PlaceLabel(o));
                    Places.Add(place);
                    // La première OU accueille les comptes que l'on ajoutera ensuite
                    if (AccountPlace?.Target.Type != ADObjectType.OrganizationalUnit) AccountPlace = place;
                }
                Objects.Add(new ScriptObjectRow(o, this));
            }
            _objectsEdited |= added.Count > 0;
            if (added.Count > 0) SelectedObject = Objects[^1];
            DomainChanged();
        }

        [RelayCommand]
        private async Task RemoveObjectAsync(ScriptObjectRow? row)
        {
            if (row is null) return;
            if (row.Target.Children.Count > 0
                && !await _dialogs.ConfirmAsync(Text["Script.Title"], string.Format(Text["Script.RemoveText"], row.Target.Name, row.Target.Children.Count), Text["Script.Remove"], Text["Recipe.Cancel"])) return;
            var gone = HiddenDomain.Flatten(row.Target).ToHashSet();
            Composer.Remove(row.Target);
            _objectsEdited = true;
            foreach (var place in Places.Where(p => gone.Contains(p.Target)).ToList())
            {
                if (NewPlace == place) NewPlace = PlaceOf(Composer.DefaultPlace(NewType.Type));
                if (AccountPlace == place) AccountPlace = PlaceOf(Composer.DefaultPlace(ADObjectType.User));
                Places.Remove(place);
            }
            foreach (var other in Objects.Where(o => gone.Contains(o.Target)).ToList()) Objects.Remove(other);
            foreach (var other in Objects) other.Refresh(nameof(ScriptObjectRow.Groups));
            Report(null);
            DomainChanged();
        }

        // ─── Partir d'un domaine existant ────────────────────────────────────────

        private async Task<bool> MayReplaceObjectsAsync() =>
            !_objectsEdited || await _dialogs.ConfirmAsync(Text["Script.Title"], Text["Script.ReplaceObjects"], Text["Script.Replace"], Text["Recipe.Cancel"]);

        /// <summary>La petite entreprise d'exemple, sous le nom de domaine déjà choisi.</summary>
        [RelayCommand]
        private async Task UseSampleAsync()
        {
            if (!await MayReplaceObjectsAsync()) return;
            Report(null);
            SetDomain(ScriptLabModels.SampleDomain(_french, DomainName));
        }

        [RelayCommand]
        private async Task ClearObjectsAsync()
        {
            if (!await MayReplaceObjectsAsync()) return;
            Report(null);
            SetDomain(DomainComposer.Empty(DomainName));
        }

        [RelayCommand]
        private async Task UseOpenLabAsync()
        {
            if (_openLab is null || !await MayReplaceObjectsAsync()) return;
            Report(null);
            SetDomain(new LabService().PrepareStart(_openLab, DateTime.Today));
        }

        [RelayCommand]
        private Task PickDomainAsync() => GuardAsync(async () =>
        {
            if (await _dialogs.OpenFileAsync(Text["Script.PickDomain"], Text["File.Domain"], "*.smad-x.json") is not { } path) return;
            // Les élèves reçoivent ce domaine : un vrai export est d'abord pseudonymisé
            var (document, _) = await StudioViewModel.ProtectRealDomainAsync(_dialogs, await StudioViewModel.LoadDomainAsync(path), "", Text.Culture);
            if (!await MayReplaceObjectsAsync()) return;
            Report(null);
            SetDomain(document);
        });
    }
}
