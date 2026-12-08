using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SMADX.ViewModels;
using SMADX.Graph;
using SMADX.Services;

namespace SMADX.Views
{
    public partial class GraphWindow : Window
    {
        private readonly GraphCanvas _canvas = new();
        private GraphViewModel? _vm;
        private GraphBuilder? _builder;

        // Une sélection faite par le graphe, recopiée dans la liste : elle ne recentre pas la vue
        private bool _syncingList;

        public GraphWindow()
        {
            InitializeComponent();
        }

        public GraphWindow(GraphViewModel vm) : this()
        {
            _vm = vm;
            DataContext = vm;

            // Héberger le canvas dans le ContentControl
            var host = this.FindControl<ContentControl>("GraphHost")!;
            host.Content = _canvas;

            // Écouter les changements de filtre
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(GraphViewModel.RefreshToken))
                    ReloadGraph();
            };

            // Écouter la sélection d'un nœud dans le canvas
            _canvas.NodeSelected += node =>
            {
                vm.SetSelectedNode(node);
                SelectInList(node);
            };

            // Double-clic sur un nœud : le focus sur lui et ses voisins
            _canvas.NodeFocusRequested += node => vm.FocusOn(node.Id);

            // Changement de langue : les textes composés par le ViewModel sont réécrits (le canvas se redessine seul)
            LocalizationService.Instance.PropertyChanged += OnLanguageChanged;
            Closed += (_, _) => LocalizationService.Instance.PropertyChanged -= OnLanguageChanged;

            ReloadGraph();
        }

        private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LocalizationService.CurrentCulture))
                _vm?.Relocalize();
        }

        private void ReloadGraph()
        {
            if (_vm == null) return;
            var builder = _builder = new GraphBuilder();
            builder.Build(_vm.Root, _vm.BuildFilter());
            _vm.UpdateDisplayed(builder.Nodes);
            _vm.UpdateTiers(builder.AvailableTiers);
            _vm.UpdateObjects(builder.AllObjects);
            // L'héritage des GPO de l'objet sélectionné, quand il n'est pas dessiné partout
            _canvas.SelectionEdges = _vm.ShowGpoInheritance && !_vm.ShowGpoInheritanceEverywhere ? builder.InheritanceOf : null;
            _canvas.LoadGraph(builder.Nodes, builder.Edges, fitWhenSettled: builder.FocusNode is not null);
            _canvas.SetHighlightedPath(_vm.HighlightedPath);
            _vm.SetSelectedNode(null);
            if (builder.FocusNode is { } focus) _canvas.Select(focus);
            _vm.UpdateStats(builder.Nodes.Count, builder.Edges.Count);
        }

        private void OnFitView(object? sender, RoutedEventArgs e) => _canvas.FitView();
        private void OnZoomIn(object? sender, RoutedEventArgs e)   => _canvas.ZoomIn();
        private void OnZoomOut(object? sender, RoutedEventArgs e)  => _canvas.ZoomOut();
        private void OnRelayout(object? sender, RoutedEventArgs e) => _canvas.ReLayout();
        private void OnRefresh(object? sender, RoutedEventArgs e)  => ReloadGraph();
        private void OnClose(object? sender, RoutedEventArgs e)    => Close();

        // La liste : un clic centre la vue sur l'objet et le sélectionne ; un double-clic le met en focus
        private void OnListSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_syncingList || _builder is null) return;
            if (this.FindControl<ListBox>("NodeList")?.SelectedItem is not GraphListItem item) return;
            if (_builder.Nodes.FirstOrDefault(n => n.Id == item.Id) is { } node) _canvas.CenterOn(node);
        }

        private void OnListDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (this.FindControl<ListBox>("NodeList")?.SelectedItem is GraphListItem item) _vm?.FocusOn(item.Id);
        }

        private void SelectInList(GraphNode? node)
        {
            var list = this.FindControl<ListBox>("NodeList");
            if (list is null || _vm is null) return;
            _syncingList = true;
            list.SelectedItem = node is null ? null : _vm.ListItems.FirstOrDefault(i => i.Id == node.Id);
            if (list.SelectedItem is { } selected) list.ScrollIntoView(selected);
            _syncingList = false;
        }

        // Entrée dans la recherche : le focus sur l'objet tapé
        private void OnSearchKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || _vm is null) return;
            _vm.FocusSearchCommand.Execute(null);
            e.Handled = true;
        }
    }
}
