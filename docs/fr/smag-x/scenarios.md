# Scénarios et examens

Un scénario de SMAG-X est une mission sur un poste préparé : un dépôt déjà commencé, un projet publié sur la forge par le formateur, des fichiers qui attendent. L'élève tape ses commandes ; **Vérifier** lui dit ce qui est atteint. Le même scénario sert d'exercice ou d'examen, et le formateur le crée, le distribue et le corrige avec [SMAD-X Studio](../exercices/studio.md#scenarios-smag-x).

## Le parcours

**Scénarios…** ouvre le parcours : quinze scénarios fournis avec SMAG-X, de difficulté croissante. Les douze premiers se jouent **seul**, les trois derniers **à deux**. Chacun part d'un cas réel : une page publiée avec une faute, un fichier de mots de passe validé par erreur, une promotion sortie trop tôt, une branche à mettre à jour avant de la fusionner.

| | Scénario | Ce qu'on y apprend |
|---|---|---|
| 1 | Premiers pas | se présenter à Git, créer un dépôt, les premiers commits |
| 2 | Les trois zones | le répertoire de travail, l'index et le dépôt ; annuler une modification ; ignorer un fichier |
| 3 | Une branche, puis la fusion | travailler sur une branche, puis la fusionner |
| 4 | Résoudre un conflit | un conflit de fusion, ses marqueurs |
| 5 | Publier sur la forge | la clé SSH, le dépôt distant, le premier envoi |
| 6 | Contribuer à un projet sur GitHub | cloner un projet, publier une branche |
| 7 | Publier une version | comparer deux versions, relire avant de valider, poser et publier une étiquette annotée |
| 8 | Mettre de côté | le stash, pour un correctif urgent au milieu d'un travail en cours |
| 9 | Remonter le temps | retirer un commit pas encore publié, ignorer un fichier déjà validé |
| 10 | Annuler un commit publié | examiner un commit, l'annuler sans réécrire l'historique |
| 11 | Retrouver un commit perdu | le reflog, rejouer des commits sur une branche |
| 12 | Rebaser avant la fusion | rejouer une branche sur la dernière version publiée, un conflit pendant le rebase, un historique linéaire |
| 13 | Travailler à deux sur un projet | deux élèves envoient sur le même projet |
| 14 | Un conflit à deux | un conflit entre deux élèves |
| 15 | Une branche relue, puis fusionnée | relire la branche d'un camarade avant de la fusionner |

![Le parcours des scénarios](../assets/screens/smagx-parcours.png)

