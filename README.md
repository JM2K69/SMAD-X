# SMA-X — Simulate, Model, Audit – eXpert

<p align="center">
  <img alt="Version" src="https://img.shields.io/github/v/release/JM2K69/SMAD-X?label=version"/>
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10-purple"/>
  <img alt="Avalonia" src="https://img.shields.io/badge/Avalonia-12.2.1-blueviolet"/>
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS%20Intel%2FM-lightgrey"/>
  <img alt="Language" src="https://img.shields.io/badge/language-FR%20%7C%20EN-green"/>
  <img alt="License" src="https://img.shields.io/badge/License-Apache%202.0-blue.svg"/>
  <img alt="Total Downloads" src="https://img.shields.io/github/downloads/JM2K69/SMAD-X/total?label=downloads&color=brightgreen&logo=github"/>
</p>

> 🇫🇷 La documentation en français est disponible dans [ReadmeFR.md](./ReadmeFR.md).

**SMA-X** (*Simulate, Model, Audit – eXpert*) is a suite of four applications to **learn systems administration and security** without risking a real infrastructure. Each simulator reproduces its subject faithfully, explains why an access is granted or denied, and serves as the basis for automatically graded labs and exams, for a whole class. Built with Avalonia UI and .NET 10, for Windows, Linux and macOS.

The name of each simulator adds one letter to the **SMA** root: **D** for the directory (Active Directory), **R** for rights, **G** for Git.

