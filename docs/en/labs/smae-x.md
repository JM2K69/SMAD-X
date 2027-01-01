# Evaluating a real environment: SMAE-X

**SMAE-X** evaluates work done on a real Windows environment: Active Directory, Group Policy (GPO), shares, files and NTFS permissions. The teacher records the state of the lab virtual machine at the start, then at the end, once they have done the lab themselves. SMAE-X shows the differences. The teacher ticks the ones to evaluate and gives them points, then SMAE-X writes a **Pester grading**: at the end of the evaluation, it runs on each learner's virtual machine and gives their grade.

!!! info "For teachers only"
    SMAE-X ships with SMAD-X Studio, in its archive from the private repository: never in the suite's public archive. The tests it writes describe the expected state: do not hand them out.

## 1. Record the initial state

**Collection script...** saves `Collect.ps1`. This script contains no answer. Run it on the starting virtual machine, on the domain controller, in a PowerShell opened as a domain administrator:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Collect.ps1
```

It writes the **snapshot** `<COMPUTER>-<date>.smae-x.json` in the current folder. Windows PowerShell 5.1, the one Windows Server ships, is enough.

| Parameter | Purpose |
| --- | --- |
| `-Output` | The file to write, instead of the default name |
| `-Folders` | Other folders to read (files and NTFS permissions), on every computer where they exist |
| `-Computers` | Other computers whose shares, files and NTFS permissions to read, remotely (PowerShell Remoting, on by default on Windows Server) |
| `-Learner` | The learner's name, written in the snapshot and in the file name (see [Grading a whole class](#5-grade-a-whole-class)) |
| `-NoAd`, `-NoGpo`, `-NoShares`, `-NoFiles` | Do not read that area |
| `-MaxItems` | The maximum number of items read under each folder (5000 by default) |

What the script reads:

| Area | What is read |
| --- | --- |
| **AD** | Users, groups, computers, managed service accounts, OUs and PSOs: their location, their attributes (first name, last name, UPN, home folder, logon script, profile, department, manager...), account options (disabled, password never expires, must change it...), SPNs and delegation, group scope and type and their members. For OUs and the domain: linked GPOs and their state, blocked inheritance, protection from accidental deletion, delegations. And the domain password policy, sites, subnets and site links. |
| **GPO** | Each GPO: its status, its WMI filter, its security filtering and its settings, taken from its report (administrative templates, security, preferences such as mapped drives...) |
| **Shares** | Each share (except administrative shares): the shared folder, the description, access-based enumeration, the share permissions |
| **Files** | Under the shared folders (except SYSVOL, NETLOGON included) and the folders given: each folder and file, its size and the SHA-256 hash of its content (up to 50 MB) |
| **NTFS** | For the same folders and files: the owner, whether inheritance is disabled, each account's explicit permissions |

## 2. Do the lab, record the final state

Do the lab on this virtual machine, or on a copy taken from the same checkpoint, as a learner would. Then run `Collect.ps1` again: that is the final snapshot.

## 3. Choose the differences to evaluate

In SMAE-X, **Choose...** loads the initial snapshot, then the final snapshot. SMAE-X compares them and lists what differs, subject by subject: an account, an OU, a GPO, a share, a folder... Each subject is **created**, **removed** or **changed**. Under it, each property that changes shows its starting value and its final value.

![The differences between two snapshots](../assets/screens/smaex-differences.png)

- A **ticked box** becomes a check: at the end, the property must have the final state's value. The subject's box ticks or unticks all its properties.
- **Points** are set property by property (1 by default, by half points).
- The **chips** filter by area (AD, GPO, Shares, Files, NTFS), the **search** by account, path or setting. **Tick** and **Untick what is shown** act on the filtered list.
- The **collection warnings** say what could not be read: an unreachable computer, a truncated folder, a file in use...

SMAE-X ticks in advance what a lab usually asks for and leaves the noise unticked:

| Difference | Ticked in advance |
| --- | --- |
| A removed subject | Yes: it must no longer exist |
| A created subject | Its existence, location, options, members, permissions and settings. Not its CN, attributes, description, owner, nor a file's exact content, which depend on how it was done |
| A changed subject | Everything that changes, except the size of a file whose content changes too |

The "Password not required" option of a created account stays unticked: it depends on the tool that creates the account.

**A new snapshot** can replace either one at any time, for instance after recording again. The points, the questions and the boxes you changed are kept for the differences found again. Boxes you did not touch are worked out again. The bottom of the window says what was added, what was removed, which boxes were ticked or unticked automatically and which expected values changed.

![Shares: permissions added and removed](../assets/screens/smaex-shares.png)

### A marking scheme by question

Without any other setting, each check earns its points. The optional **Marking scheme by question** groups the checks as in your subject: “Q1: the OU tree, 4 points”. Add a question, choose it, then click **+ question** next to the checks, or **Put what is ticked and shown in it** after filtering the list.

- A question shares its points between its checks; the points of each one become its **weight**.
- **All or nothing**: the question only earns its points when all its checks are right.
- The checks left outside questions each count for their points.

![A marking scheme by question](../assets/screens/smaex-questions.png)

**Save the evaluation...** writes a `.smae-x-eval.json` file: both snapshots and the ticked boxes with their points. **Open an evaluation...** opens it again, on this computer or another.

When you close it, SMAE-X asks whether to save what has changed. If saving fails (full disk, USB stick removed), a red message says so, the evaluation stays open and the previous file is not damaged.

## 4. Write the grading

**Write the grading...** asks for a folder and creates `evaluation-<title>-<date>` in it (with `-2`, `-3`… when it already exists: nothing is overwritten). The scripts are in the interface language.

| File | Purpose |
| --- | --- |
| `Evaluate.ps1` | Runs the tests and adds up the points |
| `Evaluation.Tests.ps1` | The Pester tests: one per check |
| `Collect.ps1` | The collection script, to record other snapshots |
| `README.md` | The notice: how to evaluate, the computers and folders read, the list of checks and their points |
| `<title>.smae-x-eval.json` | The evaluation, to open again in SMAE-X |

At the end of the evaluation, copy `Evaluate.ps1` and `Evaluation.Tests.ps1` to the domain controller of the learner's virtual machine, then, as a domain administrator:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
C:\Evaluation\Evaluate.ps1 -Learner "First Last" -Report C:\Evaluation\name.csv
```

