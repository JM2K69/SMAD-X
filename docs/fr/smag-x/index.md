# SMAG-X

SMAG-X (*Simulate, Model and Audit Git eXpert*) est la quatrième application de la suite [SMA-X](../index.md) : un simulateur **Git** pour apprendre les commandes. On tape les vraies commandes dans un terminal, et SMAG-X montre à chaque fois ce qu'elles ont changé : le graphe des commits, les trois zones (répertoire de travail, index, dépôt), les fichiers du poste et les projets de la forge. Il n'y a rien à installer, ni Git ni serveur : tout est simulé, en mémoire.

![SMAG-X pendant une session libre](../assets/screens/smagx-main.png)

*Capture : une session libre sur un carnet de recettes : une branche fusionnée, le projet envoyé sur la forge, puis un fichier préparé et un autre modifié.*

## Au démarrage

SMAG-X demande d'abord **votre identité** : prénom et nom, adresse électronique, nom d'utilisateur sur le poste. C'est votre compte sur le poste (l'invite du terminal : `alice@poste:~/projet$`), sur la forge et dans votre clé SSH. **Git, lui, ne la connaît pas encore** : comme sur un vrai poste, c'est à vous de la lui donner avec `git config`. Tant qu'elle manque, `git commit` le refuse, et l'explication donne les deux commandes à taper. **Identité…** la change ensuite.

Le terminal s'ouvre dans `~/projet`, un dossier vide.

## Les zones de la fenêtre

Le **terminal** occupe le bas de la fenêtre, sur toute la largeur de la zone de travail : les sorties de Git et de SSH sont souvent longues. Au-dessus, l'**historique**, avec à sa droite le **répertoire de travail** et l'**index**. La colonne de droite garde les **fichiers**, la **forge** et l'explication. La séparation entre le haut et le terminal se déplace à la souris, pour donner plus de place à l'un ou à l'autre.

| Zone | Ce qu'elle montre |
|---|---|
| **Terminal** | les commandes et leurs sorties, en anglais et en couleur, comme dans un vrai terminal. Flèches haut et bas : commandes précédentes ; `Ctrl+L` : effacer |
| **Historique** | le graphe des commits : les branches locales et distantes (`origin/main`) et **HEAD**, attaché à une branche ou détaché |
| **Répertoire de travail** et **Index** | ce que montrerait `git status` : en rouge ce qui n'est pas préparé, en vert ce qui partira dans le prochain commit |
| **Fichiers** | les dossiers et fichiers du dossier courant ; un clic ouvre un fichier pour le modifier, **Nouveau fichier** en crée un |
| **Forge** | les projets partagés de la forge, GitLab ou GitHub, et le compte du poste |
| **Ce qui vient de se passer** | une explication en français de la dernière commande : ce qu'elle a fait, et ce que signifie une erreur |

