# Labs on a real AD domain

SMAD-X simulates a domain. To move to a real Active Directory (the console, PowerShell, PingCastle or BloodHound), **SMAD-X Studio** prepares a real domain in the start state of one or more labs: the teacher sets it up on a training virtual machine, then hands out this **damaged domain**. Learners never get the scripts, which describe the weaknesses and their fix.

!!! danger "An isolated training domain, never production"
    The setup script weakens the domain **on purpose**: accounts without Kerberos pre-authentication, replication rights given to an ordinary account, unconstrained delegation… Run it only on an isolated training domain, on a virtual machine with a checkpoint taken first, and keep the files to yourself.

!!! tip "A lab built by hand: SMAE-X"
    To evaluate an environment you prepared yourself (accounts, shares, NTFS permissions, GPOs), without a SMAD-X lab, see [SMAE-X](smae-x.md): it compares the virtual machine's starting and final states and writes the Pester grading.

## Several labs in one domain

An attack path lab is sometimes fixed in three commands: one virtual machine per lab would be out of proportion. Studio therefore **merges the ticked labs into one domain**, so that an exam fits on one virtual machine: Kerberoasting, DCSync and Shadow Credentials for instance, each with its objectives and points. A single lab is still possible.

The built-in labs share the same base (the `Personnel` OUs, the `GG-*` groups, the `PC-00x` workstations): it is created once. What each lab adds (its accounts, groups and delegations) comes on top. When two labs disagree, the notice says what was chosen:

