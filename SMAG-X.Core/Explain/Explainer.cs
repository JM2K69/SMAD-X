using SMAGX.Git;
using SMAGX.Machine;

namespace SMAGX.Explain;

/// <summary>
/// Ce que vient de faire une commande, expliqué en français (ou en anglais) à côté de la sortie de Git, qui reste en
/// anglais : la zone touchée, ce qui a bougé, et pour une erreur courante, ce qu'il faut faire.
/// </summary>
public static partial class Explainer
{
    /// <summary>L'explication, ou null pour une commande du shell qui n'en demande pas (cd, ls…).</summary>
    public static string? Explain(Workstation ws, string line, CommandResult result, string culture)
    {
        string T(string fr, string en) => culture.StartsWith("fr") ? fr : en;
        // « a && b » : ce que vient de faire la dernière commande lancée
        if (result.Last is { } last) return Explain(ws, last.Line, last.Result, culture);
        if (result.Err.StartsWith("SMAG-X"))
            return T("SMAG-X ne sait pas faire cela : il le dit plutôt que de faire autre chose. Sur un vrai poste, cette commande marcherait.",
                "SMAG-X cannot do this: it says so rather than doing something else. On a real workstation, this command would work.");
        List<string> words;
        try { words = Shell.Tokenize(line); }
        catch (FormatException) { return T("Un guillemet n'est pas refermé : la commande n'a pas été lancée.", "A quote is not closed: the command did not run."); }
        if (words.Count == 0) return null;
        if (words[0] is "ssh-keygen" or "ssh") return ExplainSsh(words, result, T);
        if (words[0] == "mkdir" && result.ExitCode == 0 && ws.FindRepository(ws.Cwd) is not null)
            return T("Le dossier est créé. Git ne suit pas les dossiers vides : il n'apparaîtra dans git status (et dans un commit) qu'avec un fichier dedans.",
                "The folder is created. Git does not track empty folders: it will only show in git status (and in a commit) with a file inside.");
        if (words[0] is "cp" or "mv") return ExplainCopy(ws, words[0], result, T);
        if (words[0] != "git")
            return result.ExitCode == 127
                ? T($"« {words[0]} » n'est pas une commande de ce terminal. Les commandes de Git commencent par « git ».", $"\"{words[0]}\" is not a command of this terminal. Git commands start with \"git\".")
                : null;

        var err = result.Err;
        var output = result.Out + err;
        // La commande vient après les options de git lui-même (« git -C dossier log ») ; ses arguments, sous leur forme courte
        var at = 1;
        while (at < words.Count && words[at].StartsWith('-')) at += words[at] is "-C" or "-c" ? 2 : 1;
        var command = words.ElementAtOrDefault(at) ?? "";
        var args = GitCli.CleanArguments(command, words.Skip(at + 1).ToList());
        var repo = ws.FindRepository(ws.Cwd);

        // Les erreurs courantes, quelle que soit la commande
        if (result.ExitCode != 0 && OptionProblem(err, args, T) is { } option) return option;
        if (err.Contains("not a git repository"))
            return T("Il n'y a pas de dépôt Git dans ce dossier ni au-dessus. Créez-en un avec « git init », ou placez-vous dans un dépôt avec « cd ».",
                "There is no Git repository in this folder or above. Create one with \"git init\", or move into a repository with \"cd\".");
        if (err.Contains("is not a git command"))
            return T("Cette commande n'existe pas : vérifiez l'orthographe. Git propose la commande la plus proche.",
                "This command does not exist: check the spelling. Git suggests the closest one.");
        if (err.Contains("Author identity unknown"))
        {
            var name = ws.FullName ?? T("Prénom Nom", "First Last");
            var email = ws.Email ?? T("adresse", "address");
            return T($"Git ne sait pas qui vous êtes : chaque commit porte un nom et une adresse. Présentez-vous une fois pour toutes, pour tous vos dépôts :\ngit config --global user.name \"{name}\"\ngit config --global user.email {email}",
                $"Git does not know who you are: every commit carries a name and an email. Introduce yourself once and for all, for all your repositories:\ngit config --global user.name \"{name}\"\ngit config --global user.email {email}");
        }
        if (ConnectionProblem(err, T) is { } connection) return connection;
        if (command is "diff" or "show" or "tag" or "reflog" or "revert" or "cherry-pick" or "rebase" or "stash")
            return ExplainHistory(command, args, result, T);
        if (command == "commit" && (err.Contains("did not match any file") || err.Contains("with -a does not make sense")))
            return T("Git prend les mots en trop pour des noms de fichiers. Un message de plusieurs mots se met entre guillemets : git commit -m \"Mon message\". Rien n'a été validé.",
                "Git takes the extra words for file names. A message of several words goes in quotes: git commit -m \"My message\". Nothing was committed.");
        if (err.Contains("did not match any file"))
            return T("Aucun fichier ne correspond à ce nom : vérifiez-le avec « ls » ou « git status ».",
                "No file matches this name: check it with \"ls\" or \"git status\".");
        if (err.Contains("fatal: cannot switch branch while"))
            return T("Une opération est en cours (fusion, cherry-pick, revert ou rebase) : « git switch » refuse de changer de branche, pour ne pas la perdre. « git status » dit laquelle : terminez-la, ou annulez-la avec son « --abort ». « git checkout », plus ancien, aurait accepté en l'abandonnant.",
                "An operation is in progress (merge, cherry-pick, revert or rebase): \"git switch\" refuses to change branch, so as not to lose it. \"git status\" says which one: finish it, or cancel it with its \"--abort\". \"git checkout\", which is older, would have accepted and dropped it.");
        if (err.Contains("would be overwritten by checkout") || err.Contains("would be overwritten by merge"))
            return T("Git refuse : des modifications non validées seraient écrasées. Validez-les avec « git commit », ou annulez-les avec « git restore ».",
                "Git refuses: uncommitted changes would be overwritten. Commit them with \"git commit\", or discard them with \"git restore\".");
        if (err.Contains("you have unmerged files") || err.Contains("you need to resolve your current index first"))
            return T("Une fusion attend : des fichiers sont encore en conflit. Corrigez-les, retirez les marqueurs <<<<<<<, ======= et >>>>>>>, puis « git add » et « git commit ».",
                "A merge is waiting: files are still in conflict. Fix them, remove the <<<<<<<, ======= and >>>>>>> markers, then \"git add\" and \"git commit\".");

        if (err.Contains("You have not concluded your"))
            return T("Les conflits sont réglés, mais l'opération n'est pas terminée : « git commit » la conclut, son « --abort » l'annule. Ensuite seulement, vous pourrez fusionner.",
                "The conflicts are solved, but the operation is not finished: \"git commit\" concludes it, its \"--abort\" cancels it. Only then can you merge.");

        if (command == "reset" && repo is { Head: null } && err.Contains("unknown revision"))
            return T("Il n'y a encore aucun commit, donc rien à désigner par ce nom. Pour retirer un fichier de l'index : « git reset » seul, ou « git reset fichier ».",
                "There is no commit yet, so this name points to nothing. To take a file out of the index: \"git reset\" alone, or \"git reset file\".");
        if (command is "reset" or "log" && (err.Contains("unknown revision") || err.Contains("Failed to resolve") || err.Contains("bad revision")))
            return T("Git ne trouve ni commit ni fichier de ce nom : rien n'a changé. « git log --oneline » montre vos commits ; HEAD~1 est le précédent, et HEAD~5 n'existe que s'il y en a au moins six.",
                "Git finds no commit and no file with this name: nothing changed. \"git log --oneline\" shows your commits; HEAD~1 is the previous one, and HEAD~5 only exists if there are at least six.");
        if (err.Contains("both revision and filename"))
            return T("Ce nom est à la fois celui d'une branche (ou d'un commit) et celui d'un fichier. Placez « -- » avant le fichier, ou après la branche.",
                "This name is both a branch (or a commit) and a file. Put \"--\" before the file, or after the branch.");

        switch (command)
        {
            case "init":
                if (result.ExitCode != 0) return null;
                var branch = repo?.CurrentBranch ?? "main";
                return output.Contains("Reinitialized")
                    ? T("Ce dossier était déjà un dépôt : rien n'a changé.", "This folder already was a repository: nothing changed.")
                    : T($"Un dépôt est créé : le dossier caché .git gardera tout l'historique. HEAD désigne déjà la branche « {branch} », d'où « ({branch}) » dans l'invite, mais elle n'a encore aucun commit : « git branch » ne l'affichera qu'après le premier. Rien n'est encore suivi : « git add » choisit les fichiers.",
                        $"A repository is created: the hidden .git folder will keep the whole history. HEAD already points to branch \"{branch}\", hence \"({branch})\" in the prompt, but it has no commit yet: \"git branch\" only lists it after the first one. Nothing is tracked yet: \"git add\" picks the files.")
                      + (output.Contains("Using 'master'") ? T(" Git suggère de choisir le nom de la branche par défaut (souvent « main ») avec git config --global init.defaultBranch.", " Git suggests choosing the default branch name (often \"main\") with git config --global init.defaultBranch.") : "");
            case "config":
                var settings = args.Where(a => !a.StartsWith('-')).ToList();
                // « git config set nom valeur » enregistre ; get, unset et list, non
                if (settings.FirstOrDefault() == "set") settings.RemoveAt(0);
                else if (settings.FirstOrDefault() is "get" or "unset" or "list" || args.Any(a => a is "--get" or "--unset" or "--list" or "-l")) return null;
                if (result.ExitCode != 0 || settings.Count < 2) return null;
                return T($"Réglage enregistré : {settings[0]} vaut « {settings[1]} »{(args.Contains("--global") ? ", pour tous vos dépôts (--global)" : ", pour ce dépôt")}.",
                    $"Setting saved: {settings[0]} is \"{settings[1]}\"{(args.Contains("--global") ? ", for all your repositories (--global)" : ", for this repository")}.");
            case "status":
                if (result.ExitCode != 0) return null;
                return T("« git status » compare les trois zones : le répertoire de travail, l'index et le dernier commit. En vert, ce qui partira dans le prochain commit ; en rouge, ce qui n'y partira pas (encore).",
                    "\"git status\" compares the three areas: the working directory, the index and the last commit. In green, what goes into the next commit; in red, what does not (yet).");
            case "add":
                if (result.ExitCode != 0)
                    return output.Contains("ignored by one of your .gitignore")
                        ? T("Ce fichier est ignoré par .gitignore : Git ne le suivra pas, sauf avec « git add -f ».", "This file is ignored by .gitignore: Git will not track it, unless with \"git add -f\".")
                        : null;
                if (err.Contains("Nothing specified"))
                    return T("Rien n'est ajouté : dites quels fichiers, par exemple « git add a.txt », ou « git add . » pour tout le dossier.",
                        "Nothing is added: say which files, for example \"git add a.txt\", or \"git add .\" for the whole folder.");
                return T("Les fichiers passent dans l'index (la zone de préparation) : c'est cette version qui partira dans le prochain commit. Une modification faite après devra être ajoutée de nouveau.",
                    "The files go into the index (the staging area): this version goes into the next commit. A change made afterwards must be added again.");
            case "check-ignore":
                if (result.ExitCode > 1) return null;
                if (result.ExitCode == 1)
                    return T("Aucune règle n'ignore ce fichier, ou il est déjà suivi : .gitignore ne vaut que pour les fichiers que Git ne suit pas encore. « git rm --cached fichier » cesse de le suivre.",
                        "No rule ignores this file, or it is already tracked: .gitignore only applies to files Git does not track yet. \"git rm --cached file\" stops tracking it.");
                return args.Contains("-v")
                    ? T("Pour chaque fichier, la règle qui décide : le .gitignore, le numéro de ligne, le motif. Une règle qui commence par « ! » garde le fichier au lieu de l'ignorer. La dernière ligne qui convient l'emporte.",
                        "For each file, the rule that decides: the .gitignore, the line number, the pattern. A rule starting with \"!\" keeps the file instead of ignoring it. The last matching line wins.")
                    : T("Ces fichiers sont ignorés par un .gitignore. « git check-ignore -v » dit par quelle ligne.", "These files are ignored by a .gitignore. \"git check-ignore -v\" tells by which line.");
            case "commit":
                if (result.ExitCode == 0 && repo?.Head is { } head)
                {
                    var commit = repo.GetCommit(head);
                    var where = repo.CurrentBranch is { } b ? T($"la branche « {b} » avance sur lui", $"branch \"{b}\" moves forward onto it") : T("HEAD est détachée : aucune branche ne le retient", "HEAD is detached: no branch keeps it");
                    return commit.Parents.Count == 0
                        ? T($"Premier commit : une photo de l'index, à votre nom, datée, avec son message. Son identifiant est {head.Short} ; {where}.",
                            $"First commit: a snapshot of the index, under your name, dated, with its message. Its identifier is {head.Short}; {where}.")
                        : commit.Parents.Count > 1
                            ? T($"La fusion est terminée : le commit {head.Short} a deux parents, les deux branches réunies.", $"The merge is done: commit {head.Short} has two parents, both branches joined.")
                            : T($"Nouveau commit {head.Short} : une photo de l'index, rattachée au commit précédent ; {where}.", $"New commit {head.Short}: a snapshot of the index, attached to the previous commit; {where}.");
                }
                if (output.Contains("nothing to commit") || output.Contains("no changes added") || output.Contains("nothing added"))
                    return T("Rien à valider : l'index est identique au dernier commit. Choisissez d'abord les modifications avec « git add » (ou « git commit -a » pour les fichiers déjà suivis).",
                        "Nothing to commit: the index matches the last commit. First pick the changes with \"git add\" (or \"git commit -a\" for files already tracked).");
                return null;
            case "log":
                if (err.Contains("does not have any commits yet"))
                    return T("Il n'y a encore aucun commit à montrer : « git add » puis « git commit » créent le premier.",
                        "There is no commit to show yet: \"git add\" then \"git commit\" create the first one.");
                if (err.Contains("Invalid regular expression") || err.Contains("Unmatched "))
                    return T("Ce que cherchent --author et --grep est un motif : « [ », « * », « . », « \\( » y ont un sens. Avec -F, le texte est cherché tel quel.",
                        "What --author and --grep look for is a pattern: \"[\", \"*\", \".\", \"\\(\" have a meaning in it. With -F, the text is searched as it is.");
                if (err.Contains("invalid --pretty format"))
                    return T("Ce format n'existe pas. Les formats tout prêts : oneline, short, medium, full, fuller ; ou un modèle à vous, par exemple « git log --format=\"%h %an %s\" ».",
                        "This format does not exist. The ready-made formats: oneline, short, medium, full, fuller; or a template of your own, for example: git log --format=\"%h %an %s\".");
                if (result.ExitCode != 0) return null;
                if (args.TakeWhile(a => a != "--").Any(a => a is "--author" or "--grep" or "--merges" or "--no-merges"))
                    return result.Out.Length == 0
                        ? T("Aucun commit ne correspond à ce filtre. Les majuscules comptent : « -i » les ignore.", "No commit matches this filter. Upper case matters: \"-i\" ignores it.")
                        : T("« git log » ne montre que les commits choisis : --author cherche dans le nom et l'adresse de l'auteur, --grep dans le message, --merges ne garde que les fusions et --no-merges les retire. Les autres commits existent toujours.",
                            "\"git log\" only shows the chosen commits: --author searches the author's name and email, --grep the message, --merges only keeps merges and --no-merges removes them. The other commits still exist.");
                if (args.Contains("--format") || args.Any(a => a.StartsWith("--pretty=") && a.Contains('%')))
                    return T("Le modèle remplace l'affichage habituel : %h est l'identifiant court, %an l'auteur, %ar l'ancienneté, %s le sujet, %d les branches et étiquettes.",
                        "The template replaces the usual display: %h is the short identifier, %an the author, %ar the age, %s the subject, %d the branches and tags.");
                if (args.Contains("--reverse"))
                    return T("« git log --reverse » montre les mêmes commits dans l'ordre où ils ont été faits, du plus ancien au plus récent.",
                        "\"git log --reverse\" shows the same commits in the order they were made, from oldest to newest.");
                if (args.SkipWhile(a => a != "--").Count() > 1)
                    return result.Out.Length == 0
                        ? T("Aucun commit n'a touché ce chemin : vérifiez son nom.", "No commit touched this path: check its name.")
                        : T("« git log -- fichier » ne garde que les commits qui ont changé ce fichier, du plus récent au plus ancien. « -p » montre ce que chacun a changé.",
                            "\"git log -- file\" only keeps the commits that changed this file, from newest to oldest. \"-p\" shows what each one changed.");
                if (args.Contains("--graph"))
                    return T("« git log --graph » dessine les branches à gauche des commits : une colonne par branche, « |\\ » là où une fusion réunit deux branches, « |/ » là où une branche en rejoint une autre. Un commit vient toujours après ses enfants.",
                        "\"git log --graph\" draws the branches to the left of the commits: one column per branch, \"|\\\" where a merge joins two branches, \"|/\" where a branch joins another. A commit always comes after its children.");
                return T("« git log » liste les commits du plus récent au plus ancien : identifiant, auteur, date et message. « (HEAD -> main) » montre où vous êtes.",
                    "\"git log\" lists commits from newest to oldest: identifier, author, date and message. \"(HEAD -> main)\" shows where you are.");
            case "branch":
                if (result.ExitCode != 0 && output.Contains("even though it is merged to HEAD"))
                    return T("Cette branche suit une branche de la forge, et ses derniers commits n'y ont pas été envoyés : Git compare une branche suivie à sa branche distante, pas à HEAD. Envoyez-les avec « git push », ou forcez avec -D.",
                        "This branch tracks a branch on the forge, and its last commits were not sent there: Git compares a tracked branch with its remote branch, not with HEAD. Send them with \"git push\", or force with -D.");
                if (err.Contains("the requested upstream branch"))
                    return T("Cette branche n'existe pas sur la forge, ou votre poste ne la connaît pas encore : « git fetch » met à jour les origin/…, « git push -u origin nom » la publie et la suit.",
                        "This branch does not exist on the forge, or your workstation does not know it yet: \"git fetch\" updates the origin/…, \"git push -u origin name\" publishes and tracks it.");
                if (err.Contains("has no upstream information"))
                    return T("Cette branche ne suivait déjà aucune branche : rien n'a changé.", "This branch was already tracking no branch: nothing changed.");
                if (err.Contains("is not a branch"))
                    return T("On ne suit qu'une branche (origin/main, main…), pas un commit : rien n'a été fait.", "Only a branch can be tracked (origin/main, main…), not a commit: nothing was done.");
                if (result.ExitCode != 0)
                    return output.Contains("not fully merged")
                        ? T("Cette branche a des commits qui ne sont dans aucune autre : la supprimer les perdrait. Fusionnez-la d'abord, ou forcez avec -D si vous êtes sûr.",
                            "This branch has commits found nowhere else: deleting it would lose them. Merge it first, or force with -D if you are sure.")
                        : null;
                if (output.Contains("but not yet merged to HEAD"))
                    return T("La branche est supprimée sans avoir été fusionnée ici : Git l'a comparée à sa branche distante, qui a déjà ses commits. Ils restent sur la forge (origin/…), mais pas dans votre branche.",
                        "The branch is deleted without having been merged here: Git compared it with its remote branch, which already has its commits. They stay on the forge (origin/…), but not in your branch.");
                if (err.Contains("as its own upstream"))
                    return T("Une branche ne peut pas se suivre elle-même : rien n'a changé.", "A branch cannot track itself: nothing changed.");
                if (args.Contains("-u"))
                    return Follows(output, T);
                if (args.Contains("--unset-upstream"))
                    return T("La branche ne suit plus aucune branche : « git push » et « git pull » demanderont où aller, et « git status » ne comparera plus. Les commits ne changent pas.",
                        "The branch no longer tracks any branch: \"git push\" and \"git pull\" will ask where to go, and \"git status\" will no longer compare. Commits do not change.");
                if (args.Any(a => a is "-m" or "-M"))
                    return T("La branche change de nom, sur ce poste seulement : ses commits et la branche qu'elle suit restent les mêmes. Sur la forge, l'ancien nom demeure : poussez le nouveau, puis supprimez l'ancien (git push origin --delete ancien).",
                        "The branch changes its name, on this workstation only: its commits and the branch it tracks stay the same. On the forge, the old name remains: push the new one, then delete the old one (git push origin --delete old).");
                if (args.Any(a => a is "-d" or "-D"))
                    return T("La branche est supprimée : seule l'étiquette disparaît, les commits fusionnés restent dans l'historique.", "The branch is deleted: only the label goes, merged commits stay in the history.");
                if (args.Any(a => !a.StartsWith('-')))
                    return (args.Count(a => !a.StartsWith('-')) > 1
                               ? T("Une branche est créée : une simple étiquette posée sur le commit indiqué. Vous n'êtes pas dessus : « git switch » vous y emmène.",
                                   "A branch is created: just a label on the given commit. You are not on it: \"git switch\" takes you there.")
                               : T("Une branche est créée : une simple étiquette posée sur le commit actuel. Vous n'êtes pas dessus : « git switch » vous y emmène.",
                                   "A branch is created: just a label on the current commit. You are not on it: \"git switch\" takes you there."))
                           + (output.Contains("set up to track") ? " " + Follows(output, T) : "");
                return T("La branche marquée d'une étoile est celle où vous êtes (HEAD).", "The branch marked with a star is the one you are on (HEAD).");
            case "switch" or "checkout":
                if (result.ExitCode != 0) return null;
                if (err.Contains("warning: cancelling a"))
                    return T("Attention : « git checkout » a changé de branche en abandonnant le cherry-pick ou le revert en cours. Les modifications déjà préparées vous suivent. « git switch » aurait refusé.",
                        "Careful: \"git checkout\" changed branch and dropped the cherry-pick or revert in progress. The changes already staged follow you. \"git switch\" would have refused.");
                if (err.Contains("you are leaving"))
                    return T("Attention : des commits faits en HEAD détachée ne sont plus retenus par aucune branche. Notez leur identifiant : « git branch nom identifiant » les sauverait.",
                        "Careful: commits made on a detached HEAD are no longer kept by any branch. Note their identifier: \"git branch name identifier\" would save them.");
                if (repo?.HeadRef is null)
                    return T("HEAD détachée : vous êtes sur un commit, pas sur une branche. Pour garder des commits faits ici, créez une branche avec « git switch -c nom ».",
                        "Detached HEAD: you are on a commit, not on a branch. To keep commits made here, create a branch with \"git switch -c name\".");
                if (err.Contains("Switched to a new branch"))
                    return T($"La branche « {repo.CurrentBranch} » est créée, et vous êtes dessus.", $"Branch \"{repo.CurrentBranch}\" is created, and you are on it.")
                           + (output.Contains("set up to track") ? " " + Follows(output, T) : "");
                if (err.Contains("Switched to branch"))
                    return T($"Vous êtes sur « {repo.CurrentBranch} » : HEAD la désigne, et vos fichiers ont pris la version de son dernier commit.",
                        $"You are on \"{repo.CurrentBranch}\": HEAD points to it, and your files took the version of its last commit.");
                return null;
            case "merge":
                if (FileConflictText(output, T) is { } reason) return reason;
                if (output.Contains("CONFLICT"))
                    return T("Conflit : les deux branches ont modifié les mêmes lignes. Ouvrez le fichier et remplacez le bloc, de <<<<<<< à >>>>>>>, par le contenu voulu : l'une des deux versions, ou une nouvelle qui les réunit. Retirez les marqueurs, puis « git add » et « git commit ». « git merge --abort » annule tout.",
                        "Conflict: both branches changed the same lines. Open the file and replace the block, from <<<<<<< to >>>>>>>, with the wanted content: one of the two versions, or a new one joining them. Remove the markers, then \"git add\" and \"git commit\". \"git merge --abort\" cancels everything.");
                if (output.Contains("Fast-forward"))
                    return T("Avance rapide : votre branche n'avait pas bougé, Git déplace simplement son étiquette jusqu'au dernier commit de l'autre. Pas de commit de fusion.",
                        "Fast-forward: your branch had not moved, Git simply moves its label up to the other one's last commit. No merge commit.");
                if (output.Contains("Merge made"))
                    return T("Les deux branches avaient avancé : Git crée un commit de fusion, qui a deux parents.", "Both branches had moved on: Git creates a merge commit, with two parents.");
                if (output.Contains("Already up to date"))
                    return T("Rien à fusionner : ces commits sont déjà dans votre branche.", "Nothing to merge: these commits are already in your branch.");
                if (args.Contains("--abort") && result.ExitCode == 0)
                    return T("La fusion est annulée : le dépôt et vos fichiers reviennent à leur état d'avant.", "The merge is aborted: the repository and your files are back to how they were.");
                return null;
            case "restore":
                if (result.ExitCode != 0) return null;
                var staged = args.Contains("--staged") || args.Contains("-S");
                var files = args.Contains("--worktree") || args.Contains("-W");
                if (args.Any(a => a is "--source" or "-s" || a.StartsWith("--source=")))
                    return staged && !files
                        ? T("L'index prend la version du commit indiqué ; vos fichiers ne changent pas.", "The index takes the version of the given commit; your files do not change.")
                        : T("Le fichier prend la version du commit indiqué : ce qu'il contenait de non validé est perdu. Votre branche ne bouge pas : « git status » montre la différence avec le dernier commit.",
                            "The file takes the version of the given commit: what it held uncommitted is lost. Your branch does not move: \"git status\" shows the difference with the last commit.");
                if (staged && files)
                    return T("Le fichier reprend la version du dernier commit, dans l'index et dans vos fichiers : ses modifications, même ajoutées, sont perdues.",
                        "The file goes back to the last commit's version, in the index and in your files: its changes, even the added ones, are lost.");
                return staged
                    ? T("Le fichier sort de l'index : il ne partira pas dans le prochain commit, mais sa modification reste dans vos fichiers.",
                        "The file leaves the index: it will not go into the next commit, but its change stays in your files.")
                    : T("Le fichier reprend la version de l'index : vos modifications non ajoutées sont perdues.", "The file goes back to the index version: your unadded changes are lost.");
            case "reset":
                if (err.Contains("reset with paths"))
                    return T("« --hard » et « --soft » portent sur tout le dépôt, pas sur un fichier : rien n'a changé. Pour un seul fichier, « git restore fichier » annule ses modifications, et « git reset fichier » le retire de l'index.",
                        "\"--hard\" and \"--soft\" act on the whole repository, not on one file: nothing changed. For a single file, \"git restore file\" discards its changes, and \"git reset file\" takes it out of the index.");
                if (result.ExitCode != 0) return null;
                if (args.Contains("--hard"))
                    return T("La branche se place sur ce commit, et l'index comme vos fichiers reprennent son contenu : les modifications non validées sont perdues.",
                        "The branch moves to this commit, and the index and your files take its content: uncommitted changes are lost.");
                if (args.Contains("--soft"))
                    return T("Seule la branche se déplace : l'index et vos fichiers ne changent pas, prêts pour un nouveau commit.", "Only the branch moves: the index and your files do not change, ready for a new commit.");
                return T("L'index reprend le contenu du commit visé ; vos fichiers ne changent pas : les modifications sont toujours là, à ajouter de nouveau.",
                    "The index takes the content of the target commit; your files do not change: the changes are still there, to add again.");
            case "rm":
                if (result.ExitCode != 0)
                    return output.Contains("local modifications") || output.Contains("changes staged")
                        ? T("Git refuse de supprimer un fichier modifié : ses modifications seraient perdues. « --cached » le garde sur le disque, « -f » force.",
                            "Git refuses to delete a changed file: its changes would be lost. \"--cached\" keeps it on disk, \"-f\" forces.")
                        : null;
                return args.Contains("--cached")
                    ? T("Le fichier n'est plus suivi : il reste sur le disque, mais sa suppression partira dans le prochain commit. Ajoutez-le à .gitignore pour que Git l'ignore.",
                        "The file is no longer tracked: it stays on disk, but its removal goes into the next commit. Add it to .gitignore so that Git ignores it.")
                    : T("Le fichier est supprimé de vos fichiers et de l'index : sa suppression partira dans le prochain commit.", "The file is removed from your files and the index: its removal goes into the next commit.");
            case "clone":
                if (result.ExitCode != 0) return null;
                return FirstVisit(err, T) + (err.Contains("empty repository")
                    ? T("Le projet de la forge est vide : le dossier est prêt, « origin » désigne la forge. Faites un premier commit, « git push » le publiera.",
                        "The forge project is empty: the folder is ready, \"origin\" points to the forge. Make a first commit, \"git push\" will publish it.")
                    : T("Le projet de la forge est copié sur le poste, avec tout son historique. « origin » désigne la forge, et votre branche suit la sienne (origin/…).",
                        "The forge project is copied to the workstation, with its whole history. \"origin\" points to the forge, and your branch follows its own (origin/…)."));
            case "push":
                if (err.Contains("does not match\nthe name of your current branch"))
                    return T("Votre branche suit une branche d'un autre nom sur la forge : Git ne devine pas laquelle vous visez, et rien n'est envoyé. « git push origin HEAD » envoie vers une branche du même nom que la vôtre ; l'autre commande proposée envoie vers la branche suivie.",
                        "Your branch tracks a branch with another name on the forge: Git does not guess which one you mean, and nothing is sent. \"git push origin HEAD\" sends to a branch with the same name as yours; the other suggested command sends to the tracked branch.");
                if (err.Contains("(stale info)"))
                    return T("Refusé, et c'est le but de --force-with-lease : la forge a changé depuis votre dernier « git fetch ». Forcer effacerait le travail d'un camarade. Faites « git fetch », regardez ce qui est arrivé (git log origin/…), puis décidez.",
                        "Rejected, and that is the point of --force-with-lease: the forge changed since your last \"git fetch\". Forcing would erase a classmate's work. Run \"git fetch\", look at what arrived (git log origin/…), then decide.");
                if (err.Contains("GH006") || err.Contains("protected branch"))
                    return T("Refusé : cette branche est protégée sur la forge. Personne n'y pousse directement : poussez une branche à vous (git switch -c …), puis ouvrez une pull request sur la forge (« Voir le dépôt… »).",
                        "Rejected: this branch is protected on the forge. Nobody pushes to it directly: push a branch of your own (git switch -c …), then open a pull request on the forge (\"View repository…\").");
                if (err.Contains("deletion of the current branch prohibited"))
                    return T("Refusé : c'est la branche par défaut du projet, celle que reçoit un « git clone ». La forge la protège.",
                        "Rejected: this is the project's default branch, the one a \"git clone\" gets. The forge protects it.");
                if (err.Contains("remote ref does not exist"))
                    return T("Cette branche n'est pas sur la forge : elle n'a jamais été poussée, ou elle est déjà supprimée. « git fetch --prune » retire les origin/… qui n'existent plus.",
                        "This branch is not on the forge: it was never pushed, or it is already deleted. \"git fetch --prune\" removes the origin/… that no longer exist.");
                if (err.Contains("(fetch first)"))
                    return T("Refusé : la forge a des commits que vous n'avez pas (un camarade a poussé avant vous). Récupérez-les avec « git pull », puis poussez de nouveau.",
                        "Rejected: the forge has commits you do not have (a classmate pushed before you). Get them with \"git pull\", then push again.");
                if (err.Contains("non-fast-forward"))
                    return T("Refusé : votre branche est en retard sur celle de la forge. « git pull » réunit les deux historiques, puis « git push ».",
                        "Rejected: your branch is behind the forge's one. \"git pull\" joins both histories, then \"git push\".");
                if (result.ExitCode != 0) return null;
                if (err.Contains("(already exists)"))
                    return T("Refusé : cette étiquette existe déjà sur la forge et désigne un autre commit. Une étiquette publiée ne doit pas bouger : choisissez un autre nom.",
                        "Rejected: this tag already exists on the forge and points to another commit. A published tag must not move: choose another name.");
                return FirstVisit(err, T) + (err.Contains("Everything up-to-date")
                    ? T("Rien à envoyer : la forge a déjà tous vos commits.", "Nothing to send: the forge already has all your commits.")
                    : err.Contains("[deleted]")
                        ? T("La branche (ou l'étiquette) est supprimée de la forge. Votre branche locale reste (« git branch -d » la supprime), et vos camarades gardent leur origin/… jusqu'à « git fetch --prune ».",
                            "The branch (or tag) is deleted from the forge. Your local branch stays (\"git branch -d\" deletes it), and your classmates keep their origin/… until \"git fetch --prune\".")
                    : err.Contains("(forced update)")
                        ? T("La branche de la forge est remplacée par la vôtre : les commits qu'elle seule avait n'y sont plus. Prévenez vos camarades. « --force-with-lease » est plus sûr que « --force » : il refuse si quelqu'un a poussé entre-temps.",
                            "The forge's branch is replaced with yours: the commits only it had are gone from it. Tell your classmates. \"--force-with-lease\" is safer than \"--force\": it refuses if someone pushed in the meantime.")
                    : err.Contains("[new tag]") && !err.Contains("[new branch]")
                        ? T("L'étiquette est publiée sur la forge : vos camarades la reçoivent avec « git fetch » (ou en clonant).",
                            "The tag is published on the forge: your classmates get it with \"git fetch\" (or by cloning).")
                    : err.Contains("[new branch]")
                        ? T("La branche est publiée sur la forge : vos camarades la récupèrent avec « git fetch » ou « git pull ».",
                            "The branch is published on the forge: your classmates get it with \"git fetch\" or \"git pull\".")
                        : T("Vos nouveaux commits sont sur la forge ; origin/… a avancé avec eux.", "Your new commits are on the forge; origin/… moved forward with them."));
            case "fetch":
                if (result.ExitCode != 0) return null;
                if (err.Contains("[deleted]"))
                    return T("Les origin/… dont la branche n'existe plus sur la forge sont retirées. Vos branches locales restent : « git branch -d » les supprime.",
                        "The origin/… whose branch no longer exists on the forge are removed. Your local branches stay: \"git branch -d\" deletes them.");
                return FirstVisit(err, T) + T("Les commits de la forge sont téléchargés dans origin/… ; vos branches et vos fichiers ne changent pas. « git merge » ou « git pull » les réunira.",
                    "The forge's commits are downloaded into origin/…; your branches and files do not change. \"git merge\" or \"git pull\" will join them.");
            case "pull":
                if (err.Contains("no such ref was fetched") || err.Contains("couldn't find remote ref"))
                    return T("La branche à récupérer n'est plus sur la forge : elle a sans doute été supprimée après sa fusion. Revenez sur main (git switch main), puis « git pull ».",
                        "The branch to get is no longer on the forge: it was probably deleted after being merged. Go back to main (git switch main), then \"git pull\".");
                if (err.Contains("divergent branches"))
                    return T("Votre branche et celle de la forge ont chacune des commits que l'autre n'a pas : Git demande comment les réunir. « git pull --no-rebase » les fusionne (avec un commit de fusion) ; « git config --global pull.rebase false » en fait le choix par défaut.",
                        "Your branch and the forge's each have commits the other lacks: Git asks how to join them. \"git pull --no-rebase\" merges them (with a merge commit); \"git config --global pull.rebase false\" makes it the default choice.");
                if (FileConflictText(output, T) is { } missing) return missing;
                if (output.Contains("CONFLICT"))
                    return T("Conflit : vous et la forge avez modifié les mêmes lignes. Corrigez le fichier, retirez les marqueurs, puis « git add » et « git commit ».",
                        "Conflict: you and the forge changed the same lines. Fix the file, remove the markers, then \"git add\" and \"git commit\".");
                if (result.ExitCode != 0) return null;
                return FirstVisit(err, T) + T("« git pull » = « git fetch » (récupérer les commits de la forge) puis « git merge » (les réunir à votre branche).",
                    "\"git pull\" = \"git fetch\" (get the forge's commits) then \"git merge\" (join them to your branch).");
            default:
                return null;
        }
    }

