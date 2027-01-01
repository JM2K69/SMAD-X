# Avant / après, annuler / rétablir

## Mesurer l'effet d'une correction

**Analyse > Avant / après...** (`Ctrl+Shift+B`) compare le domaine à son **point de référence** :

- par défaut, l'état du domaine à son ouverture ou à sa création ;
- ou l'état actuel, après **Analyse > Poser le point de référence ici**, juste avant de commencer une correction.

![Comparaison avant / après](assets/screens/comparison.png)

| Élément | Contenu |
|---|---|
| **Score d'audit** | avant → après, en vert s'il progresse, en rouge s'il recule |
| **Niveau ANSSI estimé** | avant → après |
| **Constats corrigés** | présents au point de référence, disparus depuis |
| **Nouveaux constats** | apparus depuis : une correction peut en créer un autre |
| **Changements** | objets ajoutés, supprimés ou modifiés, avec les champs changés |

*Capture : dans la démonstration de la documentation, rendre le groupe Schema Admins à Domain Admins corrige le constat ACL-01, et le score passe de 55 à 58.*

!!! tip "Une correction peut faire apparaître un constat"
    Regardez toujours l'onglet **Nouveaux constats** : corriger un objet peut en déplacer le problème. Un compte retiré d'un groupe protégé garde par exemple `adminCount = 1`, et l'audit le signale comme **adminCount orphelin** : dans un vrai AD, SDProp ne remet pas cet attribut à zéro.

**Changements** couvre toute la configuration du domaine : la structure, les appartenances, les délégations, les liens (et leur état, « Enforced » ou désactivé) et les **paramètres des GPO** (refus d'ouverture de session, administrateurs locaux, filtre WMI, état), les réglages des PSO et de la politique de mot de passe, les **silos d'authentification**, les options des comptes. Trois choses n'y sont pas : la date de dernière connexion, qui change sans cesse, l'ordre des GPO liées à un même conteneur, et la topologie des sites. La vérification `NotModified` d'un exercice juge avec la même comparaison.

**Actualiser** relance la comparaison après de nouvelles modifications, sans fermer la fenêtre.

!!! tip "Mesurer un cloisonnement avant de le déployer"
    **Analyse > Simuler un cloisonnement...** compare de la même façon le domaine à sa migration vers le modèle de Microsoft et vers celui de HardenAD, faite sur une copie (voir [Modèles de cloisonnement](cloisonnement.md#simuler-sur-un-domaine-classique)).

## Annuler et rétablir

| Action | Raccourci |
|---|---|
| Annuler | `Ctrl+Z` (**Édition > Annuler**) |
| Rétablir | `Ctrl+Y` ou `Ctrl+Shift+Z` (**Édition > Rétablir**) |

- L'historique garde jusqu'à **100 états**. Chaque état est une copie complète du domaine, si bien qu'aucune modification n'échappe à l'annulation.
- Une modification faite dans le panneau de détails est enregistrée quand on change de sélection, ou au moment d'annuler.
- La sélection et les nœuds dépliés de l'arbre sont conservés, même quand on annule un renommage.
- L'historique repart de zéro à l'ouverture d'un fichier ou à la création d'un domaine.
