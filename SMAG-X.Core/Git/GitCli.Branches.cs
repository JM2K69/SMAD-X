using System.Text;
using SMAGX.Machine;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git branch ──────────────────────────────────────────────────────────

    private static int Branch(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        var verbose = args.RemoveAll(a => a == "-v");
        var all = args.Remove("-a") | args.Remove("--all");
        var remotes = args.Remove("-r") | args.Remove("--remotes");
        var delete = args.Remove("-d") | args.Remove("--delete");
        var forceDelete = args.Remove("-D");
        var move = args.Remove("-m") | args.Remove("--move");
        var forceMove = args.Remove("-M");
        var showCurrent = args.Remove("--show-current");
        var force = args.Remove("-f") | args.Remove("--force");
        var track = Tracks(args);
        var unset = args.Remove("--unset-upstream");
        string? upstream = null;
        if (args.IndexOf("-u") is >= 0 and var at && at + 1 < args.Count)
        {
            upstream = args[at + 1];
            args.RemoveRange(at, 2);
        }

        if (showCurrent)
        {
            if (repo.CurrentBranch is { } current) c.Out.Write(current + "\n");
            return 0;
        }
        if (delete || forceDelete) return DeleteBranches(c, args, forceDelete || (delete && force));
        if (move || forceMove) return RenameBranch(c, args, forceMove);
        if (upstream is not null) return SetUpstreamTo(c, args, upstream);
        if (unset) return UnsetUpstream(c, args);
        if (args.Count == 0) return ListBranches(c, verbose, all, remotes);
        if (args.Count > 2)
        {
            c.Out.Error(BranchUsage);
            return 129;
        }

        var name = args[0];
        var start = args.Count > 1 ? Resolve(repo, args[1]) : repo.Head;
        if (start is null)
            return c.Out.Fatal($"not a valid object name: '{(args.Count > 1 ? args[1] : repo.CurrentBranch)}'");
        if (!ValidBranchName(name)) return InvalidBranchName(c, name);
        if (repo.Refs.ContainsKey("refs/heads/" + name) && !force)
            return c.Out.Fatal($"a branch named '{name}' already exists");
        if (!CanTrack(c, args.ElementAtOrDefault(1), track, out var followed)) return 128;
        var who = c.Identity() ?? new Signature(c.Ws.User, $"{c.Ws.User}@{c.Ws.Host}", c.Ws.Clock());
        repo.UpdateRef("refs/heads/" + name, start.Value, who, $"branch: Created from {(args.Count > 1 ? args[1] : "HEAD")}");
        if (followed is not null) SetTracking(c, name, followed);
        return 0;
    }

    // ── La branche suivie (l'amont) ─────────────────────────────────────────

    /// <summary>« -t » (vrai), « --no-track » (faux), retirés des arguments ; rien : null, le choix par défaut de Git.</summary>
    private static bool? Tracks(List<string> args)
    {
        bool? track = null;
        foreach (var option in args.Where(a => a is "-t" or "--no-track")) track = option == "-t";
        args.RemoveAll(a => a is "-t" or "--no-track");
        return track;
    }

    /// <summary>La référence d'une branche, locale ou distante, telle qu'on peut la taper (« origin/main », « main », « HEAD »).</summary>
    private static string? BranchRef(Repository repo, string spec) =>
        spec is "HEAD" or "@" ? repo.HeadRef
        : new[] { spec, "refs/" + spec, "refs/heads/" + spec, "refs/remotes/" + spec }
            .FirstOrDefault(r => (r.StartsWith("refs/heads/") || r.StartsWith("refs/remotes/")) && repo.Refs.ContainsKey(r));

    /// <summary>
    /// Ce que suivra une branche créée à partir de <paramref name="start"/> : sans option, seulement une branche distante
    /// (branch.autoSetupMerge) ; avec --track, n'importe quelle branche, sinon Git refuse et rien n'est créé.
    /// </summary>
    private static bool CanTrack(GitContext c, string? start, bool? track, out string? followed)
    {
        followed = track == false ? null : BranchRef(c.Repo, start ?? "HEAD");
        if (track is null && followed?.StartsWith("refs/remotes/") != true) followed = null;
        if (track != true || followed is not null) return true;
        c.Out.Fatal(NotABranch(start ?? "HEAD"));
        return false;
    }

    private static string NotABranch(string start) => $"cannot set up tracking information; starting point '{start}' is not a branch";

    /// <summary>Note l'amont de la branche (branch.nom.remote et .merge) ; une branche locale a pour dépôt distant « . ».</summary>
    private static void SetTracking(GitContext c, string branch, string followed)
    {
        var repo = c.Repo;
        if (followed == "refs/heads/" + branch)
        {
            c.Out.Error($"warning: not setting branch '{branch}' as its own upstream\n");
            return;
        }
        var remote = ".";
        var merge = followed;
        if (followed.StartsWith("refs/remotes/"))
        {
            var rest = followed["refs/remotes/".Length..];
            remote = rest[..rest.IndexOf('/')];
            merge = "refs/heads/" + rest[(remote.Length + 1)..];
        }
        repo.Config[$"branch.{branch}.remote"] = remote;
        repo.Config[$"branch.{branch}.merge"] = merge;
        c.Out.Write($"branch '{branch}' set up to track '{Short(followed)}'.\n");
    }

    /// <summary>« git branch -u origin/main [branche] » (--set-upstream-to).</summary>
    private static int SetUpstreamTo(GitContext c, List<string> args, string upstream)
    {
        var repo = c.Repo;
        if (args.Count > 1) return c.Out.Fatal("too many arguments to set new upstream");
        if (args.Count == 0 && repo.CurrentBranch is null)
            return c.Out.Fatal($"could not set upstream of HEAD to {upstream} when it does not point to any branch");
        var branch = args.Count > 0 ? args[0] : repo.CurrentBranch!;
        if (!repo.Refs.ContainsKey("refs/heads/" + branch))
            return c.Out.Fatal("refs/heads/" + branch == repo.HeadRef ? $"no commit on branch '{branch}' yet" : $"branch '{branch}' does not exist");
        if (BranchRef(repo, upstream) is { } followed)
        {
            SetTracking(c, branch, followed);
            return 0;
        }
        if (Resolve(repo, upstream) is not null) return c.Out.Fatal(NotABranch(upstream));
        c.Out.Fatal($"the requested upstream branch '{upstream}' does not exist");
        c.Hint("\nIf you are planning on basing your work on an upstream\nbranch that already exists at the remote, you may need to\nrun \"git fetch\" to retrieve it.\n\n" +
               "If you are planning to push out a new local branch that\nwill track its remote counterpart, you may want to use\n\"git push -u\" to set the upstream config as you push.\n" +
               "Disable this message with \"git config set advice.setUpstreamFailure false\"");
        return 128;
    }

    private static int UnsetUpstream(GitContext c, List<string> args)
    {
        var repo = c.Repo;
        if (args.Count > 1) return c.Out.Fatal("too many arguments to unset upstream");
        if (args.Count == 0 && repo.CurrentBranch is null) return c.Out.Fatal("could not unset upstream of HEAD when it does not point to any branch");
        var branch = args.Count > 0 ? args[0] : repo.CurrentBranch!;
        if (!repo.Config.ContainsKey($"branch.{branch}.merge")) return c.Out.Fatal($"branch '{branch}' has no upstream information");
        ForgetUpstream(repo, branch);
        return 0;
    }

    private static void ForgetUpstream(Repository repo, string branch)
    {
        repo.Config.Remove($"branch.{branch}.remote");
        repo.Config.Remove($"branch.{branch}.merge");
    }

    private const string BranchUsage =
        "usage: git branch [<options>] [-r | -a] [--merged] [--no-merged] [(--forked <branch>)...]\n" +
        "   or: git branch [<options>] [-f] [--recurse-submodules] <branch-name> [<start-point>]\n" +
        "   or: git branch [<options>] [-l] [<pattern>...]\n" +
        "   or: git branch [<options>] [-r] (-d | -D) <branch-name>...\n" +
        "   or: git branch [<options>] (-m | -M) [<old-branch>] <new-branch>\n" +
        "   or: git branch [<options>] (-c | -C) [<old-branch>] <new-branch>\n" +
        "   or: git branch [<options>] [-r | -a] [--points-at]\n" +
        "   or: git branch [<options>] [-r | -a] [--format]\n" +
        "   or: git branch [<options>] (--delete-merged <pattern>)... [<branch-pattern>...]\n" +
        "\n" +
        "Generic options\n" +
        "    -v, --[no-]verbose    show hash and subject, give twice for upstream branch\n" +
        "    -q, --[no-]quiet      suppress informational messages\n" +
        "    -t, --[no-]track[=(direct|inherit)]\n" +
        "                          set branch tracking configuration\n" +
        "    -u, --[no-]set-upstream-to <upstream>\n" +
        "                          change the upstream info\n" +
        "    --[no-]unset-upstream unset the upstream info\n" +
        "    --[no-]color[=<when>] use colored output\n" +
        "    -r, --remotes         act on remote-tracking branches\n" +
        "    --contains <commit>   print only branches that contain the commit\n" +
        "    --no-contains <commit>\n" +
        "                          print only branches that don't contain the commit\n" +
        "    --[no-]abbrev[=<n>]   use <n> digits to display object names\n" +
        "\n" +
        "Specific git-branch actions:\n" +
        "    -a, --all             list both remote-tracking and local branches\n" +
        "    -d, --[no-]delete     delete fully merged branch\n" +
        "    -D                    delete branch (even if not merged)\n" +
        "    -m, --[no-]move       move/rename a branch and its reflog\n" +
        "    -M                    move/rename a branch, even if target exists\n" +
        "    --[no-]omit-empty     do not output a newline after empty formatted refs\n" +
        "    -c, --[no-]copy       copy a branch and its reflog\n" +
        "    -C                    copy a branch, even if target exists\n" +
        "    -l, --[no-]list       list branch names\n" +
        "    --[no-]show-current   show current branch name\n" +
        "    --[no-]create-reflog  create the branch's reflog\n" +
        "    --[no-]edit-description\n" +
        "                          edit the description for the branch\n" +
        "    --delete-merged <pattern>\n" +
        "                          delete merged branches whose upstream matches <pattern> (repeatable)\n" +
        "    --[no-]dry-run        with --delete-merged, only print which branches would be deleted\n" +
        "    -f, --[no-]force      force creation, move/rename, deletion\n" +
        "    --merged <commit>     print only branches that are merged\n" +
        "    --no-merged <commit>  print only branches that are not merged\n" +
        "    --forked <branch>     print only branches whose upstream matches <branch> (repeatable)\n" +
        "    --[no-]column[=<style>]\n" +
        "                          list branches in columns\n" +
        "    --[no-]sort <key>     field name to sort on\n" +
        "    --[no-]points-at <object>\n" +
        "                          print only branches of the object\n" +
        "    -i, --[no-]ignore-case\n" +
        "                          sorting and filtering are case insensitive\n" +
        "    --[no-]recurse-submodules\n" +
        "                          recurse through submodules\n" +
        "    --[no-]format <format>\n" +
        "                          format to use for the output\n" +
        "\n";

    /// <summary>
    /// « at v1.0 » ou « from 1a2b3c4 » : où HEAD a été détachée, comme Git le relit dans le reflog. Un nom tapé qui
    /// désigne une référence menant toujours à ce commit s'affiche (sans refs/tags/ ni refs/remotes/, mais refs/heads/
    /// reste), sinon l'identifiant abrégé.
    /// </summary>
    internal static string DetachedPlace(Repository repo)
    {
        var at = repo.DetachedAt ?? repo.DetachedHead!.Value;
        var where = repo.DetachedHead!.Value.Equals(at) ? "at" : "from";
        var shown = at.Short;
        if (repo.DetachedName is { } name)
        {
            var refs = new[] { name, "refs/" + name, "refs/tags/" + name, "refs/heads/" + name, "refs/remotes/" + name, "refs/remotes/" + name + "/HEAD" }
                .Where(r => r.StartsWith("refs/", StringComparison.Ordinal) && repo.Refs.ContainsKey(r)).Distinct().ToList();
            if (refs.Count == 1 && repo.Peel(repo.Refs[refs[0]]).Equals(at))
                shown = refs[0].StartsWith("refs/tags/") ? refs[0]["refs/tags/".Length..]
                    : refs[0].StartsWith("refs/remotes/") ? refs[0]["refs/remotes/".Length..]
                    : refs[0];
        }
        return $"{where} {shown}";
    }

    internal static bool ValidBranchName(string name) =>
        name.Length > 0 && !name.StartsWith('-') && !name.Contains("..") && !name.EndsWith('/') && !name.EndsWith(".lock")
        && name.IndexOfAny([' ', '~', '^', ':', '?', '*', '[', '\\']) < 0 && name != "HEAD";

    private static int ListBranches(GitContext c, int verbose, bool all, bool remotesOnly)
    {
        var repo = c.Repo;
        var rows = new List<(bool Current, string Name, string Display, string Color, ObjectId Id)>();
        if (!remotesOnly && repo.HeadRef is null && repo.DetachedHead is { } detached)
            rows.Add((true, "", $"(HEAD detached {DetachedPlace(repo)})", Ansi.Green, detached));
        if (!remotesOnly)
            foreach (var (name, id) in repo.Refs.Where(r => r.Key.StartsWith("refs/heads/")))
                rows.Add((name == repo.HeadRef, Short(name), Short(name), name == repo.HeadRef ? Ansi.Green : "", id));
        if (all || remotesOnly)
            foreach (var (name, id) in repo.Refs.Where(r => r.Key.StartsWith("refs/remotes/")))
                rows.Add((false, Short(name), (all ? "remotes/" : "") + Short(name), Ansi.Red, id));
        // « remotes/origin/HEAD -> origin/main » : la branche par défaut du dépôt distant (référence symbolique)
        string Target(string display) => display.EndsWith("/HEAD") && repo.RemoteHeads.TryGetValue(
            display.Replace("remotes/", "")[..^"/HEAD".Length], out var b) ? $" -> {display.Replace("remotes/", "")[..^"HEAD".Length]}{b}" : "";
        var width = rows.Count == 0 ? 0 : rows.Max(r => r.Display.Length);
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            text.Append(row.Current ? "* " : "  ");
            var display = verbose > 0 ? row.Display.PadRight(width) : row.Display;
            text.Append(row.Color).Append(display).Append(Ansi.Reset);
            if (row.Color == Ansi.Red && Target(row.Display) is { Length: > 0 } arrow)
            {
                text.Append(arrow).Append('\n');
                continue;
            }
            if (verbose > 0)
            {
                var commit = repo.GetCommit(row.Id);
                var tag = row.Name.Length > 0 && row.Color != Ansi.Red ? TrackingTag(repo, row.Name, row.Id, verbose) : "";
                text.Append(' ').Append(row.Id.Short).Append(' ').Append(tag).Append(commit.Subject);
            }
            text.Append('\n');
        }
        c.Out.Write(text.ToString());
        return 0;
    }

    /// <summary>
    /// « git branch -d » : une branche suivie doit être fusionnée dans sa branche distante, une autre dans HEAD (comme
    /// branch_merged() de Git). Quand HEAD dirait autre chose que l'amont, Git prévient, que la branche parte ou non.
    /// </summary>
    private static bool MergedForDeletion(GitContext c, string name, ObjectId id)
    {
        var repo = c.Repo;
        var head = repo.Head;
        string? referenceName = null;
        ObjectId? reference = null;
        if (Upstream(repo, name) is { } up && repo.Refs.TryGetValue(up.TrackingRef, out var tracked) && repo.CommitOf(tracked) is { } upstream)
            (referenceName, reference) = (up.TrackingRef, upstream);
        reference ??= head;
        var merged = reference is { } r && repo.IsAncestor(id, r);
        if (referenceName is not null && (head is { } h && repo.IsAncestor(id, h)) != merged)
            c.Out.Error(merged
                ? $"warning: deleting branch '{name}' that has been merged to\n         '{referenceName}', but not yet merged to HEAD\n"
                : $"warning: not deleting branch '{name}' that is not yet merged to\n         '{referenceName}', even though it is merged to HEAD\n");
        return merged;
    }

    private static int DeleteBranches(GitContext c, List<string> names, bool force)
    {
        var repo = c.Repo;
        if (names.Count == 0) return c.Out.Fatal("branch name required");
        var code = 0;
        foreach (var name in names)
        {
            var full = "refs/heads/" + name;
            if (!repo.Refs.TryGetValue(full, out var id))
            {
                c.Out.Error($"error: branch '{name}' not found\n");
                code = 1;
                continue;
            }
            if (full == repo.HeadRef)
            {
                c.Out.Error($"error: cannot delete branch '{name}' used by worktree at '{repo.Root}'\n");
                code = 1;
                continue;
            }
            if (!force && !MergedForDeletion(c, name, id))
            {
                c.Out.Error($"error: the branch '{name}' is not fully merged\n");
                c.Hint($"If you are sure you want to delete it, run 'git branch -D {name}'\nDisable this message with \"git config set advice.forceDeleteBranch false\"");
                code = 1;
                continue;
            }
            repo.Refs.Remove(full);
            repo.Reflogs.Remove(full);
            ForgetUpstream(repo, name);
            c.Out.Write($"Deleted branch {name} (was {id.Short}).\n");
        }
        return code;
    }

    private static int RenameBranch(GitContext c, List<string> args, bool force)
    {
        var repo = c.Repo;
        var (from, to) = args.Count switch
        {
            1 => (repo.CurrentBranch ?? "", args[0]),
            >= 2 => (args[0], args[1]),
            _ => ("", "")
        };
        if (to.Length == 0) return c.Out.Fatal("branch name required");
        var oldRef = "refs/heads/" + from;
        var newRef = "refs/heads/" + to;
        if (!ValidBranchName(to)) return InvalidBranchName(c, to);
        if (repo.Refs.ContainsKey(newRef) && !force && oldRef != newRef)
            return c.Out.Fatal($"a branch named '{to}' already exists");
        if (repo.Refs.TryGetValue(oldRef, out var id))
        {
            repo.Refs.Remove(oldRef);
            repo.Refs[newRef] = id;
            if (repo.Reflogs.Remove(oldRef, out var log)) repo.Reflogs[newRef] = log;
        }
        else if (oldRef != repo.HeadRef)
            return c.Out.Fatal($"no branch named '{from}'");
        if (repo.HeadRef == oldRef) repo.HeadRef = newRef;
        // L'amont suit la branche sous son nouveau nom ; une branche remplacée (-M) ne garde le sien que si l'autre n'en a pas
        if (oldRef != newRef)
            foreach (var key in new[] { "remote", "merge" })
                if (repo.Config.Remove($"branch.{from}.{key}", out var value)) repo.Config[$"branch.{to}.{key}"] = value;
        return 0;
    }

    // ── git switch ──────────────────────────────────────────────────────────

    private static int Switch(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        string? create = null;
        var forceCreate = false;
        var detach = args.Remove("--detach") | args.Remove("-d");
        var track = Tracks(args);
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] is "-c" or "--create" or "-C" or "--force-create" && i + 1 < args.Count)
            {
                forceCreate = args[i] is "-C" or "--force-create";
                create = args[i + 1];
                args.RemoveRange(i, 2);
                break;
            }
        }
        if (create is not null)
            return SwitchToNewBranch(c, create, args.FirstOrDefault(), forceCreate, "switch", track);
        if (track == true && args.Count > 0) return FollowNewBranch(c, args[0], "switch");
        if (args.Count == 0 && detach) args.Add("HEAD");
        if (args.Count == 0) return c.Out.Fatal("missing branch or commit argument");
        var target = args[0] == "-" ? repo.PreviousBranch ?? "" : args[0];
        if (args[0] == "-" && repo.PreviousBranch is null) return c.Out.Fatal("invalid reference: @{-1}");
        if (!detach && repo.Refs.ContainsKey("refs/heads/" + target))
            return Busy(c) ?? SwitchToBranch(c, target);
        if (!detach && TrackRemoteBranch(c, target, "switch") is { } dwim) return dwim;
        if (Resolve(repo, target) is { } commit)
        {
            if (!detach)
            {
                c.Out.Error($"fatal: a branch is expected, got {(repo.Refs.ContainsKey("refs/remotes/" + target) ? "remote branch" : repo.Refs.ContainsKey("refs/tags/" + target) ? "tag" : "commit")} '{target}'\n");
                c.Hint("If you want to detach HEAD at the commit, try again with the --detach option.", color: false);
                return 128;
            }
            return Busy(c) ?? SwitchToCommit(c, commit, advice: false, target);
        }
        return c.Out.Fatal($"invalid reference: {target}");
    }

    /// <summary>
    /// « git switch » refuse de quitter la branche pendant une fusion, un cherry-pick, un revert ou un rebase ; « git checkout »,
    /// plus ancien, l'accepte (voir <see cref="LeaveOperation"/>).
    /// </summary>
    private static int? Busy(GitContext c)
    {
        var (doing, command) = c.Repo switch
        {
            { MergeHead: not null } => ("merging", "merge"),
            { Sequencer.Kind: SequencerKind.Rebase } => ("rebasing", "rebase"),
            { Sequencer: { Kind: SequencerKind.CherryPick, Current: not null } } => ("cherry-picking", "cherry-pick"),
            { Sequencer: { Kind: SequencerKind.Revert, Current: not null } } => ("reverting", "revert"),
            _ => ("", "")
        };
        if (doing.Length == 0) return null;
        c.Out.Error($"fatal: cannot switch branch while {doing}\nConsider \"git {command} --quit\" or \"git worktree add\".\n");
        return 128;
    }

    /// <summary>
    /// « git checkout » d'une branche ou d'un commit abandonne la fusion, le cherry-pick ou le revert en cours, en gardant
    /// les fichiers (remove_branch_state) ; les commits qui restaient à reprendre et un rebase, eux, continuent.
    /// </summary>
    private static void LeaveOperation(GitContext c, bool silent = false)
    {
        var repo = c.Repo;
        if (repo.Sequencer is { Kind: SequencerKind.Revert or SequencerKind.CherryPick, Current: not null } state)
        {
            if (!silent) c.Out.Error(state.Kind == SequencerKind.Revert ? "warning: cancelling a revert in progress\n" : "warning: cancelling a cherry picking in progress\n");
            state.Current = null;
            if (state.Todo.Count == 0) repo.Sequencer = null;
        }
        repo.MergeHead = null;
        repo.MergeMessage = null;
    }

    /// <summary>« git switch -t origin/menu » : la branche créée porte le nom de la branche distante.</summary>
    private static int FollowNewBranch(GitContext c, string start, string verb)
    {
        var name = start;
        foreach (var prefix in new[] { "refs/", "remotes/" })
            if (name.StartsWith(prefix, StringComparison.Ordinal)) name = name[prefix.Length..];
        var slash = name.IndexOf('/');
        if (slash < 0 || slash == name.Length - 1) return c.Out.Fatal($"missing branch name; try -{(verb == "switch" ? "c" : "b")}");
        return SwitchToNewBranch(c, name[(slash + 1)..], start, force: false, verb, track: true);
    }

    /// <summary>« git switch nom » quand seule origin/nom existe : crée la branche locale qui la suit et s'y place.</summary>
    private static int? TrackRemoteBranch(GitContext c, string name, string verb)
    {
        var candidates = c.Repo.Refs.Keys.Where(r => r.StartsWith("refs/remotes/") && r.EndsWith("/" + name) && !r.EndsWith("/HEAD")
            && r["refs/remotes/".Length..].IndexOf('/') == r.Length - "refs/remotes/".Length - name.Length - 1).ToList();
        return candidates.Count == 1 ? SwitchToNewBranch(c, name, Short(candidates[0]), force: false, verb, track: true) : null;
    }

    internal static int SwitchToNewBranch(GitContext c, string name, string? startSpec, bool force, string verb, bool? track = null)
    {
        var repo = c.Repo;
        if (!ValidBranchName(name)) return InvalidBranchName(c, name);
        var exists = repo.Refs.ContainsKey("refs/heads/" + name);
        if (exists && !force) return c.Out.Fatal($"a branch named '{name}' already exists");
        var start = startSpec is null ? repo.Head : Resolve(repo, startSpec);
        if (startSpec is not null && start is null)
            return c.Out.Fatal(verb == "switch" ? $"invalid reference: {startSpec}" : $"'{startSpec}' is not a commit and a branch '{name}' cannot be created from it");
        if (verb == "switch" && Busy(c) is { } busy) return busy;
        // Sans point de départ, « git checkout -b » ne touche ni à l'index ni aux fichiers : un conflit en cours y reste
        if (startSpec is not null && repo.Index.HasConflicts) return NeedsMerge(c);
        if (!CanTrack(c, startSpec, track, out var followed)) return 128;
        var who = c.Identity() ?? new Signature(c.Ws.User, $"{c.Ws.User}@{c.Ws.Host}", c.Ws.Clock());
        if (start is { } id)
        {
            if (!SwitchTree(c, repo.Files(repo.Head), repo.Files(id), "checkout")) return 1;
            var previous = repo.CurrentBranch;
            repo.UpdateRef("refs/heads/" + name, id, who, $"branch: Created from {startSpec ?? "HEAD"}");
            repo.Log("HEAD", repo.Head, id, who, $"checkout: moving from {previous ?? repo.Head?.Hex} to {name}");
            repo.PreviousBranch = previous ?? repo.PreviousBranch;
        }
        // Une nouvelle branche au même commit ne touche pas aux fichiers : Git ne liste pas les modifications locales (mesuré)
        var moved = start is { } s && repo.Head is { } h && !s.Equals(h);
        repo.HeadRef = "refs/heads/" + name;
        repo.DetachedHead = null;
        repo.DetachedAt = null;
        repo.DetachedName = null;
        if (moved) ShowLocalChanges(c);
        if (followed is not null) SetTracking(c, name, followed);
        c.Out.Error(exists ? $"Switched to and reset branch '{name}'\n" : $"Switched to a new branch '{name}'\n");
        LeaveOperation(c);
        return 0;
    }

    internal static int SwitchToBranch(GitContext c, string name)
    {
        var repo = c.Repo;
        if (repo.Index.HasConflicts) return NeedsMerge(c);
        var full = "refs/heads/" + name;
        if (repo.HeadRef == full)
        {
            ShowLocalChanges(c);
            c.Out.Error($"Already on '{name}'\n");
            LeaveOperation(c);
            ReportTracking(c);
            return 0;
        }
        var target = repo.Refs[full];
        if (!SwitchTree(c, repo.Files(repo.Head), repo.Files(target), "checkout")) return 1;
        var who = c.Identity() ?? new Signature(c.Ws.User, $"{c.Ws.User}@{c.Ws.Host}", c.Ws.Clock());
        var from = repo.CurrentBranch ?? repo.Head?.Hex;
        if (repo.HeadRef is null && repo.DetachedHead is { } detached && !detached.Equals(target))
        {
            if (!LeavingCommits(c, detached))
                c.Out.Error($"Previous HEAD position was {detached.Short} {repo.GetCommit(detached).Subject}\n");
        }
        repo.PreviousBranch = repo.CurrentBranch ?? repo.PreviousBranch;
        repo.HeadRef = full;
        repo.DetachedHead = null;
        repo.DetachedAt = null;
        repo.DetachedName = null;
        repo.Log("HEAD", null, target, who, $"checkout: moving from {from} to {name}");
        ShowLocalChanges(c);
        c.Out.Error($"Switched to branch '{name}'\n");
        LeaveOperation(c);
        ReportTracking(c);
        return 0;
    }

    internal static int SwitchToCommit(GitContext c, ObjectId commit, bool advice, string name)
    {
        var repo = c.Repo;
        if (repo.Index.HasConflicts) return NeedsMerge(c);
        if (!SwitchTree(c, repo.Files(repo.Head), repo.Files(commit), "checkout")) return 1;
        var who = c.Identity() ?? new Signature(c.Ws.User, $"{c.Ws.User}@{c.Ws.Host}", c.Ws.Clock());
        var wasDetached = repo.HeadRef is null;
        if (wasDetached && repo.DetachedHead is { } old && !old.Equals(commit))
        {
            if (!LeavingCommits(c, old))
                c.Out.Error($"Previous HEAD position was {old.Short} {repo.GetCommit(old).Subject}\n");
        }
        repo.PreviousBranch = repo.CurrentBranch ?? repo.PreviousBranch;
        repo.Log("HEAD", repo.Head, commit, who, $"checkout: moving from {repo.CurrentBranch ?? repo.Head?.Hex} to {name}");
        repo.HeadRef = null;
        repo.DetachedHead = commit;
        repo.DetachedAt = commit;
        repo.DetachedName = name;
        ShowLocalChanges(c);
        if (advice && !wasDetached)
            c.Out.Error($"Note: switching to '{c.Args.FirstOrDefault(a => !a.StartsWith('-'))}'.\n\n" +
                        "You are in 'detached HEAD' state. You can look around, make experimental\n" +
                        "changes and commit them, and you can discard any commits you make in this\n" +
                        "state without impacting any branches by switching back to a branch.\n\n" +
                        "If you want to create a new branch to retain commits you create, you may\n" +
                        "do so (now or later) by using -c with the switch command. Example:\n\n" +
                        "  git switch -c <new-branch-name>\n\n" +
                        "Or undo this operation with:\n\n" +
                        "  git switch -\n\n" +
                        "Turn off this advice by setting config variable advice.detachedHead to false\n\n");
        c.Out.Error($"HEAD is now at {commit.Short} {repo.GetCommit(commit).Subject}\n");
        LeaveOperation(c);
        return 0;
    }

    /// <summary>Quitter une HEAD détachée : prévient des commits qu'aucune branche ne retient plus (vrai si c'est le cas).</summary>
    private static bool LeavingCommits(GitContext c, ObjectId detached)
    {
        var repo = c.Repo;
        var kept = repo.Ancestors(repo.Refs.Where(r => r.Key.StartsWith("refs/")).Select(r => r.Value));
        var lost = Walk(repo, [detached]).Where(id => !kept.Contains(id)).ToList();
        if (lost.Count == 0) return false;
        var text = new StringBuilder();
        text.Append($"Warning: you are leaving {lost.Count} commit{(lost.Count == 1 ? "" : "s")} behind, not connected to\nany of your branches:\n\n");
        foreach (var id in lost.Take(5)) text.Append($"  {id.Short} {repo.GetCommit(id).Subject}\n");
        if (lost.Count > 5) text.Append($" ... and {lost.Count - 4} more.\n");
        text.Append("\nIf you want to keep it by creating a new branch, this may be a good time\nto do so with:\n\n");
        text.Append($" git branch <new-branch-name> {detached.Short}\n\n");
        c.Out.Error(text.ToString());
        return true;
    }

    private static int NeedsMerge(GitContext c)
    {
        c.Out.Error("error: you need to resolve your current index first\n");
        foreach (var path in c.Repo.Index.Conflicts.Keys) c.Out.Write($"{path}: needs merge\n");
        return 1;
    }

    /// <summary>
    /// Remplace l'arbre « from » par « to » dans l'index et le répertoire de travail, en gardant les modifications locales
    /// des fichiers que le changement ne touche pas. Refuse (et l'écrit comme Git) si une modification locale ou un
    /// fichier non suivi serait écrasé.
    /// </summary>
    internal static bool SwitchTree(GitContext c, Dictionary<string, TreeEntry> from, Dictionary<string, TreeEntry> to, string operation)
    {
        var repo = c.Repo;
        var work = Status.WorkTree(c.Ws, repo);
        var index = repo.Index.Snapshot();
        var overwritten = new List<string>();
        var untracked = new List<string>();
        var changed = from.Keys.Union(to.Keys).Where(p => !Same(from.GetValueOrDefault(p), to.GetValueOrDefault(p)))
            .Order(StringComparer.Ordinal).ToList();
        foreach (var path in changed)
        {
            var f = from.GetValueOrDefault(path);
            var t = to.GetValueOrDefault(path);
            var i = index.GetValueOrDefault(path);
            var w = work.TryGetValue(path, out var data) ? Status.BlobId(data) : (ObjectId?)null;
            if (i is null && f is null)
            {
                if (w is { } untrackedId && t is not null && !untrackedId.Equals(t.Id)) untracked.Add(path);
                continue;
            }
            var clean = SameId(i?.Id, f?.Id) && SameId(w, i?.Id);
            var alreadyTarget = SameId(i?.Id, t?.Id) && SameId(w, t?.Id);
            if (!clean && !alreadyTarget) overwritten.Add(path);
        }
        if (overwritten.Count > 0)
        {
            c.Out.Error($"error: Your local changes to the following files would be overwritten by {operation}:\n" +
                        string.Concat(overwritten.Select(p => "\t" + p + "\n")) +
                        (operation == "merge" ? "Please commit your changes or stash them before you merge.\n" : "Please commit your changes or stash them before you switch branches.\n") +
                        "Aborting\n");
            return false;
        }
        if (untracked.Count > 0)
        {
            c.Out.Error($"error: The following untracked working tree files would be overwritten by {operation}:\n" +
                        string.Concat(untracked.Select(p => "\t" + p + "\n")) +
                        (operation == "merge" ? "Please move or remove them before you merge.\n" : "Please move or remove them before you switch branches.\n") +
                        "Aborting\n");
            return false;
        }
        foreach (var path in changed)
        {
            var t = to.GetValueOrDefault(path);
            var absolute = Workstation.Combine(repo.Root, path);
            if (t is null)
            {
                repo.Index.Remove(path);
                c.Ws.DeleteFile(absolute);
            }
            else
            {
                repo.Index.Set(new IndexEntry(path, t.Mode, t.Id));
                c.Ws.WriteFile(absolute, repo.Objects.Get<Blob>(t.Id).Data);
            }
        }
        return true;
    }

    private static bool Same(TreeEntry? a, TreeEntry? b) => a is null ? b is null : b is not null && a.Id.Equals(b.Id) && a.Mode == b.Mode;

    private static bool SameId(ObjectId? a, ObjectId? b) => a is null ? b is null : b is not null && a.Value.Equals(b.Value);

    /// <summary>Après un changement de branche, Git liste les fichiers qui gardent des modifications locales (« M	a.txt »).</summary>
    private static void ShowLocalChanges(GitContext c)
    {
        var repo = c.Repo;
        var head = repo.Files(repo.Head);
        var work = Status.WorkTree(c.Ws, repo);
        var text = new StringBuilder();
        var paths = head.Keys.Union(repo.Index.Entries.Select(e => e.Path)).Order(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var h = head.GetValueOrDefault(path);
            var i = repo.Index.Get(path);
            var w = work.TryGetValue(path, out var data) ? Status.BlobId(data) : (ObjectId?)null;
            if (i is null && h is not null) text.Append("D\t").Append(path).Append('\n');
            else if (i is not null && h is null) text.Append("A\t").Append(path).Append('\n');
            else if (i is not null && w is null) text.Append("D\t").Append(path).Append('\n');
            else if (i is not null && h is not null && (!i.Id.Equals(h.Id) || !w!.Value.Equals(h.Id))) text.Append("M\t").Append(path).Append('\n');
        }
        c.Out.Write(text.ToString());
    }

    // ── git checkout ────────────────────────────────────────────────────────

    private static int Checkout(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        var dashDash = args.IndexOf("--");
        if (dashDash >= 0)
        {
            var source = dashDash > 0 ? args[0] : null;
            return CheckoutPaths(c, source, args.Skip(dashDash + 1).ToList());
        }
        var track = Tracks(args);
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] is not ("-b" or "-B") || i + 1 >= args.Count) continue;
            var (name, force) = (args[i + 1], args[i] == "-B");
            args.RemoveRange(i, 2);
            return SwitchToNewBranch(c, name, args.FirstOrDefault(), force, "checkout", track);
        }
        if (track == true && args.Count > 0) return FollowNewBranch(c, args[0], "checkout");
        var detach = args.Remove("-d");
        if (args.Count == 0 && detach) args.Add("HEAD");
        if (args.Count == 0) return c.Out.Fatal("You are on a branch yet to be born");
        var target = args[0] == "-" ? repo.PreviousBranch ?? "" : args[0];
        if (!detach && repo.Refs.ContainsKey("refs/heads/" + target)) return SwitchToBranch(c, target);
        if (!detach && TrackRemoteBranch(c, target, "checkout") is { } dwim) return dwim;
        if (Resolve(repo, target) is { } commit)
        {
            if (args.Count > 1) return CheckoutPaths(c, target, args.Skip(1).ToList());
            return SwitchToCommit(c, commit, advice: !detach, target);
        }
        // « git checkout fichier » : restaure depuis l'index
        if (c.Ws.FileExists(c.Ws.Resolve(target)) || repo.Index.Contains(c.RepoPath(target)))
            return CheckoutPaths(c, null, args);
        c.Out.Error($"error: pathspec '{target}' did not match any file(s) known to git\n");
        return 1;
    }

    /// <summary>« git checkout [commit] -- fichiers » : remplace les fichiers par ceux de l'index, ou du commit (index compris).</summary>
    private static int CheckoutPaths(GitContext c, string? source, List<string> paths)
    {
        var repo = c.Repo;
        Dictionary<string, TreeEntry>? files = null;
        if (source is not null)
        {
            if (Resolve(repo, source) is not { } commit)
            {
                c.Out.Error($"error: pathspec '{source}' did not match any file(s) known to git\n");
                return 1;
            }
            files = repo.Files(commit);
        }
        var count = 0;
        foreach (var typed in paths)
        {
            var spec = c.RepoPath(typed);
            bool Match(string p) => spec.Length == 0 || p == spec || p.StartsWith(spec + "/", StringComparison.Ordinal);
            var matched = files is not null
                ? files.Where(f => Match(f.Key)).Select(f => (f.Key, f.Value.Mode, f.Value.Id)).ToList()
                : repo.Index.Entries.Where(e => Match(e.Path)).Select(e => (e.Path, e.Mode, e.Id)).ToList();
            if (matched.Count == 0)
            {
                c.Out.Error($"error: pathspec '{typed}' did not match any file(s) known to git\n");
                return 1;
            }
            foreach (var (path, mode, id) in matched)
            {
                if (files is not null) repo.Index.Set(new IndexEntry(path, mode, id));
                c.Ws.WriteFile(Workstation.Combine(repo.Root, path), repo.Objects.Get<Blob>(id).Data);
                count++;
            }
        }
        // Affiché seulement dans un terminal (mesuré : absent quand la sortie d'erreur n'en est pas un)
        if (c.Ws.Interactive)
            c.Out.Error($"Updated {count} path{(count == 1 ? "" : "s")} from {(source is null ? "the index" : Resolve(repo, source)!.Value.Short)}\n");
        return 0;
    }
}
