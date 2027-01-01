# SMAD-X Studio

**SMAD-X Studio** is the trainer's tool of the [SMA-X](../index.md) suite: an executable shipped in its own archive, for teachers only (see [Installation](../installation.md)), that creates labs, checks them and produces the trainer sheet. It does, with a window, what the [how-to](create.md) describes by hand. It also creates SMAR-X labs (see [SMAR-X labs](#smar-x-labs)), SMAG-X labs and exams (see [SMAG-X scenarios](#smag-x-scenarios)), and grades their copies.

!!! tip "SMAE-X, in the same archive"
    The Studio archive also holds **SMAE-X**, a separate executable: it compares the starting and final states of a real virtual machine (Active Directory, GPO, shares, files, NTFS permissions) and writes the Pester grading to run on each learner's machine. See [SMAE-X](smae-x.md).

Studio does not replace SMAD-X: the domain is prepared and fixed in SMAD-X, the lab is shaped in Studio, the learner does it in SMAD-X and hands in a **submission**, which Studio grades with the rest of the class.

![SMAD-X Studio home](../assets/screens/studio-home.png)

The **home screen** shows each way to start as a tile, under the tool of the lab: **SMAD-X** (an Active Directory domain), **SMAR-X** (access rights) and **SMAG-X** (Git). Each tile carries its tool's icon, and a small badge says what it does: **+** creates a lab, the **folder** opens one. The **recent labs**, below, also carry their tool's icon. The same commands stay in the **File** menu.

**View > Light theme** or **Dark theme** changes Studio's look; the choice is kept for the next session.

---

## Three ways to start

| **File** menu | Starting point | What Studio prepares |
|---|---|---|
| **New lab from a recommendation...** | a misconfiguration, among the audit rules and ANSSI control points | a healthy, populated domain with only that misconfiguration, the statement, the objectives and the trainer notes |
| **New lab from a domain (.smad-x.json)...** | a domain prepared and saved in SMAD-X | the statement template and the objectives suggested by the audit and the attack paths |
| **Convert a scenario into a lab...** | a `.smad-x.json` scenario whose description follows the *Context / The path / Fix it* outline | the statement taken from the context; the path and the fix go into the trainer notes |

