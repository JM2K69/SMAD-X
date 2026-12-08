using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SMADX.Models;
using SMADX.Services;

namespace SMADX.Graph
{
    /// <summary>
    /// Canvas custom Avalonia — rendu force-directed du graphe AD (style BloodHound).
    /// </summary>
    public class GraphCanvas : Control
    {
        // ── Typeface partagé ─────────────────────────────────────────────────
        private static readonly Typeface DefaultTypeface =
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal);

        private static readonly Typeface BoldTypeface =
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold, FontStretch.Normal);

        // ── Couleurs par type ────────────────────────────────────────────────
        private static readonly Dictionary<ADObjectType, Color> NodeColors = new()
        {
            { ADObjectType.Domain,                  Color.FromRgb(0x00, 0x78, 0xD4) },
            { ADObjectType.OrganizationalUnit,      Color.FromRgb(0x10, 0x7C, 0x10) },
            { ADObjectType.User,                    Color.FromRgb(0xCA, 0x50, 0x10) },
            { ADObjectType.Group,                   Color.FromRgb(0x88, 0x17, 0x98) },
            { ADObjectType.Computer,                Color.FromRgb(0x00, 0x4E, 0x8C) },
            { ADObjectType.Policy,                  Color.FromRgb(0xB1, 0x46, 0x00) },
            { ADObjectType.PasswordSettingsObject,  Color.FromRgb(0xC5, 0x07, 0x1F) },
            { ADObjectType.GMSA,                    Color.FromRgb(0x00, 0x64, 0x4D) },
            { ADObjectType.Container,               Color.FromRgb(0x60, 0x60, 0x60) },
        };

        private static readonly Dictionary<EdgeType, Color> EdgeColors = new()
        {
            { EdgeType.MemberOf,        Color.FromRgb(0x88, 0x17, 0x98) },
            { EdgeType.GroupNesting,     Color.FromRgb(0xE0, 0x40, 0xFB) },
            { EdgeType.GpoLink,         Color.FromRgb(0xB1, 0x46, 0x00) },
            { EdgeType.GpoInheritance,  Color.FromRgb(0xD0, 0x80, 0x00) },
            { EdgeType.PsoSubject,      Color.FromRgb(0xC5, 0x07, 0x1F) },
            { EdgeType.ParentChild,     Color.FromRgb(0x60, 0x60, 0x60) },
            { EdgeType.Delegation,      Color.FromRgb(0xFF, 0xB3, 0x00) },  // amber
        };

        private static readonly Dictionary<ADObjectType, string> NodeIcons = new()
        {
            { ADObjectType.Domain,               "🌐" },
            { ADObjectType.OrganizationalUnit,   "📁" },
            { ADObjectType.User,                 "👤" },
            { ADObjectType.Group,                "👥" },
            { ADObjectType.Computer,             "💻" },
            { ADObjectType.Policy,               "📋" },
            { ADObjectType.PasswordSettingsObject,"🔑" },
            { ADObjectType.GMSA,                 "🔐" },
            { ADObjectType.Container,            "📦" },
        };

        // ── État ─────────────────────────────────────────────────────────────
        private List<GraphNode> _nodes = new();
        private List<GraphEdge> _edges = new();

        /// <summary>Chemin d'attaque surligné : nœuds dans l'ordre, de la source au contrôle du domaine.</summary>
        private List<GraphNode> _highlightedPath = new();
        private ForceSimulation? _simulation;

        private double _offsetX, _offsetY;
        private double _scale = 1.0;

        private bool _isPanning;
        private Point _panStart;

        private GraphNode? _dragNode;
        private Point _dragOffset;

        private GraphNode? _hoveredNode;
        private GraphNode? _selectedNode;

        private readonly DispatcherTimer _timer;
        private int _simStepsRemaining;

        // Recadrer quand la disposition est stabilisée (un focus : le petit graphe remplit la vue)
        private bool _fitWhenSettled;

        // Les liens montrés pour l'objet sélectionné seulement (l'héritage des GPO), hors de la disposition
        private IReadOnlyList<GraphEdge> _selectionEdges = Array.Empty<GraphEdge>();

        // Le nombre de liens de chaque nœud, et les repères : les plus reliés, nommés même en vue d'ensemble
        private Dictionary<GraphNode, int> _degree = new();
        private HashSet<GraphNode> _landmarks = new();

        /// <summary>Taille à l'écran (px) à partir de laquelle tous les noms sont dessinés, s'ils ne se chevauchent pas.</summary>
        private const double ReadableLabelSize = 7.5;

        /// <summary>Taille à l'écran (px) des noms mis en avant en vue d'ensemble (sélection, voisins, repères, chemin).</summary>
        private const double OverviewLabelSize = 10.5;

        public event Action<GraphNode?>? NodeSelected;

        /// <summary>Double-clic sur un nœud : le focus sur lui et ses voisins.</summary>
        public event Action<GraphNode>? NodeFocusRequested;

        /// <summary>
        /// Les liens à montrer quand un objet est sélectionné, sans peser sur la disposition : l'héritage des GPO de
        /// l'objet (ou, pour une GPO, les objets qui la reçoivent).
        /// </summary>
        public Func<GraphNode, IReadOnlyList<GraphEdge>>? SelectionEdges { get; set; }

        public GraphCanvas()
        {
            ClipToBounds = true;
            Focusable = true;

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) =>
            {
                if (_simStepsRemaining > 0)
                {
                    _simulation?.Step(2);
                    _simStepsRemaining -= 2;
                    InvalidateVisual();
                }
                else
                {
                    _timer.Stop();
                    // Mise en place terminée : un chemin d'attaque surligné, ou un focus, est recadré pour être lisible
                    if (_highlightedPath.Count > 0 || _fitWhenSettled)
                        FitView();
                }
            };

            // Démarrer le timer uniquement quand le control est dans le visual tree,
            // l'arrêter dès qu'il en est retiré (fermeture de GraphWindow).
            // Même durée de vie pour l'abonnement à la langue : le canvas redessine ses textes quand elle change.
            AttachedToVisualTree += (_, _) =>
            {
                if (_simStepsRemaining > 0) _timer.Start();
                LocalizationService.Instance.PropertyChanged += OnLanguageChanged;
            };
            DetachedFromVisualTree += (_, _) =>
            {
                _timer.Stop();
                LocalizationService.Instance.PropertyChanged -= OnLanguageChanged;
            };
        }

        private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LocalizationService.CurrentCulture))
                InvalidateVisual();
        }

        // ── API publique ──────────────────────────────────────────────────────

        public void LoadGraph(List<GraphNode> nodes, List<GraphEdge> edges, bool fitWhenSettled = false)
        {
            _nodes = nodes;
            _edges = edges;
            _selectedNode = null;
            _selectionEdges = Array.Empty<GraphEdge>();
            _hoveredNode = null;
            _fitWhenSettled = fitWhenSettled;
            _degree = _nodes.ToDictionary(n => n, _ => 0);
            foreach (var edge in _edges)
            {
                if (_degree.ContainsKey(edge.Source)) _degree[edge.Source]++;
                if (_degree.ContainsKey(edge.Target)) _degree[edge.Target]++;
            }
            var landmarks = Math.Clamp(_nodes.Count / 20, 5, 12);
            _landmarks = _nodes.Where(n => _degree[n] > 0).OrderByDescending(n => _degree[n]).ThenBy(n => n.Label, StringComparer.Ordinal)
                .Take(landmarks).ToHashSet();
            _simulation = new ForceSimulation(_nodes, _edges);
            _simStepsRemaining = 300;
            _timer.Start();
            FitView();
            InvalidateVisual();
        }

        /// <summary>Centre la vue sur un nœud, à un zoom où les noms se lisent, et le sélectionne (la liste des objets).</summary>
        public void CenterOn(GraphNode node)
        {
            double bw = Bounds.Width > 0 ? Bounds.Width : 800;
            double bh = Bounds.Height > 0 ? Bounds.Height : 600;
            _scale = Math.Max(_scale, 0.9);
            _offsetX = bw / 2.0 - node.X * _scale;
            _offsetY = bh / 2.0 - node.Y * _scale;
            Select(node);
        }

        /// <summary>Sélectionne un nœud (le focus, après un rechargement) : ses liens et son héritage de GPO sont montrés.</summary>
        public void Select(GraphNode? node)
        {
            _selectedNode = node;
            _selectionEdges = node is not null && SelectionEdges is { } edges ? edges(node) : Array.Empty<GraphEdge>();
            NodeSelected?.Invoke(node);
            InvalidateVisual();
        }

        public void ReLayout()
        {
            var rng = new Random();
            foreach (var n in _nodes)
            {
                double angle = 2 * Math.PI * rng.NextDouble();
                double r = 150 + rng.NextDouble() * 200;
                n.X = Math.Cos(angle) * r;
                n.Y = Math.Sin(angle) * r;
                n.Vx = n.Vy = 0;
            }
            _simulation = new ForceSimulation(_nodes, _edges);
            _simStepsRemaining = 300;
            _timer.Start();
        }

        /// <summary>Cadre tout le graphe, ou le chemin d'attaque surligné s'il y en a un (avec ses abords).</summary>
        public void FitView()
        {
            if (_nodes.Count == 0) return;
            var focus = _highlightedPath.Count > 0 ? _highlightedPath : _nodes;
            double margin = _highlightedPath.Count > 0 ? 300 : 100;
            double minX = focus.Min(n => n.X - n.Radius);
            double maxX = focus.Max(n => n.X + n.Radius);
            double minY = focus.Min(n => n.Y - n.Radius);
            double maxY = focus.Max(n => n.Y + n.Radius);

            double graphW = maxX - minX + margin;
            double graphH = maxY - minY + margin;
            double bw = Bounds.Width > 0 ? Bounds.Width : 800;
            double bh = Bounds.Height > 0 ? Bounds.Height : 600;

            _scale = Math.Min(bw / graphW, bh / graphH);
            _scale = Math.Max(0.05, Math.Min(_scale, 3.0));

            double cx = (minX + maxX) / 2.0;
            double cy = (minY + maxY) / 2.0;
            _offsetX = bw / 2.0 - cx * _scale;
            _offsetY = bh / 2.0 - cy * _scale;
            InvalidateVisual();
        }

        public void ZoomIn()  => Zoom(1.25, new Point(Bounds.Width / 2, Bounds.Height / 2));
        public void ZoomOut() => Zoom(0.80, new Point(Bounds.Width / 2, Bounds.Height / 2));

        private void Zoom(double factor, Point pivot)
        {
            _offsetX = pivot.X - (pivot.X - _offsetX) * factor;
            _offsetY = pivot.Y - (pivot.Y - _offsetY) * factor;
            _scale = Math.Max(0.05, Math.Min(_scale * factor, 6.0));
            InvalidateVisual();
        }

        // ── Rendu ─────────────────────────────────────────────────────────────

        public override void Render(DrawingContext ctx)
        {
            ctx.DrawRectangle(new SolidColorBrush(Color.FromRgb(18, 20, 26)), null,
                new Rect(0, 0, Bounds.Width, Bounds.Height));

            if (_nodes.Count == 0)
            {
                DrawCenteredText(ctx,
                    LocalizationService.Instance["Graph.Empty"],
                    14, Color.FromArgb(160, 180, 180, 180),
                    Bounds.Width / 2, Bounds.Height / 2);
                return;
            }

            var transform = Matrix.CreateScale(_scale, _scale) *
                            Matrix.CreateTranslation(_offsetX, _offsetY);
            using (ctx.PushTransform(transform))
            {
                DrawEdges(ctx);
                DrawHighlightedPath(ctx);
                DrawNodes(ctx);
            }

            DrawLegend(ctx);
            DrawHint(ctx);
            DrawSelectionInfo(ctx);
            DrawTooltip(ctx);
        }

        private void DrawEdges(DrawingContext ctx)
        {
            // Les noms des liens de la sélection (droits délégués, GPO héritées) : lisibles et sans se chevaucher
            var edgeLabels = new List<(string Text, Point At, Color Color)>();
            foreach (var edge in _edges.Concat(_selectionEdges))
            {
                var color = EdgeColors.TryGetValue(edge.Type, out var c) ? c : Colors.Gray;
                bool highlighted = _selectedNode != null &&
                    (edge.Source == _selectedNode || edge.Target == _selectedNode);
                bool dimmed = _selectedNode != null && !highlighted;
                bool isInherited = edge.Type == EdgeType.GpoInheritance;
                bool isNesting   = edge.Type == EdgeType.GroupNesting;

                byte alpha = dimmed ? (byte)20 : (byte)(highlighted ? 255 : (isInherited ? 110 : 150));
                double width = highlighted ? 2.5 : (isInherited ? 1.2 : (isNesting ? 2.0 : 1.0));

                Pen pen;
                if (isInherited)
                {
                    pen = new Pen(
                        new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                        width,
                        new DashStyle(new double[] { 6, 4 }, 0));
                }
                else if (isNesting)
                {
                    pen = new Pen(
                        new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)),
                        width,
                        new DashStyle(new double[] { 3, 3 }, 0));
                }
                else
                {
                    pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), width);
                }

                double sx = edge.Source.X, sy = edge.Source.Y;
                double tx = edge.Target.X, ty = edge.Target.Y;
                double dx = tx - sx, dy = ty - sy;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1) continue;

                double nx = dx / len, ny = dy / len;
                var start = new Point(sx + nx * edge.Source.Radius, sy + ny * edge.Source.Radius);
                var end   = new Point(tx - nx * (edge.Target.Radius + 9), ty - ny * (edge.Target.Radius + 9));

                ctx.DrawLine(pen, start, end);
                if (!dimmed) DrawArrow(ctx, pen, end, nx, ny, 9);

                if (highlighted)
                {
                    string label = isInherited && !string.IsNullOrEmpty(edge.GpoName)
                        ? $"⬇ {edge.GpoName}"
                        : edge.Label;
                    edgeLabels.Add((label, new Point((start.X + end.X) / 2, (start.Y + end.Y) / 2), color));
                }
            }

            if (9 * _scale < 6.5) return;
            var placed = new List<Rect>();
            foreach (var (text, at, color) in edgeLabels)
            {
                var ft = MakeFT(text, 9, Color.FromArgb(220, color.R, color.G, color.B));
                var rect = new Rect(at.X - ft.Width / 2 - 3, at.Y - ft.Height / 2 - 2, ft.Width + 6, ft.Height + 4);
                if (placed.Any(r => r.Intersects(rect))) continue;
                placed.Add(rect);
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(160, 18, 20, 26)), null, rect);
                ctx.DrawText(ft, new Point(rect.X + 3, rect.Y + 2));
            }
        }

        /// <summary>
        /// Surligne un chemin d'attaque (identifiants des nœuds dans l'ordre). Les objets absents du graphe
        /// sont ignorés. Le chemin reste affiché jusqu'au prochain appel.
        /// </summary>
        public void SetHighlightedPath(IReadOnlyList<string> nodeIds)
        {
            var byId = _nodes.ToDictionary(n => n.Id);
            _highlightedPath = nodeIds.Select(id => byId.GetValueOrDefault(id)).OfType<GraphNode>().ToList();
            InvalidateVisual();
        }

        private static readonly Color PathColor = Color.FromRgb(231, 76, 60);

        /// <summary>Trait rouge épais avec flèche entre chaque étape, et anneau rouge autour des nœuds du chemin.</summary>
        private void DrawHighlightedPath(DrawingContext ctx)
        {
            if (_highlightedPath.Count == 0) return;

            var glow = new Pen(new SolidColorBrush(Color.FromArgb(70, PathColor.R, PathColor.G, PathColor.B)), 12);
            var line = new Pen(new SolidColorBrush(PathColor), 4);
            for (var i = 0; i + 1 < _highlightedPath.Count; i++)
            {
                var from = _highlightedPath[i];
                var to = _highlightedPath[i + 1];
                double dx = to.X - from.X, dy = to.Y - from.Y;
                var length = Math.Sqrt(dx * dx + dy * dy);
                if (length < 1) continue;
                double nx = dx / length, ny = dy / length;
                var start = new Point(from.X + nx * from.Radius, from.Y + ny * from.Radius);
                var end = new Point(to.X - nx * (to.Radius + 4), to.Y - ny * (to.Radius + 4));
                ctx.DrawLine(glow, start, end);
                ctx.DrawLine(line, start, end);
                DrawArrow(ctx, line, end, nx, ny, 14);
            }

            var ring = new Pen(new SolidColorBrush(PathColor), 3);
            foreach (var node in _highlightedPath)
                ctx.DrawEllipse(null, ring, new Point(node.X, node.Y), node.Radius + 7, node.Radius + 7);
        }

        private static void DrawArrow(DrawingContext ctx, Pen pen, Point tip, double nx, double ny, double size)
        {
            double px = -ny, py = nx;
            ctx.DrawLine(pen, tip, new Point(tip.X - nx * size + px * size * 0.4, tip.Y - ny * size + py * size * 0.4));
            ctx.DrawLine(pen, tip, new Point(tip.X - nx * size - px * size * 0.4, tip.Y - ny * size - py * size * 0.4));
        }


        private void DrawNodes(DrawingContext ctx)
        {
            // Calculer les nœuds connectés au nœud sélectionné
            HashSet<GraphNode>? connected = null;
            if (_selectedNode != null)
            {
                connected = new HashSet<GraphNode> { _selectedNode };
                foreach (var e in _edges.Concat(_selectionEdges))
                {
                    if (e.Source == _selectedNode) connected.Add(e.Target);
                    if (e.Target == _selectedNode) connected.Add(e.Source);
                }
                // Les étapes du chemin d'attaque ne sont jamais grisées : le chemin reste lisible quelle que soit la sélection
                connected.UnionWith(_highlightedPath);
            }

            // Dessiner d'abord les nœuds non-sélectionnés
            foreach (var node in _nodes)
            {
                if (node == _selectedNode) continue;
                DrawNode(ctx, node, connected);
            }

            // Dessiner le nœud sélectionné en dernier (toujours au-dessus)
            if (_selectedNode != null)
                DrawNode(ctx, _selectedNode, connected);

            DrawLabels(ctx, connected);
        }

        /// <summary>
        /// Les noms des nœuds, par-dessus les nœuds. Au zoom où ils se lisent, tous ; en vue d'ensemble, seulement
        /// l'objet sélectionné et ses voisins, le nœud survolé, le chemin d'attaque et les objets les plus reliés,
        /// à une taille lisible à l'écran. Un nom n'en recouvre jamais un autre : les plus importants passent d'abord,
        /// les autres attendent le zoom (le survol donne toujours le nom).
        /// </summary>
        private void DrawLabels(DrawingContext ctx, HashSet<GraphNode>? connected)
        {
            bool readable = 11 * _scale >= ReadableLabelSize;
            var path = _highlightedPath.ToHashSet();
            int Rank(GraphNode n) =>
                n == _selectedNode ? 0 : n == _hoveredNode ? 1 : path.Contains(n) ? 2
                : connected?.Contains(n) == true ? 3 : _landmarks.Contains(n) ? 4 : 5;
            var candidates = _nodes
                .Where(n => connected == null || connected.Contains(n) || n == _hoveredNode)
                .Select(n => (Node: n, Rank: Rank(n)))
                .Where(c => readable || c.Rank <= 4)
                .OrderBy(c => c.Rank).ThenByDescending(c => _degree.GetValueOrDefault(c.Node)).ToList();

            // Le nœud sélectionné et le nœud survolé restent visibles : aucun autre nom ne passe sur eux (ni sur le halo)
            var placed = new List<Rect>();
            foreach (var node in new[] { _selectedNode, _hoveredNode }.OfType<GraphNode>())
            {
                double halo = node.Radius + 18;
                placed.Add(new Rect(node.X - halo, node.Y - halo, 2 * halo, 2 * halo));
            }
            foreach (var (node, rank) in candidates)
            {
                bool isSel = node == _selectedNode;
                // En vue d'ensemble, un nom mis en avant garde une taille lisible à l'écran
                double size = readable ? 11 : OverviewLabelSize / _scale;
                var color = isSel ? Colors.White : Color.FromArgb(225, 225, 225, 225);
                var ft = MakeFTWith(Truncate(node.Label, 22), size, new SolidColorBrush(color), isSel ? BoldTypeface : DefaultTypeface);
                double pad = size * 0.27;
                var rect = new Rect(node.X - ft.Width / 2 - pad, node.Y + node.Radius + size * 0.4, ft.Width + 2 * pad, ft.Height + pad * 0.6);
                if (rank > 1 && placed.Any(r => r.Intersects(rect))) continue;
                placed.Add(rect);
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(165, 18, 20, 26)), null, rect);
                ctx.DrawText(ft, new Point(rect.X + pad, rect.Y + pad * 0.3));
            }
        }

        private void DrawNode(DrawingContext ctx, GraphNode node, HashSet<GraphNode>? connected)
        {
            var baseColor = NodeColors.TryGetValue(node.NodeType, out var nc) ? nc : Colors.Gray;
            bool isSel  = node == _selectedNode;
            bool isHov  = node == _hoveredNode && !isSel;
            bool isDim  = connected != null && !connected.Contains(node);
            var center  = new Point(node.X, node.Y);

            // ── Halo de sélection jaune vif ──────────────────────────────────
            if (isSel)
            {
                // Anneau externe pulsé (double ring)
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 215, 0)), 12),
                    center, node.Radius + 18, node.Radius + 18);
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 215, 0)), 3),
                    center, node.Radius + 9, node.Radius + 9);
            }

            // ── Halo hover ───────────────────────────────────────────────────
            if (isHov)
            {
                ctx.DrawEllipse(
                    new SolidColorBrush(Color.FromArgb(50, baseColor.R, baseColor.G, baseColor.B)),
                    new Pen(new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)), 1.5),
                    center, node.Radius + 8, node.Radius + 8);
            }

            // ── Cercle principal ─────────────────────────────────────────────
            byte dimAlpha = (byte)(isDim ? 50 : 255);
            double br = isSel ? 1.25 : isHov ? 1.12 : 1.0;
            var fillColor = ScaleBrightness(baseColor, br);
            var fill = new SolidColorBrush(Color.FromArgb(dimAlpha, fillColor.R, fillColor.G, fillColor.B));
            var borderAlpha = (byte)(isDim ? 40 : (isSel ? 255 : 180));
            var border = new Pen(new SolidColorBrush(Color.FromArgb(borderAlpha, 255, 255, 255)),
                                 isSel ? 2.5 : 1.2);
            ctx.DrawEllipse(fill, border, center, node.Radius, node.Radius);

            // ── Icône ────────────────────────────────────────────────────────
            var icon = NodeIcons.TryGetValue(node.NodeType, out var ic) ? ic : "?";
            double iconSize = node.Radius * 0.85;
            var iconBrush = new SolidColorBrush(Color.FromArgb(dimAlpha, 255, 255, 255));
            var ift = MakeFT(icon, iconSize, iconBrush);
            ctx.DrawText(ift, new Point(node.X - ift.Width / 2, node.Y - ift.Height / 2));

            // Le nom est dessiné à part, par-dessus tous les nœuds (DrawLabels)

            // ── Tier badge, seulement si le nœud est assez grand à l'écran pour le porter ──
            if (!string.IsNullOrEmpty(node.Tier) && !isDim && (node.Radius * _scale >= 12 || isSel))
            {
                var tft = MakeFT(node.Tier, 8, Colors.White);
                double bx = node.X + node.Radius * 0.55 - tft.Width / 2;
                double by = node.Y - node.Radius * 0.85;
                ctx.DrawEllipse(new SolidColorBrush(Color.FromRgb(60, 60, 60)), null,
                    new Point(bx + tft.Width / 2, by + tft.Height / 2),
                    tft.Width / 2 + 5, tft.Height / 2 + 3);
                ctx.DrawText(tft, new Point(bx, by));
            }
        }

        private void DrawLegend(DrawingContext ctx)
        {
            var loc = LocalizationService.Instance;
            var labelColor = Color.FromArgb(200, 220, 220, 220);
            var nodeEntries = new[]
            {
                ADObjectType.Domain,
                ADObjectType.OrganizationalUnit,
                ADObjectType.User,
                ADObjectType.Group,
                ADObjectType.Computer,
                ADObjectType.Policy,
                ADObjectType.PasswordSettingsObject,
                ADObjectType.GMSA,
                ADObjectType.Container,
            }.Select(type => (type, text: MakeFT(loc[$"ObjectType.{type}"], 11, labelColor))).ToArray();

            // Arêtes de légende (trait plein + pointillé pour héritage)
            var edgeEntries = new (Color color, bool dashed, string label)[]
            {
                (EdgeColors[EdgeType.GpoLink],        false, loc["Relation.GpoLink"]),
                (EdgeColors[EdgeType.GpoInheritance], true,  loc["Relation.GpoInheritance"]),
                (EdgeColors[EdgeType.MemberOf],       false, loc["Relation.MemberOf"]),
                (EdgeColors[EdgeType.GroupNesting],   true,  loc["Relation.GroupNesting"]),
                (EdgeColors[EdgeType.PsoSubject],     false, loc["Relation.PsoSubject"]),
                (EdgeColors[EdgeType.Delegation],     false, loc["Relation.Delegation"]),
            }.Select(e => (e.color, e.dashed, text: MakeFT(e.label, 11, labelColor))).ToArray();

            var title = MakeFT(loc["Graph.Legend"], 11, Color.FromArgb(200, 255, 255, 255));

            const double lx = 10;
            double ly = 10;
            const double rowH = 20;
            double boxH = rowH * (nodeEntries.Length + edgeEntries.Length + 2) + 14;
            // Largeur selon les libellés traduits, jamais moins que les 145 px d'origine
            double boxW = Math.Max(145, Math.Max(title.Width,
                Math.Max(nodeEntries.Max(e => e.text.Width), edgeEntries.Max(e => e.text.Width))) + 30);

            ctx.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(170, 18, 20, 26)),
                new Pen(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), 1),
                new Rect(lx - 4, ly - 4, boxW, boxH));

            ctx.DrawText(title, new Point(lx + 2, ly));
            ly += rowH;

            foreach (var (type, text) in nodeEntries)
            {
                var color = NodeColors.TryGetValue(type, out var c) ? c : Colors.Gray;
                ctx.DrawEllipse(new SolidColorBrush(color), null, new Point(lx + 7, ly + 7), 7, 7);
                ctx.DrawText(text, new Point(lx + 20, ly + 1));
                ly += rowH;
            }

            // Séparateur
            ctx.DrawLine(
                new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 1),
                new Point(lx, ly), new Point(lx + boxW - 12, ly));
            ly += 6;

            foreach (var (color, dashed, text) in edgeEntries)
            {
                Pen linePen = dashed
                    ? new Pen(new SolidColorBrush(Color.FromArgb(200, color.R, color.G, color.B)), 1.5,
                        new DashStyle(new double[] { 5, 3 }, 0))
                    : new Pen(new SolidColorBrush(Color.FromArgb(200, color.R, color.G, color.B)), 1.5);
                ctx.DrawLine(linePen, new Point(lx + 2, ly + 8), new Point(lx + 18, ly + 8));
                ctx.DrawText(text, new Point(lx + 22, ly + 1));
                ly += rowH;
            }
        }

        private void DrawHint(DrawingContext ctx)
        {
            string hint = string.Format(LocalizationService.Instance["Graph.Hint"], _nodes.Count, _edges.Count);
            var ft = MakeFT(hint, 11, Color.FromArgb(120, 200, 200, 200));
            ctx.DrawText(ft, new Point(Bounds.Width / 2 - ft.Width / 2, Bounds.Height - 22));
        }

        private void DrawSelectionInfo(DrawingContext ctx)
        {
            var node = _selectedNode;
            if (node == null) return;

            // Compter les connexions
            int connIn  = _edges.Count(e => e.Target == node);
            int connOut = _edges.Count(e => e.Source == node);

            var loc = LocalizationService.Instance;
            string typeName = loc[$"ObjectType.{node.NodeType}"];
            string line1 = node.Label;
            string line2 = string.Format(loc["Graph.Selection.Type"], typeName);
            string line3 = string.Format(loc["Graph.Selection.Relations"], connIn, connOut);
            if (!string.IsNullOrEmpty(node.Tier))
                line3 += $"   {node.Tier}";

            var ft1 = MakeFTWith(line1, 13, new SolidColorBrush(Colors.White), BoldTypeface);
            var ft2 = MakeFT(line2, 11, Color.FromArgb(200, 200, 200, 200));
            var ft3 = MakeFT(line3, 11, Color.FromArgb(160, 180, 180, 180));

            double panelW = Math.Max(ft1.Width, Math.Max(ft2.Width, ft3.Width)) + 20;
            double panelH = ft1.Height + ft2.Height + ft3.Height + 18;
            double px = Bounds.Width - panelW - 10;
            double py = 10;

            // Fond avec bordure jaune pour indiquer la sélection
            ctx.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(210, 18, 20, 26)),
                new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 215, 0)), 1.5),
                new Rect(px, py, panelW, panelH), 6, 6);

            // Pastille couleur du type
            var nodeColor = NodeColors.TryGetValue(node.NodeType, out var nc) ? nc : Colors.Gray;
            ctx.DrawEllipse(new SolidColorBrush(nodeColor), null,
                new Point(px + 12, py + 11), 6, 6);

            double ty = py + 6;
            ctx.DrawText(ft1, new Point(px + 24, ty));
            ty += ft1.Height + 3;
            ctx.DrawText(ft2, new Point(px + 10, ty));
            ty += ft2.Height + 2;
            ctx.DrawText(ft3, new Point(px + 10, ty));
        }

        private void DrawTooltip(DrawingContext ctx)
        {
            var node = _hoveredNode;
            if (node == null || node == _selectedNode) return;

            // Position en coordonnées écran du nœud
            double sx = node.X * _scale + _offsetX;
            double sy = node.Y * _scale + _offsetY;

            string text = node.Label + " (" + LocalizationService.Instance[$"ObjectType.{node.NodeType}"] + ")";
            var ft = MakeFT(text, 11, Colors.White);
            double tw = ft.Width + 12, th = ft.Height + 8;
            double tx = sx - tw / 2;
            double ty = sy - node.Radius * _scale - th - 6;
            tx = Math.Max(2, Math.Min(tx, Bounds.Width - tw - 2));
            ty = Math.Max(2, ty);

            ctx.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(220, 30, 32, 40)),
                new Pen(new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)), 1),
                new Rect(tx, ty, tw, th), 4, 4);
            ctx.DrawText(ft, new Point(tx + 6, ty + 4));
        }

        private void DrawCenteredText(DrawingContext ctx, string text, double size, Color color, double cx, double cy)
        {
            var ft = MakeFT(text, size, color);
            ctx.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Height / 2));
        }

        // ── Helpers FormattedText ─────────────────────────────────────────────
        // Les pictogrammes (icônes des nœuds, « ⬇ » des arêtes d'héritage) sont dessinés au trait : GraphSymbols.

        private static FormattedText MakeFT(string text, double size, Color color)
            => MakeFTWith(text, size, new SolidColorBrush(color), DefaultTypeface);

        private static FormattedText MakeFT(string text, double size, IBrush brush)
            => MakeFTWith(text, size, brush, DefaultTypeface);

        private static FormattedText MakeFTWith(string text, double size, IBrush brush, Typeface typeface)
            => GraphSymbols.Draw(new FormattedText(text,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                size,
                brush), text);

        // ── Interactions ──────────────────────────────────────────────────────

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var pos = e.GetPosition(this);
            double factor = e.Delta.Y > 0 ? 1.12 : 1.0 / 1.12;
            Zoom(factor, pos);
            e.Handled = true;
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var pos = e.GetPosition(this);
            var world = ScreenToWorld(pos);
            var hit = HitTest(world);

            if (hit != null && e.ClickCount == 2)
            {
                // Double-clic : le focus sur ce nœud (la fenêtre recharge le graphe autour de lui)
                e.Handled = true;
                NodeFocusRequested?.Invoke(hit);
                return;
            }
            if (hit != null)
            {
                _dragNode = hit;
                _dragOffset = new Point(hit.X - world.X, hit.Y - world.Y);
                hit.IsDragging = true;
                Select(hit);
            }
            else
            {
                _isPanning = true;
                _panStart  = new Point(pos.X - _offsetX, pos.Y - _offsetY);
                Select(null);
            }
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var pos   = e.GetPosition(this);
            var world = ScreenToWorld(pos);

            if (_dragNode != null)
            {
                _dragNode.X  = world.X + _dragOffset.X;
                _dragNode.Y  = world.Y + _dragOffset.Y;
                _dragNode.Vx = _dragNode.Vy = 0;
                InvalidateVisual();
            }
            else if (_isPanning)
            {
                _offsetX = pos.X - _panStart.X;
                _offsetY = pos.Y - _panStart.Y;
                InvalidateVisual();
            }
            else
            {
                var prev = _hoveredNode;
                _hoveredNode = HitTest(world);
                if (_hoveredNode != prev)
                {
                    Cursor = _hoveredNode != null
                        ? new Cursor(StandardCursorType.Hand)
                        : Cursor.Default;
                    InvalidateVisual();
                }
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (_dragNode != null)
            {
                _dragNode.IsDragging = false;
                _dragNode = null;
            }
            _isPanning = false;
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            if (_hoveredNode != null)
            {
                _hoveredNode = null;
                Cursor = Cursor.Default;
                InvalidateVisual();
            }
        }

        // ── Utilitaires ───────────────────────────────────────────────────────

        private Point ScreenToWorld(Point screen)
            => new Point((screen.X - _offsetX) / _scale, (screen.Y - _offsetY) / _scale);

        private GraphNode? HitTest(Point world)
        {
            foreach (var n in _nodes)
            {
                double dx = world.X - n.X, dy = world.Y - n.Y;
                if (dx * dx + dy * dy <= (n.Radius + 8) * (n.Radius + 8))
                    return n;
            }
            return null;
        }

        private static Color ScaleBrightness(Color c, double factor)
        {
            byte Clamp(double v) => (byte)Math.Max(0, Math.Min(255, v));
            return Color.FromRgb(Clamp(c.R * factor), Clamp(c.G * factor), Clamp(c.B * factor));
        }

        private static string Truncate(string s, int max)
            => s.Length <= max ? s : s[..max] + "…";

        // ── Export JPEG ───────────────────────────────────────────────────────

        /// <summary>
        /// Exporte l'arborescence du graphe en JPEG dans le fichier spécifié.
        /// </summary>
        public Task ExportToJpegAsync(string filePath)
        {
            int width  = (int)(Bounds.Width  > 0 ? Bounds.Width  : 1920);
            int height = (int)(Bounds.Height > 0 ? Bounds.Height : 1080);

            var pixelSize   = new PixelSize(width, height);
            var dpi         = new Vector(96, 96);
            using var bitmap = new RenderTargetBitmap(pixelSize, dpi);

            bitmap.Render(this);

            // Avalonia ne supporte pas JPEG natif — on encode en PNG puis on réencode en JPEG
            // via le codec SixLabors si disponible ; sinon on sauvegarde en PNG avec extension .jpg.
            using var pngStream = new MemoryStream();
            bitmap.Save(pngStream);
            pngStream.Position = 0;

            // Écriture directe de la bitmap PNG comme JPEG (qualité 90)
            // Avalonia 12 n'a pas d'encodeur JPEG intégré : on utilise la méthode Save() en PNG
            // et on renomme. Pour un vrai JPEG, intégrer SixLabors.ImageSharp ou SkiaSharp.
            using var fs = File.Create(filePath);
            bitmap.Save(fs);

            return Task.CompletedTask;
        }
    }
}