    // « branch 'menu' set up to track 'origin/menu'. »
    private static string Follows(string output, Func<string, string, string> T)
    {
        var parts = output[output.IndexOf("branch '", StringComparison.Ordinal)..].Split('\'');
        return parts[3].Contains('/')
            ? T($"« {parts[1]} » suit maintenant {parts[3]} : « git status » les compare, et « git pull » et « git push » savent où aller sans le dire.",
                $"\"{parts[1]}\" now tracks {parts[3]}: \"git status\" compares them, and \"git pull\" and \"git push\" know where to go without being told.")
            : T($"« {parts[1]} » suit maintenant {parts[3]}, une branche de ce poste : « git status » les compare.",
                $"\"{parts[1]}\" now tracks {parts[3]}, a branch of this workstation: \"git status\" compares them.");
    }

    // Les conflits sans marqueurs : un fichier supprimé ou renommé d'un côté. Il n'y a pas de bloc à corriger, il faut choisir
    private static string? FileConflictText(string output, Func<string, string, string> T)
    {
        // Des lignes en conflit aussi : l'explication des marqueurs vaut mieux
        if (output.Contains("CONFLICT (content)") || output.Contains("CONFLICT (add/add)")) return null;
        if (output.Contains("CONFLICT (modify/delete)"))
            return T("Conflit : un côté a modifié le fichier, l'autre l'a supprimé. Il n'y a pas de marqueurs à corriger, il faut choisir : « git add fichier » le garde, « git rm fichier » accepte la suppression, puis « git commit ». « git merge --abort » annule tout.",
                "Conflict: one side changed the file, the other deleted it. There are no markers to fix, you have to choose: \"git add file\" keeps it, \"git rm file\" accepts the deletion, then \"git commit\". \"git merge --abort\" cancels everything.");
        if (output.Contains("CONFLICT (rename/delete)"))
            return T("Conflit : un côté a renommé le fichier, l'autre l'a supprimé. Il est là sous son nouveau nom : « git add fichier » le garde, « git rm fichier » le supprime, puis « git commit ». « git merge --abort » annule tout.",
                "Conflict: one side renamed the file, the other deleted it. It is there under its new name: \"git add file\" keeps it, \"git rm file\" deletes it, then \"git commit\". \"git merge --abort\" cancels everything.");
        if (output.Contains("CONFLICT (rename/rename)"))
            return T("Conflit : chaque côté a donné un nom différent au même fichier, et Git a gardé les deux. Choisissez : « git rm » l'ancien nom et le nouveau nom dont vous ne voulez pas, « git add » l'autre, puis « git commit ». « git merge --abort » annule tout.",
                "Conflict: each side gave the same file a different name, and Git kept both. Choose: \"git rm\" the old name and the new name you do not want, \"git add\" the other, then \"git commit\". \"git merge --abort\" cancels everything.");
        return null;
    }

