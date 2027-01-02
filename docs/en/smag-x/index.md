# SMAG-X

SMAG-X (*Simulate, Model and Audit Git eXpert*) is the fourth application of the [SMA-X](../index.md) suite: a **Git** simulator to learn the commands. You type the real commands in a terminal, and SMAG-X shows each time what they changed: the commit graph, the three areas (working directory, index, repository), the workstation's files and the forge's projects. Nothing to install, neither Git nor a server: everything is simulated, in memory.

![SMAG-X during a free session](../assets/screens/smagx-main.png)

*Screenshot: a free session on a recipe book: a merged branch, the project sent to the forge, then one file staged and another modified.*

## On start

SMAG-X first asks for **your identity**: first and last name, email address, user name on the workstation. It is your account on the workstation (the terminal prompt: `alice@poste:~/projet$`), on the forge and in your SSH key. **Git does not know it yet**: as on a real workstation, it is up to you to give it with `git config`. While it is missing, `git commit` refuses, and the explanation gives the two commands to type. **Identity…** changes it later.

The terminal opens in `~/projet`, an empty folder.

## The areas of the window

The **terminal** fills the bottom of the window, across the whole width of the work area: Git's and SSH's output is often long. Above it, the **history**, with the **working directory** and the **index** on its right. The right column keeps the **files**, the **forge** and the explanation. The boundary between the top and the terminal moves with the mouse, to give more room to one or the other.

| Area | What it shows |
|---|---|
| **Terminal** | the commands and their output, in English and in colour, as in a real terminal. Up and down arrows: previous commands; `Ctrl+L`: clear |
| **History** | the commit graph: local and remote branches (`origin/main`) and **HEAD**, attached to a branch or detached |
| **Working directory** and **Index** | what `git status` would show: in red what is not staged, in green what goes into the next commit |
| **Files** | the folders and files of the current folder; a click opens a file to edit it, **New file** creates one |
| **Forge** | the forge's shared projects, GitLab or GitHub, and the workstation's account |
| **What just happened** | an explanation of the last command: what it did, and what an error means |

