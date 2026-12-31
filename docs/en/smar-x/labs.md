# Labs

A SMAR-X lab describes a need: who must be able to do what, on what, and nothing more. The learner sets the permissions in SMAR-X, then **Check** grades the work with the tester's engines, the ones compared with real systems.

![The window of a SMAR-X lab](../assets/screens/smarx-lab.png)

*Screenshot: a provided lab, checked at the start. Nothing is done yet: no objective is met, the guards hold.*

## Opening a lab

The **Labs** button in the header offers:

- the labs provided with SMAR-X;
- **Open a lab or resume a copy…**, for a lab given by the trainer (`.smarx-lab.json`), or to continue a saved copy (`.smarx-submission.json`);
- **Show the current lab** and **Leave the lab**, during a lab.

The lab replaces the servers of the workspace it uses (Linux, Windows or both) with its starting servers, and the tree opens on the first objective's object. The lab window opens alongside: the learner works in the main window, as usual.

During a lab, **Sample server** and **Open…** are hidden: they would replace the learner's work. **Leave the lab** reloads the sample servers.

During an exam, the menu offers only **Show the current lab**: neither **Leave the lab** nor another lab. The exam ends by saving the copy, as in SMAD-X. If SMAR-X closed, see [Resuming your work](#resuming-your-work): the session and the time go on.

## The objectives

| Objective | What is checked |
|---|---|
| Access allowed | an account can perform an operation on an object, locally or through a share |
| Access denied | an account cannot perform it |
| Exactly the accesses needed | for a few accounts, objects and operations: each access is allowed **if and only if** it is needed. Without partial credit, every cell must be right; with it, each right cell earns its share of the points |
| What a new file gets | what an account will create in a folder, another account will be able to read or modify it |
| What a new file does not give | what an account will create in a folder, another account will not be able to read or modify it |
| Hygiene rule | a good practice, see below |
| Guard | see below |

**The hygiene rules:**

- Linux: nothing is writable by others (`o+w`), except a sticky folder such as `/tmp`; no setuid or setgid program.
- Windows: neither Modify nor Full control for Everyone, Authenticated Users or Users.
- Windows, AGDLP: NTFS permissions name no account, no global group and no local group created on the server; only domain local groups and the built-in identities (see [Groups: AGDLP](windows-rules.md#groups-agdlp)).
- Windows share: the practice Microsoft recommends, a broad share which NTFS narrows down. Full Control for Administrators only, and Everyone Read at most; Authenticated Users: Change is fine.

**A guard** is marked "guard". It is met at the start and earns no point: it forbids an easy way out, such as opening a folder to everyone, adding an account to a group or changing permissions that were right. Broken, it **cancels** the objectives about the same account or the same path. An "accounts do not change" guard covers their groups, their primary group and their umask; on Windows, also whether they are administrators, even through a nested group. Nesting a group in another does not change the accounts.

## Checking

**Check** grades all the objectives on the servers as they are, as often as you like. When the lab has questions, the button reads **Check objectives**: it does not look at your answers.

| Sign | Meaning |
|---|---|
| ✔ | met |
| ◐ | partly met: a share of the points is earned |
| ✘ | not met |
| ○ | not checked yet |

Each objective says why: the access tested and its result, the accesses too many or missing, the rule that is not met. The score shows at the top right.

- **Hint** opens the hint of an objective or a question. The hints viewed are recorded in the copy.
- **Restart** puts back the starting servers. Your answers to the questions stay, with their last check.

### Checking your answers to the questions

The comprehension **questions** (choices, matching, written answer) have their own button, **Check my answers**, under the questions. Each question is then marked right, wrong or incomplete; the right answer is never given. If the trainer wrote an **explanation**, it shows when the answer is right, or when your answers are locked. A written answer SMAR-X does not recognise is left to the trainer.

This button works a limited number of times: **twice** by default, or the number the trainer chose. With no limit, trying every answer would be enough. Before each check, SMAR-X says how many are left and asks you to confirm: declining costs nothing. After the **last check, your answers are locked**: they can no longer be changed, and your copy keeps the answers that were checked.

- **Check objectives** stays available with no limit: only the questions are counted.
- The score counts checked answers only: changing an answer does not change the score until the next check.
- **Restart** and switching the language do not give checks back. The number of checks done is written in the copy.
- The trainer may allow no check at all. The text under the questions then says so: your answers will be graded by the trainer. The same goes when the file you received is a subject without the answer key, and in an exam.

## The copy

With their name and, optionally, their **ID** (their number or address, used by the grade exports), the learner saves their copy: **Save my copy…** writes a `.smarx-submission.json` file. It holds the lab received, the learner's servers, their answers, the hints viewed, and the start and save dates. The copy is **sealed**: the seal covers its whole content, so a copy edited by hand is spotted when it is graded. The servers also carry the mark of **your work session**, drawn at random when the lab opens: as on real servers, each has its identifiers, the machine SID (and the domain's) of a Windows server, the machine ID of a Linux server, and SMAR-X derives them from the session. **Restart** keeps them; reopening the lab draws others. Servers from a classmate's session are thus spotted when the copy is graded. The trainer creates labs and grades a class's copies in [SMAD-X Studio](../labs/studio.md#smar-x-labs).

If the chosen location refuses the file (protected folder, disconnected share, full disk), SMAR-X says so, with the reason, and offers to choose another one: the copy is saved only once **Copy saved** is shown.

### Resuming your work

Closing SMAR-X, opening another lab or reloading the sample while your work is not saved first asks what to do with it.

- **Recovery copy**: every minute, and on closing, SMAR-X keeps your lab work on this computer. If the program stopped, it offers to **resume** it the next time the same lab is opened. It disappears when you save your copy, or after 14 days.
- **Continuing later**: **Labs > Open a lab or resume a copy…** reopens a saved copy, on this computer or another.

The session, the time spent, the hints viewed and the checks already made are carried over. A copy changed outside SMAR-X is refused.

The recovery copy is in the user's profile (`%LOCALAPPDATA%\SMAR-X\Recovery`): on a shared Windows account, the next person could be offered it, with its author's name. Save your copy before you leave.

## Exam mode

In an exam, there are no hints, no score and no **Restart**. **Check** is available only if the trainer allowed it: it then shows only the objectives met, without explanation. The equivalent commands (`chmod`, `icacls`, PowerShell...) that SMAR-X usually writes are hidden, unless the trainer left them; the cheat sheet stays open. The learner saves their copy and hands it to the trainer.

After each save of an exam copy, SMAR-X shows an eight-character **hand-in code** (`ABCD-EFGH`). It changes at each save: the learner copies the last one onto the attendance sheet before leaving. The trainer compares it with the code of the copy they receive. The copy also keeps the time of the opening and of each save, the measured duration, and the other SMAD-X, SMAR-X or SMAG-X windows open during the exam: the trainer sees them.

The trainer's copy of an exam holds the answer key of the questions and, if **Check** is not allowed, the objective checks: SMAR-X refuses to open it. The subject is what gets handed out, without them: the learner cannot grade the copy before handing it in.

## The provided labs

| Lab | Level | Server | Topic |
|---|---|---|---|
| The project team's folder | beginner | Linux | a folder shared by a team, including for the files to come |
| The HR department share | intermediate | Windows | a broad share for a department, and its NTFS permissions following AGDLP |
| Why can't carol write? | intermediate | Linux and Samba | diagnose an access denied through a share, then fix it without granting anything more |
| The permissions of files to come | beginner | Linux | the umask: what the files created later will get |
| The drop folder where files vanish | beginner | Linux | who can delete what in a folder open to several people |
| The ACL that no longer grants anything | intermediate | Linux | reading what a POSIX ACL really grants |
| The payroll folder all of accounting can read | intermediate | Windows | restricting a subfolder without touching the rest |

## How it is verified

The objectives are checked by the tester's engines, compared with real systems (see [Faithful to real systems](index.md#faithful-to-real-systems)). Each provided lab is tested:

- it fails at the start, and its guards hold;
- its solution, written only in the tests, earns all the points;
- the easy ways out are caught: opening the folder to everyone, adding an account to the group, opening the share to Everyone.
