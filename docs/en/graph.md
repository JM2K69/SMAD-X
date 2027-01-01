# The relations graph

**View > Graph View...** (or the **Graph** button) draws objects and their links with a force-directed layout: linked objects move closer, the others move apart.

![Relations graph](assets/screens/graph.png)

## What is drawn

| Link | Meaning |
|---|---|
| MemberOf | an account is a member of a group |
| Group in group | a group is nested in another |
| GPO link | a GPO is linked to the domain or an OU; "(Enforced)" if its link is, once the object is selected. A disabled link is not drawn |
| Inherited GPO | an OU, an account or a computer receives a GPO from a parent OU (see below) |
| PSO Subject | a PSO applies to an account or a group |
| Delegation | a trustee has delegated rights over an object |
| Hierarchy | the tree's parent-child links (off by default) |

**Isolated** shows or hides objects without links.

The graph window stays dark, even with the light theme: the colors of objects and links are made for a dark background.

The graph's pictograms (nodes, buttons, filters, information bar) are drawn as line art, in the text color. They are white on the nodes and fade when a node is dimmed; a filter has its link's color. On Windows, they use the Segoe UI Symbol font. On macOS and Linux, where it is missing, they use the system emoji font. The other windows show emoji in color, even after the graph: see [Installation](installation.md#emoji).

## Filtering

A large domain, such as a domain tiered with HardenAD (over 250 objects, about a hundred of them GPOs), becomes unreadable when drawn whole. Three rows of checkboxes, under the buttons, narrow what is drawn. They work for any domain, with or without a tiering model.

| Row | What it chooses |
|---|---|
| **Links** | the link types: memberships, groups in groups, linked and inherited GPOs, PSOs, delegations, hierarchy, isolated objects |
| **Objects** | the object types: domain and OUs, users, service accounts, groups, computers, GPOs, PSOs, system containers |
| **Tiers** | the tiers carried by the objects of the open domain, whatever the model (Microsoft, HardenAD, custom tiers), and **No tier**; the row does not show in a domain without tiers |

A hidden object takes its links with it.

**Memberships are direct by default**: an account is linked to the groups it is a member of, and a group to those that contain it. **Transitive** adds indirect memberships (the group's group…), as Windows computes them for a token.

**GPO inheritance shows on selection.** Drawn for the whole domain, it would make most of the links: 2,799 of the 3,257 links of a HardenAD domain. A click on an OU, an account or a computer shows, dashed, the GPOs it receives from its parent OUs; a click on a GPO shows the objects that receive it. **everywhere**, next to **GPO Inheritance**, draws it for the whole domain, as before.

![Tier 0 only, without GPOs or containers, on a HardenAD domain](assets/screens/graph-tier0.png)

*Screenshot: a fresh domain tiered with HardenAD, narrowed to Tier 0, without GPOs or containers.*

## Readable at any zoom

- **Names follow the zoom.** In the overall view, only a few objects are named: the selected object and its neighbours, the hovered node, the attack path and the most connected objects, which serve as landmarks. Their names keep a readable size on screen. Zooming in, all names appear. Hovering a node always gives its name.
- **No name covers another.** The most important go first; a name that would overlap another waits for the zoom. The names of the selection's links (delegated rights, inherited GPOs) follow the same rule.
- **Nodes do not overlap.** The layout moves apart two nodes that are too close and leaves room for a name between them; on a large domain, nodes push each other further. The tier badge only shows on a node large enough on screen to carry it.
- **The legend** names every object type, containers and service accounts included.

![A whole HardenAD domain](assets/screens/graph-hardenad.png)

*Screenshot: a fresh domain tiered with HardenAD, whole: only the most connected objects are named, and the list of objects is on the right.*

## The list of objects

**☰ List** shows or hides, to the right of the graph, the list of the drawn objects, in alphabetical order, with their tier. **Filter the list…** keeps only the objects whose name contains the typed text; the count ("8 / 54 objects") says how many remain. A click on an object centres the view on it, at a zoom where names are readable, and selects it; a double-click focuses on it. An object selected in the graph is selected in the list too.

## Focus

Focus draws only an object and its neighbours. Type its name in **Search an object…** (the list offers the domain's objects), then **Focus** or Enter; or double-click a node. **Depth** says how far to go: 1, the objects linked directly; 2 and 3, their neighbours too. Links are followed both ways.

The focused object stays shown, even if its type or tier is hidden, and it is selected: its links and its GPO inheritance stand out. The view frames it once the layout settles, and the top bar recalls the focus and its depth. **Whole graph** goes back to the entire domain.

![Focus on Domain Admins](assets/screens/graph-focus.png)

## Navigating

| Gesture | Effect |
|---|---|
| Mouse wheel | zoom |
| Drag the background | pan |
| Drag a node | move it |
| Click a node | select it: its links, and its GPO inheritance, stand out, and its details show |
| Double-click a node | focus on it and its neighbours |
| **Fit** | frame the whole graph, or the highlighted attack path |
| **Re-layout** | restart the layout |
| **☰ List** | show or hide the list of objects |
| Click in the list | centre the view on the object and select it |
| Double-click in the list | focus on the object |

## An attack path in the graph

From the [Attack paths](attack-paths.md) window, **Show in graph** opens the graph with the path highlighted in red: arrows in the direction of the attack and rings around the objects it goes through. Once the layout settles, the view automatically frames the path.

![Highlighted attack path](assets/screens/graph-attack-path.png)

The objects of the path are always drawn and never dimmed, whatever the filters, the selection and the focus: a step with no link in the graph (an owner, an open session) does not disappear. To isolate the path, focus on its starting point (double-click): only that starting point, its neighbours and the whole path remain.

![Focus on the starting point of the path](assets/screens/graph-attack-path-focus.png)

*Screenshot: focus on GG-HelpDesk, the starting point of the path: the path up to the domain, without the rest of the domain.*
