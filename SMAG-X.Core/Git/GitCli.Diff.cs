using System.Text;
using SMAGX.Machine;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git diff ────────────────────────────────────────────────────────────

    private static int DiffCommand(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        var staged = args.Remove("--staged") | args.Remove("--cached");
        var stat = args.Remove("--stat");
        var nameOnly = args.Remove("--name-only");
        var nameStatus = args.Remove("--name-status");
        var patch = args.RemoveAll(a => a is "-p" or "-u" or "--patch") > 0;
        if (nameOnly && nameStatus) return c.Out.Fatal("options '--name-only', '--name-status', '--check', and '-s' cannot be used together");
        if (SplitRevisionsAndPaths(c, args) is not var (revs, paths)) return 128;

        Dictionary<string, DiffFile> before, after;
        var unmerged = new List<string>();
        var changed = new List<string>();
        bool Match(string path) => paths.Count == 0 || paths.Any(s => s.Length == 0 || path == s || path.StartsWith(s + "/", StringComparison.Ordinal));
        if (revs.Count == 1 && RangeOf(revs[0]) is var (left, right, symmetric))
        {
            if (TreeFor(c, left.Length == 0 ? "HEAD" : left) is not { } l || TreeFor(c, right.Length == 0 ? "HEAD" : right) is not { } r) return 128;
            if (symmetric)
            {
                var bases = repo.MergeBases(l, r);
                if (bases.Count == 0) return c.Out.Fatal($"{revs[0]}: no merge base");
                l = bases[0];
            }
            before = DiffOutput.Of(repo, repo.Files(l));
            after = DiffOutput.Of(repo, repo.Files(r));
        }
        else if (revs.Count == 2)
        {
            if (TreeFor(c, revs[0]) is not { } l || TreeFor(c, revs[1]) is not { } r) return 128;
            before = DiffOutput.Of(repo, repo.Files(l));
            after = DiffOutput.Of(repo, repo.Files(r));
        }
        else if (revs.Count > 2)
        {
            return NotSimulated(c, c.Ws.T("git diff (plus de deux révisions)", "git diff (more than two revisions)"));
        }
        else if (staged)
        {
            var source = revs.Count == 1 ? TreeFor(c, revs[0]) : repo.Head;
            if (revs.Count == 1 && source is null) return 128;
            before = DiffOutput.Of(repo, repo.Files(source));
            after = DiffOutput.Of(repo, repo.Index.Entries.Select(e => (e.Path, e.Mode, e.Id)));
            unmerged.AddRange(repo.Index.Conflicts.Keys);
            foreach (var path in unmerged) before.Remove(path);
        }
        else if (revs.Count == 1)
        {
            if (TreeFor(c, revs[0]) is not { } source) return 128;
            before = DiffOutput.Of(repo, repo.Files(source));
            after = WorkTreeSide(c, before.Keys);
        }
        else
        {
            before = DiffOutput.Of(repo, repo.Index.Entries.Select(e => (e.Path, e.Mode, e.Id)));
            after = WorkTreeSide(c, []);
        }
        before = before.Where(f => Match(f.Key)).ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
        after = after.Where(f => Match(f.Key)).ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
        var pairs = DiffOutput.Pairs(before, after);

        // Un conflit en cours : « git diff » montre le diff combiné de « nous » et « eux » contre le fichier du répertoire
        var combined = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (revs.Count == 0 && !staged)
        {
            var work = Status.WorkTree(c.Ws, repo);
            foreach (var (path, stages) in repo.Index.Conflicts.Where(p => Match(p.Key)))
            {
                // Une seule version (modifié d'un côté, supprimé ou renommé de l'autre) : rien à comparer
                if (stages[1] is null || stages[2] is null) { unmerged.Add(path); continue; }
                if (!work.TryGetValue(path, out var data)) continue;
                if (!Status.BlobId(data).Equals(stages[1]!.Id)) changed.Add(path);
                DiffFile? Side(IndexEntry? e) => e is null ? null : new DiffFile(path, e.Mode, e.Id, repo.Objects.Get<Blob>(e.Id).Data);
                combined[path] = stat || nameOnly || nameStatus ? path
                    : DiffOutput.Combined(path, [Side(stages[1]), Side(stages[2])], new DiffFile(path, (stages[1] ?? stages[2])!.Mode, Status.BlobId(data), data), worktree: true);
            }
        }

        if (nameOnly || nameStatus)
        {
            var lines = pairs.Select(p => (Key: (p.New ?? p.Old)!.Path,
                    Line: NameLine(p, nameStatus)))
                .Concat(combined.Keys.Select(path => (Key: path, Line: nameOnly ? path : "U\t" + path)))
                .Concat(unmerged.Where(Match).Select(path => (Key: path, Line: nameOnly ? path : "U\t" + path)))
                // Un fichier en conflit est cité deux fois : non fusionné, et différent de votre version
                .Concat(changed.Select(path => (Key: path, Line: nameOnly ? path : "M\t" + path)))
                .OrderBy(l => l.Key, StringComparer.Ordinal);
            c.Out.Write(string.Concat(lines.Select(l => l.Line + "\n")));
            return 0;
        }
        if (stat && combined.Count + unmerged.Count(Match) > 0)
            return NotSimulated(c, c.Ws.T("git diff --stat (pendant un conflit)", "git diff --stat (during a conflict)"));
        if (stat)
        {
            c.Out.Write(Body(stat, patch, () => DiffOutput.Stat(pairs), () => DiffOutput.Patches(pairs)));
            return 0;
        }
        // Git écrit d'abord les fichiers en conflit (diff --cc), puis les autres, chaque groupe dans l'ordre des noms
        c.Out.Write(string.Concat(combined.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Value)));
        var parts = pairs.Select(p => (Key: (p.New ?? p.Old)!.Path, Text: DiffOutput.Patch(p.Old, p.New)))
            .Concat(unmerged.Where(Match).Select(path => (Key: path, Text: $"* Unmerged path {path}\n")))
            .OrderBy(p => p.Key, StringComparer.Ordinal);
        c.Out.Write(string.Concat(parts.Select(p => p.Text)));
        return 0;
    }

    /// <summary>« a.txt » (--name-only), ou « M\ta.txt » et « R100\ta.txt\tb.txt » (--name-status).</summary>
    private static string NameLine((DiffFile? Old, DiffFile? New) pair, bool status)
    {
        var path = (pair.New ?? pair.Old)!.Path;
        if (!status) return path;
        if (pair.Old is null) return "A\t" + path;
        if (pair.New is null) return "D\t" + path;
        return pair.Old.Path != path ? $"R100\t{pair.Old.Path}\t{path}" : "M\t" + path;
    }

    /// <summary>Le répertoire de travail, pour les chemins suivis (index, et ceux d'un commit comparé) : un fichier effacé n'y est plus.</summary>
    private static Dictionary<string, DiffFile> WorkTreeSide(GitContext c, IEnumerable<string> alsoTracked)
    {
        var repo = c.Repo;
        var work = Status.WorkTree(c.Ws, repo);
        var side = new Dictionary<string, DiffFile>(StringComparer.Ordinal);
        var modes = repo.Index.Entries.ToDictionary(e => e.Path, e => e.Mode, StringComparer.Ordinal);
        foreach (var path in modes.Keys.Concat(alsoTracked).Distinct())
        {
            if (repo.Index.Conflicts.ContainsKey(path)) continue;
            if (work.TryGetValue(path, out var data))
                side[path] = new DiffFile(path, modes.GetValueOrDefault(path, TreeEntry.FileMode), Status.BlobId(data), data);
        }
        return side;
    }

    /// <summary>« a..b », « a...b », « ..b » : les deux bouts d'une plage, ou null si ce n'en est pas une.</summary>
    private static (string Left, string Right, bool Symmetric)? RangeOf(string spec)
    {
        var at = spec.IndexOf("...", StringComparison.Ordinal);
        if (at >= 0) return (spec[..at], spec[(at + 3)..], true);
        at = spec.IndexOf("..", StringComparison.Ordinal);
        return at >= 0 ? (spec[..at], spec[(at + 2)..], false) : null;
    }

    /// <summary>Le commit d'une révision tapée, ou l'erreur de Git (« bad revision ») et null.</summary>
    private static ObjectId? TreeFor(GitContext c, string spec)
    {
        if (Resolve(c.Repo, spec) is { } id) return id;
        c.Out.Fatal($"bad revision '{spec}'");
        return null;
    }

    private static bool PathExists(GitContext c, string typed)
    {
        var absolute = c.Ws.Resolve(typed);
        return c.Ws.FileExists(absolute) || c.Ws.DirectoryExists(absolute);
    }

    private const string SeparatorAdvice = "Use '--' to separate paths from revisions, like this:\n'git <command> [<revision>...] -- [<file>...]'\n";

    /// <summary>« ambiguous argument » : un mot qui n'est ni une révision ni un fichier, code 128.</summary>
    private static int Ambiguous(GitContext c, string arg)
    {
        c.Out.Error($"fatal: ambiguous argument '{arg}': unknown revision or path not in the working tree.\n" + SeparatorAdvice);
        return 128;
    }

    private static bool IsRevision(Repository repo, string arg) =>
        arg.StartsWith('^') ? Resolve(repo, arg[1..]) is not null :
        RangeOf(arg) is var (l, r, _) ? (l.Length == 0 || Resolve(repo, l) is not null) && (r.Length == 0 || Resolve(repo, r) is not null) : Resolve(repo, arg) is not null;

    /// <summary>
    /// Sépare révisions et chemins comme Git : avant « -- », chaque argument est une révision, sinon un chemin existant
    /// (les suivants aussi) ; un argument qui n'est ni l'un ni l'autre est refusé (« ambiguous argument »).
    /// </summary>
    private static (List<string> Revisions, List<string> Paths)? SplitRevisionsAndPaths(GitContext c, List<string> args)
    {
        var repo = c.Repo;
        var revs = new List<string>();
        var paths = new List<string>();
        var dashDash = args.IndexOf("--");
        var before = dashDash >= 0 ? args.Take(dashDash).ToList() : args;
        foreach (var arg in before)
        {
            if (paths.Count == 0 && IsRevision(repo, arg))
            {
                if (dashDash < 0 && PathExists(c, arg) && !arg.Contains(".."))
                {
                    c.Out.Error($"fatal: ambiguous argument '{arg}': both revision and filename\n" + SeparatorAdvice);
                    return null;
                }
                revs.Add(arg);
            }
            else if (dashDash >= 0)
            {
                c.Out.Fatal($"bad revision '{arg}'");
                return null;
            }
            else if (PathExists(c, arg) && c.InsideRepository(arg)) paths.Add(c.RepoPath(arg));
            else
            {
                Ambiguous(c, arg);
                return null;
            }
        }
        if (dashDash >= 0)
            foreach (var typed in args.Skip(dashDash + 1))
            {
                if (!c.InsideRepository(typed))
                {
                    c.Out.Fatal($"{typed}: '{typed}' is outside repository at '{repo.Root}'");
                    return null;
                }
                paths.Add(c.RepoPath(typed));
            }
        return (revs, paths);
    }

    // ── git show ────────────────────────────────────────────────────────────

    private static int Show(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        var oneline = args.Remove("--oneline");
        // De -s et -p (ou --stat), le dernier l'emporte ; -q ne tait que le détail affiché par défaut (mesuré)
        var patchAt = args.FindLastIndex(a => a is "-p" or "-u" or "--patch");
        var silentAt = args.FindLastIndex(a => a is "-s" or "--no-patch");
        var noPatch = silentAt > patchAt || patchAt < 0 && args.Contains("-q");
        var stat = args.LastIndexOf("--stat") > silentAt;
        var patch = !noPatch && (!stat || patchAt >= 0);
        args.RemoveAll(a => a is "-p" or "-u" or "--patch" or "-s" or "--no-patch" or "-q" or "--stat");
        // « git show commit -- fichier » : le reste du commit ne doit pas s'afficher comme si de rien n'était
        var specs = args.TakeWhile(a => a != "--").ToList();
        if (args.Count > specs.Count + 1 || specs.Any(s => !s.Contains(':') && ResolveObject(repo, s) is null && PathExists(c, s)))
            return NotSimulated(c, c.Ws.T("git show (un seul fichier du commit)", "git show (a single file of the commit)"));
        if (specs.Count == 0) specs.Add("HEAD");
        var text = new StringBuilder();
        var first = true;
        foreach (var spec in specs)
        {
            var colon = spec.IndexOf(':');
            if (colon >= 0)
            {
                var code = ShowPath(c, spec[..colon], spec[(colon + 1)..], text);
                if (code != 0) { c.Out.Write(text.ToString()); return code; }
                continue;
            }
            if (ResolveObject(repo, spec) is not { } id || !repo.Objects.Contains(id))
            {
                c.Out.Write(text.ToString());
                return Ambiguous(c, spec);
            }
            switch (repo.Objects.Get(id))
            {
                case Tag tag:
                    if (!first) text.Append('\n');
                    text.Append(Ansi.Paint(Ansi.Yellow, "tag " + tag.Name)).Append('\n');
                    text.Append($"Tagger: {tag.Tagger.Name} <{tag.Tagger.Email}>\n");
                    text.Append($"Date:   {tag.Tagger.LogDate}\n\n");
                    text.Append(tag.Message.TrimEnd('\n')).Append("\n\n");
                    if (repo.CommitOf(id) is { } tagged)
                        AppendCommit(repo, tagged, text, oneline ? LogFormat.Oneline : LogFormat.Medium, stat, patch, merges: true);
                    break;
                case Commit:
                    if (!first && !oneline) text.Append('\n');
                    AppendCommit(repo, id, text, oneline ? LogFormat.Oneline : LogFormat.Medium, stat, patch, merges: true);
                    break;
                case Blob blob:
                    text.Append(blob.Text);
                    break;
                case Tree tree:
                    AppendTree(spec, tree, text);
                    break;
            }
            first = false;
        }
        c.Out.Write(text.ToString());
        return 0;
    }

    /// <summary>« git show HEAD:chemin » : le fichier tel quel, ou le contenu d'un dossier.</summary>
    private static int ShowPath(GitContext c, string rev, string path, StringBuilder text)
    {
        var repo = c.Repo;
        var name = rev.Length == 0 ? "HEAD" : rev;
        if (Resolve(repo, name) is not { } commit)
        {
            c.Out.Fatal($"invalid object name '{name}'.");
            return 128;
        }
        path = path.Trim('/');
        if (path.Length == 0)
        {
            AppendTree(rev + ":", repo.Objects.Get<Tree>(repo.GetCommit(commit).Tree), text);
            return 0;
        }
        var files = repo.Files(commit);
        if (files.TryGetValue(path, out var entry))
        {
            text.Append(repo.Objects.Get<Blob>(entry.Id).Text);
            return 0;
        }
        var tree = repo.Objects.Get<Tree>(repo.GetCommit(commit).Tree);
        foreach (var part in path.Split('/'))
        {
            if (tree.Entries.FirstOrDefault(e => e.Name == part && e.IsTree) is not { } sub) { tree = null!; break; }
            tree = repo.Objects.Get<Tree>(sub.Id);
        }
        if (tree is not null)
        {
            AppendTree($"{rev}:{path}", tree, text);
            return 0;
        }
        c.Out.Fatal($"path '{path}' does not exist in '{name}'");
        return 128;
    }

    private static void AppendTree(string name, Tree tree, StringBuilder text)
    {
        text.Append(Ansi.Paint(Ansi.Yellow, "tree " + name)).Append("\n\n");
        foreach (var entry in tree.Entries) text.Append(entry.Name).Append(entry.IsTree ? "/" : "").Append('\n');
    }

    /// <summary>
    /// Un commit comme « git log » ou « git show » l'écrit : en-tête et message, puis son patch ou son diffstat contre
    /// son parent (une fusion : diff combiné en mode dense pour « show », rien pour « log »).
    /// </summary>
    private static bool AppendCommit(Repository repo, ObjectId id, StringBuilder text, LogFormat format, bool stat, bool patch, bool merges, LogGraph? graph = null,
        Func<string, bool>? inPaths = null, char names = '\0', LogFilter? filter = null, LogTemplate? template = null)
    {
        var commit = repo.GetCommit(id);
        var oneline = format.Style == LogStyle.Oneline;
        // Avec --graph, les lignes du graphe précèdent l'en-tête, puis chaque ligne du message (graph_show_commit_msg)
        graph?.ShowCommit(text);
        string message;
        if (format.Style == LogStyle.User) message = template!.Expand(id, format.Template);
        else
        {
            text.Append(Ansi.Paint(Ansi.Yellow, (oneline ? "" : "commit ") + (format.Abbreviated ? id.Short : id.Hex))).Append(Decorations(repo, id)).Append(oneline ? ' ' : '\n');
            if (!oneline) graph?.ShowOneline(text);
            message = oneline ? LogTemplate.Subject(commit.Message) : Header(commit, format.Style, filter);
        }
        // Git retient si le message finit sa ligne : le séparateur et l'espace avant les fichiers en dépendent
        var ended = message.EndsWith('\n');
        if (graph is null) text.Append(message);
        else graph.ShowCommitMessage(text, message);
        if (format.Terminated && !format.IsEmpty) text.Append(ended ? graph?.PaddingLine() : "").Append('\n');
        AppendChanges(repo, id, commit, text, format, stat, patch, merges, graph, inPaths, names);
        return ended;
    }

    /// <summary>Les lignes « Author: » et « Date: » selon le format, puis le message en retrait ; ce que --author et --grep ont trouvé est en rouge.</summary>
    private static string Header(Commit commit, LogStyle style, LogFilter? filter)
    {
        var text = new StringBuilder();
        if (commit.Parents.Count > 1) text.Append("Merge: ").Append(string.Join(' ', commit.Parents.Select(p => p.Short))).Append('\n');
        var author = LogFilter.Highlight(LogFilter.Who(commit.Author), filter?.Authors ?? []);
        var committer = LogFilter.Who(commit.Committer);
        text.Append(style switch
        {
            LogStyle.Short => $"Author: {author}\n",
            LogStyle.Full => $"Author: {author}\nCommit: {committer}\n",
            LogStyle.Fuller => $"Author:     {author}\nAuthorDate: {commit.Author.LogDate}\nCommit:     {committer}\nCommitDate: {commit.Committer.LogDate}\n",
            _ => $"Author: {author}\nDate:   {commit.Author.LogDate}\n"
        }).Append('\n');
        IEnumerable<string> lines = commit.Message.TrimEnd('\n').Split('\n');
        // Le format court s'arrête à la première ligne vide
        if (style == LogStyle.Short) lines = lines.TakeWhile(l => l.Trim().Length > 0);
        foreach (var line in lines) text.Append("    ").Append(LogFilter.Highlight(line, filter?.Words ?? [])).Append('\n');
        return text.ToString();
    }

    private static void AppendChanges(Repository repo, ObjectId id, Commit commit, StringBuilder text, LogFormat format, bool stat, bool patch, bool merges,
        LogGraph? graph, Func<string, bool>? inPaths, char names)
    {
        var oneline = format.Style == LogStyle.Oneline;
        // --name-only et --name-status l'emportent sur --stat et -p
        if (names != '\0') stat = patch = false;
        if (!stat && !patch && names == '\0') return;
        Dictionary<string, TreeEntry> Shown(ObjectId? of) => inPaths is null ? repo.Files(of)
            : repo.Files(of).Where(f => inPaths(f.Key)).ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
        var pairs = DiffOutput.Pairs(DiffOutput.Of(repo, Shown(commit.Parents.Count > 0 ? commit.Parents[0] : null)), DiffOutput.Of(repo, Shown(id)));
        string body;
        if (commit.Parents.Count > 1)
        {
            if (!merges) return;
            body = Body(stat, patch, () => DiffOutput.Stat(pairs), () => CombinedOfMerge(repo, id, commit));
        }
        else if (names != '\0') body = string.Concat(pairs.Select(p => NameLine(p, names == 's') + "\n"));
        else body = Body(stat, patch, () => DiffOutput.Stat(pairs), () => DiffOutput.Patches(pairs));
        if (body.Length == 0)
        {
            // « git show --oneline » d'une fusion sans conflit : Git écrit quand même la ligne vide du diff combiné
            if (oneline && commit.Parents.Count > 1) text.Append('\n');
            return;
        }
        // Résumé et patch ensemble : Git sépare le message par « --- », comme dans un courriel
        if ((!oneline || commit.Parents.Count > 1) && !format.IsEmpty) text.Append(graph?.PaddingLine()).Append(stat && patch && commit.Parents.Count < 2 ? "---\n" : "\n");
        if (graph is null)
        {
            text.Append(body);
            return;
        }
        // Chaque ligne du diff est précédée des colonnes du graphe (le préfixe de sortie de diff)
        foreach (var line in body.Split('\n').SkipLast(1))
            text.Append(graph.PaddingLine()).Append(line).Append('\n');
    }

    /// <summary>--stat, le patch, ou les deux séparés par une ligne vide.</summary>
    private static string Body(bool stat, bool patch, Func<string> summary, Func<string> changes)
    {
        if (!stat) return changes();
        var text = summary();
        return patch && changes() is { Length: > 0 } detail ? text + "\n" + detail : text;
    }

    /// <summary>Le diff combiné d'une fusion : les fichiers qui diffèrent de tous les parents (une résolution de conflit).</summary>
    private static string CombinedOfMerge(Repository repo, ObjectId id, Commit commit)
    {
        var result = repo.Files(id);
        var parents = commit.Parents.Select(p => repo.Files(p)).ToList();
        var paths = result.Keys.Union(parents.SelectMany(p => p.Keys)).Order(StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (var path in paths)
        {
            var mine = result.GetValueOrDefault(path);
            if (mine is null) continue;
            if (parents.Any(p => p.TryGetValue(path, out var e) && e.Id.Equals(mine.Id))) continue;
            DiffFile? Side(Dictionary<string, TreeEntry> files) =>
                files.TryGetValue(path, out var e) ? new DiffFile(path, e.Mode, e.Id, repo.Objects.Get<Blob>(e.Id).Data) : null;
            text.Append(DiffOutput.Combined(path, parents.Select(Side).ToList(), Side(result)!, worktree: false));
        }
        return text.ToString();
    }
}
