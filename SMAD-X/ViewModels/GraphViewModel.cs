using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;

namespace SMADX.ViewModels
{
    /// <summary>Un objet affiché dans la liste à côté du graphe : son pictogramme et son nom, son tier.</summary>
    public sealed record GraphListItem(string Id, string Label, string Display, string Tier);

    /// <summary>Un tier du domaine dans la ligne « Tiers » du graphe : décoché, ses objets sont masqués.</summary>
    public sealed partial class GraphTierFilter : ObservableObject
    {
        public GraphTierFilter(string key, string label)
        {
            Key = key;
            _label = label;
        }

        /// <summary>Le tier tel qu'écrit sur les objets ; « » pour les objets sans tier.</summary>
        public string Key { get; }

        [ObservableProperty] private string _label;

        [ObservableProperty] private bool _isChecked = true;
    }

    public partial class GraphViewModel : ViewModelBase
    {
        private readonly System.Func<ADObject?> _getRoot;
        private ADObject _lastRoot;

        /// <summary>
        /// Domaine à dessiner, relu à chaque rechargement : après Annuler ou l'ouverture d'un fichier,
        /// « Recharger » montre le domaine courant et non l'ancien.
        /// </summary>
        public ADObject Root => _lastRoot = _getRoot() ?? _lastRoot;

        // Filtres
        private bool _showMemberOf = true;
        public bool ShowMemberOf
        {
            get => _showMemberOf;
            set { SetProperty(ref _showMemberOf, value); RequestRefresh(); }
        }

        private bool _showGroupNesting = true;
        public bool ShowGroupNesting
        {
            get => _showGroupNesting;
            set { SetProperty(ref _showGroupNesting, value); RequestRefresh(); }
        }

        private bool _showGpoLinks = true;
        public bool ShowGpoLinks
        {
            get => _showGpoLinks;
            set { SetProperty(ref _showGpoLinks, value); RequestRefresh(); }
        }

        private bool _showGpoInheritance = true;
        public bool ShowGpoInheritance
        {
            get => _showGpoInheritance;
            set { SetProperty(ref _showGpoInheritance, value); RequestRefresh(); }
        }

        private bool _showPsoLinks = true;
        public bool ShowPsoLinks
        {
            get => _showPsoLinks;
            set { SetProperty(ref _showPsoLinks, value); RequestRefresh(); }
        }

        private bool _showHierarchy = false;
        public bool ShowHierarchy
        {
            get => _showHierarchy;
            set { SetProperty(ref _showHierarchy, value); RequestRefresh(); }
        }

        private bool _showIsolated = false;
        public bool ShowIsolated
        {
            get => _showIsolated;
            set { SetProperty(ref _showIsolated, value); RequestRefresh(); }
        }

        private bool _showDelegations = true;
        public bool ShowDelegations
        {
            get => _showDelegations;
            set { SetProperty(ref _showDelegations, value); RequestRefresh(); }
        }

        // L'héritage des GPO dessiné pour tout le domaine (sinon : pour l'objet sélectionné)
        private bool _showGpoInheritanceEverywhere;
        public bool ShowGpoInheritanceEverywhere
        {
            get => _showGpoInheritanceEverywhere;
            set { SetProperty(ref _showGpoInheritanceEverywhere, value); RequestRefresh(); }
        }

        // Les appartenances indirectes (le groupe du groupe…)
        private bool _showTransitive;
        public bool ShowTransitive
        {
            get => _showTransitive;
            set { SetProperty(ref _showTransitive, value); RequestRefresh(); }
        }

        // ── Types d'objets montrés ──
        private readonly HashSet<ADObjectType> _hiddenTypes = new();

        private bool TypeShown(ADObjectType type) => !_hiddenTypes.Contains(type);

