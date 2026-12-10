using System.Text;
using System.Text.RegularExpressions;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git tag ─────────────────────────────────────────────────────────────

    private static int TagCommand(GitContext c)
    {
        var repo = c.Repo;
        var args = SplitFlags(c.Args, "mn");
        var delete = false;
        var list = false;
        var annotate = false;
        var force = false;
        int? lines = null;
        var messages = new List<string>();
        var positional = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            switch (a)
            {
                case "-d" or "--delete": delete = true; break;
                case "-l" or "--list": list = true; break;
                case "-a" or "--annotate": annotate = true; break;
                case "-f" or "--force": force = true; break;
                case "-m" or "--message" when i + 1 < args.Count:
                    messages.Add(args[++i]);
                    annotate = true;
                    break;
                case "-n":
                    if (i + 1 < args.Count && int.TryParse(args[i + 1], out var n)) { lines = n; i++; }
                    else lines = 1;
                    break;
                default:
                    if (a.StartsWith("--message=")) { messages.Add(a["--message=".Length..]); annotate = true; }
                    else if (a.StartsWith("-n") && int.TryParse(a[2..], out var m)) lines = m;
                    else if (a.StartsWith('-') && a != "--")
                    {
                        c.Out.Error($"error: unknown option `{a.TrimStart('-')}'\n");
                        return 129;
                    }
                    else if (a != "--") positional.Add(a);
                    break;
            }
        }

        if (delete) return DeleteTags(c, positional);
        if (list || lines is not null || positional.Count == 0 && !annotate)
            return ListTags(c, positional, lines ?? 0);
        if (positional.Count == 0 || positional.Count > 2)
        {
            c.Out.Error("fatal: too many arguments\n");
            return 128;
        }

        var name = positional[0];
        var target = positional.Count > 1 ? positional[1] : "HEAD";
        if (ResolveObject(repo, target) is not { } objectId || !repo.Objects.Contains(objectId))
            return c.Out.Fatal($"Failed to resolve '{target}' as a valid ref.");
        if (!ValidBranchName(name) || name.Contains("@{") || name.EndsWith('.'))
            return c.Out.Fatal($"'{name}' is not a valid tag name.");
        var full = "refs/tags/" + name;
        var previous = repo.Refs.TryGetValue(full, out var p) ? p : (ObjectId?)null;
        if (previous is not null && !force) return c.Out.Fatal($"tag '{name}' already exists");

        var id = objectId;
        if (annotate)
        {
            var tagger = c.Identity();
            if (tagger is null) return c.IdentityMissing();
            var message = messages.Count > 0 ? CleanMessage(string.Join("\n\n", messages)) : null;
            if (message is null && c.Ws.Editor is { } editor)
                message = CleanMessage(StripComments(editor($"\n#\n# Write a message for tag:\n#   {name}\n# Lines starting with '#' will be ignored.\n") ?? ""));
            if (string.IsNullOrEmpty(message)) return c.Out.Fatal("no tag message?");
            var kind = repo.Objects.Get(objectId).TypeName;
            id = repo.Objects.Put(new Tag(objectId, kind, name, tagger, message));
        }
        repo.Refs[full] = id;
        if (force && previous is { } was && !was.Equals(id))
            c.Out.Write($"Updated tag '{name}' (was {was.Short})\n");
        return 0;
    }

    private static int DeleteTags(GitContext c, List<string> names)
    {
        var repo = c.Repo;
        var code = 0;
        foreach (var name in names)
        {
            if (repo.Refs.Remove("refs/tags/" + name, out var id))
                c.Out.Write($"Deleted tag '{name}' (was {id.Short})\n");
            else
            {
                c.Out.Error($"error: tag '{name}' not found.\n");
                code = 1;
            }
        }
        return code;
    }

    /// <summary>« git tag », « git tag -l "v1.*" », « git tag -n » : les étiquettes dans l'ordre des noms, avec leur message.</summary>
    private static int ListTags(GitContext c, List<string> patterns, int lines)
    {
        var repo = c.Repo;
        var regexes = patterns.Select(Glob).ToList();
        var text = new StringBuilder();
        foreach (var (full, id) in repo.Refs.Where(r => r.Key.StartsWith("refs/tags/")))
        {
            var name = full["refs/tags/".Length..];
            if (regexes.Count > 0 && !regexes.Any(r => r.IsMatch(name))) continue;
            if (lines == 0)
            {
                text.Append(name).Append('\n');
                continue;
            }
            var message = repo.Objects.TryGet<Tag>(id, out var tag) ? tag.Message
                : repo.Objects.TryGet<Commit>(id, out var commit) ? commit.Message : "";
            var shown = message.TrimEnd('\n').Split('\n').Take(lines).ToList();
            text.Append(name.PadRight(15)).Append(' ').Append(shown.Count > 0 ? shown[0] : "").Append('\n');
            foreach (var line in shown.Skip(1)) text.Append("    ").Append(line).Append('\n');
        }
        c.Out.Write(text.ToString());
        return 0;
    }

    /// <summary>Un motif de fnmatch (« v1.* », « v[12]* ») en expression régulière.</summary>
    private static Regex Glob(string pattern)
    {
        var regex = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (ch == '*') regex.Append(".*");
            else if (ch == '?') regex.Append('.');
            else if (ch == '[' && pattern.IndexOf(']', i + 1) is var close and > 0)
            {
                var set = pattern[(i + 1)..close];
                regex.Append('[').Append(set.StartsWith('!') ? "^" + Regex.Escape(set[1..]) : Regex.Escape(set)).Append(']');
                i = close;
            }
            else regex.Append(Regex.Escape(ch.ToString()));
        }
        return new Regex(regex.Append('$').ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }
}
