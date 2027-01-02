# Stratégie résultante des GPO

**Analyse > Stratégie résultante des GPO...** (`Ctrl+Shift+G`) répond à une question : que reçoit **cet utilisateur** sur **cet ordinateur** ? C'est ce que disent `gpresult` et les résultats de stratégie de groupe de la console, calculé ici sur le domaine affiché.

![La stratégie résultante d'un utilisateur sur un ordinateur](assets/screens/resultant-policy.png)

*Capture : domaine d'exemple, avec trois GPO ajoutées pour la documentation.*

Choisissez un utilisateur, un ordinateur et, si les sites sont décrits, le site. La fenêtre donne, pour la configuration ordinateur puis pour la configuration utilisateur :

- **les GPO appliquées**, de la plus prioritaire à la moins prioritaire, avec le lien par lequel chacune arrive ;
- **les GPO refusées**, avec la raison ;
- **les paramètres qui en résultent**, la GPO gagnante et celles sur lesquelles elle l'emporte.

!!! note "GPO vides : une différence avec `gpresult`"
    Windows n'applique pas une GPO dont la moitié concernée (ordinateur ou utilisateur) est vide : `gpresult` la range dans les GPO refusées, « Non appliqué (vide) ». SMAD-X ne connaît pas tout le contenu d'une GPO : il la montre appliquée. Les paramètres qui en résultent sont les mêmes.

**Actualiser** refait le calcul après un changement dans le domaine.

## Les règles appliquées

| Règle | Effet |
|---|---|
| Ordre d'application | site, domaine, puis OU de la plus haute à la plus proche. La dernière appliquée l'emporte : à paramètre égal, l'OU la plus proche gagne. |
| Ordre des liens | sur un même conteneur, le lien 1 l'emporte. **Monter** et **Descendre** le changent dans la fenêtre des liens. |
| Lien appliqué (Enforced) | passe devant tous les liens ordinaires et traverse un héritage bloqué. Entre liens appliqués, le plus haut placé l'emporte. |
| Héritage bloqué | l'OU ne reçoit plus les GPO liées au-dessus d'elle, sauf par un lien appliqué. |
| Lien désactivé | la GPO reste liée mais ne s'applique pas par ce lien, même « Enforced ». |
| État de la GPO | une GPO peut être désactivée en entier, ou pour ses seuls paramètres utilisateur ou ordinateur : la moitié désactivée n'applique rien. |
| Filtrage de sécurité | la GPO ne s'applique qu'aux comptes et groupes choisis. Par défaut : Utilisateurs authentifiés, ordinateurs compris. |
| Lecture par l'ordinateur | une GPO utilisateur filtrée sur un groupe doit rester **lisible par l'ordinateur**, sinon elle ne s'applique pas (depuis la mise à jour MS16-072). |
| Filtre WMI | tous les ordinateurs, les serveurs ou les postes de travail. |
| Traitement en boucle | **Fusionner** ajoute, devant les GPO de l'utilisateur, celles de l'OU de l'ordinateur ; **Remplacer** ne garde que ces dernières. |

## Régler une GPO

Sélectionnez une GPO dans l'arbre. Son panneau contient son **état** (activée, paramètres utilisateur désactivés, paramètres ordinateur désactivés, tout désactivé), son filtrage de sécurité, les comptes qui peuvent seulement la lire, et une liste de paramètres courants : écran de veille, papier peint, pare-feu, invite de commandes, traitement en boucle... **Bloquer l'héritage** est une case du panneau d'une OU ; **Lien activé**, une case de la liste des liens (**Relations**, onglet GPO → OU).

![Le filtrage et l'état d'une GPO](assets/screens/gpo-panel.png)

![Les paramètres d'une GPO](assets/screens/gpo-settings.png)

Le [script d'import](export.md#depuis-un-vrai-active-directory-le-script-dimport) relève aussi, sur un vrai domaine, l'héritage bloqué, les liens appliqués ou désactivés, l'état des GPO, le filtrage et ces paramètres-là.

## Limites

- SMAD-X connaît une vingtaine de paramètres, pas les milliers des modèles d'administration. Une GPO dont les paramètres ne sont pas connus s'affiche comme appliquée ou refusée, sans son contenu.
- Un refus « Appliquer la stratégie de groupe » posé à la main sur une GPO, un filtre WMI écrit librement, une liaison lente et les préférences ne sont pas simulés.
- Les chemins d'attaque et l'audit utilisent les mêmes règles, sans les liens de site : le site dépend de l'endroit où l'on ouvre la session.

Quatre exercices s'y entraînent, dans **Exercices > Stratégies de groupe (GPO)** : voir le [catalogue](exercices/catalogue.md).
