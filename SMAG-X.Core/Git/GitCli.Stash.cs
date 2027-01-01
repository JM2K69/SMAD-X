using System.Text;
using SMAGX.Machine;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git stash ───────────────────────────────────────────────────────────

    private const string StashRef = "refs/stash";

    /// <summary>
    /// « git stash » : les modifications (index et répertoire de travail) sont rangées dans deux commits (« index on … »
    /// et « WIP on … »), référencés par refs/stash et son reflog (stash@{0}, stash@{1}…), puis le répertoire revient à HEAD.
    /// </summary>
    private static int Stash(GitContext c)
    {
        var args = c.Args.ToList();
        var sub = args.Count > 0 && !args[0].StartsWith('-') ? args[0] : "push";
        if (args.Count > 0 && !args[0].StartsWith('-')) args.RemoveAt(0);
        return sub switch
        {
            "push" => StashPush(c, args),
            "save" => StashPush(c, StashSaveArguments(args)),
            "list" => StashList(c),
            "show" => StashShow(c, args),
            "pop" => StashApply(c, args, pop: true),
            "apply" => StashApply(c, args, pop: false),
            "drop" => StashDrop(c, args),
            "clear" => StashClear(c),
            _ => c.Out.Fatal($"subcommand wasn't specified; 'push' can't be assumed due to unexpected token '{sub}'")
        };
    }

    /// <summary>« git stash save un message » : les mots libres forment le message.</summary>
    private static List<string> StashSaveArguments(List<string> args)
    {
        var words = args.Where((a, i) => !a.StartsWith('-') && (i == 0 || args[i - 1] != "-m")).ToList();
        return words.Count == 0 ? args : [.. args.Where(a => !words.Contains(a)), "-m", string.Join(' ', words)];
    }

    private static int StashPush(GitContext c, List<string> args)
    {
        var repo = c.Repo;
        string? message = null;
        var untracked = false;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "-m": message = args[++i]; break;
                case "-u": untracked = true; break;
                case "--": break;
                // Ranger un seul fichier : le simulateur rangerait tout, il le dit plutôt
                default: return NotSimulated(c, "git stash push " + args[i]);
            }
        }
        if (repo.Head is not { } head)
        {
            c.Out.Error("You do not have the initial commit yet\n");
            return 1;
        }
        if (repo.Index.HasConflicts)
        {
            c.Out.Write(string.Concat(repo.Index.Conflicts.Keys.Select(p => $"{p}: needs merge\n")));
            c.Out.Error("error: could not write index\n");
            return 1;
        }
        var status = Status.Compute(c.Ws, repo);
        var work = Status.WorkTree(c.Ws, repo);
        var ignore = Ignore.Load(work);
        var untrackedFiles = untracked ? work.Keys.Where(p => !repo.Index.Contains(p) && !ignore.IsIgnored(p)).ToList() : [];
        if (status.Staged.Count == 0 && status.Unstaged.Count == 0 && untrackedFiles.Count == 0)
        {
            c.Out.Write("No local changes to save\n");
            return 0;
        }
        var who = c.Identity() ?? Fallback(c);
        var branch = repo.CurrentBranch ?? "(no branch)";
        var on = $"{branch}: {head.Short} {repo.GetCommit(head).Subject}";

        // Les commits du stash, écrits comme Git (stash.c) : I (l'index), U (les non suivis, avec -u), puis W
        var indexTree = repo.WriteTree(repo.Index.Entries.Select(e => (e.Path, e.Mode, e.Id)));
        var index = repo.Objects.Put(new Commit(indexTree, [head], who, who, $"index on {on}\n"));
        var workFiles = new List<(string, string, ObjectId)>();
        foreach (var entry in repo.Index.Entries)
            if (work.TryGetValue(entry.Path, out var data))
                workFiles.Add((entry.Path, entry.Mode, repo.Objects.Put(new Blob(data))));
        var parents = new List<ObjectId> { head, index };
        if (untrackedFiles.Count > 0)
        {
            var tree = repo.WriteTree(untrackedFiles.Select(p => (p, TreeEntry.FileMode, repo.Objects.Put(new Blob(work[p])))));
            parents.Add(repo.Objects.Put(new Commit(tree, [], who, who, $"untracked files on {on}\n")));
        }
        var title = message is null ? $"WIP on {on}" : $"On {branch}: {message}";
        var stash = repo.Objects.Put(new Commit(repo.WriteTree(workFiles), parents, who, who, title));
        repo.UpdateRef(StashRef, stash, who, title);

        ResetHard(c, head);
        foreach (var path in untrackedFiles) c.Ws.DeleteFile(Workstation.Combine(repo.Root, path));
        c.Out.Write($"Saved working directory and index state {title}\n");
        return 0;
    }

    private static int StashList(GitContext c)
    {
        var text = new StringBuilder();
        if (c.Repo.Reflogs.TryGetValue(StashRef, out var log))
            for (var i = log.Count - 1; i >= 0; i--)
                text.Append($"stash@{{{log.Count - 1 - i}}}: {log[i].Message}\n");
        c.Out.Write(text.ToString());
        return 0;
    }

    /// <summary>
    /// L'entrée visée (« stash@{1} », « 1 », ou la plus récente) : son rang, son commit et son nom affiché par « Dropped »,
    /// ou l'erreur de Git et null.
    /// </summary>
    private static (int Index, ObjectId Commit, string Shown)? StashEntry(GitContext c, List<string> args, out int code)
    {
        code = 0;
        var repo = c.Repo;
        var spec = args.FirstOrDefault(a => !a.StartsWith('-'));
        var log = repo.Reflogs.GetValueOrDefault(StashRef) ?? [];
        if (log.Count == 0 || !repo.Refs.ContainsKey(StashRef))
        {
            c.Out.Error(spec is null ? "No stash entries found.\n" : $"error: {spec} is not a valid reference\n");
            code = 128;
            return null;
        }
        int n;
        if (spec is null) n = 0;
        else if (int.TryParse(spec, out var number) && number >= 0) n = number;
        else if (spec.StartsWith("stash@{") && spec.EndsWith('}') && int.TryParse(spec[7..^1], out var inner) && inner >= 0) n = inner;
        else
        {
            c.Out.Error($"error: {spec} is not a valid reference\n");
            code = 128;
            return null;
        }
        if (n >= log.Count)
        {
            code = c.Out.Fatal($"log for 'stash' only has {log.Count} entries");
            return null;
        }
        return (n, log[log.Count - 1 - n].New, spec is null ? "refs/stash@{0}" : spec.StartsWith("stash@{") ? spec : $"stash@{{{n}}}");
    }

    private static int StashShow(GitContext c, List<string> args)
    {
        var repo = c.Repo;
        var patch = args.Remove("-p") | args.Remove("--patch");
        var stat = args.Remove("--stat") || !patch;
        if (StashEntry(c, args, out var code) is not var (_, stash, _)) return code;
        var commit = repo.GetCommit(stash);
        var pairs = DiffOutput.Pairs(DiffOutput.Of(repo, repo.Files(commit.Parents[0])), DiffOutput.Of(repo, repo.Files(stash)));
        c.Out.Write(Body(stat, patch, () => DiffOutput.Stat(pairs), () => DiffOutput.Patches(pairs)));
        return 0;
    }

    /// <summary>
    /// « git stash apply » et « pop » : les changements du stash sont fusionnés dans le répertoire de travail (étiquettes
    /// « Updated upstream » et « Stashed changes » en cas de conflit), désindexés sans --index, puis Git affiche l'état ;
    /// pop supprime l'entrée, sauf conflit (« The stash entry is kept »).
    /// </summary>
    private static int StashApply(GitContext c, List<string> args, bool pop)
    {
        var repo = c.Repo;
        var keepIndex = args.Remove("--index");
        if (StashEntry(c, args, out var code) is not var (n, stash, shown)) return code;
        const string Kept = "The stash entry is kept in case you need it again.\n";
        if (repo.Index.HasConflicts)
        {
            c.Out.Write(string.Concat(repo.Index.Conflicts.Keys.Select(p => $"{p}: needs merge\n")));
            c.Out.Error("error: could not write index\n");
            if (pop) c.Out.Write(Kept);
            return 128;
        }
        var commit = repo.GetCommit(stash);
        var baseFiles = repo.Files(commit.Parents[0]);
        var indexFiles = commit.Parents.Count > 1 ? repo.Files(commit.Parents[1]) : baseFiles;
        var stashed = repo.Files(stash);
        var ours = repo.Index.Entries.ToDictionary(e => e.Path, e => new TreeEntry(e.Mode, e.Path, e.Id), StringComparer.Ordinal);

        // Les fichiers non suivis du stash (-u) ne doivent pas déjà exister
        var untracked = commit.Parents.Count > 2 ? repo.Files(commit.Parents[2]) : [];
        var existing = untracked.Keys.Where(p => c.Ws.FileExists(Workstation.Combine(repo.Root, p))).ToList();
        if (existing.Count > 0)
        {
            c.Out.Error(string.Concat(existing.Select(p => $"{p} already exists, no checkout\n")) + "error: could not restore untracked files from stash\n");
            if (pop) c.Out.Write(Kept);
            return 128;
        }

        var (result, conflicts, output) = MergeTrees(repo, baseFiles, ours, stashed, "Updated upstream", "Stashed changes");
        if (!ApplyMerge(c, ours, result, conflicts, "merge"))
        {
            c.Out.Write(Status.Long(c.Ws, Status.Compute(c.Ws, repo), Tracking(repo)));
            if (pop) c.Out.Write(Kept);
            return 128;
        }
        c.Out.Write(output);
        foreach (var (path, entry) in untracked)
            c.Ws.WriteFile(Workstation.Combine(repo.Root, path), repo.Objects.Get<Blob>(entry.Id).Data);

        if (conflicts.Count == 0)
        {
            // L'index revient à ce qu'il était : sans --index, seuls les fichiers nouveaux du stash restent ajoutés ;
            // avec --index, les changements indexés au moment du stash sont indexés de nouveau
            foreach (var path in ours.Keys.Union(result.Keys).ToList())
            {
                if (conflicts.ContainsKey(path)) continue;
                var mine = ours.GetValueOrDefault(path);
                var merged = result.GetValueOrDefault(path);
                if (Same(mine, merged)) continue;
                var target = mine;
                if (keepIndex && !Same(baseFiles.GetValueOrDefault(path), indexFiles.GetValueOrDefault(path))) target = indexFiles.GetValueOrDefault(path);
                else if (mine is null && merged is not null && !baseFiles.ContainsKey(path)) target = merged;
                if (target is null) repo.Index.Remove(path);
                else repo.Index.Set(new IndexEntry(path, target.Mode, target.Id));
            }
        }

        c.Out.Write(Status.Long(c.Ws, Status.Compute(c.Ws, repo), Tracking(repo)));
        if (conflicts.Count > 0)
        {
            if (pop) c.Out.Write(Kept);
            return 1;
        }
        if (pop)
        {
            DropStash(repo, n);
            c.Out.Write($"Dropped {shown} ({stash.Hex})\n");
        }
        return 0;
    }

    private static int StashDrop(GitContext c, List<string> args)
    {
        if (StashEntry(c, args, out var code) is not var (n, stash, shown)) return code;
        DropStash(c.Repo, n);
        c.Out.Write($"Dropped {shown} ({stash.Hex})\n");
        return 0;
    }

    /// <summary>Retire stash@{n} du reflog ; refs/stash suit l'entrée la plus récente, et disparaît avec la dernière.</summary>
    private static void DropStash(Repository repo, int n)
    {
        var log = repo.Reflogs[StashRef];
        log.RemoveAt(log.Count - 1 - n);
        if (log.Count == 0)
        {
            repo.Refs.Remove(StashRef);
            repo.Reflogs.Remove(StashRef);
        }
        else repo.Refs[StashRef] = log[^1].New;
    }

    private static int StashClear(GitContext c)
    {
        c.Repo.Refs.Remove(StashRef);
        c.Repo.Reflogs.Remove(StashRef);
        return 0;
    }
}
