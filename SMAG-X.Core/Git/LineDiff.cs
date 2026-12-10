using System.Text;

namespace SMAGX.Git;

public enum EditKind { Same, Delete, Insert }

/// <summary>Une opération du script d'édition : ligne gardée, supprimée (de A) ou ajoutée (de B).</summary>
public readonly record struct Edit(EditKind Kind, int A, int B);

/// <summary>Le texte d'un fichier découpé en lignes, avec l'indication « pas de fin de ligne à la fin ».</summary>
public sealed record TextLines(IReadOnlyList<string> Lines, bool MissingFinalNewline)
{
    public static TextLines Of(byte[] data) => Of(Encoding.UTF8.GetString(data));

    public static TextLines Of(string text)
    {
        if (text.Length == 0) return new TextLines([], false);
        var lines = text.Split('\n').ToList();
        var missing = lines[^1].Length > 0;
        if (!missing) lines.RemoveAt(lines.Count - 1);
        return new TextLines(lines, missing);
    }

    /// <summary>La marque ajoutée à la clé de la dernière ligne quand elle n'a pas de fin de ligne.</summary>
    public const string NoNewline = "\\ No newline";

    /// <summary>Les lignes comparées par Git : la dernière ligne sans fin de ligne diffère de la même avec.</summary>
    public IReadOnlyList<string> Keys =>
        MissingFinalNewline ? [.. Lines.Take(Lines.Count - 1), Lines[^1] + NoNewline] : Lines;
}

/// <summary>Différence ligne à ligne : celle de Git (Xdiff), en script d'édition ou en nombres de lignes.</summary>
public static class LineDiff
{
    /// <summary>
    /// Le script d'édition (lignes gardées, supprimées, ajoutées). Sans l'heuristique d'indentation : c'est la
    /// comparaison de la fusion de Git, qui ne l'applique pas.
    /// </summary>
    public static IReadOnlyList<Edit> Compute(IReadOnlyList<string> a, IReadOnlyList<string> b, bool indentHeuristic = false)
    {
        var edits = new List<Edit>();
        int x = 0, y = 0;
        foreach (var change in Xdiff.Diff(a, b, indentHeuristic))
        {
            for (; x < change.I1; x++, y++) edits.Add(new Edit(EditKind.Same, x, y));
            for (var k = 0; k < change.Chg1; k++, x++) edits.Add(new Edit(EditKind.Delete, x, y));
            for (var k = 0; k < change.Chg2; k++, y++) edits.Add(new Edit(EditKind.Insert, x, y));
        }
        for (; x < a.Count; x++, y++) edits.Add(new Edit(EditKind.Same, x, y));
        return edits;
    }

    /// <summary>Lignes ajoutées et supprimées entre deux contenus (pour « 1 insertion(+), 2 deletions(-) »).</summary>
    public static (int Insertions, int Deletions) Count(byte[]? before, byte[]? after)
    {
        var a = before is null ? [] : TextLines.Of(before).Keys;
        var b = after is null ? [] : TextLines.Of(after).Keys;
        var changes = Xdiff.Diff(a, b);
        return (changes.Sum(c => c.Chg2), changes.Sum(c => c.Chg1));
    }
}