- two filler accounts (employees with no part in their lab) with the same name are created once, in one line of the notice;
- an object a lab relies on that has the name of another lab's object is reported: that lab may be skewed;
- two opposite settings (the domain's minimum password length, two owners for one object): the first lab wins;
- two names that differ only by case in one lab (`GG-Support` and `GG-support` for instance): a real AD accepts only one, and SMAD-X treats them as one too. One group is created, with the rights and members of both.

A lab made from the export of a **French AD** ("Admins du domaine") is prepared like any other. The setup script and the grading name the built-in accounts and groups in English and find them by their SID: they work on a domain controller installed in French as in English, and never create a second "Admins du domaine". The worksheet and the subject keep the names of the lab; the domain as a SMAD-X file has the English names. The notice reports two cases:

- a built-in account that the original directory had renamed (`adm-backup` for Administrator) keeps, in the real domain, the name Windows gives it;
- an ordinary account named after a built-in one that was renamed (a decoy called "Administrator") is created as `Administrator-2`.

## Prepare the files

In Studio, **File > Prepare a real AD domain...** lists the open lab (ticked) and the built-in labs in the interface language. Tick the ones to merge: the bottom of the window gives their number and points. “6 / 8 pts” means that six points can be checked on a real domain: the others do not count in the grade, and the notice says which. A lab with no objective that can be checked is greyed out, “no grade”: do it in SMAD-X. **Write the files...** asks for a folder: Studio creates `<lab>-real-ad` there for one lab, `exam-real-ad-<date>` for several (with `-2`, `-3`… when that folder already exists: nothing is overwritten), and opens it. The files are written in the interface language.

![Prepare a real Active Directory domain](../assets/screens/studio-real-ad.png)

On the command line, with lab files, folders or built-in lab ids:

```bash
SMAD-X.Studio real-ad path-01-kerberoasting path-13-dcsync path-14-shadow-credentials --lang en --out exams
```

The command also prepares a lab without a grade, but reports it, as it reports the points that cannot be checked.

| File | Role |
|---|---|
| `blueprint-hvlab.json` | the [HV-LAB](https://github.com/JM2K69/HV-LAB) blueprint, named after the domain (HV-LAB names the lab, the VM group and the NAT after it): a switch with NAT and the domain controller `DC01`, promoted under the first lab's domain name, on the image of its Windows Server version (`WindowsServer2022*`). No password: HV-LAB asks for it when deploying |
| `Setup.ps1` | puts the domain in the start state |
| `Grading.Tests.ps1` | the grading: one Pester 5 test per objective |
| `Grade.ps1` | runs the tests and computes the grade |
| `hand-out` | the learners' folder: the worksheet, the domain as a SMAD-X file and each lab's subject (see [What learners get](#what-learners-get)) |
| `README.md` | the notice: the labs merged, the Windows Server version to use, the steps, what a real domain does not reproduce, lab by lab, and the choices made when merging the labs |

## What learners get

The `hand-out` subfolder, and only this one, goes to the learners with the virtual machine. It holds neither solution nor grading.

| File | Role |
|---|---|
| `Worksheet.pdf` | the worksheet, in the format of the suite's sheets: band, cover page with contents, one page per lab |
| `<domain>.smad-x.json` | the domain as the script leaves it, with every lab, to open in SMAD-X (**File > Open...**) |
| `<lab>.subject.smadx-lab.json` | each lab's subject, as **Export the subject for learners** writes it |

The worksheet gives:

- **the domain**: its name, its controller (`DC01`, 192.168.60.10) and its Windows Server version, with an account and a password left blank, to fill in by hand. Give them to the learners: `-Password` of the setup script gives the same one to every account created;
- **the SMAD-X files** and, when the labs come from different domains, a reminder that their objects are all under the real domain's name;
- **how to prepare the work**: audit the domain in SMAD-X and look at its attack paths, practise on each lab's subject, write down what to change and with which tool, fix the real domain without touching what must stay, then check by exporting the real domain with the SMAD-X import script;
- **one page per lab**: its series, level, duration and points, its statement, its tasks and their points, what must stay (a broken guard cancels tasks), its questions, to answer in the subject, and a “My plan” table to fill in.

The statement is kept without the parts that describe SMAD-X's windows (“Your tools”, “Where to act”, “Questions”): the worksheet has its own. Hints, the solution and the teacher's notes are never on it.

The domain as a SMAD-X file is built by applying to a new domain the same changes as the setup script. It gives the same audit and the same attack paths as the real domain, like an export by the import script: without tiers, a SMAD-X notion, and without objectives.

## The Windows base

The domain controller must run the **Windows Server version of the labs** (2022 for the built-in labs), which the notice recalls. Standard or Datacenter will do, preferably with the Desktop Experience, to have the consoles on the controller.

The blueprint asks for the base `WindowsServer2022*`: HV-LAB takes the newest of its Windows Server 2022 bases, whatever the edition. The **Base** list of HV-LAB's Labs page only offers the full names of the bases, such as `WindowsServer2022Standard(DesktopExperience)*`, so the blueprint's pattern does not show there: it still works when deploying, or you can pick DC01's base there. Without a base of that version, create one in HV-LAB from its ISO, or take another Windows Server 2019 or newer base: the script and the grading work the same.

Windows LAPS, which the script adds to the schema when the labs need it, requires Windows Server 2025, or Windows Server 2019 or 2022 with the April 2023 cumulative update or a newer one. On an older base, run the script with `-NoLaps`.

## Set up the domain

1. Deploy the blueprint in HV-LAB (**Labs** page): `DC01` is created, then promoted to the controller of a new domain. Without HV-LAB, start from any new domain: the script adapts to its name.
2. Copy `Setup.ps1` to the domain controller and run it as a domain administrator:

    ```powershell
    .\Setup.ps1 -WhatIf
    .\Setup.ps1 -Domain adventureworks.local
    ```

3. Delete `Setup.ps1` from the virtual machine, recycle bin included. This script describes every weakness, and the learner is an administrator of this machine. The PowerShell logs may keep traces of it.
4. Then take a checkpoint of the virtual machine: it is the start state to hand out, or to restore between two groups.

The script **refuses** to go on, even with `-WhatIf`, and changes nothing:

- if the computer is not a domain controller;
- if the computer is a physical one;
- if the domain has more than 200 user accounts, not counting the labs' own. For a training domain that is already well filled, add `-PopulatedDomain`: this parameter only lifts this refusal.

The script:

- reads the domain it runs in (`Get-ADDomain`): its name, DN and controller, which plays the labs' `DC01`. The labs' SPNs and constrained delegation are rewritten for this domain;
- finds built-in groups and accounts **by their SID**: on a French domain controller, `Domain Admins` is called `Admins du domaine`;
- shows the number of controllers, accounts and computers in the domain, then asks for the domain name, without showing it: if it is not the one of this computer, nothing changes. `-Domain` gives it beforehand (to run without a question, through PowerShell Direct). `-WhatIf` shows each step without changing anything;
- skips what already exists: it can run again. A failed step does not stop the others; the final summary lists them;
- creates the OUs, the groups (scope and category), the users, the computer accounts, the group managed service accounts (with a KDS root key dated 10 hours back, usable at once), the GPOs with their settings, status, security filtering and links (in the lab's order, enforced or disabled if it says so), the OUs' blocked inheritance, the PSOs and their subjects;
- sets the memberships, the account options (`userAccountControl`), the SPNs, `msDS-AllowedToDelegateTo`, `adminCount`, the domain password policy and `ms-DS-MachineAccountQuota`;
- sets the delegations as the delegation wizard does, with the ACEs the SMAD-X import reads back in the same category, then the owners;
- empties `Schema Admins` and `Enterprise Admins`, as at the labs' start, after extending the schema when needed;
- gives each account created a random password, or the one of `-Password` (a `SecureString`), so that learners can log on with them. An account the lab describes without a password (`PASSWD_NOTREQD`) gets an **empty** password;
- extends the schema for Windows LAPS (`Update-LapsADSchema`) when the labs read or delegate the LAPS password, then writes the computers' LAPS expiration date. `-NoLaps` prevents it: the LAPS rights and dates are then not reproduced;
- keeps only the first line of each object's SMAD-X description, without formatting.

## Grade

On the learner's machine, as a domain administrator:

```powershell
.\Grade.ps1 -Scale 20 -Report grades.csv
```

Pester 5 is required, and Windows only ships Pester 3.4: without Pester 5, the script says so and stops. The first time, with Internet access, run it as an administrator with `-InstallPester`: it installs Pester 5 from the PowerShell Gallery (the NuGet provider included), then grades. Without Internet, on a connected computer, `Save-Module Pester -Path C:\Temp`, then copy the folder `C:\Temp\Pester` into `C:\Program Files\WindowsPowerShell\Modules` on the VM. Installed before the checkpoint, Pester 5 is already there on every copy of the VM.

```powershell
.\Grade.ps1 -InstallPester
```

The script runs the tests, shows one line per objective (points, points earned, state) and the grade.

- What AD holds is checked as it is: whether an object exists, its groups (direct or nested), its options, its location, a group's scope and category, a GPO's links, a PSO's subjects, a trustee's delegations (classified as the SMAD-X import classifies them).
- **An OU or a group the learner creates** is looked up by name when grading: whatever parent was chosen, unless the objective names one.
- **The resultant policy** (does this GPO apply to this computer or user, what value does this setting have) is worked out again on the real domain: link order, enforced or disabled links, blocked inheritance, GPO status, security filtering, the computer's read right and loopback processing. When the GPO does not apply, the test says why. As in SMAD-X, a GPO linked to a site is not counted. A WMI filter rules the GPO out: the labs' computers are accounts only, so the filter cannot be tried on them.
- **A finding** of the start must be gone: each one is translated into the condition that raises it, checked on the real AD.
- **An attack path** is walked again on the real AD: each edge of the start (membership, delegated right, SPN, Kerberos delegation, owner, GPO link…) is checked, then the graph of the edges still there is walked. The path is cut if the target is no longer reached.
- A broken **guard** (an account to keep deleted) cancels the objectives about the object, as in SMAD-X.
- The audit score, tiers and rules based on tiers or dates are **skipped**: the reason is given, and they do not count in the grade. If no objective can be checked, the script writes “No grade” instead of 0.
- A deleted object does not count as fixed: “this account is no longer in this group” requires the account to still exist, as in SMAD-X.

!!! note "A new path is not seen"
    A path is judged with the edges it had at the start: a new path, opened by the learner while fixing (a right set somewhere else), is not seen by Pester. To see it, export the domain (SMAD-X, **File > Generate the import script from AD...**) and open it in SMAD-X.

## What a real domain does not reproduce

Studio compares each lab with what the real domain will be after the script, and the notice says it lab by lab: the findings and attack paths of the start that will be missing, the objectives already met without doing anything, which will measure nothing, and the objectives the grading does not check, with the reason.

- **Dates**: a script cannot move a date back. An old password, a dormant account or an obsolete computer look new: the findings based on the age of a password or a logon are missing.
- **Sessions and local administrators** are not in AD, and the labs' computers are accounts only: an attack path that goes through a session is missing.
- **Logons denied by GPO**, local administrators set by GPO and **authentication silos** are not written. The labs' other GPO settings are.
- **Tiers** are a SMAD-X notion: they are judged in SMAD-X.
- An extra domain controller of a lab is only a computer account in the `Domain Controllers` OU, which is enough for the audit and the attack paths.
