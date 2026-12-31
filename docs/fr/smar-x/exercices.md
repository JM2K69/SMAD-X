# Exercices

Un exercice SMAR-X décrit un besoin : qui doit pouvoir faire quoi, sur quoi, et rien de plus. L'apprenant règle les droits dans SMAR-X, puis **Vérifier** corrige son travail avec les moteurs du testeur, ceux qui sont comparés aux vrais systèmes.

![La fenêtre d'un exercice SMAR-X](../assets/screens/smarx-lab.png)

*Capture : un exercice fourni, vérifié au départ. Rien n'est encore fait : aucun objectif n'est atteint, les gardes tiennent.*

## Ouvrir un exercice

Le bouton **Exercices** de l'en-tête propose :

- les exercices fournis avec SMAR-X ;
- **Ouvrir un exercice ou reprendre une copie…**, pour un exercice donné par le formateur (`.smarx-lab.json`), ou pour continuer une copie enregistrée (`.smarx-submission.json`) ;
- **Afficher l'exercice en cours** et **Quitter l'exercice**, pendant un exercice.

L'exercice remplace les serveurs de l'espace qu'il utilise (Linux, Windows ou les deux) par ses serveurs de départ, et l'arbre s'ouvre sur l'objet du premier objectif. La fenêtre de l'exercice s'ouvre à côté : l'apprenant travaille dans la fenêtre principale, comme d'habitude.

Pendant un exercice, **Serveur d'exemple** et **Ouvrir…** sont masqués : ils remplaceraient le travail de l'apprenant. **Quitter l'exercice** recharge les serveurs d'exemple.

Pendant un examen, le menu ne propose que **Afficher l'exercice en cours** : ni **Quitter l'exercice**, ni un autre exercice. L'examen se termine en enregistrant sa copie, comme dans SMAD-X. Si SMAR-X s'est fermé, voir [Reprendre son travail](#reprendre-son-travail) : la session et le temps continuent.

## Les objectifs

| Objectif | Ce qui est vérifié |
|---|---|
| Accès autorisé | un compte peut faire une opération sur un objet, en local ou par un partage |
| Accès refusé | un compte ne peut pas la faire |
| Exactement les accès nécessaires | pour quelques comptes, objets et opérations : chaque accès est permis **si et seulement si** il est nécessaire. Sans crédit partiel, il faut que toutes les cases soient justes ; avec, chaque case juste rapporte sa part des points |
| Ce que reçoit un nouveau fichier | ce qu'un compte créera dans un dossier, un autre compte pourra le lire ou le modifier |
| Ce qu'un nouveau fichier ne donne pas | ce qu'un compte créera dans un dossier, un autre compte ne pourra pas le lire ou le modifier |
| Règle d'hygiène | une bonne pratique, voir plus bas |
| Garde | voir plus bas |

**Les règles d'hygiène :**

- Linux : rien n'est modifiable par les autres (`o+w`), sauf un dossier sticky comme `/tmp` ; aucun programme setuid ou setgid.
- Windows : ni Modification ni Contrôle total pour Tout le monde, Utilisateurs authentifiés ou Utilisateurs.
- Windows, AGDLP : les autorisations NTFS ne nomment ni compte, ni groupe global, ni groupe local créé sur le serveur ; seulement des groupes de domaine local et les identités intégrées (voir [Les groupes : AGDLP](regles-windows.md#les-groupes-agdlp)).
- Partage Windows : la pratique que conseille Microsoft, un partage large dont NTFS fait le tri. Contrôle total aux seuls Administrateurs, et Tout le monde au plus en Lecture ; Utilisateurs authentifiés : Modifier convient.

**Une garde** est marquée « garde ». Elle est respectée au départ et ne rapporte aucun point : elle interdit une solution de facilité, comme ouvrir un dossier à tous, ajouter un compte à un groupe ou changer des droits qui étaient justes. Violée, elle **annule** les objectifs qui portent sur le même compte ou le même chemin. Une garde « les comptes ne changent pas » porte sur leurs groupes, leur groupe principal et leur umask ; sous Windows, aussi sur le fait d'être administrateur, même par un groupe imbriqué. Imbriquer un groupe dans un autre ne change pas les comptes.

## Vérifier

**Vérifier** corrige tous les objectifs sur les serveurs tels qu'ils sont, autant de fois que vous voulez. Quand l'exercice a des questions, le bouton s'appelle **Vérifier les objectifs** : il ne regarde pas vos réponses.

| Signe | Sens |
|---|---|
| ✔ | atteint |
| ◐ | atteint en partie : une part des points est acquise |
| ✘ | pas atteint |
| ○ | pas encore vérifié |

Chaque objectif dit pourquoi : l'accès testé et son résultat, les accès en trop ou qui manquent, la règle qui n'est pas respectée. Le score s'affiche en haut à droite.

- **Indice** ouvre l'indice d'un objectif ou d'une question. Les indices consultés sont notés dans la copie.
- **Recommencer** remet les serveurs de départ. Vos réponses aux questions restent, avec leur dernière vérification.

### Vérifier ses réponses aux questions

Les **questions** de compréhension (choix, association, réponse écrite) ont leur propre bouton, **Vérifier mes réponses**, sous les questions. Chaque question est alors marquée juste, inexacte ou incomplète, sans que la bonne réponse soit donnée. Si le formateur a écrit une **explication**, elle apparaît quand la réponse est juste, ou quand vos réponses sont figées. Une réponse écrite que SMAR-X ne reconnaît pas est laissée au formateur.

Ce bouton ne sert qu'un nombre limité de fois : **deux** par défaut, ou le nombre choisi par le formateur. Sans limite, il n'y aurait qu'à essayer toutes les réponses. Avant chaque vérification, SMAR-X dit combien il en reste et demande de confirmer : refuser ne coûte rien. Après la **dernière vérification, vos réponses sont figées** : elles ne se modifient plus, et votre copie garde celles qui ont été vérifiées.

- **Vérifier les objectifs** reste disponible sans limite : seules les questions sont comptées.
- Le score ne tient compte que des réponses vérifiées : changer une réponse ne change pas le score avant la vérification suivante.
- **Recommencer** et le changement de langue ne rendent pas de vérification. Le nombre de vérifications faites est écrit dans la copie.
- Le formateur peut ne permettre aucune vérification. Le texte sous les questions l'indique alors : vos réponses seront corrigées par le formateur. C'est aussi le cas quand le fichier reçu est un sujet sans corrigé, et en examen.

## La copie

Avec son nom et, s'il le veut, son **identifiant** (son numéro ou son adresse, repris par les exports de notes), l'apprenant enregistre sa copie : **Enregistrer ma copie…** écrit un fichier `.smarx-submission.json`. Il contient l'exercice reçu, les serveurs de l'apprenant, ses réponses, le nombre de vérifications de ses réponses, les indices consultés, et la date de début et d'enregistrement. La copie est **scellée** : le sceau couvre tout son contenu, si bien qu'une copie retouchée à la main se repère à la correction. Les serveurs portent aussi la marque de **votre session de travail**, tirée au hasard à l'ouverture de l'exercice : comme sur de vrais serveurs, chacun a ses identifiants, le SID de machine (et celui du domaine) d'un serveur Windows, l'identifiant de machine d'un serveur Linux, et SMAR-X les dérive de la session. **Recommencer** les garde ; rouvrir l'exercice en tire d'autres. Des serveurs venus de la session d'un camarade se repèrent ainsi à la correction. Le formateur crée les exercices et corrige les copies d'une classe dans [SMAD-X Studio](../exercices/studio.md#exercices-smar-x).

Si l'emplacement choisi refuse l'écriture (dossier protégé, partage coupé, disque plein), SMAR-X le dit, avec la raison, et propose d'en choisir un autre : la copie n'est enregistrée que lorsque **Copie enregistrée** s'affiche.

### Reprendre son travail

Fermer SMAR-X, ouvrir un autre exercice ou recharger l'exemple alors que votre travail n'est pas enregistré demande d'abord quoi en faire.

- **Copie de secours** : chaque minute, et à la fermeture, SMAR-X garde votre travail d'exercice sur ce poste. Si le programme s'est arrêté, il propose de le **reprendre** à la prochaine ouverture du même exercice. Elle disparaît quand vous enregistrez votre copie, ou au bout de 14 jours.
- **Continuer plus tard** : **Exercices > Ouvrir un exercice ou reprendre une copie…** rouvre une copie enregistrée, sur ce poste ou un autre.

La session, le temps passé, les indices consultés et les vérifications déjà faites sont repris. Une copie modifiée hors de SMAR-X est refusée.

La copie de secours est dans le profil de l'utilisateur (`%LOCALAPPDATA%\SMAR-X\Recovery`) : sur un compte Windows partagé, le suivant pourrait la voir proposée, avec le nom de son auteur. Enregistrez votre copie avant de partir.

## Le mode examen

En examen, il n'y a ni indice, ni score, ni **Recommencer**. **Vérifier** n'est disponible que si le formateur l'a permis : il montre alors seulement les objectifs atteints, sans explication. Les commandes équivalentes (`chmod`, `icacls`, PowerShell...) que SMAR-X écrit d'habitude sont cachées, sauf si le formateur les a laissées ; l'aide-mémoire reste ouvert. L'apprenant enregistre sa copie et la rend au formateur.

Après chaque enregistrement d'une copie d'examen, SMAR-X affiche un **code de remise** de huit caractères (`ABCD-EFGH`). Il change à chaque enregistrement : l'apprenant recopie le dernier sur la feuille d'émargement avant de partir. Le formateur le compare à celui de la copie qu'il reçoit. La copie garde aussi l'heure de l'ouverture et de chaque enregistrement, la durée mesurée, et les autres fenêtres de SMAD-X, SMAR-X ou SMAG-X ouvertes pendant l'examen : le formateur les voit.

L'exemplaire du formateur d'un examen contient le corrigé des questions et, si **Vérifier** n'est pas permis, les vérifications des objectifs : SMAR-X refuse de l'ouvrir. On distribue le sujet, qui ne les a pas : l'apprenant ne peut pas corriger sa copie avant de la rendre.

## Les exercices fournis

| Exercice | Niveau | Serveur | Thème |
|---|---|---|---|
| Le dossier de l'équipe projet | débutant | Linux | un dossier partagé par une équipe, y compris pour les fichiers à venir |
| Le partage du service RH | intermédiaire | Windows | un partage large pour un service, et ses autorisations NTFS selon AGDLP |
| Pourquoi carol n'écrit-elle pas ? | intermédiaire | Linux et Samba | diagnostiquer un accès refusé par un partage, puis le corriger sans rien donner de plus |
| Les droits des fichiers à venir | débutant | Linux | l'umask : ce que valent les fichiers qu'on créera |
| Le dépôt où les fichiers disparaissent | débutant | Linux | qui peut supprimer quoi dans un dossier ouvert à plusieurs |
| L'ACL qui ne donne plus rien | intermédiaire | Linux | lire ce qu'une ACL POSIX accorde vraiment |
| Le dossier Paie que toute la comptabilité lit | intermédiaire | Windows | restreindre un sous-dossier sans toucher au reste |

## Comment c'est vérifié

Les objectifs sont vérifiés par les moteurs du testeur, comparés aux vrais systèmes (voir [Fidèle aux vrais systèmes](index.md#fidele-aux-vrais-systemes)). Chaque exercice fourni est testé :

- il échoue au départ, et ses gardes tiennent ;
- sa solution, écrite seulement dans les tests, obtient tous les points ;
- les solutions de facilité sont rattrapées : ouvrir le dossier à tous, ajouter un compte au groupe, ouvrir le partage à Tout le monde.
