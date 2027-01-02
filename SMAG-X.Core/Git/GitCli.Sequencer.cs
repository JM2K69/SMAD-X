using System.Text;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git revert et git cherry-pick ───────────────────────────────────────

    private static int Revert(GitContext c) => Pick(c, SequencerKind.Revert);

    private static int CherryPick(GitContext c) => Pick(c, SequencerKind.CherryPick);

    private static string Verb(SequencerKind kind) => kind == SequencerKind.Revert ? "revert" : "cherry-pick";

    private const string RevertUsage =
        "usage: git revert [--[no-]edit] [-n] [-m <parent-number>] [-s] [-S[<keyid>]] <commit>...\n" +
        "   or: git revert (--continue | --skip | --abort | --quit)\n\n" + SequencerOptions +
        "    --[no-]reference      use the 'reference' format to refer to commits\n\n";

    private const string CherryPickUsage =
        "usage: git cherry-pick [--edit] [-n] [-m <parent-number>] [-s] [-x] [--ff]\n" +
        "                       [-S[<keyid>]] <commit>...\n" +
        "   or: git cherry-pick (--continue | --skip | --abort | --quit)\n\n" + SequencerOptions +
        "    -x                    append commit name\n" +
        "    --[no-]ff             allow fast-forward\n" +
        "    --[no-]allow-empty    preserve initially empty commits\n" +
        "    --[no-]allow-empty-message\n" +
        "                          allow commits with empty messages\n" +
        "    --[no-]keep-redundant-commits\n" +
        "                          deprecated: use --empty=keep instead\n" +
        "    --empty (stop|drop|keep)\n" +
        "                          how to handle commits that become empty\n\n";

    private const string SequencerOptions =
        "    --quit                end revert or cherry-pick sequence\n" +
        "    --continue            resume revert or cherry-pick sequence\n" +
        "    --abort               cancel revert or cherry-pick sequence\n" +
        "    --skip                skip current commit and continue\n" +
        "    --[no-]cleanup <mode> how to strip spaces and #comments from message\n" +
        "    -n, --no-commit       don't automatically commit\n" +
        "    --commit              opposite of --no-commit\n" +
        "    -e, --[no-]edit       edit the commit message\n" +
        "    -s, --[no-]signoff    add a Signed-off-by trailer\n" +
        "    -m, --[no-]mainline <parent-number>\n" +
        "                          select mainline parent\n" +
        "    --[no-]rerere-autoupdate\n" +
        "                          update the index with reused conflict resolution if possible\n" +
        "    --[no-]strategy <strategy>\n" +
        "                          merge strategy\n" +
        "    -X, --[no-]strategy-option <option>\n" +
        "                          option for merge strategy\n" +
        "    -S, --[no-]gpg-sign[=<key-id>]\n" +
        "                          GPG sign commit\n";

    /// <summary>
    /// « git revert » et « git cherry-pick » : chaque commit nommé est défait (ou rejoué) par une fusion à trois voies
    /// sur HEAD, puis commité ; un conflit arrête l'opération jusqu'à --continue, --skip ou --abort.
    /// </summary>
    private static int Pick(GitContext c, SequencerKind kind)
    {
        var repo = c.Repo;
        var verb = Verb(kind);
        var args = c.Args.ToList();
        if (args.Remove("--abort")) return SequencerAbort(c, kind);
        if (args.Remove("--continue")) return SequencerContinue(c, kind);
        if (args.Remove("--skip")) return SequencerSkip(c, kind);
        if (args.Remove("--quit"))
        {
            repo.Sequencer = null;
            return 0;
        }
        var specs = args.Where(a => a != "--").ToList();
        if (specs.Count == 0)
        {
            c.Out.Error(kind == SequencerKind.Revert ? RevertUsage : CherryPickUsage);
            return 129;
        }
        var commits = new List<ObjectId>();
        foreach (var spec in specs)
        {
            if (RangeOf(spec) is var (left, right, _))
            {
                if (Resolve(repo, left.Length == 0 ? "HEAD" : left) is not { } l || Resolve(repo, right.Length == 0 ? "HEAD" : right) is not { } r)
                    return c.Out.Fatal($"bad revision '{spec}'");
                var hidden = repo.Ancestors([l]);
                var range = Walk(repo, [r]).Where(id => !hidden.Contains(id)).ToList();
                // cherry-pick rejoue du plus ancien au plus récent, revert défait du plus récent au plus ancien
                if (kind == SequencerKind.CherryPick) range.Reverse();
                commits.AddRange(range);
            }
            else if (Resolve(repo, spec) is { } id) commits.Add(id);
            else return c.Out.Fatal($"bad revision '{spec}'");
        }
        if (repo.Sequencer is not null)
        {
            c.Out.Error("error: a cherry-pick or revert is already in progress\n");
            c.Hint($"try \"git {verb} (--continue | --abort | --quit)\"", color: false);
            return c.Out.Fatal($"{verb} failed");
        }
        if (repo.Head is not { } head) return c.Out.Fatal($"{verb} failed");
        if (repo.Index.HasConflicts)
        {
            c.Out.Error($"error: {(kind == SequencerKind.Revert ? "Reverting" : "Cherry-picking")} is not possible because you have unmerged files.\n");
            c.Hint("Fix them up in the work tree, and then use 'git add/rm <file>'\nas appropriate to mark resolution and make a commit.", color: false);
            return c.Out.Fatal($"{verb} failed");
        }
        if (!IndexMatches(repo, repo.Files(head)))
        {
            c.Out.Error($"error: your local changes would be overwritten by {verb}.\n");
            c.Hint("commit your changes or stash them to proceed.", color: false);
            return c.Out.Fatal($"{verb} failed");
        }
        if (c.Identity() is null) return c.IdentityMissing();
        var state = new SequencerState { Kind = kind, OrigHead = head };
        state.Todo.AddRange(commits);
        repo.Sequencer = state;
        return RunPicks(c);
    }

    /// <summary>L'index est-il exactement ces fichiers (aucun changement indexé, aucun conflit) ?</summary>
    private static bool IndexMatches(Repository repo, Dictionary<string, TreeEntry> files)
    {
        if (repo.Index.HasConflicts) return false;
        var index = repo.Index.Snapshot();
        return index.Count == files.Count && index.All(e => files.TryGetValue(e.Key, out var f) && f.Id.Equals(e.Value.Id) && f.Mode == e.Value.Mode);
    }

    private static int RunPicks(GitContext c)
    {
        var repo = c.Repo;
        var state = repo.Sequencer!;
        while (state.Todo.Count > 0)
        {
            var commit = state.Todo[0];
            state.Todo.RemoveAt(0);
            var code = PickOne(c, state, commit);
            if (code != 0) return code;
        }
        repo.Sequencer = null;
        return 0;
    }

    /// <summary>Le message d'un revert : « Revert "sujet" », ou « Reapply "sujet" » pour défaire un revert.</summary>
    private static string RevertMessage(ObjectId id, Commit original)
    {
        var subject = original.Subject;
        var title = subject.StartsWith("Revert \"", StringComparison.Ordinal) && !subject[8..].StartsWith("Revert \"", StringComparison.Ordinal)
            ? "Reapply \"" + subject[8..]
            : $"Revert \"{subject}\"";
        return $"{title}\n\nThis reverts commit {id.Hex}.\n";
    }

    private static int PickOne(GitContext c, SequencerState state, ObjectId commit)
    {
        var repo = c.Repo;
        var kind = state.Kind;
        var verb = Verb(kind);
        var original = repo.GetCommit(commit);
        if (original.Parents.Count > 1)
        {
            repo.Sequencer = null;
            c.Out.Error($"error: commit {commit.Hex} is a merge but no -m option was given.\n");
            return c.Out.Fatal($"{verb} failed");
        }
        var parentFiles = repo.Files(original.Parents is [var parent, ..] ? parent : null);
        var commitFiles = repo.Files(commit);
        var label = $"{commit.Short} ({original.Subject})";
        var revert = kind == SequencerKind.Revert;
        var ours = repo.Files(repo.Head);
        var (result, conflicts, output) = revert
            ? MergeTrees(repo, commitFiles, ours, parentFiles, "HEAD", "parent of " + label)
            : MergeTrees(repo, parentFiles, ours, commitFiles, "HEAD", label);
        if (!ApplyMerge(c, ours, result, conflicts, "merge"))
        {
            repo.Sequencer = null;
            return c.Out.Fatal($"{verb} failed");
        }
        c.Out.Write(output);
        var message = revert ? RevertMessage(commit, original) : original.Message;
        if (conflicts.Count > 0)
        {
            state.Current = commit;
            repo.MergeMessage = message + "\n# Conflicts:\n" + string.Concat(conflicts.Keys.Select(p => "#\t" + p + "\n"));
            c.Out.Error($"error: could not {(revert ? "revert" : "apply")} {commit.Short}... {original.Subject}\n");
            c.Hint("After resolving the conflicts, mark them with\n\"git add/rm <pathspec>\", then run\n" +
                   $"\"git {verb} --continue\".\nYou can instead skip this commit with \"git {verb} --skip\".\n" +
                   $"To abort and get back to the state before \"git {verb}\",\nrun \"git {verb} --abort\".\n" +
                   "Disable this message with \"git config set advice.mergeConflict false\"", color: false);
            return 1;
        }
        var tree = repo.WriteTree(result.Select(r => (r.Key, r.Value.Mode, r.Value.Id)));
        if (tree.Equals(repo.GetCommit(repo.Head!.Value).Tree))
        {
            state.Current = commit;
            repo.MergeMessage = message;
            return EmptyPick(c, kind);
        }
        var who = c.Identity()!;
        var author = revert ? who : original.Author;
        var created = new Commit(tree, [repo.Head!.Value], author, who, message);
        var id = repo.Objects.Put(created);
        MoveHead(repo, id, who, $"{verb}: {created.Subject}");
        c.Out.Write($"[{repo.CurrentBranch ?? "detached HEAD"} {id.Short}] {created.Subject}\n Date: {author.LogDate}\n");
        c.Out.Write(Summary(repo, ours, repo.Files(id), modes: true));
        return 0;
    }

    /// <summary>Un cherry-pick (ou un revert) qui ne change plus rien : Git s'arrête et propose un commit vide ou --skip.</summary>
    private static int EmptyPick(GitContext c, SequencerKind kind)
    {
        var repo = c.Repo;
        c.Out.Write(Status.Long(c.Ws, Status.Compute(c.Ws, repo), Tracking(repo)));
        if (kind == SequencerKind.CherryPick)
            c.Out.Error("The previous cherry-pick is now empty, possibly due to conflict resolution.\nIf you wish to commit it anyway, use:\n\n" +
                        "    git commit --allow-empty\n\nOtherwise, please use 'git cherry-pick --skip'\n");
        return 1;
    }

    private static bool NoPickInProgress(GitContext c, SequencerKind kind, out int code)
    {
        code = 0;
        if (c.Repo.Sequencer is { Kind: SequencerKind.Revert or SequencerKind.CherryPick }) return false;
        c.Out.Error("error: no cherry-pick or revert in progress\n");
        code = c.Out.Fatal($"{Verb(kind)} failed");
        return true;
    }

    private static int SequencerAbort(GitContext c, SequencerKind kind)
    {
        if (NoPickInProgress(c, kind, out var code)) return code;
        var repo = c.Repo;
        var state = repo.Sequencer!;
        ResetHard(c, state.OrigHead);
        MoveHead(repo, state.OrigHead, c.Identity() ?? Fallback(c), $"reset: moving to {state.OrigHead.Hex}");
        repo.Sequencer = null;
        repo.MergeMessage = null;
        return 0;
    }

    private static int SequencerSkip(GitContext c, SequencerKind kind)
    {
        if (NoPickInProgress(c, kind, out var code)) return code;
        var repo = c.Repo;
        ResetHard(c, repo.Head);
        repo.Sequencer!.Current = null;
        repo.MergeMessage = null;
        return RunPicks(c);
    }

    private static int SequencerContinue(GitContext c, SequencerKind kind)
    {
        if (NoPickInProgress(c, kind, out var code)) return code;
        var repo = c.Repo;
        var state = repo.Sequencer!;
        if (state.Current is not null)
        {
            if (!repo.Index.HasConflicts && state.Kind == SequencerKind.CherryPick && IndexMatches(repo, repo.Files(repo.Head)))
                return EmptyPick(c, state.Kind);
            var committed = CommitCommand(new GitContext(c.Ws, c.Out, []));
            if (committed != 0 || repo.Sequencer is null) return committed;
        }
        return RunPicks(c);
    }

    // ── git rebase ──────────────────────────────────────────────────────────

    /// <summary>
    /// « git rebase &lt;amont&gt; » : les commits de la branche absents de l'amont sont rejoués un à un sur lui (HEAD détachée
    /// pendant l'opération), puis la branche est déplacée sur le dernier ; un conflit arrête le rebase.
    /// </summary>
    private static int Rebase(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        var inProgress = repo.Sequencer is { Kind: SequencerKind.Rebase };
        foreach (var action in new[] { "--continue", "--abort", "--skip", "--quit" })
        {
            if (!args.Remove(action)) continue;
            if (!inProgress) return c.Out.Fatal("no rebase in progress");
            return action switch
            {
                "--continue" => RebaseContinue(c),
                "--abort" => RebaseAbort(c),
                "--skip" => RebaseSkip(c),
                _ => RebaseQuit(c)
            };
        }
        if (inProgress)
        {
            c.Out.Error("fatal: It seems that there is already a rebase-merge directory, and\nI wonder if you are in the middle of another rebase.  If that is the\n" +
                        "case, please try\n\tgit rebase (--continue | --abort | --skip)\nIf that is not the case, please\n\trm -fr \".git/rebase-merge\"\n" +
                        "and run me again.  I am stopping in case you still have something\nvaluable there.\n\n");
            return 128;
        }
        var positional = args.Where(a => !a.StartsWith('-')).ToList();
        if (positional.Count > 1) return NotSimulated(c, "git rebase " + string.Join(' ', positional));
        string upstreamSpec;
        if (positional.Count > 0) upstreamSpec = positional[0];
        else if (repo.CurrentBranch is { } current && Upstream(repo, current) is { } up) upstreamSpec = Short(up.TrackingRef);
        else
        {
            c.Out.Write("There is no tracking information for the current branch.\nPlease specify which branch you want to rebase against.\n" +
                        "See git-rebase(1) for details.\n\n    git rebase '<branch>'\n\n" +
                        "If you wish to set tracking information for this branch you can do so with:\n\n" +
                        $"    git branch --set-upstream-to=<remote>/<branch> {repo.CurrentBranch ?? "<branch>"}\n\n");
            return 1;
        }
        if (Resolve(repo, upstreamSpec) is not { } onto) return c.Out.Fatal($"invalid upstream '{upstreamSpec}'");
        if (repo.Head is not { } head) return c.Out.Fatal($"invalid upstream '{upstreamSpec}'");
        if (!RebaseCleanTree(c)) return 1;

        // Déjà à jour : l'amont est un ancêtre de HEAD, et l'historique depuis lui est linéaire
        if (repo.IsAncestor(onto, head) && Walk(repo, [head]).TakeWhile(id => !id.Equals(onto)).All(id => repo.GetCommit(id).Parents.Count == 1))
        {
            c.Out.Write(repo.CurrentBranch is { } branch ? $"Current branch {branch} is up to date.\n" : "HEAD is up to date.\n");
            return 0;
        }

        var hidden = repo.Ancestors([onto]);
        var commits = Walk(repo, [head]).Where(id => !hidden.Contains(id) && repo.GetCommit(id).Parents.Count == 1).ToList();
        commits.Reverse();
        // Un commit dont le même changement est déjà dans l'amont n'est pas rejoué (comparaison des patchs, comme patch-id)
        var mine = repo.Ancestors([head]);
        var upstreamPatches = Walk(repo, [onto]).Where(id => !mine.Contains(id) && repo.GetCommit(id).Parents.Count == 1).Select(id => PatchId(repo, id)).ToHashSet();
        var skipped = commits.Where(id => upstreamPatches.Contains(PatchId(repo, id))).ToList();
        foreach (var id in skipped)
        {
            commits.Remove(id);
            c.Out.Error($"warning: skipped previously applied commit {id.Short}\n");
        }
        if (skipped.Count > 0)
            c.Hint("use --reapply-cherry-picks to include skipped commits\nDisable this message with \"git config set advice.skippedCherryPicks false\"", color: false);

        var who = c.Identity() ?? Fallback(c);
        var state = new SequencerState { Kind = SequencerKind.Rebase, OrigHead = head, HeadName = repo.HeadRef, Onto = onto, Total = commits.Count };
        state.Todo.AddRange(commits);
        SwitchTree(c, repo.Files(head), repo.Files(onto), "checkout");
        repo.Log("HEAD", head, onto, who, $"rebase (start): checkout {upstreamSpec}");
        repo.HeadRef = null;
        repo.DetachedHead = onto;
        repo.DetachedAt = onto;
        repo.DetachedName = null;
        repo.Sequencer = state;
        return RebaseRun(c);
    }

    /// <summary>Un rebase exige un répertoire et un index propres (les fichiers non suivis ne comptent pas).</summary>
    private static bool RebaseCleanTree(GitContext c)
    {
        var s = Status.Compute(c.Ws, c.Repo);
        var unstaged = s.Unstaged.Count > 0;
        var staged = s.Staged.Count > 0 || s.Conflicts.Count > 0;
        if (!unstaged && !staged) return true;
        c.Out.Error(unstaged
            ? "error: cannot rebase: You have unstaged changes.\n" + (staged ? "error: additionally, your index contains uncommitted changes.\n" : "")
            : "error: cannot rebase: Your index contains uncommitted changes.\n");
        c.Out.Error("error: Please commit or stash them.\n");
        return false;
    }

    /// <summary>L'empreinte d'un changement, sans contexte ni numéros de ligne : deux commits au même patch sont équivalents.</summary>
    private static string PatchId(Repository repo, ObjectId id)
    {
        var commit = repo.GetCommit(id);
        var pairs = DiffOutput.Pairs(DiffOutput.Of(repo, repo.Files(commit.Parents[0])), DiffOutput.Of(repo, repo.Files(id)));
        var text = new StringBuilder();
        // Un renommage compte comme une suppression et un ajout : le contenu entier en fait partie
        foreach (var (a, b) in pairs.SelectMany(p =>
                     p.Old is not null && p.New is not null && p.Old.Path != p.New.Path ? new (DiffFile? Old, DiffFile? New)[] { (p.Old, null), (null, p.New) } : [p]))
        {
            text.Append((a ?? b)!.Path).Append('\0').Append((b ?? a)!.Path).Append('\0');
            foreach (var hunk in Xdiff.Hunks(TextLines.Of(a?.Data ?? []), TextLines.Of(b?.Data ?? [])))
                foreach (var (sign, line) in hunk.Lines)
                    if (sign is '+' or '-') text.Append(sign).Append(line).Append('\n');
        }
        return text.ToString();
    }

    private static int RebaseRun(GitContext c)
    {
        var repo = c.Repo;
        var state = repo.Sequencer!;
        var who = c.Identity() ?? Fallback(c);
        while (state.Todo.Count > 0)
        {
            var commit = state.Todo[0];
            state.Todo.RemoveAt(0);
            state.Done.Add(commit);
            c.Out.Error($"Rebasing ({state.Done.Count}/{state.Total})\r");
            var original = repo.GetCommit(commit);
            var head = repo.Head!.Value;
            if (original.Parents[0].Equals(head))
            {
                // Le commit s'applique déjà sur HEAD : Git le reprend tel quel (avance rapide)
                SwitchTree(c, repo.Files(head), repo.Files(commit), "checkout");
                MoveHead(repo, commit, who, $"rebase (pick): {original.Subject}");
                continue;
            }
            var ours = repo.Files(head);
            var (result, conflicts, output) = MergeTrees(repo, repo.Files(original.Parents[0]), ours, repo.Files(commit), "HEAD", $"{commit.Short} ({original.Subject})");
            ApplyMerge(c, ours, result, conflicts, "merge");
            c.Out.Write(output);
            if (conflicts.Count > 0)
            {
                state.Current = commit;
                repo.MergeMessage = original.Message + "\n# Conflicts:\n" + string.Concat(conflicts.Keys.Select(p => "#\t" + p + "\n"));
                c.Out.Error($"error: could not apply {commit.Short}... {original.Subject}\n");
                c.Hint("Resolve all conflicts manually, mark them as resolved with\n\"git add/rm <conflicted_files>\", then run \"git rebase --continue\".\n" +
                       "You can instead skip this commit: run \"git rebase --skip\".\n" +
                       "To abort and get back to the state before \"git rebase\", run \"git rebase --abort\".\n" +
                       "Disable this message with \"git config set advice.mergeConflict false\"", color: false);
                c.Out.Error($"Could not apply {commit.Short}... # {original.Subject}\n");
                return 1;
            }
            var tree = repo.WriteTree(result.Select(r => (r.Key, r.Value.Mode, r.Value.Id)));
            if (tree.Equals(repo.GetCommit(head).Tree))
            {
                // Le changement est déjà là : Git laisse tomber le commit, et le dit
                c.Out.Error($"dropping {commit.Hex} {original.Subject} -- patch contents already upstream\n");
                continue;
            }
            var id = repo.Objects.Put(new Commit(tree, [head], original.Author, who, original.Message));
            MoveHead(repo, id, who, $"rebase (pick): {original.Subject}");
        }
        return RebaseFinish(c);
    }

    private static int RebaseFinish(GitContext c)
    {
        var repo = c.Repo;
        var state = repo.Sequencer!;
        var who = c.Identity() ?? Fallback(c);
        var final = repo.Head!.Value;
        repo.Sequencer = null;
        repo.MergeMessage = null;
        if (state.HeadName is not { } branch)
        {
            c.Out.Error("Successfully rebased and updated detached HEAD.\n");
            return 0;
        }
        repo.UpdateRef(branch, final, who, $"rebase (finish): {branch} onto {state.Onto!.Value.Hex}");
        repo.Log("HEAD", final, final, who, $"rebase (finish): returning to {branch}");
        repo.HeadRef = branch;
        repo.DetachedHead = null;
        repo.DetachedAt = null;
        repo.DetachedName = null;
        c.Out.Error($"Successfully rebased and updated {branch}.\n");
        return 0;
    }

    private static int RebaseContinue(GitContext c)
    {
        var repo = c.Repo;
        var state = repo.Sequencer!;
        if (repo.Index.HasConflicts)
        {
            c.Out.Write(string.Concat(repo.Index.Conflicts.Keys.Select(p => $"{p}: needs merge\n")) +
                        "You must edit all merge conflicts and then\nmark them as resolved using git add\n");
            return 1;
        }
        if (Status.Compute(c.Ws, repo).Unstaged.Count > 0)
        {
            c.Out.Error("error: cannot rebase: You have unstaged changes.\nerror: Please commit or stash them.\n");
            return 1;
        }
        if (state.Current is { } current)
        {
            var original = repo.GetCommit(current);
            var head = repo.Head!.Value;
            var tree = repo.WriteTree(repo.Index.Entries.Select(e => (e.Path, e.Mode, e.Id)));
            if (!tree.Equals(repo.GetCommit(head).Tree))
            {
                var who = c.Identity() ?? Fallback(c);
                var message = repo.MergeMessage is { } prepared ? CleanMessage(StripComments(prepared)) : original.Message;
                var created = new Commit(tree, [head], original.Author, who, message);
                var id = repo.Objects.Put(created);
                MoveHead(repo, id, who, $"rebase (continue): {created.Subject}");
                c.Out.Write($"[detached HEAD {id.Short}] {created.Subject}\n");
                c.Out.Write(Summary(repo, repo.Files(head), repo.Files(id), modes: true));
            }
            state.Current = null;
            repo.MergeMessage = null;
        }
        return RebaseRun(c);
    }

    private static int RebaseAbort(GitContext c)
    {
        var repo = c.Repo;
        var state = repo.Sequencer!;
        var who = c.Identity() ?? Fallback(c);
        var before = repo.Head;
        ResetHard(c, state.OrigHead);
        repo.Sequencer = null;
        repo.MergeMessage = null;
        if (state.HeadName is { } branch)
        {
            repo.Log("HEAD", before, state.OrigHead, who, $"rebase (abort): returning to {branch}");
            repo.HeadRef = branch;
            repo.DetachedHead = null;
            repo.DetachedAt = null;
            repo.DetachedName = null;
        }
        else
        {
            repo.Log("HEAD", before, state.OrigHead, who, $"rebase (abort): returning to {state.OrigHead.Hex}");
            repo.DetachedHead = state.OrigHead;
        }
        return 0;
    }

    private static int RebaseSkip(GitContext c)
    {
        var repo = c.Repo;
        ResetHard(c, repo.Head);
        repo.Sequencer!.Current = null;
        repo.MergeMessage = null;
        return RebaseRun(c);
    }

    private static int RebaseQuit(GitContext c)
    {
        c.Repo.Sequencer = null;
        c.Repo.MergeMessage = null;
        return 0;
    }
}