**Français** switches the interface and the explanations to French; Git's output stays in English, like the real Git's. **Theme** switches between dark and light. When a newer version of the suite is published, a **↑** button followed by its number appears in the header: it opens the [update](../installation.md#automatic-update).

### The commands

| Family | Commands |
|---|---|
| Git | `init`, `config`, `status`, `add`, `commit` (`-m`, `-a`, `--amend`, `--no-edit`), `log` (`--oneline`, `--graph`, `--all`, `-p`, `--stat`, `--author`, `--grep`, `--merges`, `--format`, `--name-only`, `--reverse`, `v1.0..main`, `-- file`), `diff` (`--staged`, `--stat`, `--name-only`, `--name-status`, two versions, `a..b`, `a...b`), `show` (a commit, a tag, `commit:file`, `--stat`), `branch` (`-a`, `-vv`, `-d`, `-m`, `-u`, `--unset-upstream`), `switch` (`-c`, `-t`, `--detach`), `checkout`, `merge` (fast-forward, three-way merge, conflicts, `--abort`), `restore`, `reset`, `rm`, `check-ignore`, `tag` (lightweight, annotated with `-a -m`, `-l`, `-n`, `-d`, `-f`), `stash` (`push`, `-m`, `-u`, `list`, `show -p`, `pop`, `apply`, `drop`, `clear`), `revert`, `cherry-pick`, `rebase` (`--continue`, `--skip`, `--abort`), `reflog`, `remote`, `clone`, `fetch` (`--prune`), `pull`, `push` (`-u`, `--tags`, `--delete`, `--force`, `--force-with-lease`) |
| SSH | `ssh-keygen`, `ssh -T` |
| Workstation | `cd`, `pwd`, `ls`, `cat`, `mkdir`, `touch`, `rm`, `cp` (`-r` for a folder), `mv`, `echo` (and `>`, `>>`), `clear` |
| Chaining | `a && b` (b only if a succeeds), `a \|\| b` (b only if a fails), `a ; b` (b in every case), like bash; the explanation is about the last command run |

**What SMAG-X does not reproduce, it says.** An option of the real Git that the simulator does not have (`git rebase -i`, `git merge --squash`, `git log --since`, `git commit file`…), a pipe `|` or an `&` is never silently ignored. The command does not run, and the terminal answers "SMAG-X: "git rebase -i" is not reproduced by the simulator". The other messages are those of Git; that one, starting with SMAG-X, comes from the simulator.

**An option that does not exist** gets the real Git's answer, with its exit code: ``error: unknown option `zut'`` for `git status --zut`. Nothing is done. The real Git then prints the list of all the command's options; SMAG-X stops at the first line. As in Git, the start of an option is enough when only one matches (`git commit --am` for `--amend`). A single dash before a full name is refused as in Git: `git commit -amend` answers ``error: did you mean `--amend` (with two dashes)?`` and creates no commit.

A quoted pattern that matches no present file (`git log -- '*.md'`) is not simulated, and SMAG-X says so: it could refer to a file deleted since.

A few options are accepted without changing anything on screen, because the SMAG-X terminal already shows what they ask for, or has nothing more to show: `--decorate`, `--color`, `--no-pager`, `--no-verify`. `-q` silences the result of a command that succeeds (`git switch -q`, `git commit -q`…), never an error; on `push`, `pull`, `fetch` and `rebase`, it is not reproduced.

A typo gets the real Git's answer ("*The most similar command is* …"). An unknown command answers like bash (`ll: command not found`, as on Debian, where this alias is not active).

`cp` and `mv` answer like GNU coreutils, on Debian: the same messages ("cannot stat", "-r not specified; omitting directory"…), the same options (`-r`, `-v`, `-n`, `-i`, `-f`), the same exit codes. A folder moved or copied takes along the repository it holds; the current folder follows a `mv` of its folder.

**`echo` and redirections.** `echo text > file` replaces the file's content, `echo text >> file` adds the text at the end. As in bash, a chevron between quotes is part of the text: `echo "<h1>Home</h1>" > index.html` writes the tag into the file. A text that holds `<` or `>` therefore goes between quotes.

**Renaming a tracked file.** After `mv index.html accueil.html`, Git sees a deleted file (`deleted: index.html`) and an untracked file (`accueil.html`). Once both are added (`git add -A`, or `git add` of both paths), `git status` shows `renamed: index.html -> accueil.html`, and the commit sums it up as `rename index.html => accueil.html (100%)`, factoring out what is shared (`rename src/{app.js => main.js} (100%)`). `git status`, `git diff` and a commit's summary recognise exact renames, with identical content; a file renamed and modified at the same time stays there a deleted file and a new one, where Git still shows a rename (`75%`). `git merge` follows both (see [Merging a renamed file](#merging-a-renamed-file)).

After `git init`, the prompt already shows `(master)`, or `(main)` if `init.defaultBranch` is `main`: HEAD names the branch to be born, while `git branch` shows nothing yet. The real Git, with the Git Bash prompt, does the same. The tips (`hint:`) of `git init` announce the move from `master` to `main` in Git 3.0.

### Viewing, marking and rewriting history

- **Naming a commit.** Wherever Git expects a commit, you can give its identifier (even abbreviated), a branch, a tag, `HEAD~2` (two commits earlier), `HEAD^2` (the second parent of a merge), `HEAD@{1}` (the previous position of HEAD, read in the reflog), `stash@{0}` or `@{-1}` (the previous branch).
- **`git diff`** compares your files to the index; `git diff --staged`, the index to the last commit; `git diff v1.0 main`, two versions. Like the real Git, it highlights in red the spaces added at the end of a line. During a conflict, it shows the file on two columns of `+` and `-`, one per side (`diff --cc`).
- **`git log --graph`** draws the branches to the left of the commits, like the real Git: one column per open branch, `|\` where a merge joins two branches, `|/` where a branch joins another, one colour per column. The commits are put in topological order: a commit always comes after its children, and the commits of a merged branch follow the merge instead of mixing, by date, with those of the main branch. `--all` adds every branch; `-3` stops at the third commit.
- **`git log -- file`** only keeps the commits that changed this file or folder; with `-p`, it shows what each one changed in it. With `--graph`, it is not reproduced.
- **Filtered `git log`.** `--author=Alice` searches the author's name and email, `--grep=menu` the message; what is found shows in red. Two `--grep`: either one; `--author` and `--grep`: both at once. Upper case matters, unless with `-i`. It is a pattern, as with `grep`: `-E` accepts `menu|price`, `-F` searches the text as it is. `--merges` only keeps merges, `--no-merges` removes them. With `--graph`, these filters are not reproduced.
- **Formatted `git log`.** `--name-only` and `--name-status` list each commit's files; `--reverse` starts with the oldest; `--pretty` picks a format (`oneline`, `short`, `medium`, `full`, `fuller`), and `--format` a template of your own: `git log --format="%h %an, %ar: %s"` gives the short identifier, the author, the age and the subject. Colours (`%Cred`, `%C(yellow)`, `%C(auto)`) and dates (`%ad`, `%as`, `%ar`) are reproduced; columns (`%<(20)`) and signatures (`%G?`) are not, and SMAG-X says so.
- **`git reset`** refuses a commit or a file it cannot find (`ambiguous argument 'HEAD~5': unknown revision…`) and then changes nothing. `--hard` and `--soft` act on the whole repository: with a file, they are refused (`Cannot do hard reset with paths`).
- **`git tag`** places a tag: lightweight, it is just a name; annotated (`-a -m`), it is an object that keeps its author, its date and its message, which `git show` displays. `git push` does not send tags: `git push origin v1.0` sends one, `git push --tags` all of them. A tag already on the forge is not replaced (`rejected (already exists)`). `git fetch` and `git clone` get the tags of the commits they receive.
- **`git stash`** stores the changes of tracked files, and untracked files with `-u`, then leaves clean files. `git stash pop` brings them back and deletes the stash; `git stash apply` brings them back and keeps it.
- **`git revert`** creates the opposite commit without rewriting history: that is how you undo a commit already published. **`git cherry-pick`** replays a commit, or a series (`a..b`), on the branch you are on. **`git rebase`** replays the branch's commits on top of another one. All three stop on a conflict: `git status` tells where you stand, `--continue` resumes after `git add`, `--skip` drops the commit, `--abort` goes back to the start. The interactive rebase (`-i`) is not simulated.
- **`git reflog`** lists the positions taken by HEAD (or by a branch): that is where you find a commit that a `git reset --hard` removed from `git log`. The reflog stays on the workstation; the forge does not get it.

When a revert, a cherry-pick or a rebase stops on a conflict, the explanation tells how to continue or cancel everything. In a scenario, the "Nothing to commit" check is only reached once the operation is over.

### Tracking a branch

A local branch can **track** a branch of the forge: `git status` compares them, `git pull` and `git push` know where to go. It tracks it when created from it (`git switch menu` if only `origin/menu` exists, `git switch -c menu origin/menu`, `git switch -t origin/menu`) or when published (`git push -u origin menu`).

- `git branch -u origin/menu` changes the tracked branch, `git branch --unset-upstream` stops tracking, `git branch -vv` shows who tracks what. `--no-track` creates a branch that tracks nothing.
- `git branch -m new` renames the branch on the workstation; it keeps the branch it was tracking. On the forge, the old name remains: push the new one, then delete the old one.
- If the tracked branch has another name, `git push` alone refuses and suggests the two possible commands, like the real Git.
- A branch can also track a branch of the workstation (`git branch -u main test`): `git status` compares them. `git push`, `git pull` and `git fetch` from such a branch are not reproduced.

### Changing branch during a merge

During a merge, a cherry-pick, a revert or a rebase, `git switch` refuses to change branch: `fatal: cannot switch branch while merging`. You finish the operation, or cancel it with its `--abort`.

`git checkout`, which is older, only refuses while files are in conflict. Once the conflicts are solved (`git add`), it changes branch and **drops the merge without saying so**: the next commit will have a single parent. That is a good reason to prefer `git switch`.

### Merging a renamed file

If one branch renames a file and the other changes it, `git merge` puts the change into the renamed file. SMAG-X does the same, also for `cherry-pick`, `revert`, `rebase` and `stash pop`, and even if the file was changed a little on top of being renamed: half of the content has to be alike. Some conflicts then have no markers to fix, you have to choose:

| Conflict | What happened | How to get out |
|---|---|---|
| `modify/delete` | changed on one side, deleted on the other | `git add` keeps the file, `git rm` accepts the deletion |
| `rename/delete` | renamed on one side, deleted on the other | `git add` keeps it under its new name, `git rm` deletes it |
| `rename/rename` | renamed differently on each side | `git rm` the old name and the name to discard, `git add` the other |

A whole folder renamed on one side, with a new file added on the other, is not followed: the real Git then suggests moving the new file (`CONFLICT (file location)`), SMAG-X leaves it where it is.

### The .gitignore file

Patterns are read as Git does: `*.log` applies in every folder, `/notes.txt` only next to the `.gitignore`, `build/` only to a folder, `**/temp` at any depth, `[ab]` and `?` to one character. The last matching line wins, and the `.gitignore` of the closest folder comes before those above.

`!keep.log` keeps a file despite an earlier line, but not if its **folder** is ignored: Git does not even look inside. To keep a single file of a folder, write `logs/*` then `!logs/keep.txt`, not `logs/`.

`git check-ignore -v file` answers "why does Git not see this file?": it gives the `.gitignore`, the line number and the pattern. With no answer, no rule matches this file, or it is already tracked (`--no-index` looks at the rules anyway).

### Tab completion

**Tab** completes like bash and Git's completion: `git` commands, subcommands and options, local and remote branches, modified or untracked files for `git add`, staged files for `git restore --staged`, tags (for `git show`, `git diff`, `git tag -d`, `git push origin`…), the `git stash` subcommands and its entries (`stash@{0}`), folders for `cd`, hidden files as soon as you type the dot, `git@` followed by the forges for `ssh`. One Tab completes what is certain; two Tabs list the choices.

![Tab completion in the terminal](../assets/screens/smagx-tab.png)

*Screenshot: two Tabs after `cat ~/.ssh/id_ed25519` list the private key and the public key.*

### The files

The **Files** panel shows the tree: folders first, then files.

**New file** creates the file in the folder chosen in the tree, or in the folder of the chosen file; with nothing chosen, at the root. The field shows where it will be created (`css/file-name.txt`), and a path such as `img/logo.svg` also creates the missing folders. A second click on a folder deselects it.

- A folder with no file is marked **empty**: Git does not track empty folders, it will show in `git status` only with a file.
- An untracked file that a `.gitignore` leaves out is greyed and marked **ignored**: `git status` does not show it, and `git add .` does not add it. A file already tracked stays tracked, even if it matches the `.gitignore`, as in Git.

![The Files panel](../assets/screens/smagx-fichiers.png)

## The forge and SSH

Each SMAG-X has **two forges**: `gitlab.example` (GitLab) and `github.example` (GitHub). The tabs of the **Forge** card switch between them. **New project** creates a project (`classe/projet`); its SSH address (`git@gitlab.example:classe/projet.git`) is copied with one click.

The forge recognises the learner by their **SSH key**, like real ones:

1. `ssh-keygen` creates the key pair in `~/.ssh`: the private key stays on the workstation, the public key (`.pub`) is given to the forge. The questions (file, passphrase) are asked in the terminal, as in the real `ssh-keygen`; the fingerprint and the drawing (*randomart*) are the ones it would give.
2. **SSH keys…** opens the account's keys page: paste the whole line of the `.pub` file there. The page refuses a private key, a line that is not a key, and a key already registered: one key goes on only one account per forge.
3. `ssh -T git@gitlab.example` tests the connection. You always connect as `git@`; the forge recognises the account by the key. The first time, SSH asks you to check and accept the server's key (authenticity question); the answer is kept, hashed, in `~/.ssh/known_hosts`. `ssh-keygen -R` forgets a server.

The forge account has the workstation's user name. Without a key, the forge refuses connections (`Permission denied (publickey)`), like real ones.

![The forge's SSH keys page](../assets/screens/smagx-cles.png)

![The first SSH connection](../assets/screens/smagx-ssh.png)

*Screenshot: the authenticity question, on the first connection to `gitlab.example`.*

![The GitHub forge](../assets/screens/smagx-github.png)

### The remote repository

**View repository…**, on each project of the **Forge** card, opens the remote repository **as it is on the forge**, like a GitLab or GitHub project page:

- its **history**: the graph of all its commits and branches, with HEAD on the default branch;
- its **files**, those of the last commit of the branch chosen in the list; a click on a file shows it, read-only.

The window stays open alongside and is read again after each command. It shows what the workstations sent with `git push`, nothing else: a local commit appears there only once sent. Compared with the workstation's history, it shows the role of `origin/main`: the workstation's branch that tracks the forge only moves with `git fetch` or `git pull`, even when a classmate has already sent their work. A project still empty says so: the first `git push` will send a branch there.

![The remote repository, on the forge](../assets/screens/smagx-depot-distant.png)

*Screenshot: the recipe book on the forge, with the branch Bob just sent.*

### Issues, pull requests and protected branches

The same window carries the shared work, in three other tabs. You act there with the account of the workstation shown; by two, each sees what the other does.

![A project's issues](../assets/screens/smagx-issues.png)

![A pull request to review](../assets/screens/smagx-pull-request.png)

*Screenshots: a colleague's issues and pull request, on the documentation's recipe book.*

- **Issues**: opening, commenting, closing and reopening an issue, giving it labels, a milestone and assignees.
- **Pull requests** (**Merge requests** on GitLab): proposing a branch already pushed, reading its commits and changes, commenting, **approving** or **requesting changes**, then merging. You cannot approve your own pull request. Once merged, the branch is deleted in one click.
- **Settings**: the **protected branches**, the labels and the milestones.

![A project's settings](../assets/screens/smagx-reglages.png)

**Closing an issue with a merge.** `Closes #2` (or `Fixes`, `Resolves`) in a pull request's description, or in a commit message, closes issue 2 when the pull request enters the default branch. A plain `#2` makes a reference and closes nothing.

**Protecting a branch.** Nobody pushes straight to a protected branch: `git push` is refused (`GH006: Protected branch update failed` on GitHub). You enter it through a pull request, with the number of approvals required.

GitLab and GitHub keep their differences:

| | GitHub | GitLab |
|---|---|---|
| The word | pull request, `#3` | merge request, `!3` |
| The numbers | shared by issues and pull requests | separate |
| The merge | merge commit, squash or rebase | merge commit or squash |

SMAG-X simulates neither roles and their permissions (any account may act on any project), nor the protection GitLab sets on `main` by itself, nor discussions, Actions, wikis and project boards. On GitHub, labels and milestones are created in the Issues tab, not in the settings.

**Deleting a branch of the forge.** `git push origin --delete menu` (or `git push origin :menu`) deletes it on the forge, with its tracking branch `origin/menu`; the local branch stays. At the classmates' stations, `origin/menu` is still shown until `git fetch --prune`; a local branch that followed it is then marked `gone` by `git branch -vv`. The project's default branch cannot be deleted (`remote rejected`).

**Forcing a push.** `git push --force` replaces the forge's branch with yours, even if a classmate pushed in the meantime: their work disappears from the branch. `git push --force-with-lease` only forces if the forge is still where `origin/…` shows it; otherwise it refuses (`stale info`), and you must first `git fetch` to see what arrived.

**A message without quotes.** In `git commit -m Contact page draft`, the message is `Contact`; Git takes `page` and `draft` for files and refuses (`pathspec 'page' did not match any file(s) known to git`). A message of several words goes in quotes.

**Deleting a tracked branch.** `git branch -d` refuses to delete a branch whose commits would be lost (`error: the branch '…' is not fully merged`); `git branch -D` deletes it anyway. A tracked branch, sent with `git push -u`, is not compared with HEAD but with its remote branch (`origin/…`), as in the real Git:

- a branch sent to the forge but not merged is deleted, with a warning (`deleting branch '…' that has been merged to 'refs/remotes/origin/…', but not yet merged to HEAD`): its commits stay on the forge;
- a branch merged into the current branch, but whose last commits were not sent, is refused (`not deleting branch '…' that is not yet merged to 'refs/remotes/origin/…', even though it is merged to HEAD`): `git push` first, or `-D`.

## Several workstations

**Add a workstation** creates the workstation of another learner in the room, with their own identity: it shares the same forge. Each workstation has its tab, its terminal, its files, its keys and its account on the forge: this way you play two learners working on the same project, on a single computer.

![Two workstations on the same forge](../assets/screens/smagx-postes.png)

*Screenshot: Bob's workstation cloned Alice's project and sent its own branch.*

**New session** resets every workstation, and the forges too, unless they are served to a classmate (they are then theirs as well).

## Pair work, on two computers

**Pair work…** links two SMAG-X of the room, on the same network: one **serves its forge**, the other **joins** it. Each keeps its workstations; the forge is shared.

- **Serve my forge**: **Start the server** shows the computer's address and a six-digit **code**, drawn at random, to give to the classmate. The server listens on port **7878** (another free port if it is taken). If Windows asks for network access, allow private networks. Keep SMAG-X open.
- **Join a classmate**: type their address and code, then **Connect**. Your workstations then use their forge; **Back to my forge** returns them to yours.

A wrong code is refused like an unknown key (`Permission denied (publickey)`); a stopped server answers `Connection refused`; a computer that does not answer at all (wrong address, computer turned off) gives `Connection timed out`, after 10 seconds.

Pair work is for two, and the server protects itself from the other computers in the room:

- the first computer that gives the right code becomes the only one accepted. **Release (accept another computer)** accepts another one, for instance if the classmate changes computer;
- a computer that gives five wrong codes is refused until the server stops. On the serving side, SMAG-X shows its address, as it does for a computer that has the right code while a classmate is already connected;
- the server only answers addresses of the local network (private or link-local), and closes a request that is too long (over 16 MB) or too slow (over 30 seconds);
- what it receives is checked the way Git does: an altered object, a badly named branch, a branch pointing to an incomplete commit or a tree with more than 4,096 nested folders are refused, without closing SMAG-X.

The exchanges are not encrypted, neither the code nor the files: a classmate who captures the room's traffic (with Wireshark, for instance) reads them. Pair work is for the classroom, not for the Internet. It is also a good opportunity to compare with SSH, which encrypts everything.

During an **exam played alone**, pair work is closed: a classmate's forge would give their work away. See [Exam mode](scenarios.md#exam-mode).

![The Pair work window](../assets/screens/smagx-travail-a-deux.png)

During pair work, the header shows a chip: **Server on** for the one who serves, **Connected** for the one who joined. On hover, it gives the addresses, the code and the connected classmates; a click reopens **Pair work…**. The main address is the one of the network card that has a gateway; the others (virtual cards, VPN) are offered below, if the first one does not answer.

![The Server on chip](../assets/screens/smagx-serveur-actif.png)

## Scenarios

**Scenarios…** opens the path: fifteen scenarios of increasing difficulty, twelve alone then three by two, checked on request, an eight-step path towards the [GitHub Foundations certification](scenarios.md#preparing-for-the-github-foundations-certification), and the lab or exam subjects handed out by the trainer. See [Scenarios and exams](scenarios.md).

## Faithful to real Git

SMAG-X's engine is not written "from memory": command scenarios are replayed on the **real Git 2.56.1** and their output is frozen in the tests (`SMAG-X.Tests/Fidelity`). For each command, SMAG-X must give the same output, character for character, colours included, the same exit code and the same commit identifiers (SHA-1), identity and dates being fixed.

| Real system | What is compared | Tool |
|---|---|---|
| Git 2.56.1 | 24 scenarios, 1631 commands: repository, branches, branches deleted from the forge and forced pushes, undoing, errors and typos, detached HEAD, merges and conflicts, folders, pair work on a remote repository, renames, differences (`diff`, `show`, `log -p`), tags, `revert` and `reflog`, `stash`, `rebase` and `cherry-pick`, the `log --graph` graph and deleting tracked branches, options accepted or refused, a file's history and `git reset` refusals, tracking a branch, changing branch during a merge, `git log` filters and formats, `.gitignore` and `check-ignore`, renamed files in a merge | `tools/SmagxGitCheck` |
| OpenSSH 10.3 (`ssh-keygen`, `ssh`) | the questions and messages, a key's fingerprint and drawing, reading real OpenSSH private keys | measurements frozen in `SMAG-X.Tests/Fidelity/ssh` |
| bash and GNU coreutils 9.7 | 98 workstation commands, 47 of them `cp` and `mv`, and the `echo` redirections: messages, options, exit codes and resulting files | `tools/SmagxShellCheck` |

Differences (`git diff`, `git show`, `git log -p`) follow the real Git's algorithm, with its indent heuristic: same hunks, same context lines, same function name after `@@`.

SMAG-X never runs the real Git: it only serves to check the engine, during development.
