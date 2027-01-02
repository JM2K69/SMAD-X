using SMAGX.Machine;

namespace SMAGX.Explain;

public static partial class Explainer
{
    /// <summary>Les commandes qui montrent, marquent, annulent ou réécrivent l'historique : diff, show, tag, reflog, revert, cherry-pick, rebase, stash.</summary>
    private static string? ExplainHistory(string command, List<string> args, CommandResult result, Func<string, string, string> T)
    {
        var err = result.Err;
        var output = result.Out + err;
        var ok = result.ExitCode == 0;
        if (err.Contains("bad revision") || err.Contains("unknown revision") || err.Contains("invalid upstream") || err.Contains("Failed to resolve"))
            return T("Git ne trouve pas ce commit : vérifiez le nom de la branche, de l'étiquette ou l'identifiant avec « git log --oneline ».",
                "Git cannot find this commit: check the branch or tag name, or the identifier, with \"git log --oneline\".");
        switch (command)
        {
            case "diff":
                if (!ok) return null;
                if (result.Out.Length == 0)
                    return args.Contains("--staged") || args.Contains("--cached")
                        ? T("Rien n'est indexé : l'index est identique au dernier commit. « git add » y place des modifications.",
                            "Nothing is staged: the index matches the last commit. \"git add\" puts changes there.")
                        : T("Aucune différence. Sans argument, « git diff » compare vos fichiers à l'index : ce qui est déjà ajouté (git add) n'y apparaît plus, « git diff --staged » le montre.",
                            "No difference. Without arguments, \"git diff\" compares your files to the index: what is already added (git add) no longer shows, \"git diff --staged\" shows it.");
                if (result.Out.Contains("diff --cc"))
                    return T("Un fichier en conflit : deux colonnes de + et de -, une par côté (HEAD, puis l'autre). Les lignes « ++ » sont les marqueurs <<<<<<<, ======= et >>>>>>> à retirer.",
                        "A conflicted file: two columns of + and -, one per side (HEAD, then the other). The \"++\" lines are the <<<<<<<, ======= and >>>>>>> markers to remove.");
                if (result.Out.StartsWith("* Unmerged path") && !result.Out.Contains("diff --git"))
                    return T("Un fichier en conflit dont un côté n'a plus de version (supprimé ou renommé) : rien à comparer ligne à ligne. « git status » dit ce que chaque côté a fait.",
                        "A conflicted file with no version left on one side (deleted or renamed): nothing to compare line by line. \"git status\" tells what each side did.");
                if (args.Contains("--stat"))
                    return T("Le résumé des changements : pour chaque fichier, le nombre de lignes touchées, en + (ajoutées) et en - (retirées).",
                        "The summary of changes: for each file, the number of lines touched, as + (added) and - (removed).");
                var area = args.Contains("--staged") || args.Contains("--cached")
                    ? T("ce qui partira dans le prochain commit (l'index comparé au dernier commit)", "what goes into the next commit (the index compared to the last commit)")
                    : args.Any(a => !a.StartsWith('-') && a != "--")
                        ? T("les différences entre les versions demandées", "the differences between the requested versions")
                        : T("ce que vous avez modifié sans l'avoir encore ajouté (vos fichiers comparés à l'index)", "what you changed but have not added yet (your files compared to the index)");
                return T($"« git diff » montre {area}. « a/ » est l'ancienne version, « b/ » la nouvelle ; en rouge (-) les lignes retirées, en vert (+) les lignes ajoutées ; « @@ -3,2 +3,3 @@ » dit où, dans le fichier.",
                    $"\"git diff\" shows {area}. \"a/\" is the old version, \"b/\" the new one; in red (-) removed lines, in green (+) added lines; \"@@ -3,2 +3,3 @@\" tells where, in the file.");
            case "show":
                if (!ok) return null;
                if (result.Out.Contains("Tagger:"))
                    return T("Une étiquette annotée : son auteur, sa date et son message, puis le commit qu'elle désigne, avec ses changements.",
                        "An annotated tag: its author, date and message, then the commit it points to, with its changes.");
                if (args.Any(a => a.Contains(':')))
                    return T("Le fichier tel qu'il était dans ce commit : vos fichiers ne changent pas.", "The file as it was in this commit: your files do not change.");
                return T("« git show » affiche un commit : son en-tête (comme git log), puis ce qu'il a changé par rapport à son parent.",
                    "\"git show\" displays a commit: its header (as in git log), then what it changed compared to its parent.");
            case "tag":
                if (err.Contains("already exists"))
                    return T("Cette étiquette existe déjà : une étiquette ne bouge pas. Choisissez un autre nom, ou supprimez-la (git tag -d).",
                        "This tag already exists: a tag does not move. Choose another name, or delete it (git tag -d).");
                if (err.Contains("no tag message"))
                    return T("Une étiquette annotée demande un message : « git tag -a v2.0 -m \"Version 2.0\" ».", "An annotated tag needs a message: \"git tag -a v2.0 -m \\\"Version 2.0\\\"\".");
                if (err.Contains("not a valid tag name"))
                    return T("Ce nom n'est pas permis pour une étiquette : pas d'espace ni de caractères spéciaux, par exemple « v1.0 ».",
                        "This name is not allowed for a tag: no spaces or special characters, for example \"v1.0\".");
                if (!ok) return null;
                if (args.Any(a => a is "-d" or "--delete"))
                    return T("L'étiquette est supprimée de ce poste seulement : si elle a été publiée, elle reste sur la forge.",
                        "The tag is deleted from this workstation only: if it was published, it stays on the forge.");
                var names = args.Where(a => !a.StartsWith('-')).ToList();
                if (names.Count == 0 || args.Any(a => a is "-l" or "--list" or "-n"))
                    return T("Les étiquettes du dépôt, par ordre alphabétique. Elles marquent des versions : « git show v1.0 » montre l'une d'elles.",
                        "The repository's tags, in alphabetical order. They mark versions: \"git show v1.0\" shows one of them.");
                return args.Any(a => a is "-a" or "-m" or "--annotate" or "--message")
                    ? T("Une étiquette annotée est créée : un objet qui porte votre nom, la date et le message, et désigne le commit. Elle reste sur ce poste : « git push origin " + names[0] + " » (ou « git push --tags ») la publie.",
                        "An annotated tag is created: an object carrying your name, the date and the message, pointing to the commit. It stays on this workstation: \"git push origin " + names[0] + "\" (or \"git push --tags\") publishes it.")
                    : T("Une étiquette légère est posée sur le commit : un nom fixe, contrairement à une branche qui avance avec les commits. Elle reste sur ce poste : « git push origin " + names[0] + " » la publie.",
                        "A lightweight tag is placed on the commit: a fixed name, unlike a branch, which moves with commits. It stays on this workstation: \"git push origin " + names[0] + "\" publishes it.");
            case "reflog":
                return ok
                    ? T("Le reflog note chaque position prise par HEAD (commit, reset, changement de branche…), la plus récente en premier. HEAD@{1} est la position d'avant : « git reset --hard HEAD@{1} » y revient, même après un reset. Il reste sur ce poste, la forge ne le reçoit pas.",
                        "The reflog records every position HEAD took (commit, reset, branch switch…), newest first. HEAD@{1} is the previous position: \"git reset --hard HEAD@{1}\" goes back to it, even after a reset. It stays on this workstation, the forge does not get it.")
                    : null;
            case "revert" or "cherry-pick":
                return ExplainPick(command, args, result, T);
            case "rebase":
                if (output.Contains("is up to date"))
                    return T("Rien à rebaser : votre branche part déjà du dernier commit de l'autre.", "Nothing to rebase: your branch already starts from the other one's last commit.");
                if (output.Contains("needs merge"))
                    return T("Des fichiers sont encore en conflit : corrigez-les, ajoutez-les (git add), puis « git rebase --continue ».",
                        "Files are still in conflict: fix them, add them (git add), then \"git rebase --continue\".");
                if (err.Contains("cannot rebase"))
                    return T("Un rebase demande des fichiers propres : validez vos modifications (git commit) ou mettez-les de côté (git stash).",
                        "A rebase needs clean files: commit your changes (git commit) or put them aside (git stash).");
                if (output.Contains("There is no tracking information"))
                    return T("Dites sur quelle branche rebaser, par exemple « git rebase main ».", "Say which branch to rebase onto, for example \"git rebase main\".");
                if (err.Contains("no rebase in progress"))
                    return T("Aucun rebase n'est en cours.", "No rebase is in progress.");
                if (output.Contains("CONFLICT"))
                    return T("Conflit pendant le rebase : le commit rejoué touche des lignes modifiées dans la branche de base. Corrigez le fichier, « git add », puis « git rebase --continue » ; « git rebase --skip » laisse ce commit de côté, « git rebase --abort » annule tout.",
                        "Conflict during the rebase: the replayed commit touches lines changed in the base branch. Fix the file, \"git add\", then \"git rebase --continue\"; \"git rebase --skip\" drops this commit, \"git rebase --abort\" cancels everything.");
                if (!ok) return null;
                if (args.Contains("--abort"))
                    return T("Le rebase est annulé : votre branche revient où elle était.", "The rebase is aborted: your branch is back where it was.");
                if (output.Contains("patch contents already upstream"))
                    return T("Vos commits sont rejoués au-dessus de l'autre branche. Ceux marqués « dropping » n'y changeaient plus rien : Git les laisse de côté.",
                        "Your commits are replayed on top of the other branch. Those marked \"dropping\" no longer changed anything there: Git leaves them out.");
                return T("Vos commits sont rejoués un à un au-dessus de l'autre branche : mêmes changements, nouveaux identifiants, historique linéaire. Ne rebasez pas des commits déjà poussés : vos camarades auraient encore les anciens.",
                    "Your commits are replayed one by one on top of the other branch: same changes, new identifiers, a linear history. Do not rebase commits already pushed: your classmates would still have the old ones.");
            case "stash":
                if (output.Contains("No local changes to save"))
                    return T("Rien à mettre de côté : aucun fichier suivi n'est modifié. Les fichiers non suivis ne sont rangés qu'avec « git stash -u ».",
                        "Nothing to put aside: no tracked file is changed. Untracked files are only stored with \"git stash -u\".");
                if (err.Contains("No stash entries found") || err.Contains("is not a valid reference") || err.Contains("only has"))
                    return T("Ce stash n'existe pas : « git stash list » montre ceux qui restent.", "This stash does not exist: \"git stash list\" shows the remaining ones.");
                if (output.Contains("CONFLICT"))
                    return T("Conflit : le stash et vos commits touchent les mêmes lignes. Corrigez le fichier, puis « git add » ; le stash est gardé, « git stash drop » le supprimera.",
                        "Conflict: the stash and your commits touch the same lines. Fix the file, then \"git add\"; the stash is kept, \"git stash drop\" will delete it.");
                if (err.Contains("would be overwritten"))
                    return T("Git refuse : le stash modifierait des fichiers que vous avez changés. Validez ou annulez d'abord ces modifications ; le stash est gardé.",
                        "Git refuses: the stash would change files you modified. Commit or discard these changes first; the stash is kept.");
                if (!ok) return null;
                if (output.Contains("Saved working directory"))
                    return T("Vos modifications sont mises de côté (stash@{0}) et vos fichiers reviennent au dernier commit : vous pouvez changer de branche. « git stash pop » les ressortira.",
                        "Your changes are put aside (stash@{0}) and your files are back to the last commit: you can switch branches. \"git stash pop\" will bring them back.");
                var sub = args.FirstOrDefault(a => !a.StartsWith('-')) ?? "push";
                return sub switch
                {
                    "list" => T("Les modifications mises de côté, la plus récente en stash@{0}.", "The changes put aside, the most recent as stash@{0}."),
                    "show" => T("Ce que contient le stash : ses changements par rapport au commit où il a été fait.", "What the stash holds: its changes compared to the commit it was made on."),
                    "pop" => T("Les modifications sont revenues dans vos fichiers, et le stash est supprimé.", "The changes are back in your files, and the stash is deleted."),
                    "apply" => T("Les modifications sont revenues dans vos fichiers ; le stash est gardé (« git stash drop » le supprime).",
                        "The changes are back in your files; the stash is kept (\"git stash drop\" deletes it)."),
                    "drop" => T("Le stash est supprimé.", "The stash is deleted."),
                    "clear" => T("Tous les stash sont supprimés.", "All stashes are deleted."),
                    _ => null
                };
            default:
                return null;
        }
    }