        private void ShowType(ADObjectType type, bool shown, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
        {
            if (shown == TypeShown(type)) return;
            if (shown) _hiddenTypes.Remove(type); else _hiddenTypes.Add(type);
            OnPropertyChanged(property);
            RequestRefresh();
        }

        public bool ShowOus             { get => TypeShown(ADObjectType.OrganizationalUnit);     set => ShowType(ADObjectType.OrganizationalUnit, value); }
        public bool ShowUsers           { get => TypeShown(ADObjectType.User);                   set => ShowType(ADObjectType.User, value); }
        public bool ShowServiceAccounts { get => TypeShown(ADObjectType.GMSA);                   set => ShowType(ADObjectType.GMSA, value); }
        public bool ShowGroups          { get => TypeShown(ADObjectType.Group);                  set => ShowType(ADObjectType.Group, value); }
        public bool ShowComputers       { get => TypeShown(ADObjectType.Computer);               set => ShowType(ADObjectType.Computer, value); }
        public bool ShowGpos            { get => TypeShown(ADObjectType.Policy);                 set => ShowType(ADObjectType.Policy, value); }
        public bool ShowPsos            { get => TypeShown(ADObjectType.PasswordSettingsObject); set => ShowType(ADObjectType.PasswordSettingsObject, value); }
        public bool ShowContainers      { get => TypeShown(ADObjectType.Container);              set => ShowType(ADObjectType.Container, value); }

        // ── Tiers : ceux du domaine ouvert, quel que soit le modèle (Microsoft, HardenAD, tiers personnalisés) ──
        public ObservableCollection<GraphTierFilter> Tiers { get; } = new();

        public bool HasTiers => Tiers.Count > 0;

        /// <summary>Les tiers portés par les objets du domaine, après un rechargement : les nouveaux sont cochés, les choix restent.</summary>
        public void UpdateTiers(IReadOnlyList<string> tiers)
        {
            var loc = LocalizationService.Instance;
            foreach (var gone in Tiers.Where(f => !tiers.Contains(f.Key)).ToList())
            {
                gone.PropertyChanged -= OnTierChanged;
                Tiers.Remove(gone);
            }
            for (var i = 0; i < tiers.Count; i++)
            {
                var existing = Tiers.FirstOrDefault(f => f.Key == tiers[i]);
                if (existing is null)
                {
                    existing = new GraphTierFilter(tiers[i], tiers[i].Length == 0 ? loc["Graph.NoTier"] : tiers[i]);
                    existing.PropertyChanged += OnTierChanged;
                    Tiers.Insert(System.Math.Min(i, Tiers.Count), existing);
                }
                else existing.Label = tiers[i].Length == 0 ? loc["Graph.NoTier"] : tiers[i];
            }
            OnPropertyChanged(nameof(HasTiers));
        }

        private void OnTierChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(GraphTierFilter.IsChecked)) RequestRefresh();
        }

        // ── Focus : un objet et ses voisins ──
        private List<(string Id, string Label, ADObjectType Type)> _objects = new();

        /// <summary>Les noms des objets du domaine, pour la recherche du focus.</summary>
        public ObservableCollection<string> SearchItems { get; } = new();

        private string? _searchText;
        public string? SearchText
        {
            get => _searchText;
            set => SetProperty(ref _searchText, value);
        }

        public IReadOnlyList<int> FocusDepths { get; } = [1, 2, 3];

        private int _focusDepth = 1;
        public int FocusDepth
        {
            get => _focusDepth;
            set { if (SetProperty(ref _focusDepth, value) && IsFocused) RequestRefresh(); }
        }

        private string? _focusId;
        private string _focusLabel = string.Empty;

        public bool IsFocused => _focusId is not null;

        /// <summary>Les objets du domaine après un rechargement : la liste de la recherche.</summary>
        public void UpdateObjects(IReadOnlyList<(string Id, string Label, ADObjectType Type)> objects)
        {
            _objects = objects.ToList();
            var names = objects.Select(o => o.Label).Distinct().Order(System.StringComparer.CurrentCultureIgnoreCase).ToList();
            if (names.SequenceEqual(SearchItems)) return;
            SearchItems.Clear();
            foreach (var name in names) SearchItems.Add(name);
        }

