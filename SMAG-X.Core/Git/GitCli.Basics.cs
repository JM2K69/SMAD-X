using System.Text;
using SMAGX.Machine;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git init ────────────────────────────────────────────────────────────

    private static int Init(GitContext c)
    {
        var args = c.Args;
        string? branch = null;
        string? dir = null;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "-b") branch = args[++i];
            else if (args[i] != "--") dir = args[i];
        }
        var root = dir is null ? c.Ws.Cwd : c.Ws.Resolve(dir);
        c.Ws.EnsureDirectory(root);
        if (c.Ws.Repositories.ContainsKey(root))
        {
            c.Out.Write($"Reinitialized existing Git repository in {root}/.git/\n");
            return 0;
        }
        if (branch is null && c.Ws.Config(null, "init.defaultBranch") is { } configured) branch = configured;
        if (branch is null)
        {
            c.Hint("Using 'master' as the name for the initial branch. This default branch name\n" +
                   "will change to \"main\" in Git 3.0. To configure the initial branch name\n" +
                   "to use in all of your new repositories, which will suppress this warning,\ncall:\n\n" +
                   "\tgit config --global init.defaultBranch <name>\n\n" +
                   "Names commonly chosen instead of 'master' are 'main', 'trunk' and\n" +
                   "'development'. The just-created branch can be renamed via this command:\n\n" +
                   "\tgit branch -m <name>\n\n" +
                   "Disable this message with \"git config set advice.defaultBranchName false\"", color: false);
            branch = "master";
        }
        c.Ws.Repositories[root] = new Repository(root) { HeadRef = "refs/heads/" + branch };
        c.Out.Write($"Initialized empty Git repository in {root}/.git/\n");
        return 0;
    }

    // ── git config ──────────────────────────────────────────────────────────

    private static int ConfigCommand(GitContext c)
    {
        // Les options d'abord : ce qui suit le premier mot est une valeur, même « -s »
        var args = c.Args.ToList();
        var options = new HashSet<string>();
        void TakeOptions()
        {
            for (; args.Count > 0 && args[0].StartsWith('-'); args.RemoveAt(0)) options.Add(args[0]);
        }
        TakeOptions();
        var verb = args.Count > 0 && args[0] is "set" or "get" or "unset" or "list" ? args[0] : null;
        if (verb is not null)
        {
            args.RemoveAt(0);
            TakeOptions();
        }
        var global = options.Contains("--global");
        var local = options.Contains("--local");
        var list = verb == "list" || options.Contains("-l");
        var unset = verb == "unset" || options.Contains("--unset");
        var get = verb == "get" || options.Contains("--get");

        var repo = c.Ws.FindRepository(c.Ws.Cwd);
        if (list)
        {
            var text = new StringBuilder();
            if (!local) foreach (var (key, value) in c.Ws.GlobalConfig) text.Append(key).Append('=').Append(value).Append('\n');
            if (!global && repo is not null)
                foreach (var (key, value) in repo.Config) text.Append(key).Append('=').Append(value).Append('\n');
            c.Out.Write(text.ToString());
            return 0;
        }
        if (args.Count == 0)
        {
            c.Out.Error("error: wrong number of arguments, should be from 1 to 2\n");
            return 129;
        }
        var name = args[0];
        if (!name.Contains('.'))
        {
            c.Out.Error($"error: key does not contain a section: {name}\n");
            return 1;
        }
        // Un mot de plus (« git config user.name Alice --global ») est pour Git un filtre sur l'ancienne valeur
        if (args.Count > (get || unset ? 1 : 2)) return NotSimulated(c, "git config " + string.Join(' ', c.Args));
        Dictionary<string, string>? store = global ? c.Ws.GlobalConfig : repo?.Config;
        if (args.Count == 1 && !unset)
        {
            var value = global ? c.Ws.GlobalConfig.GetValueOrDefault(name) : local ? repo?.Config.GetValueOrDefault(name) : c.Ws.Config(repo, name);
            if (value is null) return 1;
            c.Out.Write(value + "\n");
            return 0;
        }
        if (store is null) return c.Out.Fatal("not in a git directory");
        if (unset) return store.Remove(name) ? 0 : 5;
        store[name] = args[1];
        return 0;
    }

    // ── git status ──────────────────────────────────────────────────────────

    private static int StatusCommand(GitContext c)
    {
        var paths = c.Args.Where(a => a is "-" || !a.StartsWith('-')).ToList();
        if (paths.FirstOrDefault(p => !c.InsideRepository(p)) is { } outside)
            return c.Out.Fatal($"{outside}: '{outside}' is outside repository at '{c.Repo.Root}'");
        var report = Status.Compute(c.Ws, c.Repo, paths.Count == 0 ? null : paths.Select(c.RepoPath).ToList());
        c.Out.Write(c.Args.Any(a => a is "-s" or "--short")
            ? Status.Short(c.Ws, report)
            : Status.Long(c.Ws, report, Tracking(c.Repo)));
        return 0;
    }


    // ── git add ─────────────────────────────────────────────────────────────

    private static int Add(GitContext c)
    {
        var args = c.Args.Where(a => a != "--").ToList();
        var all = args.Remove("-A") | args.Remove("--all");
        var force = args.Remove("-f") | args.Remove("--force");
        if (args.Count == 0 && !all)
        {
            c.Out.Error("Nothing specified, nothing added.\n");
            c.Hint("Maybe you wanted to say 'git add .'?\nDisable this message with \"git config set advice.addEmptyPathspec false\"");
            return 0;
        }
        var repo = c.Repo;
        var work = Status.WorkTree(c.Ws, repo);
        var ignore = Ignore.Load(work);
        var specs = all && args.Count == 0 ? [""] : new List<string>();
        foreach (var arg in args)
        {
            if (!c.InsideRepository(arg))
                return c.Out.Fatal($"{arg}: '{arg}' is outside repository at '{repo.Root}'");
            specs.Add(c.RepoPath(arg));
        }

        List<string> Tracked(Func<string, bool> match) => repo.Index.Entries.Select(e => e.Path).Concat(repo.Index.Conflicts.Keys).Where(match).ToList();
        static bool Under(string path, string spec) => spec.Length == 0 || path == spec || path.StartsWith(spec + "/", StringComparison.Ordinal);
        // Un seul nom inconnu, et rien n'est ajouté, même les autres
        foreach (var (spec, typed) in specs.Zip(all && args.Count == 0 ? [""] : args))
            if (!work.Keys.Any(p => Under(p, spec)) && Tracked(p => Under(p, spec)).Count == 0 && !(spec.Length == 0 || c.Ws.DirectoryExists(c.Ws.Resolve(typed))))
                return c.Out.Fatal($"pathspec '{typed}' did not match any files");

        var ignoredNamed = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var spec in specs)
        {
            bool Match(string path) => Under(path, spec);
            var files = work.Keys.Where(Match).ToList();
            var tracked = Tracked(Match);
            // Nommer un fichier ignoré, ou un fichier d'un dossier ignoré, est refusé : Git cite alors le dossier
            if (!force && spec.Length > 0 && tracked.Count == 0 && ignore.Match(spec, !work.ContainsKey(spec)) is { Rule.Negated: false } hidden)
                ignoredNamed.Add(hidden.On);
            foreach (var path in files)
            {
                if (!repo.Index.Contains(path) && !force && ignore.IsIgnored(path)) continue;
                var id = repo.Objects.Put(new Blob(work[path]));
                repo.Index.Set(new IndexEntry(path, TreeEntry.FileMode, id));
            }
            foreach (var path in tracked.Where(p => !work.ContainsKey(p)))
                repo.Index.Remove(path);
        }
        if (ignoredNamed.Count > 0)
        {
            c.Out.Error("The following paths are ignored by one of your .gitignore files:\n" + string.Join("", ignoredNamed.Select(p => p + "\n")));
            c.Hint("Use -f if you really want to add them.\nDisable this message with \"git config set advice.addIgnoredFile false\"");
            return 1;
        }
        return 0;
    }

    // ── git check-ignore ────────────────────────────────────────────────────

    /// <summary>
    /// « git check-ignore -v fichier » : quelle ligne de quel .gitignore l'ignore. Un fichier déjà suivi n'est plus ignoré
    /// (sauf avec --no-index) ; avec -v, une règle « ! » qui garde le fichier s'affiche aussi.
    /// </summary>
    private static int CheckIgnore(GitContext c)
    {
        var args = c.Args.TakeWhile(a => a != "--").ToList();
        var quiet = args.Remove("-q");
        var verbose = args.Remove("-v");
        var noIndex = args.Remove("--no-index");
        args.AddRange(c.Args.SkipWhile(a => a != "--").Skip(1));
        if (args.Count == 0) return c.Out.Fatal("no path specified");
        if (quiet && args.Count > 1) return c.Out.Fatal("--quiet is only valid with a single pathname");
        if (quiet && verbose) return c.Out.Fatal("cannot have both --quiet and --verbose");
        var repo = c.Repo;
        if (args.FirstOrDefault(p => !c.InsideRepository(p)) is { } outside)
            return c.Out.Fatal($"{outside}: '{outside}' is outside repository at '{repo.Root}'");
        var ignore = Ignore.Load(Status.WorkTree(c.Ws, repo));
        var found = false;
        foreach (var typed in args)
        {
            var path = c.RepoPath(typed);
            if (path.Length == 0) continue;
            if (!noIndex && repo.Index.Entries.Select(e => e.Path).Concat(repo.Index.Conflicts.Keys)
                    .Any(p => p == path || p.StartsWith(path + "/", StringComparison.Ordinal))) continue;
            if (ignore.Match(path, c.Ws.DirectoryExists(c.Ws.Resolve(typed))) is not var (rule, _) || rule.Negated && !verbose) continue;
            found = true;
            if (!quiet) c.Out.Write(verbose ? $"{rule.File}:{rule.Line}:{rule.Text}\t{typed}\n" : typed + "\n");
        }
        return found ? 0 : 1;
    }

    // ── git commit ──────────────────────────────────────────────────────────

    private static int CommitCommand(GitContext c)
    {
        var args = c.Args;
        var messages = new List<string>();
        var paths = new List<string>();
        bool all = false, amend = false, allowEmpty = false, options = true, quiet = false;
        for (var i = 0; i < args.Count; i++)
        {
            if (!options || args[i] is "-" || !args[i].StartsWith('-')) { paths.Add(args[i]); continue; }
            switch (args[i])
            {
                case "--": options = false; break;
                case "-m": messages.Add(args[++i]); break;
                case "-a": all = true; break;
                case "--amend": amend = true; break;
                case "--allow-empty": allowEmpty = true; break;
                case "-q": quiet = true; break;
            }
        }
        var repo = c.Repo;
        if (all && paths.Count > 0) return c.Out.Fatal($"paths '{paths[0]} ...' with -a does not make sense");
        if (repo.Index.HasConflicts)
        {
            c.Out.Write(string.Concat(repo.Index.Conflicts.Keys.Select(p => "U\t" + p + "\n")));
            c.Out.Error("error: Committing is not possible because you have unmerged files.\n");
            c.Hint("Fix them up in the work tree, and then use 'git add/rm <file>'\nas appropriate to mark resolution and make a commit.");
            return c.Out.Fatal("Exiting because of an unresolved conflict.");
        }
        if (amend && repo.Head is null) return c.Out.Fatal("You have nothing to amend.");
        // Des mots en plus sont des fichiers à valider seuls ; le plus souvent, un message tapé sans guillemets
        if (paths.Count > 0)
        {
            var unknown = paths.Where(typed => !c.InsideRepository(typed) || c.RepoPath(typed) is var path && path.Length > 0
                && !repo.Index.Entries.Any(e => e.Path == path || e.Path.StartsWith(path + "/", StringComparison.Ordinal))).ToList();
            if (unknown.Count == 0)
                return NotSimulated(c, c.Ws.T($"git commit {paths[0]} (un fichier donné à commit)", $"git commit {paths[0]} (a file given to commit)"));
            foreach (var typed in unknown) c.Out.Error($"error: pathspec '{typed}' did not match any file(s) known to git\n");
            return 1;
        }

        if (all)
        {
            var work = Status.WorkTree(c.Ws, repo);
            foreach (var entry in repo.Index.Entries.ToList())
            {
                if (!work.TryGetValue(entry.Path, out var data)) repo.Index.Remove(entry.Path);
                else repo.Index.Set(entry with { Id = repo.Objects.Put(new Blob(data)) });
            }
        }

        var parentFiles = amend
            ? repo.Files(repo.GetCommit(repo.Head!.Value).Parents is [var first, ..] ? first : null)
            : repo.Files(repo.Head);
        var tree = repo.WriteTree(repo.Index.Entries.Select(e => (e.Path, e.Mode, e.Id)));
        var headTree = repo.Head is { } h ? repo.GetCommit(h).Tree : (ObjectId?)null;
        if (!amend && !allowEmpty && repo.MergeHead is null && headTree is { } ht && ht.Equals(tree)
            || !amend && repo.Head is null && !repo.Index.Entries.Any() && !allowEmpty)
        {
            c.Out.Write(Status.Long(c.Ws, Status.Compute(c.Ws, repo), Tracking(repo)));
            return 1;
        }

        var author = c.Identity();
        if (author is null) return c.IdentityMissing();

        var message = messages.Count > 0 ? CleanMessage(string.Join("\n\n", messages))
            : amend ? repo.GetCommit(repo.Head!.Value).Message
            : repo.MergeMessage is { } merge ? CleanMessage(StripComments(merge))
            : null;
        if (message is null && c.Ws.Editor is { } editor)
            message = CleanMessage(StripComments(editor(CommitTemplate(c, repo)) ?? ""));
        if (string.IsNullOrEmpty(message))
        {
            c.Out.Error("Aborting commit due to empty commit message.\n");
            return 1;
        }

        IReadOnlyList<ObjectId> parents;
        Signature commitAuthor = author;
        // Un revert, un cherry-pick ou un rebase arrêté sur un conflit : ce commit le termine. Un cherry-pick garde l'auteur
        // d'origine ; pendant un rebase, seul « git rebase --continue » le garde, « git commit » signe du vôtre (mesuré)
        var picking = repo.Sequencer is { Current: { } pickedId } sequencer ? sequencer : null;
        var picked = picking?.Current is { } p ? repo.GetCommit(p) : null;
        var keepsAuthor = picking is { Kind: SequencerKind.CherryPick } && !amend;
        if (keepsAuthor) commitAuthor = picked!.Author;
        if (amend)
        {
            var old = repo.GetCommit(repo.Head!.Value);
            parents = old.Parents;
            commitAuthor = old.Author;
        }
        else
        {
            var list = new List<ObjectId>();
            if (repo.Head is { } head) list.Add(head);
            if (repo.MergeHead is { } mergeHead) list.Add(mergeHead);
            parents = list;
        }
        var commit = new Commit(tree, parents, commitAuthor, author, message);
        var id = repo.Objects.Put(commit);
        var root = parents.Count == 0;
        var logMessage = (amend ? "commit (amend): " : root ? "commit (initial): " : repo.MergeHead is not null ? "commit (merge): "
            : picking is { Kind: SequencerKind.CherryPick } ? "commit (cherry-pick): " : "commit: ") + commit.Subject;
        MoveHead(repo, id, author, logMessage);
        repo.MergeHead = null;
        repo.MergeMessage = null;
        if (picking is not null)
        {
            picking.Current = null;
            if (picking.Kind != SequencerKind.Rebase && picking.Todo.Count == 0) repo.Sequencer = null;
        }

        if (quiet) return 0;
        var branch = repo.CurrentBranch ?? "detached HEAD";
        c.Out.Write($"[{branch}{(root && !amend ? " (root-commit)" : "")} {id.Short}] {commit.Subject}\n");
        if (amend || picking is { Kind: SequencerKind.CherryPick }) c.Out.Write($" Date: {commitAuthor.LogDate}\n");
        if (parents.Count < 2) c.Out.Write(Summary(repo, parentFiles, repo.Files(id), modes: true));
        return 0;
    }

    /// <summary>Déplace HEAD : la branche courante, ou HEAD détachée.</summary>
    internal static void MoveHead(Repository repo, ObjectId id, Signature who, string message)
    {
        if (repo.HeadRef is { } head) repo.UpdateRef(head, id, who, message);
        else
        {
            repo.Log("HEAD", repo.DetachedHead, id, who, message);
            repo.DetachedHead = id;
        }
    }

    private static string CommitTemplate(GitContext c, Repository repo) =>
        "\n# Please enter the commit message for your changes. Lines starting\n# with '#' will be ignored, and an empty message aborts the commit.\n#\n" +
        string.Concat(Status.Long(c.Ws, Status.Compute(c.Ws, repo)).Split('\n').Select(l => l.Length == 0 ? "#\n" : "# " + l + "\n"));

    private static string StripComments(string text) =>
        string.Join('\n', text.Split('\n').Where(l => !l.StartsWith('#')));

    /// <summary>« 2 files changed, 3 insertions(+), 1 deletion(-) » puis les « create mode » et « delete mode ».</summary>
    internal static string Summary(Repository repo, Dictionary<string, TreeEntry> before, Dictionary<string, TreeEntry> after, bool modes)
    {
        var (files, insertions, deletions, created, deleted, renamed) = Changes(repo, before, after);
        var text = new StringBuilder();
        text.Append(SummaryLine(files.Count, insertions, deletions));
        if (modes) text.Append(ModeLines(before, after, created, deleted, renamed));
        return text.ToString();
    }

    /// <summary>
    /// Les « create mode », « delete mode » et « rename … (100%) », dans l'ordre des chemins (mesuré) ; un renommage
    /// prend la place de son nouveau chemin.
    /// </summary>
    private static string ModeLines(Dictionary<string, TreeEntry> before, Dictionary<string, TreeEntry> after, List<string> created, List<string> deleted,
        List<(string From, string To)> renamed)
    {
        var lines = created.Concat(deleted).Select(path => (Key: path, Line: after.TryGetValue(path, out var a) && !before.ContainsKey(path)
                ? $" create mode {a.Mode} {path}\n"
                : $" delete mode {before[path].Mode} {path}\n"))
            .Concat(renamed.Select(r => (Key: r.To, Line: $" rename {Renames.Pretty(r.From, r.To)} (100%)\n")));
        return string.Concat(lines.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => l.Line));
    }

    internal static string SummaryLine(int files, int insertions, int deletions)
    {
        var text = new StringBuilder($" {files} file{(files == 1 ? "" : "s")} changed");
        if (insertions > 0 || deletions == 0) text.Append($", {insertions} insertion{(insertions == 1 ? "" : "s")}(+)");
        if (deletions > 0 || insertions == 0) text.Append($", {deletions} deletion{(deletions == 1 ? "" : "s")}(-)");
        return text.Append('\n').ToString();
    }

    /// <summary>
    /// Les fichiers changés entre deux états, avec leurs lignes ajoutées et supprimées. Un renommage exact compte pour
    /// un fichier, nommé « {a => b}/f.txt », sans ligne changée.
    /// </summary>
    internal static (List<(string Path, int Insertions, int Deletions)> Files, int Insertions, int Deletions, List<string> Created, List<string> Deleted,
        List<(string From, string To)> Renamed)
        Changes(Repository repo, Dictionary<string, TreeEntry> before, Dictionary<string, TreeEntry> after)
    {
        var renamed = Renames.Exact(
            before.Where(e => !after.ContainsKey(e.Key)).Select(e => (e.Key, e.Value.Id)),
            after.Where(e => !before.ContainsKey(e.Key)).Select(e => (e.Key, e.Value.Id)));
        var renamedFrom = renamed.Select(r => r.From).ToHashSet(StringComparer.Ordinal);
        var renamedTo = renamed.ToDictionary(r => r.To, r => r.From, StringComparer.Ordinal);
        var files = new List<(string, int, int)>();
        var created = new List<string>();
        var deleted = new List<string>();
        int ins = 0, del = 0;
        foreach (var path in before.Keys.Union(after.Keys).Order(StringComparer.Ordinal))
        {
            if (renamedFrom.Contains(path)) continue;
            var a = renamedTo.TryGetValue(path, out var from) ? before[from] : before.GetValueOrDefault(path);
            var b = after.GetValueOrDefault(path);
            if (a is not null && b is not null && a.Id.Equals(b.Id) && a.Mode == b.Mode && from is null) continue;
            var (i, d) = LineDiff.Count(a is null ? null : repo.Objects.Get<Blob>(a.Id).Data, b is null ? null : repo.Objects.Get<Blob>(b.Id).Data);
            files.Add((from is null ? path : Renames.Pretty(from, path), i, d));
            ins += i;
            del += d;
            if (from is not null) continue;
            if (a is null) created.Add(path);
            if (b is null) deleted.Add(path);
        }
        return (files, ins, del, created, deleted, renamed);
    }

    /// <summary>Le diffstat de Git : « a.txt | 3 ++- », barres réduites pour tenir sur 80 colonnes, puis le résumé.</summary>
    internal static string Stat(Repository repo, Dictionary<string, TreeEntry> before, Dictionary<string, TreeEntry> after)
    {
        var (files, insertions, deletions, created, deleted, renamed) = Changes(repo, before, after);
        if (files.Count == 0) return "";
        const int width = 80;
        var maxChange = files.Max(f => f.Insertions + f.Deletions);
        var numberWidth = Math.Max(1, maxChange.ToString().Length);
        var nameWidth = files.Max(f => f.Path.Length);
        var graphWidth = maxChange;
        if (nameWidth + numberWidth + 6 + graphWidth > width)
        {
            if (graphWidth > width * 3 / 8 - numberWidth - 6)
                graphWidth = Math.Max(6, width * 3 / 8 - numberWidth - 6);
            if (nameWidth > width - numberWidth - 6 - graphWidth)
                nameWidth = width - numberWidth - 6 - graphWidth;
        }
        var text = new StringBuilder();
        foreach (var (path, ins, del) in files)
        {
            var name = path.Length > nameWidth ? "..." + path[^(nameWidth - 3)..] : path;
            int add = ins, rem = del;
            if (graphWidth < maxChange)
            {
                // Comme show_stats de Git : le total d'abord, puis le plus petit des deux côtés, le reste à l'autre
                var total = Scale(ins + del, graphWidth, maxChange);
                if (total < 2 && ins > 0 && del > 0) total = 2;
                if (ins < del) { add = Scale(ins, graphWidth, maxChange); rem = total - add; }
                else { rem = Scale(del, graphWidth, maxChange); add = total - rem; }
            }
            text.Append(' ').Append(name.PadRight(nameWidth)).Append(" | ").Append((ins + del).ToString().PadLeft(numberWidth));
            if (add + rem > 0)
            {
                text.Append(' ');
                if (add > 0) text.Append(Ansi.Paint(Ansi.Green, new string('+', add)));
                if (rem > 0) text.Append(Ansi.Paint(Ansi.Red, new string('-', rem)));
            }
            text.Append('\n');
        }
        text.Append(SummaryLine(files.Count, insertions, deletions));
        text.Append(ModeLines(before, after, created, deleted, renamed));
        return text.ToString();
    }

    private static int Scale(int value, int width, int max) => value == 0 ? 0 : 1 + value * (width - 1) / max;

    // ── git log ─────────────────────────────────────────────────────────────

    private static int Log(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        bool graph = false, allRefs = false, patch = false, stat = false, reverse = false, ignoreCase = false, extended = false, literal = false;
        bool nameOnly = false, nameStatus = false;
        int? limit = null;
        var format = LogFormat.Medium;
        var filter = new LogFilter();
        var patterns = new List<(List<System.Text.RegularExpressions.Regex> Of, string Typed)>();
        var rest = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var (option, value) = args[i].StartsWith("--pretty=") ? ("--pretty", args[i]["--pretty=".Length..]) : (args[i], (string?)null);
            switch (option)
            {
                case "--oneline": format = LogFormat.Oneline; break;
                case "--pretty" or "--format":
                    if (option == "--format") value = args[++i];
                    if (LogFormat.Parse(value, format.Abbreviated, out var problem, out var unsupported) is not { } parsed)
                        return unsupported ? NotSimulated(c, $"git log {option}={value}") : c.Out.Fatal(problem!);
                    format = parsed;
                    break;
                case "--abbrev-commit": format = format with { Abbreviated = true }; break;
                case "--no-abbrev-commit": format = format with { Abbreviated = false }; break;
                case "--graph": graph = true; break;
                case "--all": allRefs = true; break;
                case "-p" or "-u" or "--patch": patch = true; break;
                case "--stat": stat = true; break;
                case "--name-only": nameOnly = true; break;
                case "--name-status": nameStatus = true; break;
                case "--reverse": reverse = true; break;
                case "--author": patterns.Add((filter.Authors, args[++i])); break;
                case "--grep": patterns.Add((filter.Words, args[++i])); break;
                case "-i" or "--regexp-ignore-case": ignoreCase = true; break;
                case "-E" or "--extended-regexp": (extended, literal) = (true, false); break;
                case "-F" or "--fixed-strings": (extended, literal) = (false, true); break;
                case "--merges": filter.Merges = true; break;
                case "--no-merges": filter.NoMerges = true; break;
                case "-n": limit = int.Parse(args[++i]); break;
                case "-q": break;   // « git log » n'affiche les changements que si on les demande : rien à taire (mesuré)
                case "--": rest.AddRange(args.Skip(i)); i = args.Count; break;
                default: rest.Add(args[i]); break;
            }
        }
        args = rest;
        if (nameOnly && nameStatus) return c.Out.Fatal("options '--name-only', '--name-status', '--check', and '-s' cannot be used together");
        if (graph && reverse) return c.Out.Fatal("options '--graph' and '--reverse' cannot be used together");
        foreach (var (of, typed) in patterns)
        {
            if (LogFilter.Pattern(typed, extended, literal, ignoreCase, out var invalid) is not { } regex)
                return invalid is null ? NotSimulated(c, $"git log --grep={typed}") : c.Out.Fatal(invalid);
            of.Add(regex);
        }
        // Les commits filtrés ne se touchent plus : Git dessine alors un autre graphe (les parents cachés, les racines décalées)
        if (graph && !filter.IsEmpty) return NotSimulated(c, c.Ws.T("git log --graph (avec --author, --grep, --merges ou --no-merges)", "git log --graph (with --author, --grep, --merges or --no-merges)"));
        // Un motif vise aussi les fichiers disparus, et « :/a.txt » part du haut du dépôt : les chercher à la lettre dirait « aucun commit »
        var dash = args.IndexOf("--");
        if (args.Where((a, i) => dash >= 0 && i > dash && a.StartsWith(':') || (dash < 0 || i > dash) && a.IndexOfAny(['*', '?', '[']) >= 0)
                .FirstOrDefault(a => !PathExists(c, a)) is { } pattern)
            return NotSimulated(c, "git log -- " + pattern);
        if (SplitRevisionsAndPaths(c, args) is not var (revisions, paths)) return 128;
        // Le graphe d'un fichier demande de relier les commits gardés entre eux (la réécriture des parents de Git)
        if (graph && paths.Count > 0) return NotSimulated(c, c.Ws.T("git log --graph (d'un fichier)", "git log --graph (of a file)"));

        var starts = new List<ObjectId>();
        var excluded = new List<ObjectId>();
        if (allRefs)
        {
            starts.AddRange(repo.Refs.Values.Select(repo.CommitOf).OfType<ObjectId>());
            if (repo.Head is { } current) starts.Add(current);
        }
        var positive = false;
        foreach (var rev in revisions)
        {
            // « a..b » : ce qui est accessible depuis b mais pas depuis a ; « a...b » : depuis l'un des deux seulement ; « ^a » : sauf a
            var range = RangeOf(rev);
            var parts = range is var (left, right, symmetric)
                ? new[] { (left.Length == 0 ? "HEAD" : left, !symmetric), (right.Length == 0 ? "HEAD" : right, false) }
                : rev.StartsWith('^') ? [(rev[1..], true)] : [(rev, false)];
            var ids = new List<ObjectId>();
            foreach (var (spec, exclude) in parts)
            {
                if (Resolve(repo, spec) is not { } id) return Ambiguous(c, rev);
                ids.Add(id);
                if (exclude) excluded.Add(id);
                else { starts.Add(id); positive = true; }
            }
            if (range is (_, _, true))
            {
                starts.Add(ids[0]);
                excluded.AddRange(repo.MergeBases(ids[0], ids[1]));
            }
        }
        if (!positive && !allRefs && repo.Head is { } head) starts.Add(head);
        if (!positive && !allRefs && repo.Head is null)
            return c.Out.Fatal($"your current branch '{repo.CurrentBranch}' does not have any commits yet");

        var hidden = excluded.Count > 0 ? repo.Ancestors(excluded) : [];
        var inPaths = paths.Count == 0 ? null : (Func<string, bool>)(path => Under(path, paths));
        var commits = (inPaths is null ? Walk(repo, starts) : WalkPaths(repo, starts, inPaths, hidden, excluded.Select(repo.CommitOf).OfType<ObjectId>().ToHashSet())).Where(id => !hidden.Contains(id)).ToList();
        // --graph range les commits dans l'ordre topologique (--topo-order) avant de les compter
        if (graph) commits = LogGraph.TopoOrder(repo, commits);
        if (!filter.IsEmpty) commits = commits.Where(id => filter.Keeps(repo.GetCommit(id))).ToList();
        if (limit is { } max and >= 0) commits = commits.Take(max).ToList();
        // --reverse retourne les commits déjà comptés : « --reverse -2 » montre les deux derniers
        if (reverse) commits.Reverse();
        var drawing = graph ? new LogGraph(repo, id => !hidden.Contains(id)) : null;
        var template = new LogTemplate(repo, c.Ws.Clock());
        var text = new StringBuilder();
        var first = true;
        var ended = true;
        try
        {
            foreach (var id in commits)
            {
                drawing?.Update(id);
                if (!first && !format.Terminated) text.Append(ended ? drawing?.PaddingLine() : "").Append('\n');
                first = false;
                ended = AppendCommit(repo, id, text, format, stat, patch, merges: false, drawing, inPaths, nameOnly ? 'n' : nameStatus ? 's' : '\0', filter, template);
            }
        }
        catch (LogFormatException e)
        {
            if (e.Unsupported) return NotSimulated(c, "git log --format=" + e.Message);
            c.Out.Error(e.Message);
            return 128;
        }
        c.Out.Write(text.ToString());
        return 0;
    }

    /// <summary>« -n 3 » retiré des arguments (log, reflog) : le nombre de commits demandé, ou null.</summary>
    private static int? Limit(List<string> args)
    {
        int? limit = null;
        for (var at = args.IndexOf("-n"); at >= 0 && at + 1 < args.Count && (args.IndexOf("--") is var end && (end < 0 || at < end)); at = args.IndexOf("-n"))
        {
            limit = int.Parse(args[at + 1]);
            args.RemoveRange(at, 2);
        }
        return limit;
    }

    private static bool Under(string path, List<string> specs) =>
        specs.Any(s => s.Length == 0 || path == s || path.StartsWith(s + "/", StringComparison.Ordinal));

    /// <summary>
    /// « git log -- fichier » : les commits qui changent ces chemins par rapport à leurs parents. Une fusion qui les reprend
    /// tels quels d'un de ses parents n'apparaît pas, et seul ce parent est suivi (la simplification par défaut de Git).
    /// Dans une plage, un parent exclu ne compte que s'il est une de ses bornes (relevant_commit de Git).
    /// </summary>
    private static List<ObjectId> WalkPaths(Repository repo, IEnumerable<ObjectId> starts, Func<string, bool> inPaths,
        HashSet<ObjectId> hidden, HashSet<ObjectId> bounds)
    {
        string State(ObjectId id) => string.Concat(repo.Files(id).Where(f => inPaths(f.Key))
            .OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => $"{f.Key}\0{f.Value.Mode} {f.Value.Id.Hex}\n"));
        var read = new Dictionary<ObjectId, (IReadOnlyList<ObjectId> Followed, bool Same)>();
        (IReadOnlyList<ObjectId> Followed, bool Same) Simplify(ObjectId id)
        {
            if (read.TryGetValue(id, out var known)) return known;
            var mine = State(id);
            var parents = repo.GetCommit(id).Parents;
            if (parents.Count == 0) return read[id] = (parents, mine.Length == 0);
            var relevant = parents.Where(p => !hidden.Contains(p) || bounds.Contains(p)).ToList();
            foreach (var parent in relevant)
                if (State(parent) == mine) return read[id] = ([parent], true);
            return read[id] = (parents, relevant.Count == 0 && parents.All(p => State(p) == mine));
        }
        return Walk(repo, starts, id => Simplify(id).Followed).Where(id => !Simplify(id).Same).ToList();
    }

    /// <summary>Les commits accessibles, du plus récent au plus ancien (date du committeur, à égalité dans l'ordre de découverte), comme « git log ».</summary>
    internal static List<ObjectId> Walk(Repository repo, IEnumerable<ObjectId> starts, Func<ObjectId, IReadOnlyList<ObjectId>>? parents = null)
    {
        var queue = new List<ObjectId>();
        var seen = new HashSet<ObjectId>();
        void Insert(ObjectId id)
        {
            if (!seen.Add(id)) return;
            var date = repo.GetCommit(id).Committer.When;
            var at = queue.FindIndex(q => repo.GetCommit(q).Committer.When < date);
            if (at < 0) queue.Add(id); else queue.Insert(at, id);
        }
        foreach (var start in starts)
            if (repo.CommitOf(start) is { } commit) Insert(commit);
        var result = new List<ObjectId>();
        while (queue.Count > 0)
        {
            var id = queue[0];
            queue.RemoveAt(0);
            result.Add(id);
            foreach (var parent in parents?.Invoke(id) ?? repo.GetCommit(id).Parents) Insert(parent);
        }
        return result;
    }
}
