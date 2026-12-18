# Installation

## Download

Each version of the SMA-X suite is published on the repository's [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page, with **one archive per system**, holding the three programs:

| System | Archive | Content |
|---|---|---|
| :fontawesome-brands-windows: Windows x64 | `SMA-X-Windows.zip` | `SMAD-X.exe`, `SMAR-X.exe`, `SMAG-X.exe` |
| :fontawesome-brands-linux: Linux x64 | `SMA-X-Linux.zip` | `SMAD-X`, `SMAR-X`, `SMAG-X` |
| :fontawesome-brands-apple: macOS | `SMA-X-macOS.zip` | one folder per processor: `Apple Silicon` (M1 to M5) and `Intel`, each with `SMAD-X`, `SMAR-X`, `SMAG-X` |

- **SMAD-X**: the Active Directory simulator.
- **SMAR-X**: the [file access rights simulator](smar-x/index.md), Linux and Windows.
- **SMAG-X**: the [Git simulator](smag-x/index.md), with its GitLab and GitHub forges and its scenarios, alone or by two.

!!! note "SMAD-X Studio, for teachers only"
    [SMAD-X Studio](labs/studio.md) creates labs and exams, and grades submissions. It is not published with the simulators, so that a student cannot use it on their own exam submission: it is distributed in a private GitHub repository, with the same archives per platform (`SMAD-X-Studio-<platform>.zip`) for each version. Each Studio archive also holds **[SMAE-X](labs/smae-x.md)**, which evaluates a real environment (Active Directory, GPO, shares, files, NTFS) with Pester. Teacher? Ask the project's maintainer for access, with your GitHub account.

Each program is **a single self-contained executable**, with the licenses; a learner only runs the one of the lab. The .NET runtime, graphics libraries and the application's content (sheets, labs and PDF report fonts for SMAD-X, sample servers for SMAR-X, scenarios for SMAG-X) are included. Nothing to install.

### Verify the archive

The executables are not signed: Windows and macOS therefore ask you to allow them. Before that, check that the archive is the one from the release.

Each release also publishes `SHA256SUMS.txt`, the SHA-256 checksum of each archive. Download this file into the archive's folder, then compare the checksums:

=== "macOS"

    In a terminal, in the download folder:

    ```bash
    grep SMA-X-macOS.zip SHA256SUMS.txt | shasum -a 256 -c
    ```

    `SMA-X-macOS.zip: OK`: the archive is intact. `FAILED`: it differs from the release's archive.

=== "Linux"

    In a terminal, in the download folder:

    ```bash
    grep SMA-X-Linux.zip SHA256SUMS.txt | sha256sum -c
    ```

    `SMA-X-Linux.zip: OK`: the archive is intact. `FAILED`: it differs from the release's archive.

=== "Windows"

    In PowerShell, in the download folder:

    ```powershell
    $hash = (Get-FileHash .\SMA-X-Windows.zip -Algorithm SHA256).Hash
    Select-String -Path .\SHA256SUMS.txt -Pattern $hash -SimpleMatch
    ```

    The archive's line is shown: the archive is intact. Nothing is shown: it differs from the release's archive.