| Tool | What it does | Documentation |
|---|---|---|
| 🛡️ **SMAD-X** | The **Active Directory** simulator: a domain identical to a fresh Windows Server 2019, 2022 or 2025 installation, audited against ANSSI, NIST, CIS and MITRE ATT&CK, its attack paths, the tier model, and 26 graded labs | [SMAD-X](https://jm2k69.github.io/SMAD-X/en/smad-x/) |
| 🔐 **SMAR-X** | The **file access rights** simulator, on Linux and Windows, on the server and through a share (SMB, Samba): who can do what, on what, and why, step by step | [SMAR-X](https://jm2k69.github.io/SMAD-X/en/smar-x/) |
| 🌿 **SMAG-X** | The **Git** simulator: a terminal with the real commands, the commit graph, the three areas, GitLab and GitHub forges with SSH keys, issues and pull requests, fifteen scenarios alone or by two, on one or two computers, and a path towards the GitHub Foundations certification | [SMAG-X](https://jm2k69.github.io/SMAD-X/en/smag-x/) |
| 🧑‍🏫 **SMAD-X Studio** | The **trainer's** tool, shared by the three simulators: creates the labs and exams, writes the subject and the trainer sheet, grades a whole class | [Studio](https://jm2k69.github.io/SMAD-X/en/labs/studio/) |

> 📖 **Documentation**: [jm2k69.github.io/SMAD-X/en](https://jm2k69.github.io/SMAD-X/en/) (English) · [jm2k69.github.io/SMAD-X](https://jm2k69.github.io/SMAD-X/) (français)

<p align="center">
  <img src="./docs/en/assets/screens/main.png" alt="The SMAD-X main window" width="900"/>
</p>

<table>
  <tr>
    <td width="50%"><img src="./docs/en/assets/screens/graph-attack-path-focus.png" alt="An attack path in the SMAD-X graph"/><br/><sub><b>SMAD-X</b>: an attack path, from the help desk up to the domain</sub></td>
    <td width="50%"><img src="./docs/en/assets/screens/smarx-security.png" alt="The Security tab in SMAR-X"/><br/><sub><b>SMAR-X</b>: the Explorer Security tab, and why each access is granted or denied</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="./docs/en/assets/screens/smagx-main.png" alt="The SMAG-X main window"/><br/><sub><b>SMAG-X</b>: the terminal, the commit graph and the three areas</sub></td>
    <td width="50%"><img src="./docs/en/assets/screens/studio-submissions.png" alt="Grading a class in SMAD-X Studio"/><br/><sub><b>SMAD-X Studio</b>: a whole class graded, with the remarks on each copy</sub></td>
  </tr>
</table>

## 🔁 How they fit together

1. The trainer prepares a situation in **SMAD-X** (a domain) or in **SMAR-X** (servers), or starts from a **Studio** recipe or a **SMAG-X** scenario.
2. **Studio** turns it into a lab or an exam: the subject to hand out, the solution and the trainer sheet.
3. The learner does the lab in **SMAD-X**, **SMAR-X** or **SMAG-X**, checks their work (outside exams) and hands in a sealed **copy**.
4. **Studio** grades the class's copies: grades, success per objective and per question, CSV and Moodle exports, individual PDF reports.

## ✅ Tested on real systems

The simulators are not written "from memory". Their results were compared, one by one, with those of real systems installed and measured for the purpose. These measurements are frozen in the tests: if an engine drifts from them, the tests fail and no release goes out.

| Tool | Real system | What is compared |
|---|---|---|
| SMAD-X | freshly promoted **Windows Server 2019, 2022 and 2025** domains | the fresh domain, object by object and permission by permission, and the audit of both |
| SMAD-X | a Windows Server 2025 domain hardened by **HardenAD** 2.9.9 | the applied model: OUs, groups, GPOs and their settings, memberships, delegations |
| SMAR-X | **Linux kernel** 6.19, Debian 13 | 925 accesses and 140 file creations, Unix permissions and POSIX ACLs |
| SMAR-X | **Samba** 4.22 | 20 connections, 160 operations and 72 creations through the shares |
| SMAR-X | **Windows Server 2025**, domain controller | 1,512 opens under each account's token, the owners, the real order of the ACLs |
| SMAR-X | Windows Server 2025, from a domain-joined **Windows 11** | 1,540 opens through the shares and 50 folders listed |
| SMAR-X | Windows 11 **Explorer** and **icacls** | the Security tab (96 account views, 103 Advanced entries, 8 sequences of ticked boxes) and how icacls shows rights (16,383 combinations) |
| SMAR-X | Windows 11 (Windows PowerShell 5.1 and PowerShell 7, WindowsAccessControl) and Debian 13 | the 50 commands of the cheat sheet, replayed as they are written |
| SMAG-X | **Git** 2.56.1 | 1006 commands from 18 scenarios: the same output, colours, exit codes and commit identifiers |
| SMAG-X | **OpenSSH** 10.3 | the messages of `ssh` and `ssh-keygen`, a key's fingerprint and drawing |
| SMAG-X | **GNU coreutils** 9.7 | 98 workstation commands, 47 of them `cp` and `mv` |

## 📦 Download

Each release, on the [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page, has **one archive per system**, with the three programs:

| System | Archive | Content |
|---|---|---|
| Windows x64 | `SMA-X-Windows.zip` | `SMAD-X.exe`, `SMAR-X.exe`, `SMAG-X.exe` |
| Linux x64 | `SMA-X-Linux.zip` | `SMAD-X`, `SMAR-X`, `SMAG-X` |
| macOS | `SMA-X-macOS.zip` | an `Apple Silicon` folder (M1 to M5) and an `Intel` folder |

Each program is **a single self-contained executable**, with the licenses: nothing to install, and a learner only runs the simulator of the lab. Once unzipped, the programs **update themselves**: at start, they offer the new version and put it in their folder (see [Automatic update](https://jm2k69.github.io/SMAD-X/en/installation/#automatic-update)). Each release also publishes `SHA256SUMS.txt`, to check that an archive is the release's one (see [Verify the archive](https://jm2k69.github.io/SMAD-X/en/installation/#verify-the-archive)).

**SMAD-X Studio**, the trainers' tool (lab and exam authoring, grading), is for teachers only, so that a student cannot use it on their own exam copy: it is distributed in a private GitHub repository, with the same archives per platform and a provenance attestation (`gh attestation verify`). **SMAE-X**, which evaluates real environments (Active Directory, GPO, shares, files, NTFS) by comparing two snapshots and writing a Pester grading, ships with it ([documentation](https://jm2k69.github.io/SMAD-X/en/labs/smae-x/)). Teacher? Ask the maintainer for access, with your GitHub account.

---

## 🛡️ SMAD-X — Active Directory

<p align="center">
  <img src="./SMAD-X.png" alt="SMAD-X" width="260"/>
</p>

**SMAD-X** (*Simulate, Model and Audit Active Directory eXpert*) generates an AD structure faithful to a fresh Windows Server installation, then lets you model, audit, attack, document and export it, without any real infrastructure ([documentation](https://jm2k69.github.io/SMAD-X/en/smad-x/)).

### 🏗️ Model a domain
- **A fresh domain like a real one**, for Windows Server 2019, 2022 or 2025 (checked against real exports of each version): Builtin, Users (Administrator, Guest, krbtgt and the default groups), Computers, Domain Controllers, System (Password Settings Container, Policies), ForeignSecurityPrincipals, with the default permissions of a real freshly installed AD
- Your **OUs, accounts, groups, computers, gMSA, GPOs, PSOs, delegations and sites**: DNs computed automatically, names checked against the AD rules, container rules enforced
- **Relations**: user → group memberships, group nesting, GPO links (with a `🔗 GPO` badge in the tree), PSO subjects
- **A teaching sheet for every object**, in Markdown, with its role and security notes, editable with a preview
- **AD sites**: sites, subnets, domain controllers, replication links and linked GPOs, as a table and as a graph
- **Live search** in the tree (name, type, description), **copy / cut / paste** of an object and its children, **undo / redo**
- **Light / dark theme** and **French / English**, switched live

### 🌐 A graph you can read, even on a large domain
- Force-directed drawing of memberships, nesting, GPOs (linked and inherited), PSOs, delegations and hierarchy
- **Filters** by link type, object type and tier (Microsoft, HardenAD or custom tiers); direct or **transitive** memberships; GPO inheritance shown on selection
- **Names follow the zoom** and never overlap; the most connected objects serve as landmarks
- **List of objects** beside the graph, and **focus** on an object and its neighbours (depth 1 to 3)
- **Attack paths** highlighted in red, always drawn whole, whatever the filters and the focus

<p align="center">
  <img src="./docs/en/assets/screens/graph-hardenad.png" alt="A whole HardenAD domain in the graph" width="900"/>
</p>

### 🔍 Audit and attack paths
- **Security audit**: 41 rules sourced from the ANSSI AD checklist, NIST SP 800-53 and 800-63B, CIS Controls v8, MITRE ATT&CK and Microsoft, with a score and an estimated ANSSI level; each finding has a sheet (why it is dangerous, how to fix, references) and an `AUDIT` badge in the tree
- **Source sheets**: for each rule, the sheet of each source it cites, with its provenance and licence
- **Attack paths**: who can take control of the domain and through which steps (Kerberoasting, AS-REP roasting, ACLs and owners, GPOs, Kerberos delegation, DCSync, Shadow Credentials, RBCD, LAPS, local administrators and sessions, AdminSDHolder…)
- **Before / after** comparison of score, ANSSI level and attack paths, and a **domain timeline** that compares two saved files (added, removed, modified objects, CSV export)
- **Delegations viewer**: every delegation entry, filters by trustee, target, category and inheritance, CSV export

### 🎨 Tiering
- **Tier 0 / 1 / 2** labels, colours configurable
- **Tiering models**: apply [Microsoft's Active Directory Tier Model](https://github.com/microsoft/ActiveDirectoryTierModel) or [HardenAD](https://github.com/LoicVeirman/HardenAD) to a new or existing domain (OUs per tier, administration groups and accounts, GPOs, delegations), then audit compliance (TIER-05 to TIER-08); the model's GPOs act on attack paths
- **Simulate tiering**: migrate a copy of a classic domain to each model and compare score, ANSSI level and attack paths before and after
- **Authentication silos**: an enforced silo keeps its administrators off the other computers, which removes their sessions from attack paths (TIER-09)

### 📤 Import and export
- **Native JSON** (`.smad-x.json`): full save and reload
- **Real AD import**: a read-only PowerShell script that reads an existing domain, its sites included, into a `.smad-x.json`; SMAD-X never writes to a directory. **File > Pseudonymize Domain...** replaces names, descriptions and DNs before the domain leaves the organization, without changing the audit or the attack paths
- **Documentation report**: the whole domain or chosen objects, in Markdown, DOCX and PDF, with six themes
- **PNG image** of the graph

### 🎓 Labs and exams
- **26 built-in labs**, in French and English, graded automatically by the audit and the attack paths ([catalog](https://jm2k69.github.io/SMAD-X/en/labs/catalog/)):
  - 5 general labs (account hygiene, first audit, help desk delegation, Kerberoasting, tiering);
  - the **AD discovery** series, AD1 to AD6: touring a fresh domain, users and groups, group scopes and AGDLP, designing OUs, administrator passwords (PSO), and a review;
  - 15 **attack-path** labs, each on a realistic company.
- **Objectives and comprehension questions**: single or multiple choice, yes / no, matching, written answer. **Check the objectives** as often as needed; **Check my answers** to the questions is limited (twice by default, set by the trainer), then the answers are frozen
- **Lab mode**: a lab opened directly (`SMAD-X.exe lab.smadx-lab.json`) locks the domain; a recovery copy is kept every minute
- **Exam mode**: no hints, no score, no "Start over"; the trainer can close the audit, its "How to fix" sections, the attack paths or the comparison; the time spent is measured
- **Sealed copies** (`.smadx-submission.json`), tied to a random work session, with an exam trail and a hand-in code (see [Copies you can trust](#-copies-you-can-trust))
- **Writing your own labs**: the [lab creation guide](https://jm2k69.github.io/SMAD-X/en/labs/create/), or SMAD-X Studio

<p align="center">
  <img src="./docs/en/assets/screens/lab-checked.png" alt="A lab checked in SMAD-X" width="900"/>
</p>

## 🔐 SMAR-X — file access rights, Linux and Windows

**SMAR-X** (*Simulate, Model and Audit Rights eXpert*) answers one question: **who can do what, on what, and why**, on a sample Linux server and a sample Windows server member of a domain, locally or from the network ([documentation](https://jm2k69.github.io/SMAD-X/en/smar-x/)).

- **Tester**: an account, an operation, a path: allowed or denied, with each step of the Linux kernel or of Windows AccessCheck (the token, then each ACE in order)
- **Access matrix**: every account, every operation; a click on a cell explains it
- **Linux**: owner, group, `chmod`, special bits, POSIX ACLs and their mask, default ACLs, umask; **Samba** shares, with the `smb.conf` section
- **Windows**: the Explorer **Security tab** (Edit and Advanced windows, effective access), the `icacls` output as the real `icacls` writes it, **SMB** shares (Advanced Sharing, access-based enumeration), accounts and groups in a window like the **Active Directory console** (members, member of, nesting, AGDLP rules), and each account's **whoami**
- **From the network**: the same access on the server or through a share, side by side
- **Creation**: what a new file will get (umask, setgid, default ACL; inheritance, CREATOR OWNER)
- **Commands** that recreate what is shown, each copied in one click
- **Cheat sheet**: every abbreviation, then example commands (`icacls`, PowerShell, the **WindowsAccessControl** module (successor of NTFSSecurity) next to its `icacls` equivalents, `chmod`, `setfacl`, Samba), and a **PDF export**
- **Labs** (`.smarx-lab.json`): a need to meet with only the necessary rights, graded by the engines; 3 provided labs, others created from **recipes** in Studio (a company, its departments, Windows or Linux); comprehension questions with limited checks, as in SMAD-X; during an exam, the menu offers neither **Leave the lab** nor another lab, and a hand-in code is shown after each save

<p align="center">
  <img src="./docs/en/assets/screens/smarx-nesting.png" alt="SMAR-X accounts and groups" width="900"/>
</p>

## 🌿 SMAG-X — learning Git

**SMAG-X** (*Simulate, Model and Audit Git eXpert*) teaches the Git commands on a simulated workstation: nothing to install, neither Git nor a server ([documentation](https://jm2k69.github.io/SMAD-X/en/smag-x/)).

- **Terminal** with the real commands (`init`, `add`, `commit`, `branch`, `switch`, `merge` and conflicts, `restore`, `reset`, `diff`, `show`, `tag`, `stash`, `revert`, `cherry-pick`, `rebase`, `reflog`, `remote`, `clone`, `fetch`, `pull`, `push`…, and `cp`, `mv` like GNU coreutils), the real Git's output in colour, tab completion like bash, and an explanation of each command
- **Commit graph**, the **three areas** (working directory, index, repository) and the **files** (empty folders, files ignored by `.gitignore`)
- **Forges** `gitlab.example` and `github.example`: projects, the remote repository, **SSH keys** (`ssh-keygen`, the keys page, `ssh -T`, `known_hosts`), **issues**, **pull requests** with reviews, **protected branches**
- **Several workstations** on the same forge, or **two SMAG-X** linked on the room's network: one serves its forge, the other joins it with a six-digit code; only one partner is accepted, five wrong codes are refused, only local addresses answer
- **Scenarios**: a path of fifteen real cases, of increasing difficulty, twelve alone then three by two (a version to release, an urgent fix in the middle of work, a commit published by mistake, a lost commit, a branch to rebase…); **Check** gives sober findings, hints apart; **exam mode** and sealed **copies**, graded in SMAD-X Studio
- **GitHub Foundations certification**: seven practical steps with explained questions, then a mock exam of forty original questions, with a result per domain (a path neither published nor endorsed by GitHub)
- **Faithful**: 1006 commands replayed on the real Git 2.56.1, the same output to the character, and the same commit identifiers

<p align="center">
  <img src="./docs/en/assets/screens/smagx-scenario.png" alt="A SMAG-X scenario" width="900"/>
</p>

## 🧑‍🏫 SMAD-X Studio — labs and grading, for trainers

An executable for teachers only ([documentation](https://jm2k69.github.io/SMAD-X/en/labs/studio/)), light or dark, for **SMAD-X, SMAR-X and SMAG-X labs**:

- **A SMAD-X lab from a recommendation**: one recipe per audit rule / ANSSI control point, alone or **several combined** in the same domain, for Windows Server 2019, 2022 or 2025; Studio builds a healthy, populated domain, injects only those misconfigurations, and produces the **fixed domain**, which gets all the points
- **A SMAD-X lab from a domain** prepared in SMAD-X or imported from a real AD (Studio offers to pseudonymize it first), or **converted** from a scenario
- **A SMAR-X lab from a recipe**: a company, its departments and the platform; the correct servers are the solution, a broken copy is the start
- **A SMAG-X lab or exam** from one of the built-in scenarios: setup, objectives checked on the workstations and the forge, questions
- **One folder per lab**, laid out by role (trainer copy, subject to hand out, copies, results); every export goes to its place, and recent labs reopen in one click
- Markdown statement editor with preview, objective editor with **suggestions** from the audit and attack paths, and **guards** against brute-force fixes
- **Comprehension questions**, with **partial credit**, a **Renumber the pairs** button for matching questions, and the number of answer checks allowed (2 by default, none, or unlimited)
- **Trainer copy and subject**: your file keeps the hints and the answer key; the exported **subject** has neither, and SMAD-X refuses to open the trainer copy of an exam
- **Validation** like the shipped labs' tests, a **suggested solution**, and a **trainer sheet**
- **Grading a class**: drop the copies, or a whole homework folder, on the window; built-in SMAD-X labs are graded without the repository; written answers graded by hand with a comment; success per objective and per question; remarks on suspicious copies
- **Exports**: CSV (grade out of 20 for the school platform), **Moodle**, **individual PDF reports**, Markdown class results, and a **summary per learner** across several labs
- **Source sheets** of the audit rules, exported as PDF, and read again on the web to see what changed
- **Command line** for batches: `SMAD-X.Studio recipe all --lang en --out labs`, `convert`, `validate`, `export-subject`, `grade lab-folder`, and the same `grade` for a SMAR-X lab

<p align="center">
  <img src="./docs/en/assets/screens/studio-home.png" alt="SMAD-X Studio home" width="900"/>
</p>

## 🔏 Copies you can trust

The three simulators and Studio share the same safeguards, so that a grade reflects the learner's own work:

- **A sealed copy**: each copy is sealed with a SHA-256 fingerprint of all its content and tied to a work session drawn at random when the lab opens; a copy edited by hand, handed in under another name or built on someone else's domain is flagged
- **An exam trail**, under the seal: the sittings measured by an internal clock that setting the time does not change, the openings of the exam on the computer, the learner's successive names, a resumed recovery copy, other SMA-X windows seen open during the work
- **A hand-in code** (`ABCD-EFGH`) drawn from the seal: the learner copies it onto the attendance sheet, and Studio shows each copy's code
- **Signed hand grades**: Studio signs the grades it saves (HMAC-SHA256) with a key the learners do not have; a grade file put beside a copy by someone else does not count
- **Trapped files refused**: a copy with a duplicate key, a missing field or over 50 MB is reported, without stopping the grading of the class

None of these checks blocks anything: Studio reports, the trainer judges. They catch the common cases, not a determined forger who would rewrite a whole file consistently: the format is public and the simulators run on the learner's computer. See [The exam trail](https://jm2k69.github.io/SMAD-X/en/labs/studio/#the-exam-trail).

## 🚀 Quick start

- **Download** an archive from the [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) page and run the executable: nothing to install. SMAD-X opens a sample `contoso.com` domain; **Labs** opens the built-in labs.
- **From source** (.NET 10 SDK, Windows, macOS or Linux): `dotnet build SMAD-X.slnx`, then
  - `dotnet run --project SMAD-X/SMAD-X.csproj`
  - `dotnet run --project SMAR-X/SMAR-X.csproj`
  - `dotnet run --project SMAG-X/SMAG-X.csproj`
  - `dotnet run --project SMAD-X.Studio/SMAD-X.Studio.csproj`
- **Tests**: `dotnet test SMAD-X.Tests`, `dotnet test SMAR-X.Tests`, `dotnet test SMAG-X.Tests`

---

## 📖 Using SMAD-X

The [getting started guide](https://jm2k69.github.io/SMAD-X/en/getting-started/) walks through a first session. In short:

- **On launch**, SMAD-X loads a `contoso.com` domain, faithful to a fresh Windows Server installation.
- **File > New Domain** (`Ctrl+N`): enter the FQDN (e.g. `corp.local`), the Windows Server version, and the tiering: none, Tier 0/1/2 labels, or a published model (Microsoft or HardenAD).
- **Add objects**: select a parent in the tree, then use the toolbar (📁 OU, 👤 User, 👥 Group, 💻 Computer, 🔑 gMSA…).
- **Analysis**: audit, attack paths, before / after, delegations, timeline, sites.

| Shortcut | Action |
|---|---|
| `Ctrl+N` / `Ctrl+O` / `Ctrl+S` | New domain / open / save (in lab mode: save my copy) |
| `Ctrl+I` | Generate the AD import script |
| `Ctrl+Shift+R` | Export the documentation report |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `Ctrl+C`, `Ctrl+X`, `Ctrl+V` | Copy, cut, paste an object and its children |
| `F2` / `Del` | Rename / delete |
| `Ctrl+Shift+A` | Security audit |
| `Ctrl+Shift+K` | Attack paths |
| `Ctrl+Shift+B` | Before / after |
| `Ctrl+D` | Delegations |
| `Ctrl+T` | Domain timeline |
| `Ctrl+Shift+S` | AD sites |

The full list is in **Help > Keyboard shortcuts...** and in the [documentation](https://jm2k69.github.io/SMAD-X/en/reference/shortcuts/).

---

## 🔐 Default Accounts & Groups — Security Reference

Every default object includes an in-app Markdown description with role and security guidance.

### 🔴 Tier 0 — Critical (Domain / Forest)

| Object | Type | Role | Key Security Points |
|---|---|---|---|
| **Administrator** | Account | Full domain access | Rename it, disable when not needed, monitor PtH / Mimikatz (Event 4624 type 3) |
| **krbtgt** | Account | Signs all Kerberos TGTs | Never delete/enable — Golden Ticket risk — rotate every 180 days (double rotation) |
| **Domain Admins** | Group | Full domain control | Keep minimal, use PAW, monitor Event 4728/4729 |
| **Enterprise Admins** | Group | Full forest control | Keep **empty** — add members only for forest-wide operations |
| **Schema Admins** | Group | Modify AD schema | Keep **empty** — schema changes are irreversible |
| **Domain Controllers** | Group | All domain controllers | A compromised DC = compromised domain |
| **Read-Only Domain Controllers** | Group | Contains RODCs | Manage Password Replication Policy carefully |
| **DnsAdmins** | Group | DNS administration | Privilege escalation via DLL injection (Shay Ber 2017 — Event 4662) |
| **Key Admins** | Group | Manage msDS-KeyCredentialLink | Shadow Credentials attack (Whisker / pyWhisker) |
| **Enterprise Key Admins** | Group | Key Admins, forest-wide scope | Shadow Credentials — forest scope — keep **empty** |
| **Cloneable Domain Controllers** | Group | DC cloning | Cloned DC inherits source DC secrets — control membership |

### 🟠 Tier 1 — Elevated Privileges

| Object | Key Risk |
|---|---|
| **Group Policy Creator Owners** | Malicious GPO deployment — monitor Event 5136/5137 |
| **Cert Publishers** | PKI escalation ESC1–ESC8 (Certify / Certipy) |
| **RAS and IAS Servers** | VPN/RADIUS interception if compromised |
| **DnsUpdateProxy** | DNS hijacking via ownerless DNS records |
| **Allowed RODC Replication** | Never place Tier 0 accounts here |

### 🟡 Tier 2 — Monitoring Required

| Object | Note |
|---|---|
| **Protected Users** | Add all Tier 0/1 accounts — blocks PtH, PtT, OverPtH, RC4, DES |
| **Denied RODC Replication** | Keep up-to-date with all critical accounts |
| **Domain Users** | Default group for all domain accounts — audit memberships |
| **Domain Computers** | All domain-joined machines — monitor unauthorized joins |

### 🟢 System / Low Risk

| Object | Note |
|---|---|
| **Guest** | Disabled by default since Server 2008 — do not enable |

---

## 🏗️ Architecture

| Project | Role |
|---|---|
| **SMAD-X.Labs** | Shared foundation, with neither Active Directory nor UI: FR/EN translations and Markdown sheets, comprehension questions and their grading, copy seal and work session, exam trail and integrity checks, signed trainer marks, safe text |
| **SMAD-X.Core** | Active Directory engine: models, files, audit, attack paths, tiering, labs and their grading, exports |
| **SMAD-X.Authoring** | For Studio only: the recipes (one lab per recommendation) and the suggested solution; the learners' application does not ship them |
| **SMAD-X.UI** | Shared Avalonia elements: Markdown rendering, light / dark theme, lab questions |
| **SMAD-X** | The Active Directory application |
| **SMAD-X.Studio** | The trainer's tool: creates labs and grades copies, for the three simulators |
| **SMAR-X.Core** | Access rights engines: Linux kernel, Samba, NTFS, SMB, explained step by step; SMAR-X labs and their grading |
| **SMAR-X** | The access rights application |
| **SMAG-X.Core** | Git engine (in memory), simulated SSH and coreutils, forges and their network server, scenarios, copies and their grading |
| **SMAG-X** | The Git application |
| **SMAD-X.Tests**, **SMAR-X.Tests**, **SMAG-X.Tests** | xUnit tests; SMAR-X and SMAG-X keep the measurements made on real systems in `Fidelity/` |
| **tools/** | Measurement tools (real systems), headless documentation screenshots, lab generators, the source sheets tool (`SmadxSources`) |
| **sources/** | One sheet per item cited by the audit rules (ANSSI, NIST, CIS, MITRE ATT&CK, Microsoft, tiering models), in French and in English, with its provenance and licence |
| **docs/** | The documentation site, in French and in English (Zensical) |

---

## 🔧 Technologies

| Component | Version | Role |
|---|---|---|
| **.NET** | 10 | Cross-platform runtime |
| **Avalonia UI** | 12.2.1 | Cross-platform UI framework (Avalonia.Headless for the screenshots and UI tests) |
| **CommunityToolkit.Mvvm** | 8.4.2 | MVVM implementation |
| **OfficeIMO** (Markdown, Markdown.Pdf, Word, Word.Markdown) | 3.6.2 | Markdown model, PDF and DOCX export |
| **xUnit** | 2.9.3 | Tests |
| **System.Text.Json** | built-in | JSON serialization |

---

## 📝 Use Cases

| Profile | Use Case |
|---|---|
| **Student / trainee administrator** | Understand an Active Directory, the tier model, Linux and NTFS permissions, shares, and the misconfigurations that lead to compromise; learn Git, alone then with others |
| **Trainer** | Prepare a situation, hand it out as a lab or an exam, and let Studio grade the class |
| **Administrator** | Document and audit an existing AD (import script), produce a report, and spot its weaknesses before an audit |
| **Architect** | Design and validate a new AD structure, or a tiering model, before deployment |
| **Pentester / Red Team** | Visualize attack paths via group relations, ACLs, tiers and sessions |

---

## 🎯 Roadmap

- [x] Complete default AD structure, faithful to fresh Windows Server 2019, 2022 and 2025 domains
- [x] Force-directed relationship graph, readable on a large domain (filters, focus, names by zoom, list)
- [x] Security audit (41 rules) and attack paths, with source sheets
- [x] Tiering models (Microsoft, HardenAD), tiering simulation and authentication silos
- [x] Import from a real Active Directory (read-only PowerShell script), with pseudonymization
- [x] AD sites topology, delegations viewer, domain timeline, documentation report (Markdown, DOCX, PDF)
- [x] Graded labs and exam mode, with the AD discovery series and 15 attack-path labs
- [x] **SMAR-X**: file access rights on Linux and Windows, local and through shares, verified on real systems
- [x] **SMAG-X**: learning Git, with forges, SSH, pair work and scenarios, verified against the real Git
- [x] **SMAD-X Studio**: labs and exams for the three simulators, a whole class graded, sealed copies and exam trail
- [ ] Multi-domain / forest support

---

## 📄 License

The SMA-X suite (SMAD-X, SMAR-X, SMAG-X and SMAD-X Studio) is licensed under the **[Apache License 2.0](./LICENSE)**: you may use it, change it and distribute it, including in paid training, provided you keep the license and the [NOTICE](./NOTICE) file. It comes with no warranty.

Third-party libraries and fonts keep their own licenses (MIT, BSD, SIL Open Font License): see [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md). These files are also in every release archive.

---

> Inspired by [MockAD-Release](https://github.com/shokkadev/MockAD-Release) by shokkadev.

## 🤝 Contributing

Contributions are welcome! Feel free to open issues or pull requests.

## 👨‍💻 Author

**JM2K69**