    // Une option refusée par Git : la commande n'a pas été lancée (codes 129, et 128 pour log et show)
    private static string? OptionProblem(string err, List<string> args, Func<string, string, string> T)
    {
        if (err.Contains("requires a value") || err.Contains("requires an argument"))
            return T("Il manque quelque chose après cette option : elle attend une valeur, par exemple « git commit -m \"Mon message\" ». Rien n'a été fait.",
                "Something is missing after this option: it expects a value, for example: git commit -m \"My message\". Nothing was done.");
        if (err.Contains("(with two dashes)"))
            return T("Un nom d'option entier se tape avec deux tirets (--amend) ; un seul tiret, c'est une lettre (-m). Rien n'a été fait.",
                "A full option name takes two dashes (--amend); a single dash is for one letter (-m). Nothing was done.");
        if (err.Contains("ambiguous option"))
            return T("Plusieurs options commencent ainsi : écrivez-la en entier. Rien n'a été fait.", "Several options start like this: write it in full. Nothing was done.");
        if (err.Contains("takes no value"))
            return T("Cette option ne prend pas de valeur : retirez le signe « = » et ce qui le suit. Rien n'a été fait.", "This option takes no value: remove the \"=\" sign and what follows it. Nothing was done.");
        return err.Contains("unknown option") || err.Contains("unknown switch") || err.Contains("invalid option") || err.Contains("unrecognized argument")
            // revert, cherry-pick et stash show n'affichent que leur mode d'emploi
            || err.StartsWith("usage: git ") && args.Any(a => a.StartsWith('-'))
            ? T("Git ne connaît pas cette option pour cette commande : vérifiez l'orthographe et le nombre de tirets (-m, mais --amend). Rien n'a été fait.",
                "Git does not know this option for this command: check the spelling and the number of dashes (-m, but --amend). Nothing was done.")
            : null;
    }

