# Installation

## Télécharger

Chaque version de la suite SMA-X est publiée sur la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) du dépôt, avec **une archive par système**, qui contient les trois logiciels :

| Système | Archive | Contenu |
|---|---|---|
| :fontawesome-brands-windows: Windows x64 | `SMA-X-Windows.zip` | `SMAD-X.exe`, `SMAR-X.exe`, `SMAG-X.exe` |
| :fontawesome-brands-linux: Linux x64 | `SMA-X-Linux.zip` | `SMAD-X`, `SMAR-X`, `SMAG-X` |
| :fontawesome-brands-apple: macOS | `SMA-X-macOS.zip` | un dossier par processeur : `Apple Silicon` (M1 à M5) et `Intel`, chacun avec `SMAD-X`, `SMAR-X`, `SMAG-X` |

- **SMAD-X** : le simulateur Active Directory.
- **SMAR-X** : le [simulateur des droits d'accès aux fichiers](smar-x/index.md), Linux et Windows.
- **SMAG-X** : le [simulateur Git](smag-x/index.md), avec ses forges GitLab et GitHub et ses scénarios, seul ou à deux.

!!! note "SMAD-X Studio, réservé aux enseignants"
    [SMAD-X Studio](exercices/studio.md) crée les exercices et les examens, et corrige les copies. Il n'est pas publié avec les simulateurs, pour qu'un élève ne s'en serve pas sur sa propre copie d'examen : il est distribué dans un dépôt GitHub privé, avec les mêmes archives par plateforme (`SMAD-X-Studio-<plateforme>.zip`) à chaque version. Chaque archive de Studio contient aussi **[SMAE-X](exercices/smae-x.md)**, qui évalue un environnement réel (Active Directory, GPO, partages, fichiers, NTFS) avec Pester. Enseignant ? Demandez l'accès au mainteneur du projet, avec votre compte GitHub.

Chaque logiciel est **un seul exécutable** autonome, accompagné des licences ; un apprenant ne lance que celui de l'exercice. Le runtime .NET, les bibliothèques graphiques et le contenu de l'application (fiches, exercices et polices du rapport PDF pour SMAD-X, serveurs d'exemple pour SMAR-X, scénarios pour SMAG-X) sont inclus. Il n'y a rien à installer.

### Vérifier l'archive

Les exécutables ne sont pas signés : Windows et macOS demandent donc de les autoriser. Avant cela, vérifiez que l'archive est bien celle de la release.

Chaque release publie aussi `SHA256SUMS.txt`, l'empreinte SHA-256 de chaque archive. Téléchargez ce fichier dans le dossier de l'archive, puis comparez les empreintes :

=== "macOS"

    Dans un terminal, dans le dossier du téléchargement :

    ```bash
    grep SMA-X-macOS.zip SHA256SUMS.txt | shasum -a 256 -c
    ```

    `SMA-X-macOS.zip: OK` : l'archive est intacte. `FAILED` : elle est différente de celle de la release.

=== "Linux"

    Dans un terminal, dans le dossier du téléchargement :

    ```bash
    grep SMA-X-Linux.zip SHA256SUMS.txt | sha256sum -c
    ```

    `SMA-X-Linux.zip: OK` : l'archive est intacte. `FAILED` : elle est différente de celle de la release.

=== "Windows"

    Dans PowerShell, dans le dossier du téléchargement :

    ```powershell
    $hash = (Get-FileHash .\SMA-X-Windows.zip -Algorithm SHA256).Hash
    Select-String -Path .\SHA256SUMS.txt -Pattern $hash -SimpleMatch
    ```

    La ligne de l'archive s'affiche : l'archive est intacte. Rien ne s'affiche : elle est différente de celle de la release.

Une archive différente a été abîmée ou modifiée : ne la lancez pas, et téléchargez-la de nouveau depuis la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest).

L'empreinte repère une archive abîmée, ou reçue par un autre chemin (clé USB, partage, lien envoyé par quelqu'un). Mais `SHA256SUMS.txt` vient de la même page que l'archive. Pour vérifier que l'archive a été construite par la CI du projet, utilisez son attestation de provenance, avec la [GitHub CLI](https://cli.github.com/) connectée à un compte GitHub (`gh auth login`) :

```bash
gh attestation verify SMA-X-Windows.zip --repo JM2K69/SMAD-X
```

La commande échoue si l'archive n'a pas été construite par un workflow GitHub Actions du dépôt JM2K69/SMAD-X. Les archives de SMAD-X Studio ont aussi une attestation : même commande, avec le dépôt public (`--repo JM2K69/SMAD-X`), et non le dépôt privé de Studio.

### Décompresser et lancer

1. Décompressez l'archive dans un dossier où vous pouvez écrire (vos documents, une clé USB, `C:\Outils\SMA-X`…) : la [mise à jour](#version-et-mises-a-jour) pose la nouvelle version dans ce même dossier. Sous macOS, gardez le dossier de votre processeur, `Apple Silicon` ou `Intel` (menu Pomme > À propos de ce Mac : « Puce Apple » ou « Processeur Intel »).
2. Lancez l'exécutable : `SMAD-X.exe`, `SMAD-X.Studio.exe`, `SMAE-X.exe`, `SMAR-X.exe` ou `SMAG-X.exe` sous Windows ; `SMAD-X`, `SMAD-X.Studio`, `SMAE-X`, `SMAR-X` ou `SMAG-X` sous Linux et macOS.

=== "macOS"

    Le fichier téléchargé est mis en quarantaine par Gatekeeper. Une fois l'archive vérifiée, dans un terminal, dans le dossier de votre processeur (ici pour SMAD-X ; de même pour `SMAR-X`, `SMAG-X`, `SMAD-X.Studio` et `SMAE-X`) :

    ```bash
    chmod +x SMAD-X && xattr -d com.apple.quarantine SMAD-X
    ```

=== "Linux"

    Les exécutables gardent leur droit d'exécution dans l'archive. S'il s'est perdu (copie par un partage Windows, par exemple), rendez-le leur (ici pour SMAD-X ; de même pour `SMAR-X`, `SMAG-X`, `SMAD-X.Studio` et `SMAE-X`) :

    ```bash
    chmod +x SMAD-X
    ```

=== "Windows"

    SmartScreen peut afficher un avertissement pour un exécutable non signé. Une fois l'archive vérifiée : **Informations complémentaires > Exécuter quand même**.

Au premier lancement, SMAD-X ouvre le domaine d'exemple `contoso.com`, avec trois sites AD ; SMAR-X ouvre ses serveurs d'exemple, Linux (`srv-fic`) et Windows (`SRV-FIC`) ; SMAG-X demande votre identité, puis ouvre un terminal dans un dossier vide.

### Thème sombre et thème clair

SMAD-X, SMAR-X et SMAG-X s'ouvrent en thème sombre, SMAD-X Studio dans le dernier thème choisi ; le bouton **Thème** (**Clair / sombre** dans SMAR-X, menu **Affichage > Thème** dans SMAD-X) passe au thème clair, et inversement. Tout suit le changement, y compris les énoncés et les fiches déjà affichés. Les couleurs d'état (vert pour un objectif atteint ou un accès autorisé, rouge pour un échec ou un refus, orange, jaune, bleu) sont claires sur fond sombre et plus foncées sur fond clair, pour rester lisibles dans les deux thèmes ; les pastilles à texte blanc (initiales des comptes, numéros des étapes) gardent une teinte foncée dans les deux. Le terminal de SMAG-X et le graphe des relations de SMAD-X restent sombres dans les deux thèmes.

### Les emoji

Les emoji des fenêtres sont en couleur, quel que soit l'ordre dans lequel on les ouvre. Quand la police du texte n'a pas un caractère, la suite le cherche d'abord dans la police emoji du système :

| Système | Police emoji |
|---|---|
| Windows | Segoe UI Emoji |
| macOS | Apple Color Emoji |
| Linux | Noto Color Emoji (paquet `fonts-noto-color-emoji` sous Debian et Ubuntu) |

Si elle manque, chaque caractère prend une autre police du système qui le contient.

Deux exceptions restent au trait, dans la couleur du texte :

- les marques de résultat ✓ ✔ ✕ ✗ ✘ ◐, vertes pour un objectif atteint ou un constat corrigé, rouges pour un échec ; elles viennent de Segoe UI Symbol sous Windows ;
- les pictogrammes du [graphe des relations](graphe.md).

## Version et mises à jour

La version figure dans **Aide > À propos**. Elle est définie à un seul endroit du code source (`<Version>` dans `Directory.Build.props`, commun à SMAD-X, SMAD-X Studio, SMAR-X, SMAG-X et SMAE-X), et chaque release correspond à un tag `vX.Y.Z`. Les trois logiciels ont toujours la même version.

### La mise à jour automatique

SMAD-X, SMAR-X et SMAG-X se mettent à jour eux-mêmes, sans installation : quelques secondes après chaque lancement, ils demandent à GitHub la dernière version publiée. Si elle est plus récente, une fenêtre la propose.

![La fenêtre de mise à jour](assets/screens/smagx-mise-a-jour.png)

- **Mettre à jour** télécharge l'archive de votre système (`SMA-X-Windows.zip`, `SMA-X-Linux.zip` ou `SMA-X-macOS.zip`), puis remplace les logiciels de la suite **qui sont dans le dossier** : un dossier qui n'a que SMAG-X ne reçoit pas SMAD-X. Un clic sur **Redémarrer maintenant** relance le logiciel dans sa nouvelle version ; s'il a un travail non enregistré, il demande d'abord de l'enregistrer.
- **Ignorer cette version** ne la propose plus au lancement ; une version suivante le sera.
- **Plus tard** ferme la fenêtre. Le bouton de la version, dans l'en-tête de la fenêtre principale, devient **↑ 0.23.0** pour y revenir.

Ce bouton montre la version du poste (**v0.23.1**) : un clic demande à GitHub tout de suite s'il y a plus récent, et dit aussi quand la version est la dernière. Dans SMAD-X, **Aide > Rechercher une mise à jour…** fait de même.

Avant de remplacer quoi que ce soit, la mise à jour vérifie l'archive : son empreinte SHA-256 doit être celle de `SHA256SUMS.txt`, et chaque nouvel exécutable doit passer son `--self-test`. Seuls les exécutables de la suite et les licences sont pris dans l'archive. Si un fichier ne peut pas être remplacé (antivirus, fichier verrouillé), les anciens reprennent leur place : rien ne change. Un logiciel ouvert pendant la mise à jour garde sa version jusqu'à sa fermeture ; l'ancien exécutable, renommé `SMAG-X.exe.old`, est effacé au lancement suivant.

La mise à jour ne se propose pas pendant un examen : elle redémarre le logiciel. Le bouton de l'en-tête apparaît, mais **Mettre à jour** reste inactif jusqu'à la fin de l'examen.

Pour ménager la limite de GitHub (60 demandes par heure et par adresse IP sans compte, qu'une salle derrière une seule adresse peut atteindre), la suite lit d'abord la page de la dernière version sur github.com, une demande légère qui ne compte pas dans cette limite et suffit quand rien n'est plus récent ; elle ne demande les notes et la taille de l'archive à l'API de GitHub que si une version plus récente existe, et s'en passe si GitHub refuse. La demande ne contient rien qui désigne le poste ou l'élève : elle se présente seulement comme `SMA-X-updater`, avec la version.

!!! note "Un dossier en lecture seule"
    Un dossier où l'on ne peut pas écrire (`C:\Program Files`, partage en lecture seule) ne peut pas recevoir la nouvelle version : la fenêtre le dit, et renvoie vers la page des versions pour la télécharger à la main.

!!! tip "Couper la vérification sur un parc"
    Dans une salle gérée (déploiement centralisé, réseau d'examen sans Internet), définissez la variable d'environnement `SMAX_NO_UPDATE=1` sur les postes : la suite ne demande plus rien à GitHub, et la fenêtre ne s'ouvre plus d'elle-même. Les réglages de la mise à jour (dernière demande, version ignorée) sont dans `%LOCALAPPDATA%\SMA-X\updates.json` sous Windows, `~/.local/share/SMA-X/updates.json` sous Linux et `~/Library/Application Support/SMA-X/updates.json` sous macOS.

SMAD-X Studio et SMAE-X, distribués à part dans le dépôt privé, ne se mettent pas à jour eux-mêmes : téléchargez la nouvelle version depuis ce dépôt. Un exécutable lancé depuis les sources (`dotnet run`) ne se met pas à jour non plus.

## Construire depuis les sources

Prérequis : le [SDK .NET 10](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/JM2K69/SMAD-X.git
cd SMAD-X
dotnet run --project SMAD-X/SMAD-X.csproj
dotnet run --project SMAD-X.Studio/SMAD-X.Studio.csproj
dotnet run --project SMAR-X/SMAR-X.csproj
dotnet run --project SMAG-X/SMAG-X.csproj
```

!!! note "`dotnet run` et ses arguments"
    Sans `--project`, ce qui suit `dotnet run` est passé à l'application. Dans le dossier de Studio, `dotnet run .\SMAD-X.Studio.csproj` donne donc ce fichier à Studio comme s'il fallait l'ouvrir : Studio l'ignore et le dit dans sa barre d'état. Dans le dossier d'un projet, lancez `dotnet run` seul ; depuis la racine du dépôt, utilisez `--project`.

Pour produire l'exécutable autonome, comme la release :

```bash
dotnet publish SMAD-X/SMAD-X.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Même commande avec `SMAD-X.Studio/SMAD-X.Studio.csproj` pour Studio, `SMAE-X/SMAE-X.csproj` pour SMAE-X, `SMAR-X/SMAR-X.csproj` pour SMAR-X et `SMAG-X/SMAG-X.csproj` pour SMAG-X. Remplacez `win-x64` par `linux-x64`, `osx-x64` ou `osx-arm64` selon la plateforme. La CI réunit ensuite les trois logiciels dans l'archive de chaque système ; celle de macOS a un dossier par processeur (`osx-arm64` dans `Apple Silicon`, `osx-x64` dans `Intel`).

Avant de publier une release, la CI lance chaque exécutable publié, sans fenêtre : `SMAD-X --self-test` vérifie que les exercices, les fiches et les polices se lisent dans l'exe ; `SMAR-X --self-test` construit les serveurs d'exemple et vérifie le verdict de ses quatre moteurs (noyau Linux, Samba, NTFS, SMB) ; `SMAG-X --self-test` vérifie qu'un premier commit reçoit l'identifiant que donne le vrai Git, et que les textes existent dans les deux langues ; Studio valide un exercice. Un code de sortie autre que 0 fait échouer la release.

### Tests

```bash
dotnet test SMAD-X.slnx
```

Les tests du script d'import PowerShell exécutent réellement ses fonctions : **PowerShell 7** (`pwsh`) doit être installé, ainsi que **Windows PowerShell 5.1** sous Windows. Un test échoue s'il ne les trouve pas, plutôt que de réussir sans rien vérifier.

## Journal des erreurs

Une erreur inattendue s'affiche dans une fenêtre et est écrite dans le dossier des journaux :

| Système | Dossier |
|---|---|
| Windows | `%LOCALAPPDATA%\SMAD-X\logs` |
| Linux | `~/.local/share/SMAD-X/logs` |
| macOS | `~/Library/Application Support/SMAD-X/logs` |

Sous Linux, les menus restent dans la fenêtre : SMAD-X, Studio et SMAR-X n'utilisent pas le menu global du bureau. Dans SMAD-X, les erreurs de l'intégration au bureau (appels D-Bus : méthode de saisie IBus, portails) n'interrompent aucune action : elles vont au journal, sans fenêtre d'erreur. L'erreur répétée de la méthode de saisie IBus n'y est écrite qu'une fois par session.
