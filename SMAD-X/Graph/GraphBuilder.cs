using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Graph
{
    /// <summary>
    /// Construit le graphe de relations depuis l'arbre ADObject et applique un layout force-directed. Les filtres
    /// (GraphFilter) choisissent les liens, les types d'objets, les tiers et le focus ; l'héritage des GPO, qui fait
    /// l'essentiel des arêtes d'un grand domaine, est gardé à part et donné pour l'objet sélectionné (InheritanceOf).
    /// </summary>
    public class GraphBuilder
    {
        public List<GraphNode> Nodes { get; } = new();
        public List<GraphEdge> Edges { get; } = new();

        /// <summary>Tous les objets du domaine (identifiant, nom, type), filtrés ou non : la recherche du focus.</summary>
        public List<(string Id, string Label, ADObjectType Type)> AllObjects { get; } = new();

        /// <summary>Les tiers portés par les objets du domaine, quel que soit le modèle ; « » s'il y a des objets sans tier.</summary>
        public List<string> AvailableTiers { get; } = new();

        /// <summary>Le nœud du focus, s'il est dans le graphe.</summary>
        public GraphNode? FocusNode { get; private set; }

        private readonly Dictionary<string, GraphNode> _nodeMap = new();

        // Index nom → ADObject pour la résolution transitive
        private readonly Dictionary<string, ADObject> _objectMap = new();

        // L'héritage des GPO, hors du graphe quand il n'est pas dessiné partout : donné à la sélection
        private readonly List<GraphEdge> _inheritance = new();

        public void Build(ADObject root, GraphFilter filter)
        {
            Nodes.Clear();
            Edges.Clear();
            AllObjects.Clear();
            AvailableTiers.Clear();
            FocusNode = null;
            _nodeMap.Clear();
            _objectMap.Clear();
            _inheritance.Clear();

            // Collecter tous les objets
            var allObjects = new List<ADObject>();
            CollectAll(root, allObjects);

            // Créer les nœuds
            foreach (var obj in allObjects)
            {
                var node = new GraphNode(obj.Id.ToString(), obj.Name, obj.Type, obj.Tier);
                Nodes.Add(node);
                _nodeMap[obj.Name]   = node;
                _objectMap[obj.Name] = obj;
                AllObjects.Add((node.Id, obj.Name, obj.Type));
            }
            AvailableTiers.AddRange(allObjects.Select(o => o.Tier ?? "").Distinct()
                .OrderBy(t => t.Length == 0 ? 1 : 0).ThenBy(t => t, StringComparer.Ordinal));
            if (AvailableTiers is [""]) AvailableTiers.Clear();

            // Arêtes de hiérarchie parent-enfant (optionnel)
            if (filter.ShowHierarchy)
            {
                foreach (var obj in allObjects)
                {
                    foreach (var child in obj.Children)
                    {
                        if (_nodeMap.TryGetValue(obj.Name, out var srcNode) &&
                            _nodeMap.TryGetValue(child.Name, out var tgtNode))
                        {
                            Edges.Add(new GraphEdge(srcNode, tgtNode, EdgeType.ParentChild));
                        }
                    }
                }
            }

            // ── MemberOf (User/Computer/GMSA → Group) : direct, ou transitif sur toute la chaîne ──
            if (filter.ShowMemberOf)
            {
                foreach (var obj in allObjects.Where(o =>
                    o.Type is ADObjectType.User or ADObjectType.Computer or ADObjectType.GMSA
                    && o.MemberOf.Count > 0))
                {
                    if (!_nodeMap.TryGetValue(obj.Name, out var srcNode)) continue;
                    foreach (var group in Memberships(obj, filter.TransitiveMembership))
                        if (_nodeMap.TryGetValue(group, out var tgtNode))
                            Edges.Add(new GraphEdge(srcNode, tgtNode, EdgeType.MemberOf));
                }
            }

            // ── Group-in-Group : direct, ou transitif ──
            if (filter.ShowGroupNesting)
            {
                foreach (var obj in allObjects.Where(o =>
                    o.Type == ADObjectType.Group && o.MemberOf.Count > 0))
                {
                    if (!_nodeMap.TryGetValue(obj.Name, out var srcNode)) continue;
                    foreach (var group in Memberships(obj, filter.TransitiveMembership))
                        if (_nodeMap.TryGetValue(group, out var tgtNode) && tgtNode != srcNode)
                            Edges.Add(new GraphEdge(srcNode, tgtNode, EdgeType.GroupNesting));
                }
            }

            // ── GPO Links (Domain + OU) ──
            if (filter.ShowGpoLinks)
            {
                foreach (var container in allObjects.Where(o =>
                    (o.Type == ADObjectType.OrganizationalUnit || o.Type == ADObjectType.Domain)
                    && o.LinkedGPOs.Count > 0))
                {
                    if (!_nodeMap.TryGetValue(container.Name, out var srcNode)) continue;
                    foreach (var gpo in container.LinkedGPOs)
                    {
                        if (_nodeMap.TryGetValue(gpo, out var tgtNode))
                            Edges.Add(new GraphEdge(srcNode, tgtNode, EdgeType.GpoLink) { Enforced = container.IsEnforced(gpo) });
                    }
                }
            }

            // ── GPO Héritage : propagation récursive sur toute la profondeur, dessinée partout ou à la sélection ──
            if (filter.ShowGpoInheritance)
            {
                // Ne lancer la propagation que depuis les racines (Domain, ou OUs sans parent OU)
                foreach (var container in allObjects.Where(o =>
                    o.Type == ADObjectType.Domain ||
                    (o.Type == ADObjectType.OrganizationalUnit && o.LinkedGPOs.Count > 0)))
                {
                    foreach (var gpoName in container.LinkedGPOs)
                    {
                        if (!_nodeMap.TryGetValue(gpoName, out var gpoNode)) continue;
                        PropagateGpoInheritance(container, gpoNode, gpoName, container.IsEnforced(gpoName));
                    }
                }
                if (filter.GpoInheritanceEverywhere) Edges.AddRange(_inheritance);
            }

            // ── PSO Subjects ──
            if (filter.ShowPsoLinks)
            {
                foreach (var pso in allObjects.Where(o =>
                    o.Type == ADObjectType.PasswordSettingsObject && o.PSOAppliesTo.Count > 0))
                {
                    if (!_nodeMap.TryGetValue(pso.Name, out var srcNode)) continue;
                    foreach (var t in pso.PSOAppliesTo)
                    {
                        if (_nodeMap.TryGetValue(t, out var tgtNode))
                            Edges.Add(new GraphEdge(srcNode, tgtNode, EdgeType.PsoSubject));
                    }
                }
            }

            // ── Delegations ACL : trustee → OU/Container cible ──
            if (filter.ShowDelegations)
            {
                var seen = new HashSet<(GraphNode, GraphNode, string)>();
                foreach (var obj in allObjects.Where(o => o.Delegations.Count > 0))
                {
                    if (!_nodeMap.TryGetValue(obj.Name, out var targetNode)) continue;

                    foreach (var del in obj.Delegations)
                    {
                        if (!_nodeMap.TryGetValue(del.TrusteeName, out var trusteeNode)) continue;
                        if (seen.Add((trusteeNode, targetNode, del.Right)))
                            Edges.Add(new GraphEdge(trusteeNode, targetNode, EdgeType.Delegation, del.Right));
                    }
                }
            }

            var focus = filter.FocusId is { } focusId ? Nodes.FirstOrDefault(n => n.Id == focusId) : null;
            // Les objets toujours dessinés : l'objet du focus, et les étapes du chemin d'attaque surligné
            var kept = Nodes.Where(n => n == focus || filter.KeptIds.Contains(n.Id)).ToHashSet();

            // Les types d'objets et les tiers masqués (les objets toujours dessinés restent, même s'ils en font partie)
            if (filter.HiddenTypes.Count > 0 || filter.HiddenTiers.Count > 0)
            {
                bool Hidden(GraphNode n) => !kept.Contains(n) &&
                    (filter.HiddenTypes.Contains(n.NodeType == ADObjectType.Domain ? ADObjectType.OrganizationalUnit : n.NodeType)
                     || filter.HiddenTiers.Contains(n.Tier ?? ""));
                var hidden = Nodes.Where(Hidden).ToHashSet();
                Nodes.RemoveAll(hidden.Contains);
                Edges.RemoveAll(e => hidden.Contains(e.Source) || hidden.Contains(e.Target));
                _inheritance.RemoveAll(e => hidden.Contains(e.Source) || hidden.Contains(e.Target));
            }

            // Le focus : l'objet et ses voisins, jusqu'à la profondeur choisie (les liens sont suivis dans les deux sens)
            if (focus is not null)
            {
                var reached = new HashSet<GraphNode> { focus };
                var frontier = new List<GraphNode> { focus };
                for (var depth = 0; depth < Math.Max(1, filter.FocusDepth) && frontier.Count > 0; depth++)
                {
                    var next = new List<GraphNode>();
                    foreach (var edge in Edges)
                    {
                        if (frontier.Contains(edge.Source) && reached.Add(edge.Target)) next.Add(edge.Target);
                        else if (frontier.Contains(edge.Target) && reached.Add(edge.Source)) next.Add(edge.Source);
                    }
                    frontier = next;
                }
                // Les GPO que l'objet reçoit (ou les objets qui reçoivent la GPO) font partie de son voisinage
                if (filter.ShowGpoInheritance && !filter.GpoInheritanceEverywhere)
                    foreach (var edge in InheritanceOfNode(focus))
                        reached.Add(edge.Source == focus ? edge.Target : edge.Source);
                // Le chemin d'attaque reste entier, même si ses étapes ne sont pas voisines de l'objet du focus
                reached.UnionWith(kept);
                Nodes.RemoveAll(n => !reached.Contains(n));
                Edges.RemoveAll(e => !reached.Contains(e.Source) || !reached.Contains(e.Target));
                FocusNode = focus;
            }

            // Supprimer les nœuds isolés si le filtre le demande (le focus et le chemin d'attaque restent toujours)
            if (!filter.ShowIsolated)
            {
                var connected = new HashSet<GraphNode>(
                    Edges.SelectMany(e => new[] { e.Source, e.Target }));
                connected.UnionWith(kept);
                if (FocusNode is not null)
                {
                    connected.Add(FocusNode);
                    foreach (var edge in InheritanceOfNode(FocusNode))
                    {
                        connected.Add(edge.Source);
                        connected.Add(edge.Target);
                    }
                }
                Nodes.RemoveAll(n => !connected.Contains(n));
            }

            ApplyInitialLayout();
        }

        /// <summary>
        /// L'héritage des GPO d'un objet affiché : les GPO qu'il reçoit de ses OU parentes, ou, pour une GPO, les objets
        /// qui la reçoivent par héritage. Seulement entre objets affichés.
        /// </summary>
        public IReadOnlyList<GraphEdge> InheritanceOf(GraphNode node)
        {
            var shown = Nodes.ToHashSet();
            return InheritanceOfNode(node).Where(e => shown.Contains(e.Source) && shown.Contains(e.Target)).ToList();
        }

        private IEnumerable<GraphEdge> InheritanceOfNode(GraphNode node) =>
            node.NodeType == ADObjectType.Policy
                ? _inheritance.Where(e => e.Target == node)
                : _inheritance.Where(e => e.Source == node);

        // Les groupes d'un objet : ceux dont il est directement membre, ou toute la chaîne (le groupe du groupe…)
        private IEnumerable<string> Memberships(ADObject obj, bool transitive)
        {
            if (!transitive) return obj.MemberOf.Distinct();
            var visited = new List<string>();
            var queue = new Queue<string>(obj.MemberOf);
            while (queue.Count > 0)
            {
                var name = queue.Dequeue();
                if (visited.Contains(name)) continue;
                visited.Add(name);
                if (_objectMap.TryGetValue(name, out var group))
                    foreach (var parent in group.MemberOf)
                        if (!visited.Contains(parent)) queue.Enqueue(parent);
            }
            return visited;
        }

        /// <summary>
        /// Positionne les nœuds en cercle avant la simulation
        /// </summary>
        private void ApplyInitialLayout()
        {
            var rng = new Random(42);
            for (int i = 0; i < Nodes.Count; i++)
            {
                double angle = 2 * Math.PI * i / Math.Max(1, Nodes.Count);
                double r = 200 + rng.NextDouble() * 100;
                Nodes[i].X = Math.Cos(angle) * r;
                Nodes[i].Y = Math.Sin(angle) * r;
            }
        }

        /// <summary>
        /// Propage une arête d'héritage GPO de manière récursive et illimitée en profondeur.
        /// Traverse tous les types de conteneurs enfants (OU et Container) pour ne pas rater
        /// des OUs imbriquées dans des Containers intermédiaires.
        /// </summary>
        private void PropagateGpoInheritance(ADObject parent, GraphNode gpoNode, string gpoName, bool enforced)
        {
            foreach (var child in parent.Children)
            {
                if (child.Type == ADObjectType.OrganizationalUnit)
                {
                    if (!_nodeMap.TryGetValue(child.Name, out var childNode)) continue;

                    bool hasDirectLink = child.LinkedGPOs.Contains(gpoName);
                    if (!hasDirectLink) AddInheritance(childNode, gpoNode, gpoName, enforced);

                    // Propager dans la sous-OU (OUs imbriquées + objets enfants)
                    PropagateGpoInheritance(child, gpoNode, gpoName, enforced);
                }
                else if (child.Type == ADObjectType.Container)
                {
                    // Traverser les Containers sans ajouter d'arête
                    PropagateGpoInheritance(child, gpoNode, gpoName, enforced);
                }
                else if (child.Type is ADObjectType.Computer or ADObjectType.User or ADObjectType.GMSA)
                {
                    // Les objets dans une OU héritent des GPOs de leur OU parente
                    if (_nodeMap.TryGetValue(child.Name, out var childNode))
                        AddInheritance(childNode, gpoNode, gpoName, enforced);
                }
            }
        }

        private void AddInheritance(GraphNode child, GraphNode gpo, string gpoName, bool enforced)
        {
            if (!_inheritance.Any(e => e.Source == child && e.Target == gpo))
                _inheritance.Add(new GraphEdge(child, gpo, EdgeType.GpoInheritance, gpoName) { Enforced = enforced });
        }

        private static void CollectAll(ADObject obj, List<ADObject> result)
        {
            result.Add(obj);
            foreach (var child in obj.Children)
                CollectAll(child, result);
        }
    }
}