    // La première connexion à une forge : sa clé est maintenant dans known_hosts
    private static string FirstVisit(string err, Func<string, string, string> T) =>
        err.Contains("Permanently added")
            ? T("Première connexion à ce serveur : sa clé est désormais dans ~/.ssh/known_hosts, et ssh vérifiera à chaque fois qu'elle n'a pas changé. ",
                "First connection to this server: its key is now in ~/.ssh/known_hosts, and ssh will check each time that it has not changed. ")
            : "";

    // Les refus de ssh, pour git comme pour ssh
    private static string? ConnectionProblem(string err, Func<string, string, string> T)
    {
        if (err.Contains("REMOTE HOST IDENTIFICATION HAS CHANGED"))
            return T("La clé du serveur ne correspond plus à celle notée dans ~/.ssh/known_hosts : ssh refuse, c'est peut-être une usurpation. Ici, c'est sans doute known_hosts qui a été modifié : « ssh-keygen -R serveur » oublie l'ancienne clé.",
                "The server key no longer matches the one noted in ~/.ssh/known_hosts: ssh refuses, it may be an impersonation. Here, known_hosts was probably edited: \"ssh-keygen -R server\" forgets the old key.");
        if (err.Contains("Host key verification failed"))
            return T("Vous n'avez pas accepté la clé du serveur : ssh ne se connecte pas. Si c'est bien votre forge, relancez la commande et répondez « yes ».",
                "You did not accept the server key: ssh does not connect. If it is your forge, run the command again and answer \"yes\".");
        if (err.Contains("Permission denied (publickey)"))
            return err.Contains("git@")
                ? T("La forge ne reconnaît aucune de vos clés. Créez une paire avec « ssh-keygen » si ce n'est pas fait, puis ajoutez la clé publique (le fichier .pub) à votre compte : « Clés SSH… » dans la carte Forge.",
                    "The forge does not recognise any of your keys. Create a pair with \"ssh-keygen\" if not done yet, then add the public key (the .pub file) to your account: \"SSH keys…\" in the Forge card.")
                : T("Sur une forge, on se connecte toujours au compte « git » (git@…) : c'est votre clé qui dit qui vous êtes.",
                    "On a forge, you always connect to the \"git\" account (git@…): your key tells who you are.");
        if (err.Contains("Could not resolve hostname"))
            return T("Ce serveur n'existe pas sur le réseau de la salle : les forges sont gitlab.example et github.example.",
                "This server does not exist on the room's network: the forges are gitlab.example and github.example.");
        if (err.Contains("port 22: Connection"))
            return T("La forge ne répond pas : le SMAG-X qui la sert est fermé, ou son serveur est arrêté (« Travail à deux… »).",
                "The forge does not answer: the SMAG-X serving it is closed, or its server is stopped (\"Pair work…\").");
        return null;
    }

