# From SMAD-X to PowerShell

Two tools link the console to the command line: one translates what you have just done, the other lets you type the commands on a simulated domain.

## In PowerShell: the command of each action

**Analysis > In PowerShell...** (`Ctrl+Shift+P`) shows the commands that would do, in a real domain, what you did in SMAD-X. The list follows your work, undo included.

![The commands of three actions](assets/screens/powershell.png)

- It starts from the domain as it was opened, or from the [reference point](before-after.md) you set. In a lab, it starts from the lab's starting domain.
- It is a **summary**, not a log: creating an account and then deleting it leaves no command. The order is one that works, for example the OU before the accounts it contains.
- Each command can be copied alone, or all of them together with their explanation as a comment.
- **Requiring a password from an account that has none** takes two commands: Windows refuses the second one while the password is empty. SMAD-X therefore gives `Set-ADAccountPassword` first, then `Set-ADAccountControl -PasswordNotRequired $false`.
- What has no simple command (a delegation, a silo...) is listed apart. The GPO links of a site are not translated.

!!! warning "SMAD-X runs nothing"
    To play these commands you need a test domain, the ActiveDirectory and GroupPolicy modules (RSAT tools) and an account allowed to. Their names and parameters are checked against Microsoft's online help, and the solutions of 16 built-in labs were played with them on an English Windows Server 2022 domain controller. Read them through all the same: your domain is not the lab's.

In an exam, the trainer can close this window: it would answer in the learner's place.

## Practising on a simulated domain

**File > Practise PowerShell on this domain...** puts the displayed domain, a PowerShell module (`SmadxSimulation.psm1`) and the first commands to type in a folder. You then work in the real PowerShell, 5.1 or 7, with the commands of the ActiveDirectory module, but on that file:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
Import-Module .\SmadxSimulation.psm1
Connect-SmadxDomain .\contoso.smad-x.json