        /// <summary>Le focus sur un objet (par son identifiant) : lui et ses voisins seulement.</summary>
        public void FocusOn(string id)
        {
            var match = _objects.FirstOrDefault(o => o.Id == id);
            if (match.Id is null) return;
            _focusId = match.Id;
            _focusLabel = match.Label;
            SearchText = match.Label;
            OnPropertyChanged(nameof(IsFocused));
            RequestRefresh();
        }

        /// <summary>« Focus » : l'objet dont le nom est tapé dans la recherche (sans tenir compte de la casse).</summary>
        [RelayCommand]
        private void FocusSearch()
        {
            var text = SearchText?.Trim();
            if (string.IsNullOrEmpty(text)) return;
            var match = _objects.FirstOrDefault(o => string.Equals(o.Label, text, System.StringComparison.CurrentCultureIgnoreCase));
            if (match.Id is null)
                match = _objects.FirstOrDefault(o => o.Label.Contains(text, System.StringComparison.CurrentCultureIgnoreCase));
            if (match.Id is not null) FocusOn(match.Id);
        }

        /// <summary>« Tout le graphe » : la fin du focus.</summary>
        [RelayCommand]
        private void ClearFocus()
        {
            if (_focusId is null) return;
            _focusId = null;
            _focusLabel = string.Empty;
            OnPropertyChanged(nameof(IsFocused));
            RequestRefresh();
        }

        // ── La liste des objets affichés, à côté du graphe ──
        private List<GraphListItem> _allListItems = new();

        /// <summary>Les objets affichés dont le nom contient le filtre de la liste, par ordre alphabétique.</summary>
        public ObservableCollection<GraphListItem> ListItems { get; } = new();

        private bool _showList = true;
        public bool ShowList
        {
            get => _showList;
            set => SetProperty(ref _showList, value);
        }

        private string? _listFilter;
        public string? ListFilter
        {
            get => _listFilter;
            set { if (SetProperty(ref _listFilter, value)) ApplyListFilter(); }
        }

        /// <summary>« 12 / 247 objets » : ceux de la liste, sur ceux du graphe.</summary>
        public string ListCount => string.Format(LocalizationService.Instance["Graph.ListCount"], ListItems.Count, _allListItems.Count);

        /// <summary>Les objets du graphe après un rechargement : la liste, filtrée comme avant.</summary>
        public void UpdateDisplayed(IEnumerable<Graph.GraphNode> nodes)
        {
            _allListItems = nodes
                .Select(n => new GraphListItem(n.Id, n.Label, $"{GetIcon(n.NodeType)} {n.Label}", n.Tier ?? ""))
                .OrderBy(i => i.Label, System.StringComparer.CurrentCultureIgnoreCase).ToList();
            ApplyListFilter();
        }