    // cp et mv : ce que voit Git d'une copie ou d'un déplacement, et les erreurs courantes
    private static string? ExplainCopy(Workstation ws, string command, CommandResult result, Func<string, string, string> T)
    {
        var err = result.Err;
        if (err.Contains("-r not specified"))
            return T("C'est un dossier : cp ne copie un dossier et son contenu qu'avec l'option -r (récursif).",
                "It is a folder: cp only copies a folder and its content with the -r (recursive) option.");
        if (err.Contains("cannot stat"))
            return T("Ce fichier n'existe pas ici : vérifiez son nom (ls) et le dossier où vous êtes (pwd).",
                "This file does not exist here: check its name (ls) and the folder you are in (pwd).");
        if (err.Contains("missing"))
            return T($"{command} attend la source puis la destination : « {command} source destination ».",
                $"{command} expects the source then the destination: \"{command} source destination\".");
        if (result.ExitCode != 0) return null;
        var inRepo = ws.FindRepository(ws.Cwd) is not null;
        return command == "cp"
            ? inRepo
                ? T("La copie est un nouveau fichier : Git ne la suit pas tant qu'elle n'est pas ajoutée (« git add »). L'original ne change pas.",
                    "The copy is a new file: Git does not track it until it is added (\"git add\"). The original does not change.")
                : T("Le fichier est copié : l'original et la copie sont maintenant indépendants.", "The file is copied: the original and the copy are now independent.")
            : inRepo
                ? T("Le fichier a changé de nom ou de dossier. Pour Git, s'il était suivi, l'ancien chemin paraît supprimé et le nouveau n'est pas suivi : « git add » des deux (ou « git add -A ») les réunit en un renommage, « renamed » dans git status.",
                    "The file changed name or folder. For Git, if it was tracked, the old path looks deleted and the new one is untracked: \"git add\" of both (or \"git add -A\") joins them into a rename, \"renamed\" in git status.")
                : T("Le fichier a changé de nom ou de dossier : il n'existe plus à l'ancien endroit.", "The file changed name or folder: it no longer exists at the old place.");
    }

