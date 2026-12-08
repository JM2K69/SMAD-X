using System;
using System.Collections.Generic;
using System.Linq;

namespace SMADX.Graph
{
    /// <summary>
    /// Simulation force-directed (Fruchterman-Reingold simplifié) pour positionner les nœuds. La répulsion grandit
    /// avec le nombre de nœuds, et une passe d'anti-collision écarte deux nœuds qui se chevauchent, en laissant la
    /// place d'un nom entre eux.
    /// </summary>
    public class ForceSimulation
    {
        private const double RepulsionK = 8000.0;
        private const double AttractionK = 0.05;
        private const double Damping = 0.85;
        private const double MaxDisplace = 30.0;

        /// <summary>
        /// Une légère gravité vers le centre : sans elle, les petits groupes sans lien avec le reste s'éloignent sans
        /// fin, et « Ajuster » rétrécit le graphe pour les cadrer.
        /// </summary>
        private const double Gravity = 0.012;

        /// <summary>L'écart minimal entre les bords de deux nœuds : la place d'un nom sous le nœud.</summary>
        public const double CollisionGap = 18.0;

        private readonly List<GraphNode> _nodes;
        private readonly List<GraphEdge> _edges;
        private readonly double _repulsion;

        public ForceSimulation(List<GraphNode> nodes, List<GraphEdge> edges)
        {
            _nodes = nodes;
            _edges = edges;
            // Un grand graphe s'étale davantage : au-delà de 80 nœuds, la répulsion croît comme la racine du nombre
            _repulsion = RepulsionK * Math.Max(1.0, Math.Sqrt(nodes.Count / 80.0));
        }

        /// <summary>
        /// Effectue N itérations de simulation
        /// </summary>
        public void Step(int iterations = 1)
        {
            for (int iter = 0; iter < iterations; iter++)
            {
                // Reset forces, et la gravité vers le centre
                foreach (var n in _nodes) { n.Fx = -Gravity * n.X; n.Fy = -Gravity * n.Y; }

                // Répulsion entre tous les nœuds
                for (int i = 0; i < _nodes.Count; i++)
                {
                    for (int j = i + 1; j < _nodes.Count; j++)
                    {
                        var a = _nodes[i];
                        var b = _nodes[j];
                        double dx = a.X - b.X;
                        double dy = a.Y - b.Y;
                        double distSq = dx * dx + dy * dy + 1.0;
                        double dist = Math.Sqrt(distSq);
                        double force = _repulsion / distSq;
                        double fx = force * dx / dist;
                        double fy = force * dy / dist;
                        a.Fx += fx; a.Fy += fy;
                        b.Fx -= fx; b.Fy -= fy;
                    }
                }

                // Attraction le long des arêtes
                foreach (var edge in _edges)
                {
                    var a = edge.Source;
                    var b = edge.Target;
                    double dx = b.X - a.X;
                    double dy = b.Y - a.Y;
                    double dist = Math.Sqrt(dx * dx + dy * dy) + 0.001;
                    double force = AttractionK * dist;
                    double fx = force * dx / dist;
                    double fy = force * dy / dist;
                    a.Fx += fx; a.Fy += fy;
                    b.Fx -= fx; b.Fy -= fy;
                }

                // Mise à jour des positions (ne pas déplacer les nœuds en drag)
                foreach (var n in _nodes)
                {
                    if (n.IsDragging) continue;
                    n.Vx = (n.Vx + n.Fx) * Damping;
                    n.Vy = (n.Vy + n.Fy) * Damping;
                    double disp = Math.Sqrt(n.Vx * n.Vx + n.Vy * n.Vy);
                    if (disp > MaxDisplace)
                    {
                        n.Vx = n.Vx / disp * MaxDisplace;
                        n.Vy = n.Vy / disp * MaxDisplace;
                    }
                    n.X += n.Vx;
                    n.Y += n.Vy;
                }

                ResolveCollisions();
            }
        }

        /// <summary>
        /// Anti-collision : deux nœuds plus proches que leurs rayons et l'écart minimal sont écartés, chacun de la
        /// moitié du chevauchement (un nœud tenu à la souris ne bouge pas : l'autre fait tout le chemin).
        /// </summary>
        private void ResolveCollisions()
        {
            // Écarter une paire peut en rapprocher une autre : plusieurs passes, jusqu'à ce que plus rien ne se chevauche
            for (int pass = 0; pass < CollisionPasses; pass++)
                if (!CollisionPass()) return;
        }

        /// <summary>Le nombre maximal de passes d'anti-collision par étape.</summary>
        public const int CollisionPasses = 12;

        // Une passe : vrai si au moins une paire a été écartée
        private bool CollisionPass()
        {
            bool moved = false;
            for (int i = 0; i < _nodes.Count; i++)
            {
                for (int j = i + 1; j < _nodes.Count; j++)
                {
                    var a = _nodes[i];
                    var b = _nodes[j];
                    double min = a.Radius + b.Radius + CollisionGap;
                    double dx = b.X - a.X;
                    double dy = b.Y - a.Y;
                    double distSq = dx * dx + dy * dy;
                    if (distSq >= min * min) continue;
                    double dist = Math.Sqrt(distSq);
                    double ux, uy;
                    if (dist < 0.01)
                    {
                        // Deux nœuds au même point : une direction fixe, propre à la paire
                        double angle = (i * 7919 + j * 104729) % 360 * Math.PI / 180;
                        (ux, uy, dist) = (Math.Cos(angle), Math.Sin(angle), 0);
                    }
                    else (ux, uy) = (dx / dist, dy / dist);
                    double overlap = min - dist;
                    if (a.IsDragging && b.IsDragging) continue;
                    double moveA = a.IsDragging ? 0 : b.IsDragging ? overlap : overlap / 2;
                    double moveB = overlap - moveA;
                    a.X -= ux * moveA; a.Y -= uy * moveA;
                    b.X += ux * moveB; b.Y += uy * moveB;
                    moved = true;
                }
            }
            return moved;
        }
    }
}
