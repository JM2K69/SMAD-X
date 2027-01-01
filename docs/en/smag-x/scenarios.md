# Scenarios and exams

A SMAG-X scenario is a mission on a prepared workstation: a repository already started, a project published on the forge by the trainer, files waiting. The learner types their commands; **Check** tells them what is reached. The same scenario serves as a lab or an exam, and the trainer creates, hands out and grades it with [SMAD-X Studio](../labs/studio.md#smag-x-scenarios).

## The path

**Scenarios…** opens the path: fifteen scenarios that come with SMAG-X, of increasing difficulty, then the eight steps of the [GitHub Foundations certification](#preparing-for-the-github-foundations-certification). The first twelve are played **alone**, the last three **by two**. Each one starts from a real case: a page published with a typo, a password file committed by mistake, a promotion released too early, a branch to update before merging it.

| | Scenario | What you learn |
|---|---|---|
| 1 | First steps | introducing yourself to Git, creating a repository, the first commits |
| 2 | The three areas | the working directory, the index and the repository; discarding a change; ignoring a file |
| 3 | A branch, then the merge | working on a branch, then merging it |
| 4 | Resolving a conflict | a merge conflict, its markers |
| 5 | Publishing on the forge | the SSH key, the remote, the first push |
| 6 | Contributing to a project on GitHub | cloning a project, publishing a branch |
| 7 | Releasing a version | comparing two versions, reviewing before committing, placing and publishing an annotated tag |
| 8 | Putting aside | the stash, for an urgent fix in the middle of work in progress |
| 9 | Going back in time | removing a commit not published yet, ignoring a file already committed |
| 10 | Undoing a published commit | examining a commit, undoing it without rewriting history |
| 11 | Recovering a lost commit | the reflog, replaying commits on a branch |
| 12 | Rebasing before merging | replaying a branch on the latest published version, a conflict during the rebase, a linear history |
| 13 | Working by two on a project | two learners push to the same project |
| 14 | A conflict by two | a conflict between two learners |
| 15 | A branch reviewed, then merged | reviewing a classmate's branch before merging it |

![The scenario path](../assets/screens/smagx-parcours.png)

Each scenario gives its level, its indicative duration and its statement. **Start** prepares fresh workstations, under your identity (or Alice's and Bob's for a pair scenario): your current workstations and the forge start over.

## Preparing for the GitHub Foundations certification

Below the path, the **GitHub Foundations certification** section prepares for the exam of the same name (GH-900): seven steps, each with a mission to do on `github.example` then six questions, and a mock exam of forty questions.

| | Step | The mission | The questions |
|---|---|---|---|
| 1 | Git and GitHub | creating a repository, connecting it to GitHub, publishing a branch | Git, GitHub, accounts, plans |
| 2 | GitHub Flow | a branch, a pull request, its merge, a forgotten branch to delete | GitHub Flow, the ways to merge |
| 3 | A well-kept repository | README, license, contributing guide, CODEOWNERS | a repository's files, templates, tabs |
| 4 | Collaborating | an issue, the pull request that closes it, reviewing a colleague's | issues, discussions, reviews, notifications |
| 5 | Projects and community | sorting issues: label, milestone, assignee, duplicate | GitHub Projects, open source, InnerSource |
| 6 | Automating | a GitHub Actions workflow and a development container, to write and publish | Actions, Codespaces, Copilot |
| 7 | Security and administration | protecting `main`, seeing a push refused, going through a pull request | roles, two-factor authentication, Dependabot |
| 8 | Mock exam | none: forty questions in one hundred minutes | the seven domains of the programme, by weight |

![The mock exam, at the end of the certification path](../assets/screens/smagx-certification.png)

- The mock exam can only be checked **once**. It then gives the result per domain: that is what tells you what to review. GitHub sets the pass mark at 700 out of 1000 without saying how many right answers that takes; aim for 80%, with no domain below half.
- Actions, Codespaces, Copilot, discussions and GitHub Projects boards are not simulated: SMAG-X checks the files you write, and the questions cover the rest.

!!! note "Questions written for SMAG-X"
    This path is neither published nor endorsed by GitHub or Microsoft, and its questions are not those of the exam. The programme changes: before you register, read the [official GH-900 study guide](https://learn.microsoft.com/en-us/credentials/certifications/resources/study-guides/gh-900).

## The scenario panel

During a scenario, the left panel recalls the mission, the role played on the workstation shown, the time spent and the objectives.

![A scenario in progress](../assets/screens/smagx-scenario.png)

*Screenshot: a demonstration scenario, made for the documentation; "Check" has just been asked.*

- **Check** compares the real state of the repositories, the workstations and the forge with each objective. SMAG-X only checks on request, like SMAD-X: nothing changes until you ask. When an objective expects a text in a file (a title, a line), the finding quotes it if it is missing: it must be written exactly, punctuation and capitals included. A mistake already committed is fixed by a new commit: the check reads the current state.
- A missed objective gets a sober **finding** ("notes.txt is not ignored by Git"): what is missing, never the command to type.
- **Hint** gives a lead, separately. Hints viewed are counted, and appear on the copy.
- A **guard** (marked *guard*) is true at the start and earns nothing: breaking it cancels the objectives of the same role. It prevents succeeding by destroying the work already done.
- **Restart** replays the setup; **Leave the scenario** goes back to free work.

When every objective is reached, the panel congratulates the learner.

### The questions

A scenario may also ask **questions** (choice, true or false, matching, written answer), below the objectives, with their own points. They have their own button, **Check my answers**.

![Questions once checked](../assets/screens/smagx-questions.png)

*Screenshot: a demonstration scenario, made for the documentation; its only check has just been used.*

- This button works a limited number of times: **twice** by default, once for the mock exam, or the number the trainer chose. SMAG-X says how many are left and asks you to confirm.
- After the **last check, the answers are locked**. The count is kept in the copy: neither **Restart** nor resuming gives a check back.
- A question's **explanation** appears when the answer is right, or when the answers are locked.
- When the questions have a domain, the **result per domain** shows after the check.
- With a subject handed out by the trainer, and in an exam, the answer key is not in the file: the answers are saved in the copy and graded in Studio.

## By two

A pair scenario has two roles, **Alice** and **Bob**, each with their workstation, identity and SSH key. It is played in two ways, chosen in the path (**Where to play it?**):

| Choice | What happens |
|---|---|
| **Both workstations on this SMAG-X** | a single learner, or two learners on the same computer: one tab per role |
| **I play Alice and serve the forge** | on two computers: this SMAG-X plays Alice and starts its forge's server |
| **I play Bob and join the forge** | the other SMAG-X, which first joined Alice's forge with **Pair work…**, once she has started the scenario |

See [Pair work, on two computers](index.md#pair-work-on-two-computers) to link both SMAG-X.

![A pair scenario on a single SMAG-X](../assets/screens/smagx-scenario-deux.png)

*Screenshot: the demonstration pair scenario, at the start; the panel recalls the role of the workstation shown.*

## A subject handed out by the trainer

The trainer creates their labs and exams in [SMAD-X Studio](../labs/studio.md#smag-x-scenarios), then hands out the **subject**, a `.smagx-lab.json` file. In the path, **Open a lab or resume a copy…** loads it: it joins the **Files** list and is played like the others.

![A subject opened from its file](../assets/screens/smagx-fichier.png)

SMAG-X refuses the **trainer's copy** of an exam, which holds the answer key or the checks: only the subject handed out opens.

## Exam mode

A subject marked as an exam by the trainer is played in **exam mode**:

- no hint, no score;
- **Check** shows only if the trainer allowed it: it then tells which objectives are reached, with no finding and no score. Without it, the subject does not even hold the checks;
- **Restart** and **Leave the scenario** disappear; **Scenarios…**, **Identity…** and **New session** are disabled: you do not leave the exam;
- **Pair work…** is closed when the exam is played on a single SMAG-X, and a connection opened before is cut at the start. An exam played by two, on two SMAG-X, keeps it;
- the time spent is measured, against the planned duration.

![An exam in progress](../assets/screens/smagx-examen.png)

*Screenshot: the demonstration subject, handed out as an exam.*

## Saving your copy

**Save my copy…** asks for the learner's first and last name, and an optional ID (student number, email) that the grades will show, then where to save the file (`<scenario>.<name>.smagx-submission.json`).

![Save my copy](../assets/screens/smagx-copie.png)

The copy holds the scenario received, the work of this SMAG-X's workstations (their repositories, files and keys) and the state of the forge (repositories, issues, pull requests, protected branches), the answers to the questions and the number of checks, the hints viewed and the time spent. It is **sealed**: a copy edited after it was saved shows at grading. Hand the file as it is to the trainer, who grades it in Studio.

You can save your copy at any time, and again later, on the same file: hand in only the last one. Two copies of the same work session are flagged at grading as copies of each other. Each workstation of the scenario also has its machine ID (`/etc/machine-id`), derived from the session: workstations taken from a classmate's copy are spotted at grading, even under another name. In a lab too, the button is there, for work to hand in.

In an exam, after each save, the scenario panel shows an eight-character **hand-in code** (`ABCD-EFGH`). It changes at each save: copy the last one onto the attendance sheet before leaving. Your trainer compares it with the code of the copy they receive. The copy also keeps the time of the opening and of each save, the measured duration, the other SMAD-X, SMAR-X or SMAG-X windows open during the exam, and each forge server started or joined, with its address and the time: your trainer sees them.

### Resuming your work

Every minute, and on closing, SMAG-X keeps a **recovery copy** of your scenario on this computer. If the program stopped, it offers to **resume** it the next time the same scenario is opened. It disappears when you save your copy, or after 14 days. To continue later or on another computer, **Open a lab or resume a copy…** reopens a saved copy.

- The session, the time spent and the hints viewed are carried over. A copy changed outside SMAG-X is refused.
- The passphrase of an SSH key is not written in the copy: after resuming, SMAG-X no longer asks for it.
- A scenario played **on two computers** has neither recovery copy nor resume: the forge is shared. Save your copy before closing.
- Free work, outside a scenario, is not saved: SMAG-X warns before erasing it.

!!! note "By two, on two computers"
    Each learner saves their copy on their SMAG-X: it holds their workstation and the shared forge. Studio grades each copy on the objectives of its role and those of the forge; the objectives of the other's workstation, absent from the copy, are not counted, and Studio says so.