    private static string? ExplainSsh(List<string> words, CommandResult result, Func<string, string, string> T)
    {
        var err = result.Err;
        if (ConnectionProblem(err, T) is { } problem) return problem;
        if (words[0] == "ssh")
        {
            if (result.Display.Contains("Welcome to GitLab") || result.Display.Contains("successfully authenticated"))
                return FirstVisit(err, T) + T("La forge vous reconnaît à votre clé : Git pourra cloner et pousser par SSH. Elle n'ouvre pas de terminal, ce test suffit.",
                    "The forge recognises you by your key: Git can clone and push over SSH. It opens no terminal, this test is enough.");
            return null;
        }
        var output = result.Out;
        if (words.Any(w => w.StartsWith("-R")))
            return output.Contains("found")
                ? T("Le serveur est oublié : à la prochaine connexion, ssh demandera de nouveau s'il faut lui faire confiance.",
                    "The server is forgotten: on the next connection, ssh will ask again whether to trust it.")
                : null;
        if (output.Contains("SHA256:") && !output.Contains("Your public key"))
            return T("L'empreinte (SHA256:…) résume la clé : la forge l'affiche à côté de chaque clé, pour les comparer d'un coup d'œil.",
                "The fingerprint (SHA256:…) sums up the key: the forge shows it next to each key, to compare them at a glance.");
        if (result.ExitCode == 0 && output.Contains("Your public key has been saved in "))
        {
            var start = output.IndexOf("Your public key has been saved in ", StringComparison.Ordinal) + "Your public key has been saved in ".Length;
            var pub = output[start..output.IndexOf('\n', start)];
            return T($"Une paire de clés est créée. La clé privée ne quitte jamais le poste ; la clé publique ({pub}) se donne à la forge : affichez-la avec « cat {pub} », copiez-la et ajoutez-la dans « Clés SSH… » de la carte Forge.",
                $"A key pair is created. The private key never leaves the workstation; the public key ({pub}) is given to the forge: show it with \"cat {pub}\", copy it and add it in \"SSH keys…\" of the Forge card.");
        }
        return null;
    }
}
