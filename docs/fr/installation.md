# Installation

## Télécharger

Chaque version de la suite SMA-X est publiée sur la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) du dépôt, avec **une archive par application et par plateforme** :

| Plateforme | SMAD-X | SMAR-X | SMAG-X |
|---|---|---|---|
| :fontawesome-brands-windows: Windows x64 | `SMAD-X-win-x64.zip` | `SMAR-X-win-x64.zip` | `SMAG-X-win-x64.zip` |
| :fontawesome-brands-linux: Linux x64 | `SMAD-X-linux-x64.zip` | `SMAR-X-linux-x64.zip` | `SMAG-X-linux-x64.zip` |
| :fontawesome-brands-apple: macOS Intel | `SMAD-X-osx-x64.zip` | `SMAR-X-osx-x64.zip` | `SMAG-X-osx-x64.zip` |
| :fontawesome-brands-apple: macOS Apple Silicon (M1 à M5) | `SMAD-X-osx-arm64.zip` | `SMAR-X-osx-arm64.zip` | `SMAG-X-osx-arm64.zip` |

- **SMAD-X** : le simulateur Active Directory.
- **SMAR-X** : le [simulateur des droits d'accès aux fichiers](smar-x/index.md), Linux et Windows.
- **SMAG-X** : le [simulateur Git](smag-x/index.md), avec ses forges GitLab et GitHub et ses scénarios, seul ou à deux.

!!! note "SMAD-X Studio, réservé aux enseignants"
    [SMAD-X Studio](exercices/studio.md) crée les exercices et les examens, et corrige les copies. Il n'est pas publié avec les simulateurs, pour qu'un élève ne s'en serve pas sur sa propre copie d'examen : il est distribué dans un dépôt GitHub privé, avec les mêmes archives par plateforme (`SMAD-X-Studio-<plateforme>.zip`) à chaque version. Enseignant ? Demandez l'accès au mainteneur du projet, avec votre compte GitHub.

On ne télécharge que l'application dont on a besoin. Chaque archive contient **un seul exécutable** autonome et les licences. Le runtime .NET, les bibliothèques graphiques et le contenu de l'application (fiches, exercices et polices du rapport PDF pour SMAD-X, serveurs d'exemple pour SMAR-X, scénarios pour SMAG-X) sont inclus. Il n'y a rien à installer.

### Vérifier l'archive

Les exécutables ne sont pas signés : Windows et macOS demandent donc de les autoriser. Avant cela, vérifiez que l'archive est bien celle de la release.

Chaque release publie aussi `SHA256SUMS.txt`, l'empreinte SHA-256 de chaque archive. Téléchargez ce fichier dans le dossier de l'archive, puis comparez les empreintes (ici pour SMAD-X ; remplacez par le nom de votre archive) :

=== "macOS"

    Dans un terminal, dans le dossier du téléchargement :

    ```bash
    grep SMAD-X-osx-arm64.zip SHA256SUMS.txt | shasum -a 256 -c
    ```

    `SMAD-X-osx-arm64.zip: OK` : l'archive est intacte. `FAILED` : elle est différente de celle de la release.

=== "Linux"

    Dans un terminal, dans le dossier du téléchargement :

    ```bash
    grep SMAD-X-linux-x64.zip SHA256SUMS.txt | sha256sum -c
    ```

    `SMAD-X-linux-x64.zip: OK` : l'archive est intacte. `FAILED` : elle est différente de celle de la release.

=== "Windows"

    Dans PowerShell, dans le dossier du téléchargement :

    ```powershell
    $hash = (Get-FileHash .\SMAD-X-win-x64.zip -Algorithm SHA256).Hash
    Select-String -Path .\SHA256SUMS.txt -Pattern $hash -SimpleMatch
    ```

    La ligne de l'archive s'affiche : l'archive est intacte. Rien ne s'affiche : elle est différente de celle de la release.

Une archive différente a été abîmée ou modifiée : ne la lancez pas, et téléchargez-la de nouveau depuis la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest).

L'empreinte repère une archive abîmée, ou reçue par un autre chemin (clé USB, partage, lien envoyé par quelqu'un). Mais `SHA256SUMS.txt` vient de la même page que l'archive. Pour vérifier que l'archive a été construite par la CI du projet, utilisez son attestation de provenance, avec la [GitHub CLI](https://cli.github.com/) connectée à un compte GitHub (`gh auth login`) :

```bash
gh attestation verify SMAD-X-win-x64.zip --repo JM2K69/SMAD-X
```

La commande échoue si l'archive n'a pas été construite par un workflow GitHub Actions du dépôt JM2K69/SMAD-X. Les archives de SMAD-X Studio ont aussi une attestation : même commande, avec le dépôt public (`--repo JM2K69/SMAD-X`), et non le dépôt privé de Studio.

### Décompresser et lancer

1. Décompressez l'archive où vous voulez.
2. Lancez l'exécutable : `SMAD-X.exe`, `SMAD-X.Studio.exe`, `SMAR-X.exe` ou `SMAG-X.exe` sous Windows ; `SMAD-X`, `SMAD-X.Studio`, `SMAR-X` ou `SMAG-X` sous Linux et macOS.

=== "macOS"

    Le fichier téléchargé est mis en quarantaine par Gatekeeper. Une fois l'archive vérifiée, dans un terminal, dans le dossier décompressé (ici pour SMAD-X ; remplacez par `SMAD-X.Studio`, `SMAR-X` ou `SMAG-X` selon l'archive) :

    ```bash
    chmod +x SMAD-X && xattr -d com.apple.quarantine SMAD-X
    ```

=== "Linux"

    Rendez le fichier exécutable (ici pour SMAD-X ; remplacez par `SMAD-X.Studio`, `SMAR-X` ou `SMAG-X` selon l'archive) :

    ```bash
    chmod +x SMAD-X
    ```

=== "Windows"

    SmartScreen peut afficher un avertissement pour un exécutable non signé. Une fois l'archive vérifiée : **Informations complémentaires > Exécuter quand même**.

Au premier lancement, SMAD-X ouvre le domaine d'exemple `contoso.com`, avec trois sites AD ; SMAR-X ouvre ses serveurs d'exemple, Linux (`srv-fic`) et Windows (`SRV-FIC`) ; SMAG-X demande votre identité, puis ouvre un terminal dans un dossier vide.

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

La version figure dans **Aide > À propos**. Elle est définie à un seul endroit du code source (`<Version>` dans `Directory.Build.props`, commun à SMAD-X, SMAD-X Studio, SMAR-X et SMAG-X), et chaque release correspond à un tag `vX.Y.Z`.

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

Même commande avec `SMAD-X.Studio/SMAD-X.Studio.csproj` pour Studio, `SMAR-X/SMAR-X.csproj` pour SMAR-X et `SMAG-X/SMAG-X.csproj` pour SMAG-X. Remplacez `win-x64` par `linux-x64`, `osx-x64` ou `osx-arm64` selon la plateforme.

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
