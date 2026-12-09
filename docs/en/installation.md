# Installation

## Download

Each version of the SMA-X suite is published on the repository's [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page, with **one archive per application and per platform**:

| Platform | SMAD-X | SMAR-X | SMAG-X |
|---|---|---|---|
| :fontawesome-brands-windows: Windows x64 | `SMAD-X-win-x64.zip` | `SMAR-X-win-x64.zip` | `SMAG-X-win-x64.zip` |
| :fontawesome-brands-linux: Linux x64 | `SMAD-X-linux-x64.zip` | `SMAR-X-linux-x64.zip` | `SMAG-X-linux-x64.zip` |
| :fontawesome-brands-apple: macOS Intel | `SMAD-X-osx-x64.zip` | `SMAR-X-osx-x64.zip` | `SMAG-X-osx-x64.zip` |
| :fontawesome-brands-apple: macOS Apple Silicon (M1 to M5) | `SMAD-X-osx-arm64.zip` | `SMAR-X-osx-arm64.zip` | `SMAG-X-osx-arm64.zip` |

- **SMAD-X**: the Active Directory simulator.
- **SMAR-X**: the [file access rights simulator](smar-x/index.md), Linux and Windows.
- **SMAG-X**: the [Git simulator](smag-x/index.md), with its GitLab and GitHub forges and its scenarios, alone or by two.

!!! note "SMAD-X Studio, for teachers only"
    [SMAD-X Studio](labs/studio.md) creates labs and exams, and grades submissions. It is not published with the simulators, so that a student cannot use it on their own exam submission: it is distributed in a private GitHub repository, with the same archives per platform (`SMAD-X-Studio-<platform>.zip`) for each version. Teacher? Ask the project's maintainer for access, with your GitHub account.

Download only the application you need. Each archive holds **a single self-contained executable** and the licenses. The .NET runtime, graphics libraries and the application's content (sheets, labs and PDF report fonts for SMAD-X, sample servers for SMAR-X, scenarios for SMAG-X) are included. Nothing to install.

### Verify the archive

The executables are not signed: Windows and macOS therefore ask you to allow them. Before that, check that the archive is the one from the release.

Each release also publishes `SHA256SUMS.txt`, the SHA-256 checksum of each archive. Download this file into the archive's folder, then compare the checksums (here for SMAD-X; use the name of your archive):

=== "macOS"

    In a terminal, in the download folder:

    ```bash
    grep SMAD-X-osx-arm64.zip SHA256SUMS.txt | shasum -a 256 -c
    ```

    `SMAD-X-osx-arm64.zip: OK`: the archive is intact. `FAILED`: it differs from the release's archive.

=== "Linux"

    In a terminal, in the download folder:

    ```bash
    grep SMAD-X-linux-x64.zip SHA256SUMS.txt | sha256sum -c
    ```

    `SMAD-X-linux-x64.zip: OK`: the archive is intact. `FAILED`: it differs from the release's archive.

=== "Windows"

    In PowerShell, in the download folder:

    ```powershell
    $hash = (Get-FileHash .\SMAD-X-win-x64.zip -Algorithm SHA256).Hash
    Select-String -Path .\SHA256SUMS.txt -Pattern $hash -SimpleMatch
    ```

    The archive's line is shown: the archive is intact. Nothing is shown: it differs from the release's archive.

An archive that differs was damaged or modified: do not run it, and download it again from the [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page.

The checksum detects an archive that is damaged, or received another way (USB key, share, link sent by someone). But `SHA256SUMS.txt` comes from the same page as the archive. To check that the archive was built by the project's CI, use its provenance attestation, with the [GitHub CLI](https://cli.github.com/) signed in to a GitHub account (`gh auth login`):

```bash
gh attestation verify SMAD-X-win-x64.zip --repo JM2K69/SMAD-X
```

The command fails if the archive was not built by a GitHub Actions workflow of the JM2K69/SMAD-X repository. SMAD-X Studio archives have an attestation too: same command, with the public repository (`--repo JM2K69/SMAD-X`), not Studio's private repository.

### Unzip and run

1. Unzip the archive anywhere.
2. Run the executable: `SMAD-X.exe`, `SMAD-X.Studio.exe`, `SMAR-X.exe` or `SMAG-X.exe` on Windows; `SMAD-X`, `SMAD-X.Studio`, `SMAR-X` or `SMAG-X` on Linux and macOS.

=== "macOS"

    The downloaded file is quarantined by Gatekeeper. Once the archive is verified, in a terminal, in the unzipped folder (here for SMAD-X; use `SMAD-X.Studio`, `SMAR-X` or `SMAG-X` depending on the archive):

    ```bash
    chmod +x SMAD-X && xattr -d com.apple.quarantine SMAD-X
    ```

=== "Linux"

    Make the file executable (here for SMAD-X; use `SMAD-X.Studio`, `SMAR-X` or `SMAG-X` depending on the archive):

    ```bash
    chmod +x SMAD-X
    ```

=== "Windows"

    SmartScreen may warn about an unsigned executable. Once the archive is verified: **More info > Run anyway**.

On first launch, SMAD-X opens the `contoso.com` sample domain, with three AD sites; SMAR-X opens its sample servers, Linux (`srv-fic`) and Windows (`SRV-FIC`); SMAG-X asks for your identity, then opens a terminal in an empty folder.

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

The version is shown in **Help > About**. It is defined in a single place in the source code (`<Version>` in `Directory.Build.props`, shared by SMAD-X, SMAD-X Studio, SMAR-X and SMAG-X), and each release matches a `vX.Y.Z` tag.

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

Same command with `SMAD-X.Studio/SMAD-X.Studio.csproj` for Studio, `SMAR-X/SMAR-X.csproj` for SMAR-X and `SMAG-X/SMAG-X.csproj` for SMAG-X. Replace `win-x64` with `linux-x64`, `osx-x64` or `osx-arm64` as needed.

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
