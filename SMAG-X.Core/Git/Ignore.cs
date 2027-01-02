using System.Text;

namespace SMAGX.Git;

/// <summary>Une ligne d'un .gitignore : son fichier et son numéro (pour « git check-ignore -v »), et ce qu'elle vise.</summary>
public sealed record IgnoreRule(string File, int Line, string Text, string Pattern, bool Negated, bool FolderOnly, bool Anchored);

/// <summary>
/// Les motifs des fichiers .gitignore du dépôt, lus comme dir.c de Git : le fichier du dossier le plus proche l'emporte, puis
/// la dernière ligne ; un dossier ignoré emporte tout ce qu'il contient, même ce qu'un « ! » voudrait garder.
/// </summary>
public sealed class Ignore
{
    /// <summary>Par dossier (« » ou « src/ ») : les règles de son .gitignore, de haut en bas.</summary>
    private readonly Dictionary<string, List<IgnoreRule>> _rules = new(StringComparer.Ordinal);

    public static Ignore Load(SortedDictionary<string, byte[]> work)
    {
        var ignore = new Ignore();
        foreach (var (path, data) in work.Where(f => f.Key == ".gitignore" || f.Key.EndsWith("/.gitignore", StringComparison.Ordinal)))
        {
            var rules = new List<IgnoreRule>();
            var number = 0;
            foreach (var raw in Encoding.UTF8.GetString(data).TrimStart('\uFEFF').Split('\n'))
            {
                number++;
                if (Parse(path, number, raw.EndsWith('\r') ? raw[..^1] : raw) is { } rule) rules.Add(rule);
            }
            ignore._rules[path[..^".gitignore".Length]] = rules;
        }
        return ignore;
    }

    private static IgnoreRule? Parse(string file, int number, string line)
    {
        if (line.StartsWith('#')) return null;
        // Les espaces de fin ne comptent pas, sauf après « \ »
        var end = 0;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\' && i + 1 < line.Length) i++;
            else if (line[i] == ' ') continue;
            end = i + 1;
        }
        var text = line[..end];
        var negated = text.StartsWith('!');
        var pattern = negated ? text[1..] : text;
        var folderOnly = pattern.EndsWith('/');
        if (folderOnly) pattern = pattern[..^1];
        if (pattern.Length == 0) return null;
        // Une barre ailleurs qu'à la fin attache le motif au dossier de son .gitignore ; sans elle, il vaut à tous les niveaux
        var anchored = pattern.Contains('/');
        return new IgnoreRule(file, number, text, pattern.StartsWith('/') ? pattern[1..] : pattern, negated, folderOnly, anchored);
    }

    public bool IsIgnored(string path, bool folder = false) => Match(path, folder) is { Rule.Negated: false };

    /// <summary>
    /// La règle qui décide du sort d'un chemin (« ! » compris), et ce qu'elle touche : le chemin lui-même, ou le premier dossier
    /// ignoré qui le contient. Null si aucune ne le vise.
    /// </summary>
    public (IgnoreRule Rule, string On)? Match(string path, bool folder)
    {
        for (var slash = path.IndexOf('/'); slash > 0; slash = path.IndexOf('/', slash + 1))
            if (Last(path[..slash], folder: true) is { Negated: false } rule) return (rule, path[..slash]);
        return Last(path, folder) is { } found ? (found, path) : null;
    }

    private IgnoreRule? Last(string path, bool folder)
    {
        for (var at = path.LastIndexOf('/'); ; at = at > 0 ? path.LastIndexOf('/', at - 1) : -1)
        {
            if (_rules.TryGetValue(path[..(at + 1)], out var rules))
                for (var i = rules.Count - 1; i >= 0; i--)
                {
                    var rule = rules[i];
                    if (rule.FolderOnly && !folder) continue;
                    if (Wildcard.Matches(rule.Anchored ? path[(at + 1)..] : path[(path.LastIndexOf('/') + 1)..], rule.Pattern)) return rule;
                }
            if (at < 0) return null;
        }
    }
}

/// <summary>
/// Les jokers de Git (wildmatch.c, avec WM_PATHNAME) : « * » et « ? » ne passent pas les « / », « ** » oui quand il est seul
/// entre deux barres, « [a-z] », « [!a] » et « \ » qui protège le caractère suivant. Comme Git, il compare des octets : « ? » ne
/// vaut pas « é ».
/// </summary>
public static class Wildcard
{
    public static bool Matches(string text, string pattern) => Match(Encoding.UTF8.GetBytes(pattern), 0, Encoding.UTF8.GetBytes(text), 0, []);

