# Faults: an incident management session

Each learner gets a **ticket** and a **real broken virtual machine**. They find the cause, repair it and write a report. A Pester grading checks the repair. SMAE-X prepares the whole session: **Faults...** button in the header.

![Preparing a fault session](../assets/screens/smaex-faults.png)

*Screenshot: fictitious learners; the titles of the faults, the tickets and the repairs, which the window shows, are hidden here.*

!!! warning "For teachers only, and to try before a session"
    Every possible draw was played and graded on an English Windows Server 2022 domain controller, with Windows PowerShell 5.1. A French server or another version have not been tried yet: do so on a virtual machine of your own. The scripts are **for teachers only**: they name the faults and their repairs.

## Preparing the session

1. Tick the faults to draw from. Each one shows the ticket the learner will read and the expected repair.
2. Write the list of learners, one per line, and the number of faults per learner.
3. **Write the folder...** creates the tickets and the scripts.

The **draw** gives everyone a different combination, as long as the class is not larger than the number of combinations (14 with the six faults, two per learner). The same **seed** and the same list give the same draw again. The NTFS permission and the share permission never come together: their symptoms would be mixed up.

Six faults are provided: DNS client, service, NTFS permission, share permission, GPO, account. The window and the notice give the cause and the expected repair of each one; this page, which your learners can read, does not.

## The folder written

| Folder | Content |
|---|---|
| `Tickets to hand out` | one ticket per learner, with the outline of the report, without the cause |
| `Teacher only` | the notice (draw, marking scheme, repairs) and, for each learner, `Faults.ps1`, `Evaluate.ps1` and `Evaluation.Tests.ps1` |

## Breaking a machine

On the lab's domain controller, as a domain administrator:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Faults.ps1 Prepare lab.local
```

`Prepare` creates the scenery of the tickets: the Agence OU, the c.morel account (with the password you type), the GG_Compta group, the Compta share, the Bureau Agence GPO. It replaces nothing: when one of these names already exists, it stops. Then take a **checkpoint**, and:

```powershell
.\Faults.ps1 Inject lab.local -Checkpoint 'Before the faults'
```

`Inject` checks that everything works, breaks the machine, then checks that the faults show and that the rest still works. `Check` shows the state, `Restore` repairs. The safest way to make the machine new again remains the checkpoint.

The script **refuses** a physical machine, a domain whose name you did not type, and an injection without a checkpoint name. It cannot verify that the checkpoint exists: taking it is up to you.

!!! tip "The script contains the answers"
    Remove it from the virtual machine before handing it over. The injection also leaves traces in PowerShell's history and in the Windows logs. From the Hyper-V host, `Invoke-Command -VMName` with `-FilePath` leaves neither the script nor the history there; the notice gives the command. The logs keep their traces.

## Grading

Copy the learner's `Evaluate.ps1` and `Evaluation.Tests.ps1` to their virtual machine, then run `.\Evaluate.ps1` ([Pester 5](smae-x.md#4-write-the-grading) is required). When the DNS is not repaired, grading can take a minute. The marking scheme:

- **three points per fault**: two when the user can work again, one more when the repair is clean, that is, when it restores access without opening more than needed or weakening security;
- **one point** when nothing else is broken, provided at least one fault is repaired;
- what could not be read shows as **Not read**, without points: you decide.

The report is graded separately, by hand.