Chaque scénario donne son niveau, sa durée indicative et son énoncé. **Commencer** prépare des postes neufs, sous votre identité (ou celles d'Alice et de Bob pour un scénario à deux) : vos postes actuels et la forge repartent à zéro.

## Le panneau du scénario

Pendant un scénario, le panneau de gauche rappelle la mission, le rôle joué sur le poste affiché, le temps passé et les objectifs.

![Un scénario en cours](../assets/screens/smagx-scenario.png)

*Capture : un scénario de démonstration, propre à la documentation ; « Vérifier » vient d'être demandé.*

- **Vérifier** compare l'état réel des dépôts, des postes et de la forge à chaque objectif. SMAG-X ne vérifie que sur demande, comme SMAD-X : rien ne change tant qu'on ne demande pas. Quand un objectif attend un texte dans un fichier (un titre, une ligne), le constat le cite s'il manque : il s'écrit à l'identique, ponctuation et majuscules comprises. Une erreur déjà validée se corrige par un nouveau commit : la vérification lit l'état du moment.
- Un objectif manqué reçoit un **constat** sobre (« notes.txt n'est pas ignoré par Git ») : ce qui manque, jamais la commande à taper.
- **Indice** donne une piste, à part. Les indices consultés sont comptés, et figurent sur la copie.
- Une **garde** (marquée *garde*) est vraie au départ et ne rapporte rien : la casser annule les objectifs du même rôle. Elle empêche de réussir en détruisant le travail déjà fait.
- **Recommencer** rejoue le départ ; **Quitter le scénario** revient au travail libre.

Quand tous les objectifs sont atteints, le panneau félicite l'élève.

## À deux

Un scénario à deux a deux rôles, **Alice** et **Bob**, avec chacun son poste, son identité et sa clé SSH. Il se joue de deux façons, au choix dans le parcours (**Où le jouer ?**) :

| Choix | Ce qui se passe |
|---|---|
| **Les deux postes sur ce SMAG-X** | un seul élève, ou deux élèves sur un même ordinateur : un onglet par rôle |
| **Je joue Alice et je sers la forge** | sur deux ordinateurs : ce SMAG-X joue Alice et démarre le serveur de sa forge |
| **Je joue Bob et je rejoins la forge** | l'autre SMAG-X, qui a d'abord rejoint la forge d'Alice avec **Travail à deux…**, une fois qu'elle a lancé le scénario |

Voir [Travail à deux, sur deux ordinateurs](index.md#travail-a-deux-sur-deux-ordinateurs) pour relier les deux SMAG-X.

![Un scénario à deux sur un seul SMAG-X](../assets/screens/smagx-scenario-deux.png)

*Capture : le scénario à deux de démonstration, au départ ; le panneau rappelle le rôle du poste affiché.*

## Un sujet distribué par le formateur

Le formateur crée ses exercices et ses examens dans [SMAD-X Studio](../exercices/studio.md#scenarios-smag-x), puis distribue le **sujet**, un fichier `.smagx-lab.json`. Dans le parcours, **Ouvrir un exercice ou reprendre une copie…** le charge : il rejoint la liste **Fichiers** et se joue comme les autres.

![Un sujet ouvert depuis son fichier](../assets/screens/smagx-fichier.png)

SMAG-X refuse l'**exemplaire du formateur** d'un examen, qui contient le corrigé ou les vérifications : seul le sujet distribué s'ouvre.

## Le mode examen

Un sujet marqué examen par le formateur se joue en **mode examen** :

- ni indice, ni score ;
- **Vérifier** n'apparaît que si le formateur l'a autorisé : il dit alors quels objectifs sont atteints, sans constat ni score. Sans lui, le sujet ne contient même pas les vérifications ;
- **Recommencer** et **Quitter le scénario** disparaissent ; **Scénarios…**, **Identité…** et **Nouvelle session** sont désactivés : on ne sort pas de l'examen ;
- le temps passé est mesuré, sur la durée prévue.

![Un examen en cours](../assets/screens/smagx-examen.png)

*Capture : le sujet de démonstration, distribué en examen.*

## Enregistrer sa copie

**Enregistrer ma copie…** demande le prénom et le nom de l'élève, et un identifiant facultatif (numéro d'élève, adresse) que reprendront les notes, puis où enregistrer le fichier (`<scénario>.<nom>.smagx-submission.json`).

![Enregistrer ma copie](../assets/screens/smagx-copie.png)

La copie contient le scénario reçu, le travail des postes de ce SMAG-X (leurs dépôts, leurs fichiers, leurs clés) et l'état de la forge, les indices consultés et le temps passé. Elle est **scellée** : une copie modifiée après son enregistrement se voit à la correction. Rendez le fichier tel quel au formateur, qui le corrige dans Studio.

On peut enregistrer sa copie à tout moment, et de nouveau plus tard, sur le même fichier : ne rendez que la dernière. Deux copies d'une même session de travail sont signalées à la correction comme la copie l'une de l'autre. Chaque poste du scénario a aussi son identifiant de machine (`/etc/machine-id`), dérivé de la session : des postes repris de la copie d'un camarade se repèrent à la correction, même sous un autre nom. En exercice aussi, le bouton est là, pour un travail à rendre.

En examen, après chaque enregistrement, le panneau du scénario affiche un **code de remise** de huit caractères (`ABCD-EFGH`). Il change à chaque enregistrement : recopiez le dernier sur la feuille d'émargement avant de partir. Votre formateur le compare à celui de la copie qu'il reçoit. La copie garde aussi l'heure de l'ouverture et de chaque enregistrement, la durée mesurée, et les autres fenêtres de SMAD-X, SMAR-X ou SMAG-X ouvertes pendant l'examen : votre formateur les voit.

### Reprendre son travail

Chaque minute, et à la fermeture, SMAG-X garde une **copie de secours** de votre scénario sur ce poste. Si le programme s'est arrêté, il propose de la **reprendre** à la prochaine ouverture du même scénario. Elle disparaît quand vous enregistrez votre copie, ou au bout de 14 jours. Pour continuer plus tard ou sur un autre poste, **Ouvrir un exercice ou reprendre une copie…** rouvre une copie enregistrée.

- La session, le temps passé et les indices consultés sont repris. Une copie modifiée hors de SMAG-X est refusée.
- La phrase secrète d'une clé SSH n'est pas écrite dans la copie : après une reprise, SMAG-X ne la demande plus.
- Un scénario joué **sur deux ordinateurs** n'a ni copie de secours ni reprise : la forge est partagée. Enregistrez votre copie avant de fermer.
- Le travail libre, hors scénario, ne s'enregistre pas : SMAG-X prévient avant de l'effacer.

!!! note "À deux, sur deux ordinateurs"
    Chaque élève enregistre sa copie sur son SMAG-X : elle contient son poste et la forge commune. Studio corrige chaque copie sur les objectifs de son rôle et ceux de la forge ; les objectifs du poste de l'autre, absent de la copie, ne sont pas comptés, et Studio le signale.