        private void ApplyListFilter()
        {
            var filter = ListFilter?.Trim() ?? "";
            var items = filter.Length == 0 ? _allListItems
                : _allListItems.Where(i => i.Label.Contains(filter, System.StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (!items.SequenceEqual(ListItems))
            {
                ListItems.Clear();
                foreach (var item in items) ListItems.Add(item);
            }
            OnPropertyChanged(nameof(ListCount));
        }

        // Infos nœud sélectionné
        private string _selectedNodeInfo = string.Empty;
        public string SelectedNodeInfo
        {
            get => _selectedNodeInfo;
            set => SetProperty(ref _selectedNodeInfo, value);
        }

        // Stats
        private string _statsText = string.Empty;
        public string StatsText
        {
            get => _statsText;
            set => SetProperty(ref _statsText, value);
        }

        // Trigger pour recharger le graphe (observé par la View)
        private int _refreshToken;
        public int RefreshToken
        {
            get => _refreshToken;
            private set => SetProperty(ref _refreshToken, value);
        }

        public GraphViewModel(ADObject root) : this(() => root)
        {
        }

        public GraphViewModel(System.Func<ADObject?> getRoot)
        {
            _getRoot = getRoot;
            _lastRoot = getRoot() ?? throw new System.ArgumentException("Aucun domaine à afficher.", nameof(getRoot));
        }

        /// <summary>
        /// Graphe ouvert depuis la fenêtre des chemins d'attaque : le chemin (identifiants des objets, dans l'ordre) est
        /// surligné, et ses étapes restent dessinées quels que soient les filtres et le focus (BuildFilter : KeptIds).
        /// </summary>
        public GraphViewModel(System.Func<ADObject?> getRoot, IReadOnlyList<string> highlightedPath) : this(getRoot)
        {
            HighlightedPath = highlightedPath;
        }

        /// <summary>Objets du chemin d'attaque à surligner (vide = aucun).</summary>
        public IReadOnlyList<string> HighlightedPath { get; } = System.Array.Empty<string>();

        public Graph.GraphFilter BuildFilter() => new Graph.GraphFilter
        {
            ShowMemberOf       = ShowMemberOf,
            ShowGroupNesting   = ShowGroupNesting,
            ShowGpoLinks       = ShowGpoLinks,
            ShowGpoInheritance = ShowGpoInheritance,
            ShowPsoLinks       = ShowPsoLinks,
            ShowDelegations    = ShowDelegations,
            ShowHierarchy      = ShowHierarchy,
            ShowIsolated       = ShowIsolated,
            GpoInheritanceEverywhere = ShowGpoInheritanceEverywhere,
            TransitiveMembership     = ShowTransitive,
            FocusId    = _focusId,
            FocusDepth = FocusDepth,
        }.With(f =>
        {
            foreach (var type in _hiddenTypes) f.HiddenTypes.Add(type);
            foreach (var tier in Tiers.Where(t => !t.IsChecked)) f.HiddenTiers.Add(tier.Key);
            foreach (var id in HighlightedPath) f.KeptIds.Add(id);
        });

        private Graph.GraphNode? _selectedNode;
        private int _nodeCount, _edgeCount;

        public void SetSelectedNode(Graph.GraphNode? node)
        {
            _selectedNode = node;
            if (node == null)
            {
                SelectedNodeInfo = string.Empty;
                return;
            }
            var loc = LocalizationService.Instance;
            SelectedNodeInfo =
                $"{GetIcon(node.NodeType)} {node.Label}  |  {loc["Details.Type"]} {loc[$"ObjectType.{node.NodeType}"]}" +
                (string.IsNullOrEmpty(node.Tier) ? string.Empty : $"  |  {loc["Details.Tier"]} {node.Tier}");
        }

        public void UpdateStats(int nodeCount, int edgeCount)
        {
            _nodeCount = nodeCount;
            _edgeCount = edgeCount;
            var stats = string.Format(LocalizationService.Instance["Graph.Stats"], nodeCount, edgeCount);
            StatsText = IsFocused ? string.Format(LocalizationService.Instance["Graph.FocusStats"], _focusLabel, FocusDepth) + "   " + stats : stats;
        }

        /// <summary>Après un changement de langue : statistiques et nœud sélectionné réécrits dans la nouvelle langue.</summary>
        public void Relocalize()
        {
            foreach (var tier in Tiers.Where(t => t.Key.Length == 0)) tier.Label = LocalizationService.Instance["Graph.NoTier"];
            OnPropertyChanged(nameof(ListCount));
            UpdateStats(_nodeCount, _edgeCount);
            SetSelectedNode(_selectedNode);
        }

        private void RequestRefresh() => RefreshToken++;

        private static string GetIcon(ADObjectType t) => t switch
        {
            ADObjectType.Domain                  => "🌐",
            ADObjectType.OrganizationalUnit      => "📁",
            ADObjectType.User                    => "👤",
            ADObjectType.Group                   => "👥",
            ADObjectType.Computer                => "💻",
            ADObjectType.Policy                  => "📋",
            ADObjectType.PasswordSettingsObject  => "🔑",
            ADObjectType.GMSA                    => "🔐",
            ADObjectType.Container               => "📦",
            _                                    => "◉"
        };
    }

    internal static class GraphFilterExtensions
    {
        /// <summary>Complète un filtre construit par initialiseur (ses collections n'ont pas de setter).</summary>
        public static Graph.GraphFilter With(this Graph.GraphFilter filter, System.Action<Graph.GraphFilter> fill)
        {
            fill(filter);
            return filter;
        }
    }
}
