# Prise en main

## L'écran principal

![Fenêtre principale](assets/screens/main.png)

| Zone | Rôle |
|---|---|
| **En-tête** | le nom de l'application, puis ses menus : Fichier, Édition, Affichage, Configuration, **Analyse**, **Exercices**, Aide |
| **Barre d'outils** | créer un objet (OU, conteneur, utilisateur, groupe, ordinateur, gMSA, stratégie, PSO) sous l'objet sélectionné ; Relations, Graphe, Audit de sécurité, Exporter en PNG |
| **Structure Active Directory** | l'arbre du domaine, avec une barre de recherche (nom, type ou description) et des badges : tier, `GPO` liée, `DEL` délégation, `AUDIT` constat |
| **Sites AD** | sous l'arbre : les sites, leurs sous-réseaux et leurs contrôleurs de domaine |
| **Détails de l'objet** | une carte par sujet : l'objet (nom, type, DN, tier) et ses actions (Renommer, Copier, Supprimer), sa fiche Markdown, puis selon l'objet **Sécurité**, groupes, GPO liées, politique de mot de passe |
| **Barre d'état** | dernier message et nombre d'objets par type |

## Un premier domaine

=== "Partir de l'exemple"

    Au démarrage, SMAD-X charge `contoso.com` : un domaine en production depuis deux ans, avec trois sites (Paris, Lyon et le site par défaut), des OU métier, des GPO, des PSO et quelques écarts courants que l'audit fait découvrir. Les administrateurs nominatifs (`adm-…`) sont membres de `GG-Tier0-Admins`, lui-même membre de Domain Admins. **Fichier > Nouvelle structure (exemple)** (`Ctrl+Shift+N`) la recharge à tout moment.

=== "Créer un domaine"

    **Fichier > Nouveau domaine...** (`Ctrl+N`), saisissez le nom DNS (par exemple `corp.local`), choisissez la version de Windows Server du premier contrôleur de domaine (2019, 2022 ou 2025) et le cloisonnement en tiers. SMAD-X crée l'AD DS que cette version installe, sans aucune modification :

    - les conteneurs Builtin (tous ses groupes : Administrators, Account Operators, Print Operators, Pre-Windows 2000 Compatible Access…), Users (comptes et groupes intégrés), Computers, ForeignSecurityPrincipals, Keys, LostAndFound, Managed Service Accounts, Program Data, Infrastructure, NTDS Quotas, TPM Devices ;
    - System, avec AdminSDHolder, Password Settings Container et Policies (Default Domain Policy et Default Domain Controllers Policy) ;
    - l'OU Domain Controllers et DC01 ;
    - la politique de mot de passe par défaut : 7 caractères, complexité, historique de 24, durée de vie de 42 jours, pas de verrouillage ;
    - ce qui est propre à la version : le conteneur `System\SOA-Policies` sous 2022, les groupes OpenSSH Users, External Trust Accounts et Forest Trust Accounts sous 2025 ;
    - le quota de jonction : tout utilisateur peut joindre 10 ordinateurs au domaine (ms-DS-MachineAccountQuota).

    Rien n'est durci : l'audit d'un domaine neuf montre ce qu'une installation laisse à corriger.

    Le cloisonnement en tiers classe les objets intégrés dans les tiers 0, 1 et 2 (**Étiquettes Tier 0, 1 et 2**), ou crée en plus la structure d'un modèle publié, celui de Microsoft ou celui de HardenAD : voir [Modèles de cloisonnement](cloisonnement.md).

=== "Ouvrir un fichier"

    **Fichier > Ouvrir...** (`Ctrl+O`) charge un `.smad-x.json`. Un fichier d'une ancienne version est converti à la lecture ; un fichier écrit par une version plus récente de SMAD-X est refusé avec un message clair.

Si vous avez un travail non enregistré, SMAD-X demande quoi en faire avant de remplacer le domaine : **Enregistrer**, **Ne pas enregistrer** ou **Annuler**. C'est vrai aussi quand vous ouvrez un exercice depuis le menu.

## Ajouter et modifier des objets