    private static string? ExplainPick(string command, List<string> args, CommandResult result, Func<string, string, string> T)
    {
        var err = result.Err;
        var output = result.Out + err;
        var revert = command == "revert";
        if (err.Contains("no cherry-pick or revert in progress"))
            return T("Aucun revert ni cherry-pick n'est en cours.", "No revert or cherry-pick is in progress.");
        if (err.Contains("unmerged files"))
            return T($"Des fichiers sont encore en conflit : corrigez-les, ajoutez-les (git add), puis « git {command} --continue ».",
                $"Files are still in conflict: fix them, add them (git add), then \"git {command} --continue\".");
        if (err.Contains("your local changes would be overwritten"))
            return T("Des changements sont dans l'index : validez-les (git commit) ou mettez-les de côté (git stash) avant.",
                "Changes are in the index: commit them (git commit) or put them aside (git stash) first.");
        if (err.Contains("is now empty"))
            return T("Ce commit n'apporte plus rien : ses changements sont déjà là. « git cherry-pick --skip » le laisse de côté, « git cherry-pick --abort » annule.",
                "This commit brings nothing new: its changes are already here. \"git cherry-pick --skip\" drops it, \"git cherry-pick --abort\" cancels.");
        if (output.Contains("CONFLICT"))
            return revert
                ? T("Conflit : le commit à défaire touche des lignes modifiées depuis. Corrigez le fichier, retirez les marqueurs, puis « git add » et « git revert --continue » ; « git revert --abort » annule.",
                    "Conflict: the commit to undo touches lines changed since. Fix the file, remove the markers, then \"git add\" and \"git revert --continue\"; \"git revert --abort\" cancels.")
                : T("Conflit : le commit rejoué touche des lignes modifiées ici. Corrigez le fichier, retirez les marqueurs, puis « git add » et « git cherry-pick --continue » ; « git cherry-pick --abort » annule.",
                    "Conflict: the replayed commit touches lines changed here. Fix the file, remove the markers, then \"git add\" and \"git cherry-pick --continue\"; \"git cherry-pick --abort\" cancels.");
        if (result.ExitCode != 0) return null;
        if (args.Contains("--abort"))
            return T($"Le {command} est annulé : le dépôt et vos fichiers reviennent à leur état d'avant.", $"The {command} is aborted: the repository and your files are back to how they were.");
        if (!result.Out.Contains('[')) return null;
        if (revert)
            return result.Out.Contains("Reapply")
                ? T("Ce commit défait un revert : les changements annulés reviennent.", "This commit undoes a revert: the cancelled changes come back.")
                : T("Un nouveau commit défait les changements du commit visé. L'historique n'est pas réécrit : c'est la bonne façon d'annuler un commit déjà publié (poussé).",
                    "A new commit undoes the changes of the target commit. History is not rewritten: this is the right way to cancel a commit already published (pushed).");
        return T("Le commit est rejoué ici : un nouveau commit, aux mêmes changements et au même auteur, mais avec un autre identifiant (son parent a changé).",
            "The commit is replayed here: a new commit, with the same changes and the same author, but another identifier (its parent changed).");
    }
}
