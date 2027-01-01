# Le graphe des relations

**Affichage > Vue graphique des relations...** (ou le bouton **Graphe**) dessine les objets et leurs liens dans une disposition dirigée par les forces : les objets liés se rapprochent, les autres s'écartent.

![Graphe des relations](assets/screens/graph.png)

## Ce qui est dessiné

| Lien | Signification |
|---|---|
| MemberOf | un compte est membre d'un groupe |
| Groupe dans groupe | un groupe est imbriqué dans un autre |
| GPO liée | une GPO est liée au domaine ou à une OU ; « (Enforced) » si son lien l'est, une fois l'objet sélectionné. Un lien désactivé n'est pas dessiné |
| GPO héritée | une OU, un compte ou un ordinateur reçoit une GPO d'une OU parente (voir plus bas) |
| PSO Subject | une PSO s'applique à un compte ou à un groupe |
| Délégation | un mandataire a des droits délégués sur un objet |
| Hiérarchie | les liens parent-enfant de l'arbre (désactivés par défaut) |

**Isolés** affiche ou masque les objets sans lien.

La fenêtre du graphe reste sombre, même en thème clair : les couleurs des objets et des liens sont faites pour un fond sombre.

Les pictogrammes du graphe (nœuds, boutons, filtres, barre d'information) sont dessinés au trait, dans la couleur du texte. Ils sont blancs sur les nœuds et pâlissent quand un nœud est estompé ; un filtre a la couleur de son lien. Sous Windows, ils prennent la police Segoe UI Symbol. Sous macOS et Linux, où elle manque, ils prennent la police emoji du système. Les autres fenêtres affichent les emoji en couleur, même après le graphe : voir [Installation](installation.md#les-emoji).

## Filtrer

Un grand domaine, comme un domaine cloisonné selon HardenAD (plus de 250 objets, dont une centaine de GPO), devient illisible s'il est dessiné en entier. Trois lignes de cases à cocher, sous les boutons, réduisent ce qui est dessiné. Elles valent pour tout domaine, avec ou sans modèle de cloisonnement.

| Ligne | Ce qu'elle choisit |
|---|---|
| **Liens** | les types de liens : appartenances, groupes dans des groupes, GPO liées et héritées, PSO, délégations, hiérarchie, objets isolés |
| **Objets** | les types d'objets : domaine et OU, utilisateurs, comptes de service, groupes, ordinateurs, GPO, PSO, conteneurs système |
| **Tiers** | les tiers portés par les objets du domaine ouvert, quel que soit le modèle (Microsoft, HardenAD, tiers personnalisés), et **Sans tier** ; la ligne n'apparaît pas dans un domaine sans tiers |

Un objet masqué emporte ses liens.

**Les appartenances sont directes par défaut** : un compte est relié aux groupes dont il est membre, et un groupe à ceux qui le contiennent. **Transitives** ajoute les appartenances indirectes (le groupe du groupe…), comme les calcule Windows pour un jeton.

**L'héritage des GPO se montre à la sélection.** Dessiné pour tout le domaine, il ferait l'essentiel des liens : 2 799 des 3 257 liens d'un domaine HardenAD. Un clic sur une OU, un compte ou un ordinateur montre, en pointillés, les GPO qu'il reçoit de ses OU parentes ; un clic sur une GPO montre les objets qui la reçoivent. **partout**, à côté de **Héritage GPO**, le dessine pour tout le domaine, comme avant.

![Le Tier 0 seul, sans GPO ni conteneurs, sur un domaine HardenAD](assets/screens/graph-tier0.png)

*Capture : un domaine neuf cloisonné selon HardenAD, réduit au Tier 0, sans GPO ni conteneurs.*

## Lisible à tout zoom

- **Les noms suivent le zoom.** En vue d'ensemble, seuls quelques objets sont nommés : l'objet sélectionné et ses voisins, le nœud survolé, le chemin d'attaque et les objets les plus reliés, qui servent de repères. Leurs noms gardent une taille lisible à l'écran. En zoomant, tous les noms apparaissent. Le survol d'un nœud donne toujours son nom.
- **Aucun nom n'en recouvre un autre.** Les plus importants passent d'abord ; un nom qui chevaucherait un autre attend le zoom. Les noms des liens de la sélection (droits délégués, GPO héritées) suivent la même règle.
- **Les nœuds ne se chevauchent pas.** La disposition écarte deux nœuds trop proches et laisse entre eux la place d'un nom ; sur un grand domaine, les nœuds se repoussent davantage. Le badge du tier n'apparaît que sur un nœud assez grand à l'écran pour le porter.
- **La légende** nomme tous les types d'objets, conteneurs et comptes de service compris.

![Un domaine HardenAD en entier](assets/screens/graph-hardenad.png)

*Capture : un domaine neuf cloisonné selon HardenAD, en entier : seuls les objets les plus reliés sont nommés, et la liste des objets est à droite.*

## La liste des objets

**☰ Liste** affiche ou masque, à droite du graphe, la liste des objets dessinés, par ordre alphabétique, avec leur tier. **Filtrer la liste…** ne garde que les objets dont le nom contient le texte tapé ; le compte (« 8 / 54 objets ») dit combien en restent. Un clic sur un objet centre la vue sur lui, à un zoom où les noms se lisent, et le sélectionne ; un double-clic le met en focus. Un objet sélectionné dans le graphe l'est aussi dans la liste.

## Le focus

Le focus ne dessine qu'un objet et ses voisins. Tapez son nom dans **Rechercher un objet…** (la liste propose les objets du domaine), puis **Focus** ou Entrée ; ou double-cliquez sur un nœud. **Profondeur** dit jusqu'où aller : 1, les objets reliés directement ; 2 et 3, leurs voisins aussi. Les liens sont suivis dans les deux sens.

L'objet du focus reste affiché, même si son type ou son tier est masqué, et il est sélectionné : ses liens et son héritage de GPO sont mis en avant. La vue se cadre sur lui une fois la disposition stabilisée, et la barre du haut rappelle le focus et sa profondeur. **Tout le graphe** revient au domaine entier.

![Le focus sur Domain Admins](assets/screens/graph-focus.png)

## Naviguer

| Geste | Effet |
|---|---|
| Molette | zoom |
| Glisser le fond | déplacer la vue |
| Glisser un nœud | le déplacer |
| Clic sur un nœud | le sélectionner : ses liens, et l'héritage de ses GPO, sont mis en avant, et ses informations s'affichent |
| Double-clic sur un nœud | le focus sur lui et ses voisins |
| **Ajuster** | cadrer tout le graphe, ou le chemin d'attaque surligné |
| **Re-layout** | relancer la disposition |
| **☰ Liste** | afficher ou masquer la liste des objets |
| Clic dans la liste | centrer la vue sur l'objet et le sélectionner |
| Double-clic dans la liste | le focus sur l'objet |

## Un chemin d'attaque dans le graphe

Depuis la fenêtre [Chemins d'attaque](chemins-d-attaque.md), **Afficher dans le graphe** ouvre le graphe avec le chemin surligné en rouge : flèches dans le sens de l'attaque et cercles autour des objets traversés. Une fois la disposition stabilisée, la vue se cadre automatiquement sur le chemin.

![Chemin d'attaque surligné](assets/screens/graph-attack-path.png)

Les objets du chemin restent toujours dessinés et jamais grisés, quels que soient les filtres, la sélection et le focus : une étape sans lien dans le graphe (un propriétaire, une session ouverte) ne disparaît pas. Pour isoler le chemin, faites le focus sur son point de départ (double-clic) : il ne reste que ce point de départ, ses voisins et le chemin entier.

![Le focus sur le point de départ du chemin](assets/screens/graph-attack-path-focus.png)

*Capture : le focus sur GG-HelpDesk, le point de départ du chemin : le chemin jusqu'au domaine, sans le reste du domaine.*
