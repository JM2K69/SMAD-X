using System;
using System.Collections.Generic;
using SMADX.Models;

namespace SMADX.Graph
{
    /// <summary>
    /// Filtres pour la vue graphique : les types de liens, les types d'objets et les tiers montrés, et le focus sur un
    /// objet et son voisinage. Valables pour tout domaine, avec ou sans modèle de tiering.
    /// </summary>
    public class GraphFilter
    {
        public bool ShowHierarchy       { get; set; } = false;
        public bool ShowMemberOf        { get; set; } = true;
        public bool ShowGroupNesting    { get; set; } = true;
        public bool ShowGpoLinks        { get; set; } = true;
        public bool ShowGpoInheritance  { get; set; } = true;
        public bool ShowPsoLinks        { get; set; } = true;
        public bool ShowDelegations     { get; set; } = true;
        public bool ShowIsolated        { get; set; } = false;

        /// <summary>
        /// L'héritage des GPO dessiné pour tout le domaine. Faux : seulement pour l'objet sélectionné (ce qu'il reçoit,
        /// ou, pour une GPO, où elle s'applique) ; sur un grand domaine, l'héritage fait l'essentiel des arêtes.
        /// </summary>
        public bool GpoInheritanceEverywhere { get; set; } = false;

        /// <summary>Les appartenances transitives (le groupe du groupe…) ; faux : les appartenances directes seulement.</summary>
        public bool TransitiveMembership { get; set; } = false;

        /// <summary>Les types d'objets masqués (ADObjectType.Domain suit OrganizationalUnit).</summary>
        public HashSet<ADObjectType> HiddenTypes { get; } = new();

        /// <summary>Les tiers masqués, tels qu'écrits sur les objets ; « » pour les objets sans tier.</summary>
        public HashSet<string> HiddenTiers { get; } = new(StringComparer.Ordinal);

        /// <summary>L'objet du focus (son identifiant) : seuls lui et ses voisins, jusqu'à FocusDepth liens, sont dessinés.</summary>
        public string? FocusId { get; set; }

        public int FocusDepth { get; set; } = 1;

        /// <summary>
        /// Les objets toujours dessinés (leurs identifiants), quels que soient les types, les tiers, le focus et les
        /// objets isolés : les étapes d'un chemin d'attaque, dont certains liens (un propriétaire, une session) ne sont
        /// pas des arêtes du graphe.
        /// </summary>
        public HashSet<string> KeptIds { get; } = new(StringComparer.Ordinal);
    }
}
