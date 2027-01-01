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
        args.Remove("show");
        var limit = Limit(args);
        var typed = args.FirstOrDefault(a => a != "--") ?? "HEAD";
        if (ReflogName(repo, typed) is not { } full || Resolve(repo, typed) is null) return Ambiguous(c, typed);
        var text = new StringBuilder();
        if (repo.Reflogs.TryGetValue(full, out var log))
        {
            var shown = 0;
            for (var i = log.Count - 1; i >= 0 && (limit is null or < 0 || shown < limit); i--, shown++)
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