An archive that differs was damaged or modified: do not run it, and download it again from the [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page.

The checksum detects an archive that is damaged, or received another way (USB key, share, link sent by someone). But `SHA256SUMS.txt` comes from the same page as the archive. To check that the archive was built by the project's CI, use its provenance attestation, with the [GitHub CLI](https://cli.github.com/) signed in to a GitHub account (`gh auth login`):

```bash
gh attestation verify SMA-X-Windows.zip --repo JM2K69/SMAD-X
```

The command fails if the archive was not built by a GitHub Actions workflow of the JM2K69/SMAD-X repository. SMAD-X Studio archives have an attestation too: same command, with the public repository (`--repo JM2K69/SMAD-X`), not Studio's private repository.

### Unzip and run

1. Unzip the archive in a folder you can write to (your documents, a USB stick, `C:\Tools\SMA-X`…): the [update](#version-and-updates) puts the new version in this same folder. On macOS, keep the folder of your processor, `Apple Silicon` or `Intel` (Apple menu > About This Mac: "Apple chip" or "Intel processor").
2. Run the executable: `SMAD-X.exe`, `SMAD-X.Studio.exe`, `SMAE-X.exe`, `SMAR-X.exe` or `SMAG-X.exe` on Windows; `SMAD-X`, `SMAD-X.Studio`, `SMAE-X`, `SMAR-X` or `SMAG-X` on Linux and macOS.

=== "macOS"

    The downloaded file is quarantined by Gatekeeper. Once the archive is verified, in a terminal, in the folder of your processor (here for SMAD-X; likewise for `SMAR-X`, `SMAG-X`, `SMAD-X.Studio` and `SMAE-X`):

    ```bash
    chmod +x SMAD-X && xattr -d com.apple.quarantine SMAD-X
    ```

=== "Linux"

    The executables keep their execute permission in the archive. If it was lost (copied through a Windows share, for example), give it back (here for SMAD-X; likewise for `SMAR-X`, `SMAG-X`, `SMAD-X.Studio` and `SMAE-X`):

    ```bash
    chmod +x SMAD-X
    ```

=== "Windows"

    SmartScreen may warn about an unsigned executable. Once the archive is verified: **More info > Run anyway**.

On first launch, SMAD-X opens the `contoso.com` sample domain, with three AD sites; SMAR-X opens its sample servers, Linux (`srv-fic`) and Windows (`SRV-FIC`); SMAG-X asks for your identity, then opens a terminal in an empty folder.

### Dark and light themes

SMAD-X, SMAR-X and SMAG-X open in the dark theme, SMAD-X Studio in the last theme chosen; the **Theme** button (**Light / dark** in SMAR-X, **View > Theme** menu in SMAD-X) switches to the light theme, and back. Everything follows the change, including the statements and sheets already shown. Status colors (green for a met objective or an allowed access, red for a failure or a denial, orange, yellow, blue) are light on the dark background and darker on the light one, to stay readable in both themes; badges with white text (account initials, step numbers) keep a dark shade in both. The SMAG-X terminal and the SMAD-X relations graph stay dark in both themes.

### Emoji

Emoji are in color in every window, whatever the order you open them in. When the text font lacks a character, the suite looks for it first in the system emoji font:

| System | Emoji font |
|---|---|
| Windows | Segoe UI Emoji |
| macOS | Apple Color Emoji |
| Linux | Noto Color Emoji (package `fonts-noto-color-emoji` on Debian and Ubuntu) |

If it is missing, each character uses another system font that has it.

Two exceptions stay as line art, in the text color:

- the result marks ✓ ✔ ✕ ✗ ✘ ◐, green for a met objective or a fixed finding, red for a failure; they come from Segoe UI Symbol on Windows;
- the pictograms of the [relations graph](graph.md).

## Version and updates

The version is shown in **Help > About**. It is defined in a single place in the source code (`<Version>` in `Directory.Build.props`, shared by SMAD-X, SMAD-X Studio, SMAR-X, SMAG-X and SMAE-X), and each release matches a `vX.Y.Z` tag. The three programs always have the same version.

### Automatic update

SMAD-X, SMAR-X and SMAG-X update themselves, without installation: a few seconds after each start, they ask GitHub for the latest published version. If it is newer, a window offers it.

![The update window](assets/screens/smagx-mise-a-jour.png)

- **Update** downloads your system's archive (`SMA-X-Windows.zip`, `SMA-X-Linux.zip` or `SMA-X-macOS.zip`), then replaces the programs of the suite **that are in the folder**: a folder holding only SMAG-X does not get SMAD-X. A click on **Restart now** starts the program again in its new version; if it has unsaved work, it first asks to save it.
- **Skip this version** no longer offers it at start; a later version will be offered.
- **Later** closes the window. The version button, in the main window's header, becomes **↑ 0.23.0** to come back to it.

That button shows the computer's version (**v0.23.1**): a click asks GitHub right away whether there is a newer one, and also says when the version is the latest. In SMAD-X, **Help > Check for updates…** does the same.

Before replacing anything, the update checks the archive: its SHA-256 checksum must be the one in `SHA256SUMS.txt`, and each new executable must pass its `--self-test`. Only the suite's executables and the licenses are taken from the archive. If a file cannot be replaced (antivirus, locked file), the old ones are put back: nothing changes. A program open during the update keeps its version until it is closed; the old executable, renamed `SMAG-X.exe.old`, is deleted at the next start.

The update is not offered during an exam: it restarts the program. The header button appears, but **Update** stays disabled until the exam is over.

To spare GitHub's limit (60 requests per hour and per IP address without an account, which a classroom behind a single address can reach), the suite first reads the latest version's page on github.com, a light request that does not count against that limit and is enough when nothing is newer; it asks GitHub's API for the notes and the archive size only when a newer version exists, and does without them if GitHub refuses. The request holds nothing that identifies the computer or the student: it only presents itself as `SMA-X-updater`, with the version.

!!! note "A read-only folder"
    A folder you cannot write to (`C:\Program Files`, a read-only share) cannot receive the new version: the window says so, and points to the releases page to download it by hand.

!!! tip "Turning the check off on a fleet"
    In a managed classroom (central deployment, exam network without Internet), set the environment variable `SMAX_NO_UPDATE=1` on the computers: the suite no longer asks GitHub anything, and the window no longer opens by itself. The update settings (last request, skipped version) are in `%LOCALAPPDATA%\SMA-X\updates.json` on Windows, `~/.local/share/SMA-X/updates.json` on Linux and `~/Library/Application Support/SMA-X/updates.json` on macOS.

SMAD-X Studio and SMAE-X, distributed separately in the private repository, do not update themselves: download the new version from that repository. An executable started from source (`dotnet run`) does not update itself either.

## Build from source

Prerequisite: the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
git clone https://github.com/JM2K69/SMAD-X.git
cd SMAD-X
dotnet run --project SMAD-X/SMAD-X.csproj
dotnet run --project SMAD-X.Studio/SMAD-X.Studio.csproj
dotnet run --project SMAR-X/SMAR-X.csproj
dotnet run --project SMAG-X/SMAG-X.csproj
```

!!! note "`dotnet run` and its arguments"
    Without `--project`, what follows `dotnet run` is passed to the application. In Studio's folder, `dotnet run .\SMAD-X.Studio.csproj` therefore gives that file to Studio as if it had to be opened: Studio ignores it and says so in its status bar. In a project's folder, run `dotnet run` on its own; from the repository root, use `--project`.

To produce the self-contained executable, like the release:

```bash
dotnet publish SMAD-X/SMAD-X.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Same command with `SMAD-X.Studio/SMAD-X.Studio.csproj` for Studio, `SMAE-X/SMAE-X.csproj` for SMAE-X, `SMAR-X/SMAR-X.csproj` for SMAR-X and `SMAG-X/SMAG-X.csproj` for SMAG-X. Replace `win-x64` with `linux-x64`, `osx-x64` or `osx-arm64` as needed. The CI then puts the three programs together in each system's archive; the macOS one has a folder per processor (`osx-arm64` in `Apple Silicon`, `osx-x64` in `Intel`).

Before publishing a release, the CI runs each published executable, without a window: `SMAD-X --self-test` checks that the labs, sheets and fonts can be read inside the exe; `SMAR-X --self-test` builds the sample servers and checks the verdict of its four engines (Linux kernel, Samba, NTFS, SMB); `SMAG-X --self-test` checks that a first commit gets the identifier the real Git gives, and that the texts exist in both languages; Studio validates a lab. An exit code other than 0 fails the release.

### Tests

```bash
dotnet test SMAD-X.slnx
```

The PowerShell import script tests really run its functions: **PowerShell 7** (`pwsh`) must be installed, plus **Windows PowerShell 5.1** on Windows. A test fails if they are missing, rather than passing without checking anything.

## Error log

An unexpected error is shown in a window and written to the log folder:

| System | Folder |
|---|---|
| Windows | `%LOCALAPPDATA%\SMAD-X\logs` |
| Linux | `~/.local/share/SMAD-X/logs` |
| macOS | `~/Library/Application Support/SMAD-X/logs` |

On Linux, menus stay in the window: SMAD-X, Studio and SMAR-X do not use the desktop's global menu. In SMAD-X, errors from the desktop integration (D-Bus calls: IBus input method, portals) stop no action: they go to the log, without an error window. The repeated IBus input method error is written there only once per session.