**English** passe l'interface et les explications en anglais ; les sorties de Git restent en anglais, comme celles du vrai Git. **Thème** passe du sombre au clair. Quand une version plus récente de la suite est publiée, un bouton **↑** suivi de son numéro apparaît dans l'en-tête : il ouvre la [mise à jour](../installation.md#la-mise-a-jour-automatique).

### Les commandes

| Famille | Commandes |
|---|---|
| Git | `init`, `config`, `status`, `add`, `commit` (`-m`, `-a`, `--amend`, `--no-edit`), `log` (`--oneline`, `--graph`, `--all`, `-p`, `--stat`, `--author`, `--grep`, `--merges`, `--format`, `--name-only`, `--reverse`, `v1.0..main`, `-- fichier`), `diff` (`--staged`, `--stat`, `--name-only`, `--name-status`, deux versions, `a..b`, `a...b`), `show` (un commit, une étiquette, `commit:fichier`, `--stat`), `branch` (`-a`, `-vv`, `-d`, `-m`, `-u`, `--unset-upstream`), `switch` (`-c`, `-t`, `--detach`), `checkout`, `merge` (avance rapide, fusion à trois voies, conflits, `--abort`), `restore`, `reset`, `rm`, `check-ignore`, `tag` (légère, annotée avec `-a -m`, `-l`, `-n`, `-d`, `-f`), `stash` (`push`, `-m`, `-u`, `list`, `show -p`, `pop`, `apply`, `drop`, `clear`), `revert`, `cherry-pick`, `rebase` (`--continue`, `--skip`, `--abort`), `reflog`, `remote`, `clone`, `fetch` (`--prune`), `pull`, `push` (`-u`, `--tags`, `--delete`, `--force`, `--force-with-lease`) |
| SSH | `ssh-keygen`, `ssh -T` |
| Poste | `cd`, `pwd`, `ls`, `cat`, `mkdir`, `touch`, `rm`, `cp` (`-r` pour un dossier), `mv`, `echo` (et `>`, `>>`), `clear` |
| Enchaîner | `a && b` (b seulement si a réussit), `a \|\| b` (b seulement si a échoue), `a ; b` (b dans tous les cas), comme bash ; l'explication porte sur la dernière commande lancée |

**Ce que SMAG-X ne reproduit pas, il le dit.** Une option du vrai Git que le simulateur n'a pas (`git rebase -i`, `git merge --squash`, `git log --since`, `git commit fichier`…), un tube `|` ou un `&` ne sont jamais passés sous silence. La commande n'est pas lancée, et le terminal répond « SMAG-X : « git rebase -i » n'est pas reproduite par le simulateur ». Les autres messages sont ceux de Git ; celui-là, qui commence par SMAG-X, vient du simulateur.

**Une option qui n'existe pas** reçoit la réponse du vrai Git, avec son code de retour : ``error: unknown option `zut'`` pour `git status --zut`. Rien n'est fait. Le vrai Git affiche ensuite la liste de toutes les options de la commande ; SMAG-X s'arrête à la première ligne. Comme dans Git, un début d'option suffit s'il n'y en a qu'une (`git commit --am` pour `--amend`). Un seul tiret devant un nom entier est refusé comme dans Git : `git commit -amend` répond ``error: did you mean `--amend` (with two dashes)?`` et ne crée aucun commit.

Un motif entre guillemets qui ne correspond à aucun fichier présent (`git log -- '*.md'`) n'est pas reproduit, et SMAG-X le dit : il pourrait viser un fichier supprimé depuis.

Quelques options sont acceptées sans rien changer à l'écran, parce que le terminal de SMAG-X montre déjà ce qu'elles demandent, ou n'a rien à montrer de plus : `--decorate`, `--color`, `--no-pager`, `--no-verify`. `-q` tait le résultat d'une commande réussie (`git switch -q`, `git commit -q`…), jamais une erreur ; sur `push`, `pull`, `fetch` et `rebase`, il n'est pas reproduit.

Une faute de frappe reçoit la réponse du vrai Git (« *The most similar command is* … »). Une commande inconnue répond comme bash (`ll: command not found`, comme sur Debian, où cet alias n'est pas actif).

`cp` et `mv` répondent comme GNU coreutils, sous Debian : mêmes messages (« cannot stat », « -r not specified; omitting directory »…), mêmes options (`-r`, `-v`, `-n`, `-i`, `-f`), mêmes codes de retour. Un dossier déplacé ou copié emporte le dépôt qu'il contient ; le dossier courant suit un `mv` de son dossier.

**`echo` et les redirections.** `echo texte > fichier` remplace le contenu du fichier, `echo texte >> fichier` ajoute le texte à la fin. Comme dans bash, un chevron entre guillemets fait partie du texte : `echo "<h1>Accueil</h1>" > index.html` écrit la balise dans le fichier. Un texte qui contient `<` ou `>` se met donc entre guillemets.

**Renommer un fichier suivi.** Après `mv index.html accueil.html`, Git voit un fichier supprimé (`deleted: index.html`) et un fichier non suivi (`accueil.html`). Une fois les deux ajoutés (`git add -A`, ou `git add` des deux chemins), `git status` affiche `renamed: index.html -> accueil.html`, et le commit résume `rename index.html => accueil.html (100%)`, en factorisant ce qui est commun (`rename src/{app.js => main.js} (100%)`). `git status`, `git diff` et le résumé d'un commit reconnaissent les renommages exacts, au contenu identique ; un fichier renommé et modifié en même temps y reste un fichier supprimé et un nouveau, là où Git affiche encore un renommage (`75%`). `git merge`, lui, suit les deux (voir [Fusionner un fichier renommé](#fusionner-un-fichier-renomme)).

Après `git init`, l'invite montre déjà `(master)`, ou `(main)` si `init.defaultBranch` vaut `main` : HEAD désigne la branche à naître, alors que `git branch` n'affiche encore rien. Le vrai Git, avec l'invite de Git Bash, fait de même. Les conseils (`hint:`) de `git init` annoncent le passage de `master` à `main` dans Git 3.0.

### Voir, marquer et réécrire l'historique

- **Désigner un commit.** Partout où Git attend un commit, on peut donner son identifiant (même abrégé), une branche, une étiquette, `HEAD~2` (deux commits plus tôt), `HEAD^2` (le second parent d'une fusion), `HEAD@{1}` (la position précédente de HEAD, lue dans le reflog), `stash@{0}` ou `@{-1}` (la branche d'avant).
- **`git diff`** compare vos fichiers à l'index ; `git diff --staged`, l'index au dernier commit ; `git diff v1.0 main`, deux versions. Comme le vrai Git, il surligne en rouge les espaces ajoutés en fin de ligne. Pendant un conflit, il montre le fichier sur deux colonnes de `+` et de `-`, une par côté (`diff --cc`).
- **`git log --graph`** dessine les branches à gauche des commits, comme le vrai Git : une colonne par branche en cours, `|\` là où une fusion réunit deux branches, `|/` là où une branche en rejoint une autre, une couleur par colonne. Les commits y sont rangés dans l'ordre topologique : un commit vient toujours après ses enfants, et les commits d'une branche fusionnée suivent la fusion au lieu de se mêler, par date, à ceux de la branche principale. `--all` ajoute toutes les branches ; `-3` s'arrête au troisième commit.
- **`git log -- fichier`** ne garde que les commits qui ont changé ce fichier ou ce dossier ; avec `-p`, il montre ce que chacun y a changé. Avec `--graph`, il n'est pas reproduit.
- **`git log` filtré.** `--author=Alice` cherche dans le nom et l'adresse de l'auteur, `--grep=menu` dans le message ; ce qui est trouvé s'affiche en rouge. Deux `--grep` : l'un ou l'autre ; `--author` et `--grep` : les deux à la fois. Les majuscules comptent, sauf avec `-i`. C'est un motif, comme avec `grep` : `-E` accepte `menu|prix`, `-F` cherche le texte tel quel. `--merges` ne garde que les fusions, `--no-merges` les retire. Avec `--graph`, ces filtres ne sont pas reproduits.
- **`git log` mis en forme.** `--name-only` et `--name-status` listent les fichiers de chaque commit ; `--reverse` commence par le plus ancien ; `--pretty` choisit un format (`oneline`, `short`, `medium`, `full`, `fuller`), et `--format` un modèle à vous : `git log --format="%h %an, %ar : %s"` donne l'identifiant court, l'auteur, l'ancienneté et le sujet. Les couleurs (`%Cred`, `%C(yellow)`, `%C(auto)`) et les dates (`%ad`, `%as`, `%ar`) sont reproduites ; les colonnes (`%<(20)`) et les signatures (`%G?`) ne le sont pas, et SMAG-X le dit.
- **`git reset`** refuse un commit ou un fichier qu'il ne trouve pas (`ambiguous argument 'HEAD~5': unknown revision…`) et ne change alors rien. `--hard` et `--soft` portent sur tout le dépôt : avec un fichier, ils sont refusés (`Cannot do hard reset with paths`).
- **`git tag`** pose une étiquette : légère, c'est un simple nom ; annotée (`-a -m`), c'est un objet qui garde son auteur, sa date et son message, que `git show` affiche. `git push` n'envoie pas les étiquettes : `git push origin v1.0` en envoie une, `git push --tags` toutes. Une étiquette déjà sur la forge n'est pas remplacée (`rejected (already exists)`). `git fetch` et `git clone` récupèrent les étiquettes des commits qu'ils reçoivent.
- **`git stash`** range les modifications des fichiers suivis, et les fichiers non suivis avec `-u`, puis rend des fichiers propres. `git stash pop` les ressort et supprime le stash ; `git stash apply` les ressort et le garde.
- **`git revert`** crée le commit inverse sans réécrire l'historique : c'est ainsi qu'on annule un commit déjà publié. **`git cherry-pick`** rejoue un commit, ou une suite (`a..b`), sur la branche où l'on est. **`git rebase`** rejoue les commits de la branche au-dessus d'une autre. Les trois s'arrêtent sur un conflit : `git status` dit où l'on en est, `--continue` reprend après `git add`, `--skip` laisse le commit de côté, `--abort` revient au départ. Le rebase interactif (`-i`) n'est pas simulé.
- **`git reflog`** liste les positions prises par HEAD (ou par une branche) : on y retrouve un commit qu'un `git reset --hard` a fait disparaître de `git log`. Le reflog reste sur le poste ; la forge ne le reçoit pas.

Quand un revert, un cherry-pick ou un rebase s'arrête sur un conflit, l'explication dit comment continuer ou tout annuler. Dans un scénario, la vérification « Rien à valider » n'est atteinte qu'une fois l'opération terminée.

### Suivre une branche

Une branche locale peut **suivre** une branche de la forge : `git status` les compare, `git pull` et `git push` savent où aller. Elle la suit quand on la crée à partir d'elle (`git switch menu` s'il n'existe qu'`origin/menu`, `git switch -c menu origin/menu`, `git switch -t origin/menu`) ou quand on la publie (`git push -u origin menu`).

- `git branch -u origin/menu` change la branche suivie, `git branch --unset-upstream` cesse de suivre, `git branch -vv` montre qui suit quoi. `--no-track` crée une branche qui ne suit rien.
- `git branch -m nouveau` renomme la branche sur le poste ; elle garde la branche qu'elle suivait. Sur la forge, l'ancien nom demeure : on pousse le nouveau, puis on supprime l'ancien.
- Si la branche suivie porte un autre nom, `git push` seul refuse et propose les deux commandes possibles, comme le vrai Git.
- Une branche peut aussi suivre une branche du poste (`git branch -u main essai`) : `git status` les compare. `git push`, `git pull` et `git fetch` depuis une telle branche ne sont pas reproduits.

### Changer de branche pendant une fusion

Pendant une fusion, un cherry-pick, un revert ou un rebase, `git switch` refuse de changer de branche : `fatal: cannot switch branch while merging`. On termine l'opération, ou on l'annule avec son `--abort`.

`git checkout`, plus ancien, ne refuse que s'il reste des fichiers en conflit. Une fois les conflits réglés (`git add`), il change de branche et **abandonne la fusion sans le dire** : le commit suivant n'aura qu'un parent. C'est une bonne raison de préférer `git switch`.

### Fusionner un fichier renommé

Si une branche renomme un fichier et que l'autre le modifie, `git merge` range la modification dans le fichier renommé. SMAG-X fait de même, aussi pour `cherry-pick`, `revert`, `rebase` et `stash pop`, et même si le fichier a été un peu modifié en plus d'être renommé : il suffit que la moitié du contenu se ressemble. Certains conflits n'ont alors pas de marqueurs à corriger, il faut choisir :

| Conflit | Ce qui s'est passé | Pour en sortir |
|---|---|---|
| `modify/delete` | modifié d'un côté, supprimé de l'autre | `git add` garde le fichier, `git rm` accepte la suppression |
| `rename/delete` | renommé d'un côté, supprimé de l'autre | `git add` le garde sous son nouveau nom, `git rm` le supprime |
| `rename/rename` | renommé autrement de chaque côté | `git rm` l'ancien nom et le nom à écarter, `git add` l'autre |

Un dossier entier renommé d'un côté, avec un nouveau fichier ajouté de l'autre, n'est pas suivi : le vrai Git propose alors de déplacer le nouveau fichier (`CONFLICT (file location)`), SMAG-X le laisse où il est.

### Le fichier .gitignore

Les motifs sont lus comme par Git : `*.log` vaut dans tous les dossiers, `/notes.txt` seulement à côté du `.gitignore`, `build/` seulement pour un dossier, `**/temp` à toute profondeur, `[ab]` et `?` pour un caractère. La dernière ligne qui convient l'emporte, et le `.gitignore` du dossier le plus proche passe avant ceux du dessus.

`!garde.log` garde un fichier malgré une ligne précédente, mais pas si son **dossier** est ignoré : Git n'y regarde même pas. Pour ne garder qu'un fichier d'un dossier, on écrit `logs/*` puis `!logs/garde.txt`, et non `logs/`.

`git check-ignore -v fichier` répond à « pourquoi Git ne voit-il pas ce fichier ? » : il donne le `.gitignore`, le numéro de ligne et le motif. Sans réponse, aucune règle ne vise ce fichier, ou il est déjà suivi (`--no-index` regarde quand même les règles).

### La tabulation

**Tab** complète comme bash et la complétion de Git : les commandes, les sous-commandes et les options de `git`, les branches locales et distantes, les fichiers modifiés ou non suivis pour `git add`, les fichiers préparés pour `git restore --staged`, les étiquettes (pour `git show`, `git diff`, `git tag -d`, `git push origin`…), les sous-commandes de `git stash` et ses entrées (`stash@{0}`), les dossiers pour `cd`, les fichiers cachés dès qu'on tape le point, `git@` suivi des forges pour `ssh`. Une tabulation complète ce qui est sûr ; deux tabulations listent les choix.

![La tabulation dans le terminal](../assets/screens/smagx-tab.png)

*Capture : deux tabulations après `cat ~/.ssh/id_ed25519` listent la clé privée et la clé publique.*

### Les fichiers

Le panneau **Fichiers** montre l'arborescence : les dossiers d'abord, puis les fichiers.

**Nouveau fichier** crée le fichier dans le dossier choisi dans l'arborescence, ou dans le dossier du fichier choisi ; sans choix, à la racine. Le champ montre où il sera créé (`css/nom-du-fichier.txt`), et un chemin comme `img/logo.svg` crée aussi les dossiers qui manquent. Un second clic sur un dossier le désélectionne.

- Un dossier sans fichier porte la mention **vide** : Git ne suit pas les dossiers vides, il n'apparaîtra dans `git status` qu'avec un fichier.
- Un fichier non suivi qu'un `.gitignore` écarte est grisé et marqué **ignoré** : `git status` ne le montre pas, et `git add .` ne l'ajoute pas. Un fichier déjà suivi reste suivi, même s'il correspond au `.gitignore`, comme dans Git.

![Le panneau Fichiers](../assets/screens/smagx-fichiers.png)

## La forge et SSH

Chaque SMAG-X a **deux forges** : `gitlab.example` (GitLab) et `github.example` (GitHub). Les onglets de la carte **Forge** passent de l'une à l'autre. **Nouveau projet** crée un projet (`classe/projet`) ; son adresse SSH (`git@gitlab.example:classe/projet.git`) se copie d'un clic.

La forge reconnaît l'élève à sa **clé SSH**, comme les vraies :

1. `ssh-keygen` crée la paire de clés dans `~/.ssh` : la clé privée reste sur le poste, la clé publique (`.pub`) se donne à la forge. Les questions (fichier, phrase de passe) se posent dans le terminal, comme dans le vrai `ssh-keygen` ; l'empreinte et le dessin (*randomart*) sont ceux qu'il donnerait.
2. **Clés SSH…** ouvre la page des clés du compte : on y colle la ligne entière du fichier `.pub`. La page refuse une clé privée, une ligne qui n'est pas une clé, et une clé déjà enregistrée : une même clé ne va que sur un seul compte par forge.
3. `ssh -T git@gitlab.example` teste la connexion. On se connecte toujours en `git@` ; la forge reconnaît le compte à la clé. La première fois, SSH demande de vérifier et d'accepter la clé du serveur (question d'authenticité) ; la réponse est retenue, hachée, dans `~/.ssh/known_hosts`. `ssh-keygen -R` oublie un serveur.

Le compte de la forge porte le nom d'utilisateur du poste. Sans clé, la forge refuse les connexions (`Permission denied (publickey)`), comme les vraies.

![La page Clés SSH de la forge](../assets/screens/smagx-cles.png)

![La première connexion SSH](../assets/screens/smagx-ssh.png)

*Capture : la question d'authenticité, à la première connexion à `gitlab.example`.*

![La forge GitHub](../assets/screens/smagx-github.png)

### Le dépôt distant

**Voir le dépôt…**, sur chaque projet de la carte **Forge**, ouvre le dépôt distant **tel qu'il est sur la forge**, comme la page d'un projet GitLab ou GitHub :

- son **historique** : le graphe de tous ses commits et de ses branches, avec HEAD sur la branche par défaut ;
- ses **fichiers**, ceux du dernier commit de la branche choisie dans la liste ; un clic sur un fichier l'affiche, en lecture seule.

La fenêtre reste ouverte à côté et se relit après chaque commande. Elle montre ce que les postes ont envoyé avec `git push`, rien d'autre : un commit local n'y apparaît qu'une fois envoyé. Comparée à l'historique du poste, elle fait voir le rôle de `origin/main` : la branche du poste qui suit la forge n'avance qu'avec `git fetch` ou `git pull`, même quand un camarade a déjà envoyé son travail. Un projet encore vide le dit : le premier `git push` y enverra une branche.

![Le dépôt distant, sur la forge](../assets/screens/smagx-depot-distant.png)

*Capture : le carnet de recettes sur la forge, avec la branche que Bob vient d'envoyer.*

### Issues, pull requests et branches protégées

La même fenêtre porte le travail en commun, dans trois autres onglets. On y agit avec le compte du poste affiché ; à deux, chacun voit ce que fait l'autre.

![Les issues d'un projet](../assets/screens/smagx-issues.png)

![Une pull request à relire](../assets/screens/smagx-pull-request.png)

*Captures : les issues et la pull request d'une collègue, sur le carnet de recettes de la documentation.*

- **Issues** : ouvrir, commenter, fermer et rouvrir une issue, lui donner des étiquettes (*labels*), un jalon (*milestone*) et des personnes (*assignees*).
- **Pull requests** (**Merge requests** sur GitLab) : proposer une branche déjà envoyée, lire ses commits et ses changements, commenter, **approuver** ou **demander des changements**, puis fusionner. On n'approuve pas sa propre pull request. Une fois la fusion faite, la branche se supprime d'un clic.
- **Réglages** : les **branches protégées**, les étiquettes et les jalons.

![Les réglages d'un projet](../assets/screens/smagx-reglages.png)

**Fermer une issue par une fusion.** `Closes #2` (ou `Fixes`, `Resolves`) dans la description d'une pull request, ou dans un message de commit, ferme l'issue 2 quand la pull request entre dans la branche par défaut. Un simple `#2` fait un renvoi, sans rien fermer.

**Protéger une branche.** Personne ne pousse directement sur une branche protégée : `git push` est refusé (`GH006: Protected branch update failed` sur GitHub). On y entre par une pull request, avec le nombre d'approbations demandé.

GitLab et GitHub gardent leurs différences :

| | GitHub | GitLab |
|---|---|---|
| Le mot | pull request, `#3` | merge request, `!3` |
| Les numéros | communs aux issues et aux pull requests | séparés |
| La fusion | commit de fusion, *squash* ou *rebase* | commit de fusion ou *squash* |

SMAG-X ne simule ni les rôles et leurs droits (tout compte peut agir sur tout projet), ni la protection que GitLab pose de lui-même sur `main`, ni les discussions, Actions, les wikis et les tableaux de projet. Sur GitHub, étiquettes et jalons se créent dans l'onglet Issues, pas dans les réglages.

**Supprimer une branche de la forge.** `git push origin --delete menu` (ou `git push origin :menu`) la supprime sur la forge, avec sa branche de suivi `origin/menu` ; la branche locale reste. Chez les camarades, `origin/menu` reste affichée jusqu'à `git fetch --prune` ; une branche locale qui la suivait est alors marquée `gone` par `git branch -vv`. La branche par défaut du projet ne se supprime pas (`remote rejected`).

**Forcer un push.** `git push --force` remplace la branche de la forge par la vôtre, même si un camarade a poussé entre-temps : son travail disparaît de la branche. `git push --force-with-lease` ne force que si la forge en est restée là où `origin/…` la montre ; sinon il refuse (`stale info`), et il faut d'abord `git fetch` pour voir ce qui est arrivé.

**Un message sans guillemets.** Dans `git commit -m Page de contact`, le message est `Page` ; Git prend `de` et `contact` pour des fichiers et refuse (`pathspec 'de' did not match any file(s) known to git`). Un message de plusieurs mots se met entre guillemets.

**Supprimer une branche suivie.** `git branch -d` refuse de supprimer une branche dont des commits seraient perdus (`error: the branch '…' is not fully merged`) ; `git branch -D` la supprime quand même. Une branche suivie, envoyée avec `git push -u`, n'est pas comparée à HEAD mais à sa branche distante (`origin/…`), comme dans le vrai Git :

- une branche envoyée sur la forge mais pas fusionnée est supprimée, avec un avertissement (`deleting branch '…' that has been merged to 'refs/remotes/origin/…', but not yet merged to HEAD`) : ses commits restent sur la forge ;
- une branche fusionnée dans la branche courante, mais dont les derniers commits n'ont pas été envoyés, est refusée (`not deleting branch '…' that is not yet merged to 'refs/remotes/origin/…', even though it is merged to HEAD`) : `git push` d'abord, ou `-D`.

## Plusieurs postes

**Ajouter un poste** crée le poste d'un autre élève de la salle, avec sa propre identité : il partage la même forge. Chaque poste a son onglet, son terminal, ses fichiers, ses clés et son compte sur la forge : on joue ainsi deux élèves qui travaillent sur le même projet, sur un seul ordinateur.

![Deux postes sur la même forge](../assets/screens/smagx-postes.png)

*Capture : le poste de Bob a cloné le projet d'Alice et envoyé sa propre branche.*

**Nouvelle session** remet tous les postes à neuf, et les forges aussi, sauf si elles sont servies à un camarade (elles sont alors les siennes aussi).

## Travail à deux, sur deux ordinateurs

**Travail à deux…** relie deux SMAG-X de la salle, sur le même réseau : l'un **sert sa forge**, l'autre la **rejoint**. Chacun garde ses postes ; la forge est commune.

- **Servir ma forge** : **Démarrer le serveur** affiche l'adresse de l'ordinateur et un **code** à six chiffres, tiré au hasard, à donner au camarade. Le serveur écoute sur le port **7878** (un autre port libre s'il est pris). Si Windows demande l'accès au réseau, autorisez les réseaux privés. Gardez SMAG-X ouvert.
- **Rejoindre un camarade** : tapez son adresse et son code, puis **Se connecter**. Vos postes utilisent alors sa forge ; **Revenir à ma forge** les rend à la vôtre.

Un code faux est refusé comme une clé inconnue (`Permission denied (publickey)`) ; un serveur arrêté répond `Connection refused` ; un ordinateur qui ne répond pas du tout (adresse fausse, ordinateur éteint) donne `Connection timed out`, au bout de 10 secondes.

Le travail est à deux, et le serveur se protège des autres postes de la salle :

- le premier poste qui donne le bon code devient le seul accepté. **Libérer (accepter un autre poste)** en accepte un autre, par exemple si le camarade change d'ordinateur ;
- un poste qui donne cinq codes faux est refusé jusqu'à l'arrêt du serveur. Chez celui qui sert, SMAG-X affiche son adresse, comme celle d'un poste qui a le bon code alors qu'un camarade est déjà connecté ;
- le serveur ne répond qu'aux adresses du réseau local (privées ou locales au lien), et ferme une demande trop longue (plus de 16 Mo) ou trop lente (plus de 30 secondes) ;
- ce qu'il reçoit est vérifié comme le fait Git : un objet altéré, une branche mal nommée, une branche vers un commit incomplet ou un arbre de plus de 4 096 dossiers imbriqués sont refusés, sans fermer SMAG-X.

Les échanges ne sont pas chiffrés, ni le code, ni les fichiers : un camarade qui capture le trafic de la salle (avec Wireshark, par exemple) les lit. Le travail à deux sert en salle, pas sur Internet. C'est aussi une bonne occasion de comparer avec SSH, qui chiffre tout.

Pendant un **examen joué seul**, le travail à deux est fermé : la forge d'un camarade donnerait son travail. Voir [Le mode examen](scenarios.md#le-mode-examen).

![La fenêtre Travail à deux](../assets/screens/smagx-travail-a-deux.png)

Pendant le travail à deux, l'en-tête montre une pastille : **Serveur actif** chez celui qui sert, **Connecté** chez celui qui a rejoint. Au survol, elle donne les adresses, le code et les camarades connectés ; un clic rouvre **Travail à deux…**. L'adresse principale est celle de la carte réseau qui a une passerelle ; les autres (cartes virtuelles, VPN) sont proposées en dessous, si la première ne répond pas.

![La pastille Serveur actif](../assets/screens/smagx-serveur-actif.png)

## Scénarios

**Scénarios…** ouvre le parcours : quinze scénarios de difficulté croissante, douze seul puis trois à deux, vérifiés sur demande, un parcours de huit étapes vers la [certification GitHub Foundations](scenarios.md#preparer-la-certification-github-foundations), et les sujets d'exercice ou d'examen distribués par le formateur. Voir [Scénarios et examens](scenarios.md).

## Fidèle au vrai Git

Le moteur de SMAG-X n'est pas écrit « de mémoire » : des scénarios de commandes sont rejoués sur le **vrai Git 2.56.1** et leurs sorties sont figées dans les tests (`SMAG-X.Tests/Fidelity`). SMAG-X doit donner, pour chaque commande, la même sortie, au caractère près, couleurs comprises, le même code de retour et les mêmes identifiants de commit (SHA-1), l'identité et les dates étant fixées.

| Système réel | Ce qui est comparé | Outil |
|---|---|---|
| Git 2.56.1 | 24 scénarios, 1631 commandes : dépôt, branches, branches supprimées de la forge et push forcés, annulations, erreurs et fautes de frappe, HEAD détaché, fusions et conflits, dossiers, travail à deux sur un dépôt distant, renommages, différences (`diff`, `show`, `log -p`), étiquettes, `revert` et `reflog`, `stash`, `rebase` et `cherry-pick`, le graphe de `log --graph` et la suppression des branches suivies, les options acceptées ou refusées, l'historique d'un fichier et les refus de `git reset`, le suivi d'une branche, les changements de branche pendant une fusion, les filtres et formats de `git log`, `.gitignore` et `check-ignore`, les fichiers renommés dans une fusion | `tools/SmagxGitCheck` |
| OpenSSH 10.3 (`ssh-keygen`, `ssh`) | les questions et messages, l'empreinte et le dessin d'une clé, la lecture de vraies clés privées OpenSSH | relevés figés dans `SMAG-X.Tests/Fidelity/ssh` |
| bash et GNU coreutils 9.7 | 98 commandes du poste, dont 47 `cp` et `mv` et les redirections d'`echo` : messages, options, codes de retour et fichiers obtenus | `tools/SmagxShellCheck` |

Les différences (`git diff`, `git show`, `git log -p`) suivent l'algorithme du vrai Git, avec son heuristique d'indentation : mêmes blocs, mêmes lignes de contexte, même nom de fonction après `@@`.

Le vrai Git n'est pas lancé par SMAG-X : il sert seulement à vérifier le moteur, pendant le développement.
