using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;

namespace SMADX.ViewModels
{
    /// <summary>Un choix d'une liste : un utilisateur, un ordinateur ou un site ; null pour « aucun ».</summary>
    public sealed record PolicyChoice<T>(T? Value, string Label) where T : class
    {
        public override string ToString() => Label;
    }

    /// <summary>Un lien de GPO dans l'ordre d'application, avec son sort.</summary>
    public sealed record PolicyLinkItem(string Number, string Gpo, string Where, string Status, bool Applies);

    /// <summary>Un paramètre effectif : sa valeur, la GPO qui l'emporte et celles qu'elle bat.</summary>
    public sealed record PolicySettingItem(string Name, string Value, string Winner, string Overridden)
    {
        public bool HasOverridden => Overridden.Length > 0;
    }

    /// <summary>
    /// Fenêtre « Stratégie résultante des GPO » : ce que reçoit un utilisateur sur un ordinateur, et pourquoi chaque GPO
    /// s'applique ou non. Elle suit le domaine affiché : « Actualiser » recalcule après une modification.
    /// </summary>
    public sealed partial class ResultantPolicyViewModel : ObservableObject
    {
        private readonly Func<ADObject?> _getRoot;
        private readonly Func<ADSitesTopology?> _getSites;
        private bool _loading;

        [ObservableProperty]
        private PolicyChoice<ADObject>? _selectedUser;

        [ObservableProperty]
        private PolicyChoice<ADObject>? _selectedComputer;