Get-ADUser -Filter 'Enabled -eq $false'
New-ADGroup -Name GG_Accounting -GroupScope Global
Save-SmadxDomain .\after.smad-x.json
```

Everything stays **in memory**: no real domain is read or changed, and the starting file does not change. `Save-SmadxDomain` writes the result to a new file, to open again in SMAD-X.

!!! info "Not on a computer that has the RSAT tools"
    When the real ActiveDirectory module is installed, the simulated one refuses to load: a command it does not know would be run by the real one, on the real domain.

### The simulated commands

| Object | Commands |
|---|---|
| Domain | `Get-ADDomain` |
| Users, groups, computers, OUs | `Get-`, `New-`, `Set-`, `Remove-` with `ADUser`, `ADGroup`, `ADComputer`, `ADOrganizationalUnit` |
| Any object | `Get-`, `New-`, `Set-`, `Remove-`, `Move-`, `Rename-ADObject` |
| Members | `Get-`, `Add-`, `Remove-ADGroupMember`, `Get-ADPrincipalGroupMembership` |
| Accounts | `Enable-ADAccount`, `Disable-ADAccount`, `Set-ADAccountControl`, `Set-ADAccountPassword` |

They behave like the real ones where mistakes are most common:

- `Get-ADUser` only returns ten properties. Ask for the others with `-Properties`.
- `-Identity` wants a logon name, a DN, a SID or a GUID, not the display name.
- `-Filter` has its own syntax: `-eq`, `-ne`, `-like`, `-notlike`, `-lt`, `-le`, `-gt`, `-ge`, `-and`, `-or`, `-not`. There is no `-match`.
- An account created without a password is disabled; a password that is too weak is refused.
- A global group cannot contain a domain local group.
- A new OU is protected from accidental deletion.
- Built-in groups and accounts have their real SID (`S-1-5-32-544` for Administrators, a SID ending in `-512` for Domain Admins) and cannot be deleted. In the export of an AD in another language, they are recognised by that SID: "Utilisateurs du domaine" is the primary group of every user.
- `-WhatIf` and `-Confirm` work, and a deletion asks for confirmation.

GPOs, PSOs, delegations and managed service accounts are not simulated. A password is never saved: only its compliance is checked. Properties SMAD-X does not know (department, phone...) are kept during the session, but not in the file. The exact text of the messages may differ from your version of Windows.

### Seeing the pipeline

`Show-Pipeline` plays a pipeline one step at a time and shows what goes through after each bar:

```powershell
Show-Pipeline { Get-ADUser -Filter * | Where-Object Enabled -eq $false | Select-Object Name }
```

For each step: the number of objects, their type and the first few. You can see where a filter discarded everything, or why nothing can be processed after `Format-Table`.

### Comparing two scripts

`Compare-SmadxScript` plays two scripts, each on a new copy of the same domain, and compares what they return and what they change:

```powershell
Compare-SmadxScript .\my-script.ps1 .\reference.ps1 .\other-domain.smad-x.json
```

`Same` is `True` when the result is the same; otherwise the other properties say what is missing and what is extra. The output order only counts with `-Ordered`. Compare on **another domain** than the one in the statement: a script with hard-coded names no longer passes there.

!!! warning "These scripts really run"
    Only the domain is simulated: a script can read and delete your files. Read someone else's before you run it, or play it in a virtual machine. This is a training tool: it produces no sealed copy.

## Creating a script exercise

You need a domain, a statement, your solution and a **second domain** that learners do not see.

SMAD-X Studio, the teachers' tool, has an assistant that builds it all: see [A PowerShell script exercise](labs/studio.md#a-powershell-script-exercise). By hand:

1. **The domain of the statement.** In SMAD-X, build it by hand or start from a sample, then choose **File > Practise PowerShell on this domain...**. Add traps: an account already disabled, an empty OU, two similar names.
2. **The hidden domain.** Change the names, the OUs and the number of accounts, then save it under another name, `hidden-domain.smad-x.json`. Whatever the statement names must exist in both.
3. **The statement.** Ask for a script, for example `answer.ps1`. Say what it must **change** and what it must **return**: anything else counts as a difference.
4. **The solution.** Write `solution.ps1` and try it on both domains. The script loads neither the module nor the domain: the comparison does it.

A possible statement:

> Write `answer.ps1`: it creates the global group `GG_Welcome` in the default container, then puts every enabled user account in it. It returns nothing. It will be tried on a domain you do not know.

Give learners the module, the domain of the statement and `First-steps.txt`. Keep the solution and the hidden domain.

### Grading a whole class

Put the scripts handed in in a `handed-in` folder, one file named after each learner. The unzipped folder of a Moodle assignment works too, with a single script per learner. Next to it, place the module, the solution, the hidden domain and this script:

```powershell
# grade.ps1: run it in this folder, after reading the learners' scripts. They run with your rights:
# grade in a virtual machine that holds no data.
Import-Module .\SmadxSimulation.psm1
Get-ChildItem .\handed-in -Recurse -Filter *.ps1 | ForEach-Object {
    $r = Compare-SmadxScript $_.FullName .\solution.ps1 .\hidden-domain.smad-x.json
    $missing = @($r.OutputMissing) + @($r.DomainMissing)
    [pscustomobject]@{
        Learner = if ($_.Directory.Name -eq 'handed-in') { $_.BaseName } else { $_.Directory.Name.Split('_')[0] }
        Right = $r.Same
        Differences = $missing.Count + @($r.OutputExtra).Count + @($r.DomainExtra).Count
        Missing = $missing -join ' ; '
        Error = $r.Error -replace '\s+', ' '
    }
} | Export-Csv .\results.csv -NoTypeInformation -Delimiter ';' -Encoding UTF8
```

`results.csv` opens in a spreadsheet: right or not, the number of differences, what is missing and the error if any. It is not a grade: one omission can cause several differences, and a script stopped by an error may have done part of the work. The marking scheme is yours.

!!! danger "Grade in a virtual machine"
    Learners' scripts run with **your rights**. Read them first, and grade in a virtual machine that holds no data. A script that waits for input blocks the grading.