    private static bool Match(byte[] p, int pi, byte[] t, int ti, HashSet<(int, int)> failed)
    {
        // Un même couple de positions ne se cherche qu'une fois : « a*a*a*a*b » reste rapide
        if (failed.Contains((pi, ti))) return false;
        var from = (pi, ti);
        for (; pi < p.Length; pi++, ti++)
        {
            var ch = p[pi];
            if (ch == '*')
            {
                var next = pi;
                while (next < p.Length && p[next] == '*') next++;
                // « ** » n'est spécial qu'entre deux barres, au début ou à la fin
                var deep = next - pi == 2 && (pi == 0 || p[pi - 1] == '/') && (next == p.Length || p[next] == '/' || p[next] == '\\' && next + 1 < p.Length && p[next + 1] == '/');
                if (deep && next < p.Length && Match(p, next + 1, t, ti, failed)) return true;   // « a/**/b » vaut aussi « a/b »
                if (next == p.Length) return deep || Array.IndexOf(t, (byte)'/', ti) < 0;
                for (; ; ti++)
                {
                    if (Match(p, next, t, ti, failed)) return true;
                    if (ti >= t.Length || !deep && t[ti] == '/') break;
                }
                failed.Add(from);
                return false;
            }
            if (ti >= t.Length) { failed.Add(from); return false; }
            bool same;
            if (ch == '?') same = t[ti] != '/';
            else if (ch == '[') same = Choice(p, ref pi, t[ti]);
            else
            {
                if (ch == '\\' && pi + 1 < p.Length) ch = p[++pi];
                same = ch == t[ti];
            }
            if (!same) { failed.Add(from); return false; }
        }
        if (ti == t.Length) return true;
        failed.Add(from);
        return false;
    }

    /// <summary>« [a-c] », « [!a] », « [^a] », « [[:digit:]] » : laisse la position sur le crochet fermant ; un crochet jamais fermé ne vaut rien.</summary>
    private static bool Choice(byte[] p, ref int pi, byte c)
    {
        var i = pi + 1;
        var negated = i < p.Length && p[i] is (byte)'!' or (byte)'^';
        if (negated) i++;
        var found = false;
        var first = true;
        int previous = -1;
        for (; ; i++, first = false)
        {
            if (i >= p.Length) return false;
            var ch = p[i];
            if (ch == ']' && !first) break;
            if (ch == '-' && previous >= 0 && i + 1 < p.Length && p[i + 1] != ']')
            {
                ch = p[++i];
                if (ch == '\\') { if (++i >= p.Length) return false; ch = p[i]; }
                found |= c >= previous && c <= ch;
                previous = -1;
                continue;
            }
            if (ch == '[' && i + 1 < p.Length && p[i + 1] == ':')
            {
                var close = i + 2;
                while (close < p.Length && p[close] != ']') close++;
                if (close >= p.Length) return false;
                if (p[close - 1] == ':' && close - 1 > i + 1)
                {
                    if (Class(Encoding.ASCII.GetString(p, i + 2, close - i - 3), (char)c) is not { } member) return false;
                    found |= member;
                    i = close;
                    previous = -1;
                    continue;
                }
            }
            if (ch == '\\') { if (++i >= p.Length) return false; ch = p[i]; }
            found |= ch == c;
            previous = ch;
        }
        pi = i;
        return found != negated && c != '/';
    }

    private static bool? Class(string name, char c) => name switch
    {
        "alnum" => char.IsAsciiLetterOrDigit(c),
        "alpha" => char.IsAsciiLetter(c),
        "blank" => c is ' ' or '\t',
        "cntrl" => c < ' ' || c == 127,
        "digit" => char.IsAsciiDigit(c),
        "graph" => c is > ' ' and < (char)127,
        "lower" => char.IsAsciiLetterLower(c),
        "print" => c is >= ' ' and < (char)127,
        "punct" => c is > ' ' and < (char)127 && !char.IsAsciiLetterOrDigit(c),
        "space" => c is ' ' or >= '\t' and <= '\r',
        "upper" => char.IsAsciiLetterUpper(c),
        "xdigit" => char.IsAsciiHexDigit(c),
        _ => null
    };
}