        [ObservableProperty]
        private PolicyChoice<ADSite>? _selectedSite;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasLoopback))]
        private string _loopback = string.Empty;

        [ObservableProperty]
        private bool _hasNoSettings;

        public ObservableCollection<PolicyChoice<ADObject>> Users { get; } = new();
        public ObservableCollection<PolicyChoice<ADObject>> Computers { get; } = new();
        public ObservableCollection<PolicyChoice<ADSite>> Sites { get; } = new();
        public ObservableCollection<PolicyLinkItem> ComputerLinks { get; } = new();
        public ObservableCollection<PolicyLinkItem> UserLinks { get; } = new();
        public ObservableCollection<PolicySettingItem> Settings { get; } = new();

        public bool HasLoopback => Loopback.Length > 0;
        public bool HasComputer => SelectedComputer != null;
        public bool HasUser => SelectedUser?.Value != null;
        public bool HasSites => Sites.Count > 1;

        private static LocalizationService Loc => LocalizationService.Instance;

        /// <param name="selected">Objet sélectionné dans l'arbre : l'utilisateur ou l'ordinateur proposé d'emblée.</param>
        public ResultantPolicyViewModel(Func<ADObject?> getRoot, Func<ADSitesTopology?> getSites, ADObject? selected = null)
        {
            _getRoot = getRoot;
            _getSites = getSites;
            Load(selected);
        }

        [RelayCommand]
        private void Refresh() => Load(null);

        /// <summary>
        /// Relit le domaine et garde les choix. L'ordinateur proposé pour un utilisateur est un poste de sa propre OU s'il y
        /// en a un, sinon le premier qui n'est pas un contrôleur de domaine.
        /// </summary>
        private void Load(ADObject? selected)
        {
            var objects = _getRoot() is { } root ? Flatten(root).ToList() : [];
            var user = (selected?.Type == ADObjectType.User ? selected : SelectedUser?.Value)?.Id;
            var computer = (selected?.Type == ADObjectType.Computer ? selected : SelectedComputer?.Value)?.Id;
            var site = SelectedSite?.Value?.Name;

            _loading = true;
            Users.Clear();
            Users.Add(new PolicyChoice<ADObject>(null, Loc["Rsop.NoUser"]));
            foreach (var o in objects.Where(o => o.Type == ADObjectType.User).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase))
                Users.Add(new PolicyChoice<ADObject>(o, Label(o)));
            Computers.Clear();
            foreach (var o in objects.Where(o => o.Type == ADObjectType.Computer).OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase))
                Computers.Add(new PolicyChoice<ADObject>(o, Label(o)));
            Sites.Clear();
            Sites.Add(new PolicyChoice<ADSite>(null, Loc["Rsop.NoSite"]));
            foreach (var s in _getSites()?.Sites ?? [])
                Sites.Add(new PolicyChoice<ADSite>(s, s.Name));

            SelectedUser = Users.FirstOrDefault(c => c.Value != null && c.Value.Id == user) ?? Users[0];
            var ou = SelectedUser.Value?.Parent;
            SelectedComputer = Computers.FirstOrDefault(c => c.Value!.Id == computer)
                               ?? Computers.FirstOrDefault(c => ou != null && c.Value!.Parent == ou)
                               ?? Computers.FirstOrDefault(c => !AuditContext.IsDomainController(c.Value!))
                               ?? Computers.FirstOrDefault();
            SelectedSite = Sites.FirstOrDefault(c => c.Value != null && c.Value.Name == site) ?? DefaultSite();
            _loading = false;
            OnPropertyChanged(nameof(HasSites));
            Compute();
        }

        private PolicyChoice<ADSite> DefaultSite()
        {
            var site = SelectedComputer?.Value is { } computer ? GroupPolicyEffects.SiteOf(computer, _getSites()) : null;
            return Sites.FirstOrDefault(c => c.Value == site) ?? Sites[0];
        }

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));

        private static string Label(ADObject o) => o.Parent is { } parent ? $"{o.Name}  ({parent.Name})" : o.Name;

        partial void OnSelectedUserChanged(PolicyChoice<ADObject>? value) => Compute();

        partial void OnSelectedComputerChanged(PolicyChoice<ADObject>? value)
        {
            if (_loading) return;
            _loading = true;
            SelectedSite = DefaultSite();
            _loading = false;
            Compute();
        }

        partial void OnSelectedSiteChanged(PolicyChoice<ADSite>? value) => Compute();

        private void Compute()
        {
            if (_loading) return;
            ComputerLinks.Clear();
            UserLinks.Clear();
            Settings.Clear();
            Loopback = string.Empty;
            OnPropertyChanged(nameof(HasComputer));
            OnPropertyChanged(nameof(HasUser));
            HasNoSettings = false;
            if (_getRoot() is not { } root || SelectedComputer?.Value is not { } computer) return;

            var policies = new AuditContext(root, DateTime.Now).Policies;
            var site = SelectedSite?.Value;
            var report = policies.Resultant(computer, SelectedUser?.Value, site);
            if (report.Loopback is { } loopback) Loopback = Loc[$"Rsop.Loopback.{loopback}"];
            Fill(ComputerLinks, report.ComputerLinks);
            Fill(UserLinks, report.UserLinks);

            var culture = Loc.CurrentCulture.Name;
            foreach (var s in report.Settings)
                Settings.Add(Item(s.Setting.Name.Resolve(culture), s.Setting.Display(s.Value, culture), s.Winner,
                                  s.Overridden.Select(o => $"{o.Gpo.Name} ({s.Setting.Display(o.Value, culture)})")));
            var applied = report.ComputerLinks.Where(l => l.Applies).Select(l => l.Gpo).ToList();
            AddList("Rsop.DenyLocal", applied, g => g.GpoDenyInteractiveLogon);
            AddList("Rsop.DenyRemote", applied, g => g.GpoDenyRemoteInteractiveLogon);
            AddList("Rsop.LocalAdmins", applied.Where(g => g.GpoReplaceLocalAdmins).ToList(), g => g.GpoLocalAdmins);
            foreach (var gpo in applied.Where(g => !g.GpoReplaceLocalAdmins && g.GpoLocalAdmins != null))
                Settings.Add(Item(Loc["Rsop.LocalAdmins"], "+ " + Names(gpo.GpoLocalAdmins!), gpo, []));
            HasNoSettings = Settings.Count == 0;
        }

        /// <summary>Un paramètre à liste : la GPO prioritaire donne toute la liste, celles des autres ne s'y ajoutent pas.</summary>
        private void AddList(string key, IReadOnlyList<ADObject> applied, Func<ADObject, ICollection<string>?> list)
        {
            var defining = applied.Where(g => list(g) != null).ToList();
            if (defining.Count > 0)
                Settings.Add(Item(Loc[key], Names(list(defining[0])!), defining[0], defining.Skip(1).Select(g => $"{g.Name} ({Names(list(g)!)})")));
        }

        private static string Names(ICollection<string> names) => names.Count == 0 ? Loc["Rsop.Empty"] : string.Join(", ", names);

        private static PolicySettingItem Item(string name, string value, ADObject winner, IEnumerable<string> overridden)
        {
            var beaten = string.Join(", ", overridden);
            return new PolicySettingItem(name, value, string.Format(Loc["Rsop.Winner"], winner.Name),
                                         beaten.Length > 0 ? string.Format(Loc["Rsop.Overridden"], beaten) : string.Empty);
        }

        private static void Fill(ObservableCollection<PolicyLinkItem> items, IEnumerable<GpoLinkResult> links)
        {
            var number = 0;
            foreach (var l in links)
                items.Add(new PolicyLinkItem(l.Applies ? (++number).ToString() : "–", l.Gpo.Name,
                    string.Format(Loc[$"Rsop.Link.{l.Level}"], l.HolderName, l.Order) + (l.Enforced ? Loc["Rsop.Link.Enforced"] : ""),
                    l.Applies ? Loc["Rsop.Applied"]
                        : string.Format(Loc["Rsop.Refused"], l.BlockedBy is { } by ? string.Format(Loc["Rsop.BlockedBy"], by.Name) : Loc[$"Gpo.Refusal.{l.Refusal}"]),
                    l.Applies));
        }
    }
}