1. Sélectionnez le conteneur parent dans l'arbre.
2. Cliquez sur le type d'objet dans la barre d'outils, ou faites un clic droit sur le parent.
3. Renseignez le panneau de détails. Le DN est calculé automatiquement.

| Action | Raccourci |
|---|---|
| Renommer | `F2` |
| Copier / coller (avec les enfants) | `Ctrl+C` / `Ctrl+V` |
| Déplacer : couper, puis coller dans le nouveau conteneur | `Ctrl+X` / `Ctrl+V` |
| Supprimer | `Suppr` |
| Annuler / rétablir | `Ctrl+Z` / `Ctrl+Y` |

SMAD-X applique les règles d'AD : caractères interdits, longueur, unicité des noms, et types d'enfants autorisés (un conteneur ne peut pas contenir d'OU, par exemple).

Le nom d'un compte ou d'un groupe est son **nom d'ouverture de session** (`sAMAccountName`). Il est unique **dans tout le domaine**, pas seulement dans son OU : un second « alice » est refusé, même ailleurs, et même pour un groupe. Un ordinateur ou un gMSA peut s'appeler comme un utilisateur, car AD ajoute un `$` à son nom. La longueur aussi est celle d'AD : **20 caractères** pour un utilisateur, **15** pour un ordinateur ou un gMSA (nom NetBIOS), 64 pour un groupe ou une OU. SMAD-X propose des noms courts (`PC-001`, puis `PC-002`) et libres, pour un objet neuf comme pour une copie. Un fichier fait avant la 0.27.0 peut contenir des noms qu'AD refuserait : il s'ouvre tel quel, et la barre d'état les cite.

Un nouveau nom se valide par **Entrée** ou en quittant le champ, **Échap** l'annule. Comme dans l'annuaire, renommer un objet met à jour tout ce qui le désigne : appartenances aux groupes, PSO, GPO liées, réglages des GPO, administrateurs locaux et sessions des machines, silos, propriétaires, délégations et contrôleurs des sites. SMAD-X met aussi à jour les services délégués, du texte qu'un vrai annuaire ne corrige pas seul. L'audit et les chemins d'attaque restent donc les mêmes, sauf pour deux sortes de noms que l'audit cherche tels quels : les groupes et comptes d'un modèle de cloisonnement, et le groupe DnsAdmins. Supprimer un objet retire ces références, sauf les services délégués, que l'annuaire garde ; la barre d'état indique combien ont été touchées. Déplacer une OU, un compte, un ordinateur ou un groupe (**Couper** puis **Coller**) garde l'objet tel quel, avec ses appartenances et ses délégations : seul son DN change, et un objet sans tier prend celui de son nouveau conteneur. Les conteneurs système, les GPO, les PSO et les contrôleurs de domaine ne se déplacent pas.

## La fiche de chaque objet

Chaque objet porte une **description en Markdown**. Celles des objets intégrés sont déjà rédigées, en français et en anglais : rôle, points de sécurité, recommandations. Changer de langue traduit ces descriptions d'origine, jamais celles que vous avez écrites ou modifiées. Le bouton **Éditer** passe en édition, et **Fichier > Importer une description (.md)...** remplace la fiche par un fichier.

Dans une fiche, une explication de l'audit ou l'énoncé d'un exercice, chaque bloc de code (une commande PowerShell, par exemple) a, à sa droite, un bouton qui le **copie dans le presse-papiers** ; une coche confirme la copie.

## Les sites AD

![Fenêtre des sites](assets/screens/sites.png)

**Analyse > Voir les sites...** (`Ctrl+Shift+S`) gère la topologie : sites, sous-réseaux, contrôleurs de domaine, liens de réplication, avec un tableau et une vue graphique. Dans les tableaux, une colonne s'élargit ou se rétrécit en faisant glisser le bord droit de son en-tête.

## Langue et thème

**Affichage > Langue** et **Affichage > Thème** changent la langue (français, anglais) et le thème (sombre, clair) sans redémarrer.

## Pour aller plus loin

- [Modéliser la sécurité d'un domaine](modelisation.md) : options de compte, délégations, propriétaires, tiers.
- [Auditer le domaine](audit.md).
- [Faire un premier exercice](exercices/index.md).