The result gives each check and its points, then the total and the grade out of 20 (`-Scale 10` for a grade out of 10). The CSV report keeps one line per check.

If a learner will use the virtual machine again, delete these files from it afterwards, recycle bin included: `Evaluation.Tests.ps1` describes the expected state.

!!! warning "Scripts generated with 0.24.0"
    `Evaluation.Tests.ps1` generated by SMAE-X 0.24.0 does not show the grade. Generate it again with 0.24.1, from the same evaluation.

Pester 5 is required; Windows only ships Pester 3.4. With Internet access, `Evaluate.ps1 -InstallPester` installs it. Without Internet: on a connected computer, `Save-Module Pester -Path C:\Temp`, then copy `C:\Temp\Pester` into `C:\Program Files\WindowsPowerShell\Modules` on the virtual machine. Best: install it in the base virtual machine, before its checkpoint.

## 5. Grade a whole class

The Pester grading runs machine by machine. For a class, another way avoids installing Pester and copying the answers to the machines: each learner hands in the **snapshot** of their machine, and SMAE-X grades them together.

1. **Collection script...**, once the evaluation is open, writes a `Collect.ps1` that already reads the folders and computers of this evaluation. It does not contain the answers.
2. On each virtual machine: `.\Collect.ps1 -Learner "Full Name"`. The script shows a short **fingerprint** of the file.
3. **Grade a class...** adds the snapshots: files, a folder, or the ZIP of submissions of a Moodle assignment.

![Grading a class](../assets/screens/smaex-class.png)

*Screenshot: fictitious learners.*

- **Not read**: an unreachable computer or a forbidden folder does not prove that the work is missing. The check earns no points and shows apart; **Mark right** or **Mark wrong** decides. The decision is kept in the evaluation: SMAE-X offers to save it when you close the window.
- **Unreadable**: a damaged file, or one over 50 MB, has its own line with the reason. The others are graded.
- **Another domain name**: a learner who created `LAB` instead of `WORKSHOP` is not penalised, the names of their domain are replaced with yours. The same goes for the computer name, network paths (`\\SRV\Share`) included, when there is only one on each side.
- **Success by check** shows what the class got right, and what to teach again.
- **CSV table...** and **PDF reports...** write the grades and one report per learner. **For Moodle** fills in the grading worksheet of your assignment and prepares the ZIP of the reports, as in [Studio](studio.md#round-trip-with-moodle).

!!! warning "A snapshot is not proof"
    It is a text file the learner can change. For a graded evaluation, run the collection yourself, or note the fingerprint shown on the attendance sheet: SMAE-X shows the one of the file received. For an exam, the Pester grading on the machine remains the safest.

## How a check judges

The collection script and the tests carry **the same reading functions**: a test reads again on the learner's virtual machine exactly what the snapshot read, and compares.

- **Subjects are matched by name**: an account by its logon name (sAMAccountName), an OU by its path, a GPO and a share by their name, a file by its full path. A learner must use the same names, and their computers must have the same names as the teacher's. [Grading a class](#5-grade-a-whole-class) accepts another domain name; the Pester grading does not.
- **Values are compared ignoring case.** A "no longer exists" check passes when the subject is gone. A false option is not recorded: it reads "no".
- **NTFS permissions and delegations** compare an account's explicit permissions: the same rights with the same inheritance. SMAE-X shows them as `icacls` does: `(OI)(CI)(M)`.
- **AD delegations** only keep the rights given to created accounts and groups: the rights Windows sets by default (built-in accounts, Domain Admins...) are left aside. Protection from accidental deletion is a property of its own.
- **GPO settings** come from their report (`Get-GPOReport`), flattened: `User › Drive Maps › DriveMapSettings › Drive[P:] › Properties › @path`. SIDs, which change from one domain to another, and help texts are left aside. The report is in Windows' language: the learner's virtual machine must have the same language as the teacher's.
- **A file** is checked by its presence (ticked in advance) or by its exact content (the SHA-256 hash, to tick). `desktop.ini` and `Thumbs.db` are ignored.

## Limits

- The tests run on the domain controller (or on a server with the RSAT Active Directory and Group Policy Management tools). The other computers are read remotely.
- Under each folder, 5000 items at most are read (`-MaxItems` to change that number).
- DNS, roles and features, services and the local accounts of member servers are not read. Only the [faults](faults.md) have checks for the DNS client and a service.
