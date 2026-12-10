using System.Text;

namespace SMAGX.Git;

public static partial class GitCli
{
    // ── git reflog ──────────────────────────────────────────────────────────

    /// <summary>
    /// « git reflog [show] [-n] [référence] » : les positions passées de HEAD (ou d'une branche), de la plus récente à
    /// la plus ancienne, chacune avec son sélecteur « HEAD@{n} » et le message de l'opération qui l'a produite.
    /// </summary>
    private static int ReflogCommand(GitContext c)
    {
        var repo = c.Repo;
        var args = c.Args.ToList();
        if (args.FirstOrDefault() == "show") args.RemoveAt(0);
        else if (args.FirstOrDefault() is { } sub && !sub.StartsWith('-') && sub is "expire" or "delete" or "exists" or "list" or "drop")
        {
            c.Out.Error($"SMAG-X : « git reflog {sub} » n'est pas reproduite par le simulateur.\n");
            return 1;
        }
        int? limit = null;
        var names = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            if (a == "-n" && i + 1 < args.Count && int.TryParse(args[i + 1], out var n)) { limit = n; i++; }
            else if (a.StartsWith("--max-count=") && int.TryParse(a["--max-count=".Length..], out var m)) limit = m;
            else if (a.Length > 1 && a[0] == '-' && int.TryParse(a[1..], out var k)) limit = k;
            else if (!a.StartsWith('-')) names.Add(a);
        }
        var typed = names.FirstOrDefault() ?? "HEAD";
        if (ReflogName(repo, typed) is not { } full || Resolve(repo, typed) is null)
        {
            c.Out.Error($"fatal: ambiguous argument '{typed}': unknown revision or path not in the working tree.\n" +
                        "Use '--' to separate paths from revisions, like this:\n'git <command> [<revision>...] -- [<file>...]'\n");
            return 128;
        }
        var text = new StringBuilder();
        if (repo.Reflogs.TryGetValue(full, out var log))
        {
            var shown = 0;
            for (var i = log.Count - 1; i >= 0 && (limit is null || shown < limit); i--, shown++)
            {
                var entry = log[i];
                text.Append(Ansi.Paint(Ansi.Yellow, entry.New.Short)).Append(Decorations(repo, entry.New))
                    .Append($" {typed}@{{{log.Count - 1 - i}}}: {entry.Message}\n");
            }
        }
        c.Out.Write(text.ToString());
        return 0;
    }
}