**Open a lab (its folder)...** (`Ctrl+O`) reopens a lab by its folder, or by one of its role folders, whether it is a SMAD-X, a SMAR-X or a SMAG-X lab: Studio finds there everything the creation laid out (your copy, the subject, the solution, the notes) and grades the submissions of `3-submissions` straight away. Dropping that folder on the Studio window does the same, and the start screen lists the **recent labs**, reopened in one click. **Open a lab file (.smadx-lab.json)...** resumes a lab saved on its own, with its notes. **Open a built-in SMAD-X lab** opens one of the labs of the SMAD-X **Labs** menu, to grade its submissions without the repository (see [Built-in SMAD-X labs](#built-in-smad-x-labs)).

Studio can also be started with a file, as SMAD-X does to send it a domain. A lab folder or lab file opens, a `.smad-x.json` domain becomes the start of a new lab, and a submission for a built-in SMAD-X lab opens that lab and is graded. Any other file is ignored, and the status bar says so: "nothing is open".

When a domain cannot be read, the status bar names the file and says why:

- it cannot be found, with its full path;
- it cannot be read, for instance because it is open in another program;
- it comes from a newer version of SMAD-X;
- it is not a SMAD-X domain, with the technical detail.

### A domain taken from a real Active Directory

The starting domain goes to every learner with the subject. When that domain comes from the [import script](../export.md#from-a-real-active-directory-the-import-script) and has not been pseudonymized, Studio warns before creating the lab: the export holds people's names, their descriptions and the organization's attack map. Two choices:

- **Pseudonymize**: Studio replaces names, descriptions and DNs with pseudonyms, like **File > Pseudonymize Domain...** in SMAD-X (see [Pseudonymizing an exported domain](../export.md#pseudonymizing-an-exported-domain)). The audit and the attack paths do not change. The lab's title becomes the name of the pseudonymized domain, no longer that of the file. The original file is not modified: delete it after use.
- **Keep the real names**: the domain stays as it is, for instance for a lab that does not leave the organization.

A domain created in SMAD-X, or already pseudonymized, does not raise this warning.

**As soon as it is created**, Studio asks where to keep the lab, suggesting the folder of the previous one, and creates its folder there, laid out by role (see [The files](#the-files)): your copy, the subject to hand out and the trainer sheet are already written. Each step then writes in its place, without asking: the subject in `2-to-hand-out`, the sheet in `1-trainer`, the submissions you add in `3-submissions`, the grades and reports in `4-results`. If you cancel the folder choice, the lab stays open without being saved: **Save** will ask where to keep it.

### From a recommendation

![Choosing the recommendation](../assets/screens/studio-recipe.png)

Each audit rule has its recipe, with the matching ANSSI control point and its level (N1 to N4). The list can be filtered by rule id, ANSSI point or title word. Choose the lab language, the Windows Server version that promoted the domain (2019, 2022 or 2025) and the domain name: Studio builds a realistic directory (departments, users, workstations), checks that it is healthy, then injects **only** the chosen misconfiguration. This starting domain comes from a new AD that Studio hardens: built-in accounts fixed, a 12-character password policy with lockout, a join quota of 0, delegation groups for the service desk and IT. Recipes TIER-05 to TIER-08 (compliance with a tiering model) start from this domain migrated to Microsoft's model, free of findings once migrated (see [Tiering models](../tiering.md)): they only combine with each other, and their fix moves objects (**Cut**, **Paste**) or restores a GPO setting.

#### Combining several recommendations

Tick several rows to put their misconfigurations **in the same domain**: the lab gets one objective per targeted rule, the objectives suggested by the audit and the attack paths, and the guards of every recipe. Level and duration grow with the number of misconfigurations, and the trainer notes have one section per rule. With nothing ticked, the highlighted row is used; **Untick all** goes back to a single recommendation.

Some recipes do not go together: two recipes that create the same object (KRB-01 and KRB-02 both create the business application's service account), or a recipe that cancels another one's misconfiguration. Studio explains it under the list and disables **Create the lab** while the combination is not possible.

The statement it writes stays general ("check compliance before the yearly audit"): it names neither the rule nor the object to fix. Enrich it with your organisation's context.

#### The fixed domain

Studio also produces the **fixed domain**: the starting domain with the expected fix of each chosen recommendation applied, the one the rule sheet describes, without deleting anything. Validation uses it to check that it gets all the objectives' points, and the trainer sheet lists what it changes. It is saved with the lab, in `1-trainer/fixed-domain.smad-x.json` (see [The files](#the-files)): open it in SMAD-X to show the fix, but do not give it to learners.

### The source sheets

![The source sheets](../assets/screens/studio-sources.png)

**File > Source sheets...**, or the **Source sheets** tile on the home screen, opens the sources cited by the audit rules. In the recommendations window, a row's ANSSI point (`vuln_spn_priv`) opens its rule's sources directly.

The list is the recommendations one: the rule, its title, its ANSSI point and level, with the same filter, which also finds a source identifier (`T1558.003`, `AC-6(5)`). On the right, the chosen rule's sources are chips (ANSSI, NIST, CIS, MITRE ATT&CK, Microsoft, tiering models); the chosen chip shows its sheet, in French or in English depending on **Sheet language**. These are the repository's sheets (see [Sources](../reference/sources.md)): the item, the SMAD-X rules that cite it, the official text where the licence allows it, the source and the licence.

| Button | What it does |
|---|---|
| **Export the sheet as PDF...** | the sheet shown, in SMAD-X colours, in the chosen language, named as Studio shows it: the rule, the framework and the identifier (`ACL-03 - ANSSI vuln_permissions_naming_context.pdf`) |
| **Export the sheets of the ticked rules...** | one PDF per source of each ticked rule (with nothing ticked, of the chosen rule), in the chosen folder, named the same way; a source cited by two ticked rules gets one PDF under each one's name (`KRB-01 - MITRE ATT&CK T1558.003.pdf`, `KRB-02 - MITRE ATT&CK T1558.003.pdf`) |
| **Open the official source** | the source's page in the browser, in French when Microsoft Learn translates it and the sheet language is French |
| **Check the source** | reads the shown source's framework again on the web and says what changed since the retrieval shown: a title, a level, a text |
| **Back to the shipped sheets** | only shows after a check: forgets the retrievals made in Studio |

The sheets come from the retrieval shipped with Studio, whose date shows under the buttons. **Check the source** keeps the new retrieval in Studio's settings folder (`sources.json`, next to `settings.json`): that framework's sheets then come from it, PDFs included, and the line under the buttons reads "Read again by Studio on …". A newer Studio version, shipped with a newer retrieval, takes over again. Nothing is kept if the source cannot be reached, or if a cited item has disappeared from its source: the message says so. The MITRE ATT&CK data is about 55 MB. The check does not change SMAD-X's rules: it only warns you that ANSSI, NIST or MITRE changed a point since your version.

!!! warning "For the trainer"
    An ANSSI sheet holds the **official recommendation**, that is, the fix. Keep these sheets to yourself, like the trainer sheet.

---

## The tabs

### Lab

![Lab tab](../assets/screens/studio-lab.png)

Title, identifier (the file name), language, menu series (general labs, AD discovery, Group Policy or attack paths), level and duration. The starting domain summary gives the Windows Server version that promoted it, the number of objects, the attack paths outside Tier 0 and the audit score.

A lab is either **bilingual** or exists in **one language** only. The *Language of the texts being edited* list, at the top of the window, chooses which texts you edit.

**Exam mode**: in SMAD-X, the lab has no hints, no score and no "Start over", and no other domain can be opened; the time spent is measured. The learner saves a submission and hands it in. Two settings complete exam mode:

- **Allow "Check"**: the learner sees which objectives are met, with no score and no explanation. The subject handed out then holds the objective checks, readable in a text editor: the learner can read the target of each objective there (the object, attribute or group checked). The trainer sheet says so;
- **Tools closed during the exam**: security audit, the "How to fix" section of the sheets, attack paths, before / after comparison, resultant policy of the GPOs, "In PowerShell". All are open by default: they help analyse, but they also show what grading checks. With a closed tool, **Save** and **Export** of the domain are disabled: reopened in a second SMAD-X in free mode, the file would give back the audit and attack paths. The submission is saved with **Save my submission**. Closing a tool is an instruction, not a guarantee: the learner controls their computer. A second SMAD-X, SMAR-X or SMAG-X open during the exam is written into the submission, and Studio reports it (see [The exam trail](#the-exam-trail)).

**An exam taken from a built-in lab**: learners have the built-in SMAD-X labs for practice, with the hints, **Check** and **Start over**. An exam that repeats one as it is can therefore be rehearsed before the test. Ticking **Exam mode** on such a lab says so in the status bar, and **Validate the lab** gives this warning: "This exam repeats the built-in lab "*title* (*identifier*)": learners have it for practice in SMAD-X, with hints and Check. Change the start or the objectives." Studio compares the starting domain and the objectives' checks. The title, the texts, the hints, the points, the duration and the order of the objectives do not count: changing them is not enough. The warning goes away as soon as the starting domain or a check differs. It blocks nothing, and a practice lab never gets it.

**Question checks allowed to the learner** (outside exams): how many times the learner can use **Check my answers** in SMAD-X. The default is **2**. **0** allows none, and **No limit** allows any number. After the last check, the learner's answers are locked. Objectives can still be checked with no limit. The default is not written to the file, so a lab from an earlier version allows two.

The learner can check answers only if their file holds the answer key. The subject in `2-to-hand-out` does not: with it, no check is possible, and you grade the answers. The number of checks done is kept in the submission. When grading, a submission with more checks than your setting is reported as an error. A received lab whose setting differs from yours is reported too.

This is not a security lock. The copy handed out in practice holds the answer key, and the submission seal does not stop a learner who carefully rewrites it. The limit is there to support learning, not to police it. For an assessment, use exam mode.

**Your copy and the subject**: the file Studio saves in `1-trainer` is **your copy**, with the hints and the answer key of the questions; submissions are graded with it. It is not handed out: for an exam, SMAD-X refuses to open it. At every save, Studio also writes the **subject**, under the same name, in `2-to-hand-out`: without the answer key and, for an exam, without the hints. That is the file to hand out. For an exam where **Check** is not allowed, the subject has no objective checks either: only their titles and points remain, so a learner cannot grade the submission before handing it in, even with Studio. In practice, or when the exam allows **Check**, the checks stay: the button needs them. Opened in Studio, such a subject says so, and grading refuses it: grade with your copy. **Export the subject for learners...** (**File** menu, or the button in the Lab tab) saves the lab and rewrites the subject in `2-to-hand-out`, without asking: the subject and the copy that will grade the submissions stay identical. For a lab saved on its own by an earlier version, it asks where to write the subject, and refuses to write it over your copy.

Closing Studio with an unsaved lab or notes asks you to save.

### Statement

![Statement tab](../assets/screens/studio-statement.png)

The statement is written in Markdown, with a preview as the learner will see it. **Insert the template** lays out the *Context / Your mission / Your tools* outline.

!!! warning "The statement never gives the answer"
    It describes the situation, the mission and the constraints. The attack path and the fix go into the **trainer notes**. Validation rejects a statement that contains a solution section.

### Objectives

![Objectives tab](../assets/screens/studio-objectives.png)

On the left, the objectives and the total points; on the right, the selected objective: title, hint, points and check. Only the fields the chosen check needs are shown, and object names autocomplete from the starting domain. A name missing from the starting domain is an object the learner must create, with this exact name: validation flags it with a warning. The available checks are described in the [how-to](create.md), including those for [discovery labs](create.md#54-discovery-labs): an object in an OU, a group's scope or type, a linked GPO, an applied PSO, and those for [labs about GPOs](create.md#55-labs-about-gpos): the GPO that applies, the value of a setting.

**Suggest objectives** analyses the starting domain and suggests what the lab does not contain yet:

![Objective suggestions](../assets/screens/studio-suggestions.png)

- one objective per attack path outside Tier 0, and "no path left to domain control";
- one objective per failed audit rule;
- **guards** (**Guard** box, 🛡 in the list), already met at start, that refuse a brute-force solution (deleting the account instead of fixing it). A guard earns no points; broken, it cancels the objectives that concerned the protected object at start: its audit finding, the attack paths that went through it, the checks that name it.

Recommended suggestions are ticked; **Add selection** adds them to the list.

**Partial credit** (◐ in the list): for a check that can be counted, the objective earns the share of the way covered since the start. It applies to a rule's findings over the whole domain (3 accounts fixed out of 4: 75 % of the points), to the findings of a severity, to the audit score (the share of the way to the target score) and to the attack paths outside Tier 0 or from any domain user. A broken guard also cancels the share earned.

### Questions

![Questions tab](../assets/screens/studio-questions.png)

Comprehension questions, asked in the lab window with the objectives and graded with them. **Add a question**, then choose its form:

| Form | The learner… | Answer key | Partial credit |
|---|---|---|---|
| **Single choice** | ticks one answer | the right answer | no |
| **Multiple choice** | ticks several answers | the right answers | each right answer ticked counts, each wrong one counts against |
| **Yes / no** | answers yes or no to a statement | the right answer | no |
| **Matching** | matches each item with a proposal, from a list | the pairs; distractors are possible | the share of items matched right |
| **Written answer** | writes the answer | the accepted answers, one per line (optional) | no |

A written answer is recognised regardless of case, accents, extra spaces and final punctuation. Any other answer, or a question with no accepted answer, is graded **by hand** in the Submissions tab.

**Explanation**, optional, says why the answer is the right one. The learner reads it once the answer is checked right, or once the answers are locked.

The answer key stays in your copy. The exported subject holds neither the right choices, nor the pairs, nor the accepted answers, nor the explanations, and a matching question's proposals are shuffled in it. In an exam, SMAD-X saves the answers in the submission without grading them; outside exams, the lab handed out holds the answer key, and **Check** grades the questions too (validation points it out).

Studio draws at random the identifiers of a matching question's items and proposals (`k7m2q`, for instance). The subject keeps these identifiers: if they followed the order of the pairs (p1 with a, p2 with b…), anyone opening the subject in a text editor would read the answer key there. Matching questions created by an earlier version of Studio have such identifiers. Studio points it out under their pairs, and the validation of an exam warns about it (outside an exam, the file handed out holds the answer key anyway). Before handing out the subject, click **Renumber the pairs**, under the pairs: after confirmation, Studio draws new identifiers for the items, the proposals and the distractors, and each item keeps its proposal. Submissions already made on the old subject would no longer be graded for this question: renumber before handing out, never after.

### Validation

![Validation tab](../assets/screens/studio-validation.png)

**Validate the lab** runs the checks of the shipped labs' tests:

- texts present in every language of the lab, unique ids, positive points;
- no main objective met at start, every guard met, each guard actually effective, and the shortcut it refuses earns no more than half the points;
- cited objects and rules exist in the starting domain: a missing object is a warning (the learner must create it), an error for a guard; for discovery checks, the fields are filled in and the container is not ambiguous;
- no solution visible to the learner, neither in the statement nor in the domain descriptions;
- complete questions: texts, at least two choices, a right answer (exactly one for single choice or yes / no), each matching item linked to a proposal;
- for an exam, matching identifiers that do not give the answer key away (a warning, see [Questions](#questions));
- for an exam, a start and checks that are not those of a built-in SMAD-X lab: the learner would have it for practice (a warning, see [Lab](#lab)). `SMAD-X.Studio validate` reports it too.

#### The solution

Validation also checks the solution, the **fixed domain**: it must get all the objectives' points. There are three ways to get it:

| How | What Studio does |
|---|---|
| the lab comes from recommendations | it produces the fixed domain with the lab: the expected fix of each recommendation |
| **Suggest a solution** | for any lab: it fixes each finding of the starting audit as its rule sheet describes, deleting nothing (it disables, removes a membership or a delegation, renews a password), the most severe first; then it fulfils the objectives the audit does not see: a delegation to give, a membership, an account option, a tier, an object to put in an OU, a group's scope or type, a GPO to link, a PSO to apply. It also creates the objects the lab asks to create (an OU, a group, an account whose objective gives its type), in the OU where an objective puts them, otherwise in their default place (Users, Computers, Policies…). A PSO it creates is set as the learner should set it: a strong policy (at least 12 characters, complexity, a history of 24, expiry after one year) and a higher priority than the PSOs that already exist. A fix that would break a guard is set aside. |
| **Choose the fixed domain (solution)...** | your own fix, made in SMAD-X as a learner would and saved as `.smad-x.json`: Studio brings it back to the dates of the start |

In all three cases, the fixed domain is kept with the lab, in `1-trainer`, and the trainer sheet lists what it changes. What a suggested solution does not reach shows in the validation ("The solution fails"). To finish it: save, open `1-trainer/fixed-domain.smad-x.json` in SMAD-X, do the rest, save, then **Choose the fixed domain (solution)...**.

### Trainer sheet

The **trainer notes** (the solution, things to watch for) and the trainer sheet preview: objectives, guards, questions and their answer key, attack paths and audit of the starting domain, what the fixed domain changes, then the notes. **Export trainer sheet...** saves the lab and writes the sheet as Markdown in `1-trainer`. In the previews, each code block has a button that copies it to the clipboard.

---

## Grading a class

![Submissions tab](../assets/screens/studio-submissions.png)

Each learner saves their work in SMAD-X with **Save my submission**: a `.smadx-submission.json` file holding the lab they received, their domain, their answers to the questions and the hints viewed. The simplest: with the lab open, **drop the submissions on the Studio window**, or a folder of submissions (a USB stick, an assignment downloaded from the school platform): Studio files them in `3-submissions` and grades them straight away. A file of grades by hand that comes with a submission is not copied: only the grades you save in Studio count (see [Grading by hand and commenting](#grading-by-hand-and-commenting)). A submission already filed is not copied again; another file of the same name gets a number. You can also put the submissions into `3-submissions` yourself, from the file explorer: they are graded when the lab opens, or as soon as you come back to Studio if it is already open. Opened by its folder, the lab is always **your copy** (`1-trainer`), not the subject, which has no answer key. For a built-in SMAD-X lab, there is nothing to open: drop the submissions on Studio (see [Built-in SMAD-X labs](#built-in-smad-x-labs)). In the **Submissions** tab, the same submissions can also be added with buttons:

- **Add submissions...**: pick one or several submissions at once;
- **Add a folder...**: every submission in the folder and its subfolders, filed with their subfolders (a Moodle download has one folder per learner, and the submissions may have the same name there).

Studio grades each submission with **your** copy of the lab, as it is open: the starting domain is prepared again at the date the learner started, and the check runs at the date of the submission. The score the learner may have seen is never reused. After changing objectives or points, **Regrade** grades everything again.

Each row gives the grade (to the hundredth with partial credit; followed by `*` when answers remain to be graded), the percentage, the number of hints viewed, the time spent, one dot per objective then per question (green met, orange in part, red not met, grey to grade; hover for details), for an exam the **hand-in code**, and the remarks. The hand-in code is drawn from the submission's seal: compare it with the one the learner copied onto the attendance sheet. A submission edited after the session, or swapped with a classmate's, no longer has the code written down; a submission without a seal shows "—". The possible remarks:

| Remark | Meaning |
|---|---|
| submission for another lab | it is not graded |
| submission changed outside SMAD-X | its seal no longer matches its content: name, dates, hints or domain edited by hand |
| submission edited outside SMAD-X then resumed in SMAD-X | in practice, the submission was changed in an editor, then reopened and saved by SMAD-X: its seal is valid again, but it keeps the date of each resume. Its content cannot be trusted |
| same work session as …'s submission | one submission handed in under several names: one is a copy of the other |
| same ID as …'s submission, under another name | two submissions carry the same ID (the school platform's) under two names: one learner made a mistake, or used a classmate's. Settle it before reporting the grade: the Moodle export leaves these submissions out, so that the grade does not go to the wrong learner |
| shared work with …'s submission | objects modified at the same instant, to the ten-millionth of a second, or created with the same identifier: SMAD-X dates each change with the real time and draws a created object's identifier at random. Two learners working on their own do not leave the same traces, even with the same solution |
| *n* objects modified outside the sittings | in an exam, changes dated outside the submission's sittings (the day before, for instance): work done elsewhere then copied, or the computer's clock changed (warning) |
| the domain does not come from this submission's session | someone else's work, handed in under one's own submission; Studio names the original learner if it has their submission |
| unsealed submission, no work session | the submission was not saved by SMAD-X: these checks are impossible |
| starting domain replaced, session check impossible | the lab received, inside the submission, was replaced by another domain to escape the session check |
| exam submission made outside exam mode, exam settings changed | the lab received was changed to get checking, "Start over" or closed tools back |
| hints viewed during the exam | the submission carries hints although the exam has none |
| the learner received your copy instead of the subject | the lab received held the hints or the answer key |
| you are grading with the subject handed out | the lab open in Studio is the subject of an exam without **Check**: it has no objective checks, open your copy |
| submission made on a subject that contained the checks | the subject of this exam was exported by an older version of Studio: the learner could grade the submission before handing it in (warning) |
| question with no answer key: open your copy | the lab open in Studio is the subject: the questions cannot be graded |
| the answer changed since you graded it | the learner handed in a new submission: grade the answer again |
| hand grades not signed by your Studio | the grade file beside the submission has no valid signature: grades from an earlier version of Studio, edited ones, or put there by someone else. They do not count (see [Grading by hand and commenting](#grading-by-hand-and-commenting)) |
| time exceeded | the learner spent more than the planned duration (nothing was blocked) |
| another SMAD-X (SMAR-X, SMAG-X) window was open during the exam | the learner could use it for help, for instance a second SMAD-X in free mode with the audit; the time it was seen is given (warning). Two SMAG-X open on one computer for pair work trigger it too |
| forge server started, or another SMAG-X's server joined, during the exam | SMAG-X: the address and the time are given. In an exam played on two SMAG-X, this is the expected connection, mentioned without an alert: compare the address with the one in the classmate's copy. Otherwise, a warning: SMAG-X closes pair work in an exam played alone |
| exam opened *n* times on this computer, including other sessions | the subject was opened and closed without a submission before this one (read, prepared elsewhere, then done again), or the computer is shared; the time of the first opening is given (warning) |
| the computer's clock changed during the sitting | the computer's clock and the internal clock do not give the same duration, or the submission is dated before its start: the clock was set back or forward (warning) |
| name changed in the same session | the submission was saved under one name, then under another: it may have passed from one learner to another |
| submission resumed from a recovery copy in the name of… | the computer had stopped without saving, and that learner's recovery copy was resumed (warning) |
| submission made with another SMAD-X version | its audit rules differ from those of your Studio: the grade may differ from the learner's; grade a class with a single version |
| other starting domain | the submission was made on another version of the lab: the grade may be wrong |
| no name, several submissions | check before recording the grade |
| unreadable submission: *file* | the file is damaged, trapped (a duplicate key, an empty field where one is needed, over 50 MB) or is not a SMAD-X submission. Its line carries the file name; the other submissions are graded as usual |

Red remarks need your attention; the grade stays displayed. Two identical solutions, each done on its own, are not reported: what gives a copy away is not the solution, it is the work session. SMAD-X draws it at random when the lab opens, derives from it the internal identifiers of every object in the learner's domain, and seals each submission with a SHA-256 fingerprint of all its content.

Reopening an edited submission in SMAD-X does not give it a clean seal. In an exam, SMAD-X refuses to resume a submission whose seal is broken or missing, and does not offer a recovery copy in that case (it stays in its folder): the learner opens the subject again, or hands you the submission as it is. In practice, SMAD-X resumes it, but every submission saved afterwards keeps a sealed trace of that resume, which the remark "submission edited outside SMAD-X then resumed in SMAD-X" reports.

### The exam trail

In an exam, SMAD-X, SMAR-X and SMAG-X write into each submission, under the seal, a **trail** of how it was made:

- the **sittings**: opening and last save, by the computer's clock, and the duration measured by an internal clock that setting the time does not change. The time spent counts the longer of the two: setting the computer's clock back does not shorten it;
- the **openings** of this exam on the computer, written to the user's profile as soon as it opens, even if the learner closes without saving;
- the learner's successive **names** in the session, and the resume of a **recovery copy**, with the name of whoever wrote it;
- **other windows** of SMAD-X, SMAR-X or SMAG-X seen open during the work (checked every 30 seconds, whatever the name of the executable);
- for SMAG-X, the **forge servers** started or joined, with their address and the time.

Studio turns it into the remarks of the table above. None blocks anything: a shared computer, a crash or a recovery copy explain many cases. It is up to you to judge, with the learner.

**The hand-in code**: after each save of an exam submission, the tool shows an eight-character code (`ABCD-EFGH`), drawn from the submission's seal. The learner copies the last one onto the attendance sheet before leaving. Studio shows each submission's code: a submission edited after the session (uploaded in the evening to the learning platform) or swapped with a classmate's no longer has the code written on the sheet.

**Recovery copies and shared computers**: with one Windows account for the whole room, a learner's recovery copy may be offered to the next one on the same computer. It shows its author's name; if someone else resumes it, the trail keeps it and Studio reports the resume, then the name change. Recovery copies older than two weeks are deleted, and their folder is readable by the user only (0700 permissions on Linux and macOS). With one account per learner, the problem does not arise.

!!! note "What these checks guarantee"
    They catch the common cases: a submission edited in a text editor, a classmate's submission handed in under one's own name, a domain taken from someone else. The format is public and SMAD-X runs on the learner's computer: they do not stop a determined forger who would rewrite the whole file consistently. An absolute guarantee would require collecting submissions on a machine the learner does not control.

### Built-in SMAD-X labs

The labs of the SMAD-X **Labs** menu (**Built-in labs**, **AD discovery** and **Attack paths**, see the [catalog](catalog.md)) are embedded in Studio: their submissions are graded without the repository or any lab file.

- **Drop the submissions on the window**, or their folder, with no lab open: Studio reads in the submissions the lab they name, opens the built-in lab that has this identifier and grades them. The status bar says so: "Submissions for the built-in SMAD-X lab *title*: Studio opened it." Submissions for several labs are sorted by lab (see [A homework folder: several labs](#a-homework-folder-several-labs)). Starting Studio with a submission (`SMAD-X.Studio submission.smadx-submission.json`) does the same.
- **File > Open a built-in SMAD-X lab** opens the lab of your choice, in one of five submenus: **Built-in labs** (bilingual), **AD discovery, in French** (`decouverte-01` to `decouverte-06`), **AD discovery, in English** (`discovery-01` to `discovery-06`), **Attack paths, in French** (`chemin-01` to `chemin-15`) and **Attack paths, in English** (`path-01` to `path-15`). The series are offered in both languages whatever the interface language. Each entry gives *identifier · title*, sorted by identifier: it is the start of the submission's file name, `<identifier>_<First Last>.smadx-submission.json`. For the submission `path-04-write-members_Lou Martin.smadx-submission.json`, pick **path-04-write-members · …**. Then add the submissions: drop them on the window, or use the buttons of the **Submissions** tab.

Next to the submissions, a learner sometimes hands in a `<identifier>_<First Last>_<date>_<time>.md` file: it is the report they exported from SMAD-X (**Export result**), with the score shown in their window. Studio does not use it and ignores it when it is dropped with the submissions: it grades the `.smadx-submission.json`.

The lab opened is the one SMAD-X gives the learners, hints and answer key included: the grades are those of `SMAD-X.Studio grade` with the lab's file in the repository (`SMAD-X.Core/Labs/<identifier>.smadx-lab.json`). It has no file: the submissions stay where they are, and each export asks where to write. As it comes, it has nothing to save, and closing Studio asks nothing. **Save** lays it out in a lab folder, by role like a lab created in Studio: the submissions added afterwards go to `3-submissions`, and the exports to `4-results`.

Dropped with no lab open, the submissions for a lab that does not come with SMAD-X (a lab created in Studio, for instance) open nothing: the status bar gives the identifier of their lab and asks you to open your copy first. A lab already open stays open: the submissions dropped are added to it, as usual.

!!! warning "A built-in lab you changed"
    If you handed out a changed version of a built-in lab (saved in Studio, with other objectives or other points, but the same identifier), open your copy before dropping the submissions: the built-in lab would grade them with its original objectives. Another starting domain is reported by the remark "other starting domain"; other objectives are not.

### A homework folder: several labs

A practical session often has learners do several labs: each learner hands in a folder with one submission per lab, sometimes with their screenshots and `.md` reports. **Drop the whole homework folder on the window**: Studio looks for the submissions in it, subfolders included, and sorts them by lab from the identifier of each one. The other files are ignored.

- With no lab open, the first built-in lab of the batch, in identifier order, opens with its own submissions only, and Studio shows the **Submissions** tab. A lab already open receives the submissions that are its own, filed in `3-submissions` if it has its folder; the others are not added to it.
- At the top of the **Submissions** tab, one button per lab of the batch gives its identifier and its number of submissions, for instance `chemin-04-write-members (2)`. A click opens that lab with its submissions, graded straight away; the button of the open lab is highlighted. Opening a lab of the batch another way (from the menu, or your copy for a lab that does not come with SMAD-X) adds its submissions to it too.
- **Summary per learner (CSV)...** writes one row per learner: their grade out of the scale for each lab of the batch, the number of labs handed in, the **average of the labs handed in** and the **average over all the labs of the batch**, where a lab not handed in counts 0. Keep the one that matches your instructions. For a lab laid out in its folder, the summary goes to `4-results`; otherwise Studio asks where to write it.

A learner is recognised from one submission to the next by their **ID**, ignoring case, otherwise by their name: a typo in the name of one submission does not create a second learner if they kept the same ID. If they handed in two submissions for the same lab, the latest counts. The **Remarks** column says so, as it does for a submission to check or answers to grade in Studio. One ID under several names in a lab leaves the grade empty, with the remark "to settle in Studio": a classmate's grade is not replaced.

The open lab counts as it is in Studio (your points, your grades by hand); the other built-in labs count as they come. A lab of the batch that does not come with SMAD-X appears in the summary only when it is open. A new drop replaces the batch, and submissions for a single lab are graded as before.

### Grading by hand and commenting

Select a submission: the **Selected submission** panel shows each answer, the automatic grading and a **Points given** field. Left empty, the automatic grading counts; filled in, it replaces it, for instance for a written answer Studio did not recognise. The **comment** appears in the learner's report. **Save the grade** writes it all beside the submission, in `<submission>.smadx-marks.json`: the sealed submission itself is never changed. If the learner hands in a new submission with another answer, the grade given by hand no longer applies.

Studio **signs** each grade file (HMAC-SHA256) with a key of its own, created with the first grade saved: `1-trainer/marks.key` for a lab laid out in its folder, otherwise a key of your Windows session (`%LOCALAPPDATA%\SMAD-X\Studio\marks.key`), for a lab saved on its own or built into SMAD-X. Learners do not have this key: a grade file put beside a submission by someone else does not count, and the submission's line says so ("hand grades not signed by your Studio"). Never hand out the key, any more than the rest of `1-trainer`. On another computer, a lab laid out in its folder takes its key along; for a lab saved on its own, copy `marks.key`, or sign your grades again.

Grades saved by an earlier version of Studio are not signed. Nothing is lost: they stay beside the submissions, each submission's line reports them, and the selected submission's panel shows their points and comment. Read them again: **Save the grade** signs them. **Sign unsigned grades...** signs them for every submission at once, after listing the learners concerned: confirm only if they really are your grades.

### Exporting the grades

The **Success per objective** tab shows what the class understood and what to go over again, objective by objective and question by question. The exports use the **Grade out of** scale (20 by default) and are written, without asking anything, in the lab folder's `4-results` folder:

| Button | Produces |
|---|---|
| **Export grades (CSV)...** | a spreadsheet for Excel: name, ID, points, grade out of the scale, hints, time, answers to grade, points of each objective and each question, remarks. The grade column can be pasted into the school platform. |
| **Export for Moodle (CSV)...** | the Moodle grade import file (*Grades > Import > CSV file*): the learner's ID, name and grade out of the scale. In Moodle, map the ID column to the students' email address or ID number, and the grade to the grade item, whose maximum grade must be the scale. A submission whose ID is also that of a submission under another name is not written (see the remarks); of several submissions from one learner, only the latest is. |
| **Individual reports (PDF)...** | one PDF per graded submission, in `4-results/reports`: the grade, each objective with its explanation, the answers to the questions and the comment; for an exam, the submission's hand-in code. It holds neither the answer key nor the trainer-only remarks. A report that cannot be written (a PDF open in a viewer, for instance) does not stop the others: the status bar names the missing ones. |
| **Export class results (Markdown)...** | the class results: average, median, everyone's grade, success per objective and per question. |

In SMAD-X, the learner can enter an **ID** (their number or address) beside their name: the exports use it.

Names taken from submissions lose their invisible characters (zero-width space, reversed writing direction): a name shows as it is written, and two names that differ only by such characters are the same name. In the Markdown class results, an address written by a learner (`https://…`, `www.…`, an email) stays text, never a clickable link.

### Round trip with Moodle

The **Moodle** menu of the submissions tab works with a Moodle **assignment**, for the three kinds of labs. Everything goes through **files**: Studio does not connect to Moodle and writes nothing there.

1. In Moodle, download all submissions. In Studio, **Add the ZIP of submissions...** files the copies with the others and grades them. The other files of the ZIP are left out, and the status bar counts them.
2. Read them, and grade by hand what needs it.
3. In Moodle, download the assignment's **grading worksheet**. **Fill in Moodle's grading worksheet...** writes the grades in it, on the assignment's scale, and the comments. Then import it into Moodle.
4. **ZIP of reports to upload to Moodle...** prepares the PDFs with the names that the upload of multiple feedback files expects.

Each learner is recognised by the **participant number** that Moodle puts in the file names, not by their name: keep those names. Studio says who has no graded submission, and who is missing from the worksheet.

**Create a grading worksheet...** helps out when the assignment offers none. In Moodle, the worksheet and the grouped upload are turned on in the assignment settings: *Offline grading worksheet* and *Feedback files*.

!!! info "Try it first with a test assignment"
    This exchange follows Moodle's documented format, but has not yet been tried on a real assignment. Keep the original worksheet: Studio writes a new one.

---

## SMAR-X labs

Studio also creates [SMAR-X labs](../smar-x/labs.md): an access need to meet with only the permissions required, on Linux and Windows servers. One lab is open at a time, from SMAD-X or from SMAR-X; the **SMAR-X lab** badge shows it.

| **File** menu | What it does |
|---|---|
| **New SMAR-X lab from a recipe...** | a lab generated for a company, its departments and its server (see [From a recipe](#from-a-recipe)) |
| **New SMAR-X lab on the sample servers** | a lab on SMAR-X's sample servers, Linux and Windows |
| **New SMAR-X lab from servers (.smar-x.json)...** | a lab on servers prepared in SMAR-X and saved with **Save…** |
| **Open a SMAR-X lab (.smarx-lab.json)...** | reopens a lab; its solution, stored next to it, is read again |

**Save** (`Ctrl+S`), **Save as** and **Export the subject** apply to the open lab. The subject has no answer key for the questions and, for an exam, no hints, nor, without **Check**, the objective checks.

### From a recipe

**New SMAR-X lab from a recipe...** generates a full lab for a company: the statement, the objectives and guards, the starting servers, the fixed servers (the solution) and the trainer notes. Studio validates it at once, then asks where to lay it out.

![SMAR-X recipes in Studio](../assets/screens/studio-smarx-recipe.png)

| Setting | What it gives |
|---|---|
| **Company** | the domain name: "Martin Works" gives `martinworks.local` (`MARTINWORKS`) |
| **Departments** | 2 to 8 departments, separated by commas. Each one gets its folder (`D:\Partages\<department>`, `/srv/<department>`), its global group `G_<department>`, its domain local groups `DL_<department>_L` and `DL_<department>_LM`, and two accounts |
| **Server** | Windows, Linux, or both with the same need |
| **Lab language** | the language chosen when opening; the statement is written in both |

The **business rules** are the same for every recipe, and the statement gives them in a table: each department reads and modifies its folder; a Direction (a department whose name starts with "Direction"), if there is one, reads and modifies every folder; the second department reads the first one's folder. Group and folder names lose their accents and spaces.

| Recipe | Server | The scenario |
|---|---|---|
| `SMX-ARBO` | Windows, Linux or both | to build: open each department's folder following the business rules |
| `SMX-GROUPE` | Windows, Linux or both | an account is in another department's group |
| `SMX-NOMINATIF` | Windows | ACLs name accounts and global groups, to move to AGDLP |
| `SMX-OUVERT` | Windows, Linux or both | a department's folder is writable by everyone |
| `SMX-PARTAGE` | Windows | NTFS grants, but the share blocks |
| `SMX-AUDIT` | Linux | a `777` folder, a setuid, a drop folder without sticky bit, an ACL mask |

Each generated lab is checked by SMAR-X's tests, for each recipe, each server and several companies: it fails at the start, its guards hold, and its solution meets every objective. The known easy ways out are caught by the guards.

The lab is laid out in a folder by role, like a SMAD-X lab (see [The files](#the-files)):

```
smx-arbo-martinworks-mixte/
├── README.md
├── 1-trainer/         your copy, trainer-notes.md, fixed-servers.smar-x.json, marks.key
├── 2-to-hand-out/     the subject, to open in SMAR-X
├── 3-submissions/     the copies (.smarx-submission.json)
└── 4-results/         grades.csv, grades-moodle.csv, class-results.md, reports/ (one PDF per learner)
```

The trainer notes give the commands that take the starting servers to the fixed ones, and only those: excessive permissions and members are removed (`icacls /remove`, `Revoke-SmbShareAccess`, `setfacl -x`), and an existing share is changed, not created again. The tests replay them for each recipe: they earn all the points. The notes of a lab created before 0.27.0 left these removals out: generate it again to get the right ones. Hand out only `2-to-hand-out`.

### The tabs

The **Lab**, **Statement** and **Questions** tabs are those of a SMAD-X lab, with the same setting for [question checks](#lab): 2 by default, 0 for none, or no limit. The **Objectives** tab offers SMAR-X's checks:

![Objectives of a SMAR-X lab](../assets/screens/studio-smarx-objectives.png)

*Screenshot: a demo lab, specific to the documentation.*

| Check | Fields |
|---|---|
| Access allowed, access denied | account, operation, path, and the share the access goes through (or locally) |
| Exactly the accesses needed | the accounts, paths and operations checked, one per line; the accesses needed, one per line (`account operation path`); the share |
| What a new file gets | the account that creates, the folder, the other account and the operation it must be able to perform |
| A new file: access denied to another account | the same fields: the other account must not be able to perform the operation. An older SMAR-X cannot read a lab that uses it |
| Hygiene rule | the rule, and the path or the share concerned |
| The account does not change | the account, or `*` for all |
| The path's permissions do not change | the path |

The lists offer the starting servers' accounts, paths and shares.

- **"Exactly the accesses needed"**: each cell (account, path, operation) is right when the access is allowed exactly when it is needed. Without **partial credit**, the objective is met when every cell is right. With it, each right cell earns its share of the points, including the denials already right at the start.
- **A guard** is met at the start and earns nothing. Broken, it cancels the objectives about the same account or path. An unchanged account and a path's unchanged permissions are guards.

**Equivalent commands in an exam**: SMAR-X writes the command (`chmod`, `icacls`, PowerShell...) that matches the ticked boxes. In an exam it is hidden, because it would answer in the learner's place. **Show the equivalent commands** brings it back.

### Validating

**Validate the lab** checks:

- that it has an ID, a title in both languages and at least one objective;
- that at the start, no scored objective is met and every guard holds;
- that the **solution** meets every objective;
- for an exam, that it does not repeat a built-in SMAR-X lab as it is (same starting servers and same checks): the learner has it for practice, with hints and **Check**. It is a warning, as for [SMAD-X](#lab); the status bar also says so when you tick **Exam mode**.

The solution is the fixed servers, prepared in SMAR-X then saved (`.smar-x.json`): **Choose the fixed servers (solution)...** loads them. Studio stores it next to the lab, as `id.solution.smar-x.json`, never inside it.

![Validation of a SMAR-X lab](../assets/screens/studio-smarx-validation.png)

### Grading the copies

**Add submissions...** loads the copies (`.smarx-submission.json`) handed in by the learners. Studio grades them with the lab as it is open, answer key included. It flags:

- a copy edited after it was saved (broken seal), or without a seal;
- the copy of another lab;
- two copies of the same work session: one is a copy of the other;
- **servers from another session**. As on a real Windows, each Windows server of a lab has its machine SID and, if it is a domain member, that domain's SID; each Linux server has its machine ID (`/etc/machine-id`). SMAR-X derives them from the work session when the lab opens, and Studio does the computation again. Servers that do not come from it are someone else's work: Studio names the original learner if it has their copy. A SID or ID removed from a copy is flagged. A copy from an earlier SMAR-X version, without these identifiers, only gets a warning;
- for an exam, the same checks as for SMAD-X and SMAG-X: a copy made outside exam mode or with other settings (**Check** allowed or not), on your copy instead of the subject, or on a subject that held the checks; the hints viewed; the time exceeded;
- hand grades not signed by your Studio, which do not count;
- an unreadable copy (damaged or trapped), on its own line with the file name, without stopping the grading of the others;
- the written answers to grade by hand.

Each copy has its grade (followed by `*` when answers remain to be graded), its dots (one per objective, then per question: green met, orange partly, red not met, grey to grade; hovering gives the explanation), for an exam its **hand-in code**, and its remarks. Compare the hand-in code with the one the learner copied onto the attendance sheet: a copy edited after the session, or swapped with a classmate's, no longer has the code written down. The remarks are those of SMAD-X submissions: seal, twin session, work from another session, same ID under another name, exam checks and exam trail.

![Copies of a SMAR-X lab](../assets/screens/studio-smarx-submissions.png)

*Screenshot: Camille Martin's copy is selected; on the right, the answers, the points to give by hand and the comment.*

As for a SMAD-X lab (see [Grading by hand and commenting](#grading-by-hand-and-commenting)):

- **Selected submission** shows each answer, its automatic grading and a **Points given** field; the **comment** goes into the learner's report. **Save the grade** writes it all beside the copy, in `<copy>.smarx-marks.json`, signed with your key: the copy, sealed, is never changed. If the learner hands in another answer, the grade given by hand no longer applies. **Sign unsigned grades...** signs those of an earlier version of Studio;
- **Success per objective** shows, objective by objective (guards included) then question by question, how many graded copies meet it.

The exports are those of a SMAD-X lab (see [Exporting the grades](#exporting-the-grades)), on the **Grade out of** scale (20 by default). For a lab laid out by role, they are written without asking into `4-results`, and the copies of `3-submissions` are graded as soon as the lab opens; otherwise, Studio asks where to save them:

| Button | Produces |
|---|---|
| **Export grades (CSV)...** | one line per copy, with the same columns as a SMAD-X lab |
| **Export for Moodle (CSV)...** | the Moodle grade import file: ID, name, grade out of the scale. As for SMAD-X, an ID carried by copies under different names is not written |
| **Individual reports (PDF)...** | one PDF per graded copy, in `4-results/reports`: the grade, each objective with its explanation, the answers to the questions and the comment; for an exam, the copy's hand-in code. It holds neither the answer key nor the trainer-only remarks. |
| **Export class results (Markdown)...** | average, median, everyone's grade, success per objective and per question |

In SMAR-X too, the learner can enter an **ID** beside their name: the exports use it. The [command line](#command-line) also grades the copies of a SMAR-X lab.

---

## SMAG-X scenarios

Studio also creates the labs and exams of [SMAG-X](../smag-x/index.md), the Git simulator, from the scenarios that come with SMAG-X, and grades their copies. The **SMAG-X scenario** badge marks an open scenario.

| **File** menu | What it does |
|---|---|
| **New SMAG-X lab or exam (Git)...** | a lab or an exam from a built-in scenario (see [From a built-in scenario](#from-a-built-in-scenario)) |
| **Open a SMAG-X scenario (.smagx-lab.json)...** | reopens a scenario saved on its own |

The home screen has the same commands in its **SMAG-X** card, and **Lab folder** reopens a scenario laid out by role. **Save** (`Ctrl+S`), **Save as** and **Export subject** apply to the open scenario.

### From a built-in scenario

The window lists the fifteen scenarios of the [SMAG-X path](../smag-x/scenarios.md#the-path) and the eight steps of the [GitHub Foundations certification](../smag-x/scenarios.md#preparing-for-the-github-foundations-certification) (**C1** to **C8**), with their step, alone or by two, their level and duration, and the start of their statement. Then you choose:

- **Practice**: the learner checks whenever they want, sees their points and can ask for hints;
- **Exam**: no hint, no score, no **Restart**, and no other scenario can be opened; the time spent is measured. **Allow "Check"** lets the learner see which objectives are reached, with no finding and no score.

![New SMAG-X lab or exam](../assets/screens/studio-smagx-scenario.png)

Studio takes over the scenario's setup, objectives and texts, to adapt afterwards. An exam gets an ID of its own (`publier-exam`), so that its copies are not mixed up with those of the lab of the same name. Studio validates the scenario, then asks where to store it, in a folder by role:

```
publier-exam/
├── README.md
├── 1-trainer/        your copy: checks and hints; marks.key
├── 2-to-hand-out/    the subject, to open in SMAG-X (Scenarios… > Open a lab file…)
├── 3-submissions/    the copies (.smagx-submission.json)
└── 4-results/        grades.csv, grades-moodle.csv
```

The subject never has an exam's hints; for an exam without **Check**, it does not have the objectives' checks either, and SMAG-X refuses to open your copy. Hand out only `2-to-hand-out`.

An exam taken as it is from a built-in scenario gets this warning straight away, at validation: "This exam repeats the built-in scenario "*title* (*identifier*)": learners have it for practice in SMAG-X, with hints and Check. Change the setup or the objectives." The learner can indeed open this scenario as a practice lab in SMAG-X and rehearse it with every aid. Change the setup (a branch, a file, a commit message) or a check: the warning goes away at the next validation. The title, the texts, the points and the order of the objectives do not count. The warning blocks nothing; ticking **Exam mode** on such a scenario also says so in the status bar.

### The SMAG-X tabs

| Tab | What you set there |
|---|---|
| **Lab** | the title, ID, level, duration; the roles (`moi`, the learner under their own identity, or Alice and Bob for a pair scenario); the total points; **Exam mode** and **Allow "Check"**, with what the subject handed out will hold |
| **Statement** | the mission, in Markdown, in each language |
| **Setup** | what is played before the learner takes over (see [The setup](#the-setup)) |
| **Objectives** | what **Check** and grading verify (see below) |
| **Questions** | the questions asked with the objectives (see [A scenario's questions](#a-scenarios-questions)) |
| **Validation** | the scenario's checks (see [Validating a scenario](#validating-a-scenario)) |
| **Submissions** | grading a class's copies (see [Grading SMAG-X copies](#grading-smag-x-copies)) |

#### The setup

The setup prepares the workstations and the forge, one action per line:

| Line | What it does |
|---|---|
| `@role` | moves to the role's workstation (`@moi`, `@alice`, `@bob`) |
| `@formateur` | moves to a hidden workstation, the trainer's, which publishes on the forge |
| `$ command` | runs a command on the current workstation, as in its terminal |
| `write file content` | writes a file (`\n` for a line break) |
| `append file content` | adds to the end of a file |
| `delete file`, `mkdir folder` | deletes a file, creates a folder |
| `forge [host:]project` | creates a project on the forge (`gitlab.example` by default, or `github.example:project`) |
| `@camille` | moves to a second hidden workstation, a colleague's, which opens issues and pull requests |
| `label project name`, `milestone project name` | creates an issue label or milestone in a project |
| `issue project title` | opens an issue, in the name of the current workstation; after `\n`, its description |
| `pull project source target title` | opens a pull request from a branch already pushed; after `\n`, its description |
| `protect project branch 1` | protects a branch, with the number of approvals required |
| `key` | gives the role its SSH key on the forge (after an `ssh-keygen`) |
| `trust host` | accepts the server's key, as after a first connection |

`{name}`, `{email}` and `{login}` stand for the role's identity: the one the learner chose when SMAG-X started, for `moi`. For a GitHub project, its name is written `github.example:classe/project` in all these lines.

#### The objectives

![Objectives of a SMAG-X scenario](../assets/screens/studio-smagx-objectives.png)

*Screenshot: a demonstration scenario, made for the documentation.*

Each objective has a title, a hint, points and a check. Only the fields the chosen check needs are shown: the role (its workstation), the repository (a folder relative to the home folder, `projet` by default), the branch (without a branch, HEAD), the file, the text, the message of an annotated tag, the project and the forge.

| Check | What is true |
|---|---|
| Git configuration | a `git config` key has the given value (`{name}`, `{email}`: the role's identity); without a value, it is set |
| Repository created | a repository exists in the folder |
| Number of commits | the branch has at least this number of commits |
| File in the last commit | the branch's last commit holds the file (and the text, if given) |
| Working tree file | the file exists on the workstation (and holds the text) |
| Nothing to commit | the index and the working directory are those of the last commit, with no merge, revert, cherry-pick or rebase in progress |
| Ignored file (.gitignore) | the file, untracked, is ignored by a `.gitignore` |
| Branch created, On the branch | the branch exists; HEAD is on it |
| Merge commit | the branch's history holds a merge |
| Last commit message, Commit in the history | the last commit, or a commit of the history, has this message |
| Remote | the remote (`origin`) points to the forge's project |
| Branch tracking the forge | the branch tracks a remote branch |
| SSH key on the forge | the role's account has a key on the forge |
| Server accepted (known_hosts) | the workstation accepted the server's key |
| Branch on the forge, File on the forge, Merge on the forge | the forge's project has the branch, the file in its last commit, a merge |
| Role's commit on the forge | the branch's history, on the forge, has a commit by the role's author |
| Workstation and forge on the same commit | the workstation's branch and the forge's point to the same commit |
| Tag (git tag), Tag on the forge | the tag (the text) exists on the workstation, or on the forge's project; with a branch, it marks its last commit; with a message, it is annotated and carries this message |
| Empty stash | no change waits in the stash (inverted: at least one) |
| Commit reverted (git revert) | the branch's history holds the revert of the commit that has this message |
| Issue on the forge | an issue whose title contains the text exists; optionally, its state, label, milestone, assignee, or the branch whose merge closed it |
| Pull request on the forge | the branch has a pull request, opened by the role if one is chosen; optionally, its state (open, merged, closed) |
| Pull request review | the role reviewed the branch's pull request; optionally, the verdict |
| Protected branch on the forge | the branch is protected, with at least the given number of approvals |

**Invert the check** turns it around ("the file contains no conflict marker", "the branch no longer exists"). A **guard** is true at the start and earns nothing; broken, it cancels the objectives of the same role.

#### A scenario's questions

![Questions of a SMAG-X scenario](../assets/screens/studio-smagx-questions.png)

*Screenshot: a demonstration scenario, made for the documentation.*

The **Questions** tab is the one of SMAD-X labs, with the same [forms of questions](#questions) and the same **Explanation**. It has one more field, **Domain**: when the questions have one, SMAG-X also gives the result per domain. A scenario may have questions only, with no objective.

The **Lab** tab sets the number of **question checks allowed to the learner**: 2 by default. As with SMAD-X, the subject handed out has neither answer key nor explanations: the learner answers, and the answers are graded in the **Submissions** tab.

#### Validating a scenario

**Validate the lab** checks that the scenario has an ID, a title, a statement and objectives or questions, that each question has a valid answer key, that the roles are consistent (by two, only one serves the forge), that the setup plays without error on fresh workstations, that no scored objective is met at the start and that the guards hold. For an exam, a setup and checks taken from a built-in scenario give a warning (see [From a built-in scenario](#from-a-built-in-scenario)).

### Grading SMAG-X copies

The learner saves their copy in SMAG-X (see [Saving your copy](../smag-x/scenarios.md#saving-your-copy)). **Add submissions...** loads them, or drop them on the window: for a scenario laid out by role, they are first copied into `3-submissions`. Studio rebuilds each copy's workstations, repositories and forge, then checks them objective by objective, with the scenario as it is open here.

![Copies of a SMAG-X exam](../assets/screens/studio-smagx-submissions.png)

*Screenshot: the copies of fictitious learners, on the demonstration scenario.*

Studio flags:

- a copy edited after it was saved (broken seal), or without a seal;
- the copy of another scenario;
- two copies of the same work session: one is a copy of the other;
- **workstations from another session**: when the scenario starts, SMAG-X gives each workstation a machine ID (`/etc/machine-id`), derived from the work session and the workstation's role. Studio does the computation again and names the original learner if it has their copy. An ID removed from a copy is flagged. A copy from an earlier SMAG-X version, without these IDs, only gets a warning;
- for an exam: a copy made outside exam mode, with other settings, on your copy instead of the subject, or on a subject that held the checks; the hints viewed; the time exceeded;
- the objectives of another learner's workstation, when the pair scenario was played on two SMAG-X: they are not counted in this copy;
- a comment not signed by your Studio, which does not count;
- an unreadable copy (damaged or trapped), on its own line with the file name, without stopping the grading of the others.

Studio refuses to grade with the subject of an exam without **Check**, which does not have the checks: open your copy, in `1-trainer`.

Each copy has its grade, the number of hints viewed, its badges (one per objective: green reached, red not reached; hovering gives the finding), for an exam its **hand-in code**, and its remarks. Compare the hand-in code with the one the learner copied onto the attendance sheet: a copy edited after the session, or swapped with a classmate's, no longer has the code written down. Each commit carries the real time, to the second, and its parent: Studio reports two copies made outside a pair (Serve/Join) that share a commit made after the start (**shared work**, warning), and, in an exam, commits dated before the start was prepared or after the copy was saved (work done elsewhere then copied, or the computer's clock changed). The same ID under two names is reported as in SMAD-X, and the Moodle export leaves those copies out. **Success per objective** shows how many copies reach each objective. The **comment** of the selected copy is saved next to it (`<copy>.smagx-marks.json`), signed with your key, and goes into the grades export; **Sign unsigned grades...** signs those of an earlier version of Studio.

| Button | Produces |
|---|---|
| **Export grades (CSV)...** | one line per copy: learner, ID, points, grade on the scale, hints, time, each objective's points, remarks, comment |
| **Export for Moodle (CSV)...** | Moodle's grade import file |

For a scenario laid out by role, the exports are written to `4-results` without asking. **Grade out of** sets the scale (20 by default).

---

## The files

Studio lays each new lab out in a folder named after it, created in the chosen folder (or in the chosen folder itself, if it is empty; a lab of the same name is never overwritten: the new folder gets a number), with one subfolder per role. **File > Save to a folder...** moves it elsewhere. Folders and files have English or French names, depending on the interface language when the lab folder is created:

```
iam-review/
├── README.md                the role of each folder
├── 1-trainer/               keep it to yourself
│   ├── iam-review.smadx-lab.json   your copy: statement, starting domain, objectives, questions, hints and answer key
│   ├── trainer-notes.md            the trainer notes (the solution)
│   ├── fixed-domain.smad-x.json    the fixed domain, for a lab created from recommendations
│   ├── marks.key                   the key that signs your grades by hand, created with the first grade
│   └── trainer-sheet.md            the trainer sheet
├── 2-to-hand-out/
│   └── iam-review.smadx-lab.json   the subject: the only file to give learners
├── 3-submissions/           the submissions handed in (<id>_<name>.smadx-submission.json)
│                            and, beside each one, your signed grades by hand (<id>_<name>.smadx-marks.json)
└── 4-results/               grades.csv, grades-moodle.csv, class-results.md, reports/ (one PDF per learner)
```

At every **Save**, Studio rewrites your copy, the notes, the fixed domain, the sheet, the subject and the README. Your copy and the subject have the same name: the folder tells which one to hand out. The notes and the fixed domain are never written into the lab, and the subject has no answer key (nor, for an exam without **Check**, the checks): handing out `2-to-hand-out` does not reveal the solution.

Change the lab ID (**Lab** tab): at the next save, your copy and the subject take the new name, and so does the folder if it had the old one. Do it before handing out the subject: a submission carries the ID of the lab it was made from, and Studio refuses to grade it with another one. **File > Open the lab folder** (or the button beside its path) opens it in the file explorer.

A lab saved on its own by an earlier version still opens, with its notes beside it (`<id>.smadx-lab.notes.md`); **Save to a folder...** lays it out by role.

---

## A PowerShell script exercise

**File > PowerShell script exercise...**, or the **PowerShell script** tile of the start screen, creates an exercise in which learners write a script on a [simulated domain](../in-powershell.md#practising-on-a-simulated-domain). An answer is right when it does the same as your solution on a **second domain**, which learners do not see.

The window has three steps. The first one builds the domain learners receive:

![The domain of the exercise: its name and its objects](../assets/screens/studio-script-domain.png)

1. **Name the domain.** The name changes everywhere at once, down to the name of the file you hand out.
2. **Adjust the objects already present.** The domain opens with the OUs, accounts, groups and computers of a small company, besides the Windows objects. Change a name, a location, a description, the groups or the enabled state right in the list; `✕` deletes. Add your objects one by one, or several accounts at once, with invented names, some of them disabled or without a description. **Clear** leaves only the Windows objects. **File...** starts from one of your domains, and **Open lab** from the start of the lab open in Studio. An export of a real Active Directory is pseudonymized first.
3. **Write the statement and the solution**, second tab. Say what the script must **change** and what it must **return**: anything else counts as a difference. The solution loads neither the module nor the domain. Four models are provided if you want to start from an example; they only replace the statement and the solution, never your domain.
4. **Keep Studio's hidden domain**, third tab, or choose your own file. Studio takes your domain, changes the names and adds accounts. Names mentioned in the statement stay, and the window lists them. Those found only in the solution change: a hard-coded solution therefore fails when tried.
5. **Try the solution** runs it in PowerShell on both domains and shows what it returns and what it changes: `+` added, `-` removed, `~` modified. Studio points out a solution that stops, does nothing, does not give the same result twice, or returns the same on both domains.
6. **Write the exercise...** creates a folder named after the exercise.

![Trying the solution on both domains](../assets/screens/studio-script-lab.png)

```
the-welcome-group/
├── learners/                to hand out
│   ├── STATEMENT.md
│   ├── First-steps.txt
│   ├── SmadxSimulation.psm1
│   └── script-lab.smad-x.json
└── teacher-solution/        to keep
    ├── solution.ps1
    ├── grade.ps1            grades the whole class
    ├── hidden-domain.smad-x.json
    ├── SmadxSimulation.psm1
    └── handed-in/           where learners' scripts go
```

**Reopen an exercise...** opens that folder again. **Update the exercise** then rewrites it in place, leaving the scripts handed in alone.

Grading runs in PowerShell with `grade.ps1`: see [Grading a whole class](../in-powershell.md#grading-a-whole-class). Studio only runs your solution, never the learners' scripts.

!!! info "Trying needs a computer without the RSAT tools"
    If the real ActiveDirectory module is installed, the simulated module will not load: the window says so, and the exercise can still be written. The trial stops after one minute, for instance if the solution waits for input. Only the domain is simulated: the solution really runs, with your rights.

---

## A real AD domain

**File > Prepare a real AD domain...** merges the open lab and built-in labs into a real Active Directory domain, for a practical or an exam on one virtual machine: setup script, Pester grading and HV-LAB blueprint. See [Labs on a real AD domain](real-ad.md).

## Command line

Studio also produces labs in batches and grades a class, without a window:

```bash
SMAD-X.Studio list-recipes --lang en
```

```bash
SMAD-X.Studio recipe KRB-01 DLG-02 --lang en --domain training.lab --out labs
```

```bash
SMAD-X.Studio recipe KRB-01 DLG-02 ACL-01 --combine --lang en --out labs
```

```bash
SMAD-X.Studio recipe all --lang fr --out exercices
```

```bash
SMAD-X.Studio convert scenarios --lang en --out labs
```

```bash
SMAD-X.Studio validate labs --solution fixed.smad-x.json
```

```bash
SMAD-X.Studio grade labs/anssi-krb-01 --lang en
```

```bash
SMAD-X.Studio grade labs/anssi-krb-01/1-trainer/anssi-krb-01.smadx-lab.json submissions-group-a submissions-group-b --lang en --csv grades.csv --moodle moodle.csv --reports reports --report results.md
```

```bash
SMAD-X.Studio grade permissions/hr-share.smarx-lab.json hr-copies --lang en --csv grades.csv --moodle moodle.csv --report results.md
```

```bash
SMAD-X.Studio recipe SMX-ARBO SMX-GROUPE --company "Martin Works" --services "Accounting,Production,Sales,Direction" --platform both --lang en --out labs
```

| Command | Purpose |
|---|---|
| `list-recipes` | lists the recipes: rule, severity, ANSSI point, title |
| `recipe <rule>...` or `recipe all` | creates one lab per recipe, each in its own folder laid out by role (your copy, notes, fixed domain, sheet, subject); with `--combine`, a single lab that brings them together |
| `convert <file or folder>...` | converts `.smad-x.json` scenarios, each into its own folder |
| `validate <file or folder>...` | validates labs (every one in a folder, subfolders included, subjects excepted), with their fixed domain, or the one given by `--solution` |
| `export-subject <file or folder>...` | rewrites the subject of each lab into its `2-to-hand-out` folder, or into `--out` |
| `grade <lab folder>` | grades the submissions of `3-submissions` and writes every result to `4-results` |
| `grade <lab> <submission or folder>...` | grades the given submissions, wherever they are; `--csv`, `--moodle`, `--reports` and `--report` choose the files. `+` met, `~` in part, `-` not met, `?` to grade by hand in Studio. Grades by hand count when they are signed with the lab's key (in its `1-trainer` folder) or, for a lab saved on its own, with the key of your Windows session |
| `recipe <SMX-ID>...` or `recipe smx-all` | SMAR-X recipes (see [From a recipe](#from-a-recipe)): one lab per recipe, for the company of `--company`, `--services` and `--platform`, each in its folder laid out by role (your copy, notes, fixed servers, subject) |
| `grade <SMAR-X lab folder>` | grades the copies of `3-submissions` and writes every result to `4-results` |
| `real-ad <lab, folder or id>...` | merges the labs into a real AD domain: setup script, Pester grading, HV-LAB blueprint and notice, in `--out` (see [Labs on a real AD domain](real-ad.md)) |
| `grade <SMAR-X lab> [<copy or folder>...]` | grades the copies of a SMAR-X lab: the `.smarx-lab.json` file, or a folder holding just one. Without copies given, it takes every `.smarx-submission.json` of its folder, subfolders included. Same lines, same signs and same options |

| Option | Effect |
|---|---|
| `--lang fr` or `--lang en` | language of the lab and of the messages |
| `--domain <name>` | domain name created by a recipe (`corp.example.lab` by default) |
| `--server 2019`, `2022` or `2025` | Windows Server version that promoted this domain (`2022` by default) |
| `--out <folder>` | folder in which the lab folders are created (the current folder by default) |
| `--date yyyy-mm-dd` | reference date: the same date gives the same file, byte for byte |
| `--solution <file>` | fixed domain to grade during validation |
| `--combine` | `recipe`: a single lab with every misconfiguration in the same domain |
| `--exam` | `recipe`, `convert`: lab in exam mode |
| `--exam-check` | with `--exam`: "Check" allowed (objectives met, no score) |
| `--exam-close audit,fixes,paths,comparison,rsop,powershell` | with `--exam`: tools closed during the exam |
| `--csv <file>` | `grade`: grade spreadsheet for Excel |
| `--moodle <file>` | `grade`: Moodle grade import file |
| `--reports <folder>` | `grade`: one PDF report per learner |
| `--scale <n>` | `grade`: scale of the exported grades (20 by default) |
| `--report <file>` | `grade`: class results in Markdown |
| `--company <name>` | SMAR-X `recipe`: the company, which gives the domain (`Lumen` by default) |
| `--services <A,B,C>` | SMAR-X `recipe`: 2 to 8 departments (`Compta,RH,Ventes,Direction` by default) |
| `--platform windows`, `linux` or `both` | SMAR-X `recipe`: the server (`windows` by default); a recipe that does not run on it is refused |
| `--verbose` | also shows the checks that passed |

Each lab written is validated straight away. The exit code is **0** when all is well, **1** when a lab has errors (it is still written, to be fixed in Studio), the recipes cannot be combined, there is no submission to grade or a submission needs attention (not graded, changed or copied), and **2** for a wrong command.
