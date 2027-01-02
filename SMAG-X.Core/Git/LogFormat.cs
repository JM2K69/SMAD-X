using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SMAGX.Git;

/// <summary>Ce que « git log » écrit d'un commit, de la ligne unique au détail complet ; User : un modèle (--format="%h %s").</summary>
internal enum LogStyle { Oneline, Short, Medium, Full, Fuller, User }

/// <summary>
/// Le format de « git log » (--oneline, --pretty, --format). Un modèle « format:… » est séparé d'une fin de ligne, un modèle
/// « tformat:… » (ou donné à --format) en est suivi ; « --oneline » et --abbrev-commit raccourcissent l'identifiant.
/// </summary>
internal sealed record LogFormat(LogStyle Style, string Template = "", bool Terminated = false, bool Abbreviated = false)
{
    public static readonly LogFormat Medium = new(LogStyle.Medium);
    public static readonly LogFormat Oneline = new(LogStyle.Oneline, Terminated: true, Abbreviated: true);

    /// <summary>Un modèle vide (« --format= ») : rien n'est écrit du commit, pas même une ligne vide avant ses fichiers.</summary>
    public bool IsEmpty => Style == LogStyle.User && Template.Length == 0;

    /// <summary>Les noms de Git ; un début suffit, et le nom le plus court l'emporte (« f » : full).</summary>
    private static readonly (string Name, LogStyle? Style)[] Names =
    [
        ("raw", null), ("medium", LogStyle.Medium), ("short", LogStyle.Short), ("email", null), ("mboxrd", null),
        ("fuller", LogStyle.Fuller), ("full", LogStyle.Full), ("oneline", LogStyle.Oneline), ("reference", null)
    ];

    /// <summary>Le format nommé ou décrit ; l'erreur de Git, ou un format qu'il connaît et pas le simulateur.</summary>
    public static LogFormat? Parse(string? text, bool abbreviated, out string? error, out bool unsupported)
    {
        error = null;
        unsupported = false;
        if (text is null) return new LogFormat(LogStyle.Medium, Abbreviated: abbreviated);
        if (text.StartsWith("format:", StringComparison.Ordinal)) return new LogFormat(LogStyle.User, text["format:".Length..], Abbreviated: abbreviated);
        if (text.Length == 0 || text.StartsWith("tformat:", StringComparison.Ordinal) || text.Contains('%'))
            return new LogFormat(LogStyle.User, text.StartsWith("tformat:", StringComparison.Ordinal) ? text["tformat:".Length..] : text, true, abbreviated);
        var found = Names.Where(n => n.Name.StartsWith(text, StringComparison.Ordinal)).OrderBy(n => n.Name.Length).ToList();
        if (found.Count == 0) error = $"invalid --pretty format: {text}";
        else if (found[0].Style is { } style) return new LogFormat(style, Terminated: style == LogStyle.Oneline, Abbreviated: abbreviated);
        else unsupported = true;
        return null;
    }
}

/// <summary>Un modèle que Git refuse (couleur inconnue), ou un « %… » de Git que le simulateur ne reproduit pas.</summary>
internal sealed class LogFormatException(string text, bool unsupported) : Exception(text)
{
    public bool Unsupported { get; } = unsupported;
}

/// <summary>Les « %… » d'un modèle de « git log », remplacés comme format_commit_item de Git.</summary>
internal sealed class LogTemplate(Repository repo, DateTimeOffset now)
{
    private readonly StringBuilder _text = new();
    private bool _autoColor;

    public string Expand(ObjectId id, string template)
    {
        _text.Clear();
        _autoColor = false;
        var commit = repo.GetCommit(id);
        for (var i = 0; i < template.Length;)
        {
            if (template[i] != '%') { _text.Append(template[i++]); continue; }
            if (i + 1 < template.Length && template[i + 1] == '%') { _text.Append('%'); i += 2; continue; }
            // « %+b », « %-b », « % b » : une fin de ligne (ou une espace) seulement si la valeur n'est pas vide
            var magic = i + 1 < template.Length && template[i + 1] is '+' or '-' or ' ' ? template[i + 1] : '\0';
            var start = magic == '\0' ? i + 1 : i + 2;
            var before = _text.Length;
            var length = start < template.Length ? Item(id, commit, template[start..]) : 0;
            if (length == 0) { _text.Append('%'); i++; continue; }
            if (magic == '-' && _text.Length == before)
                while (_text.Length > 0 && _text[^1] == '\n') _text.Length--;
            else if (magic is '+' or ' ' && _text.Length > before) _text.Insert(before, magic == '+' ? '\n' : ' ');
            i = start + length;
        }
        return _text.ToString();
    }

    /// <summary>La valeur ajoutée au texte ; rend la longueur lue, 0 si Git ne connaît pas ce code (il reste alors tel quel).</summary>
    private int Item(ObjectId id, Commit commit, string p)
    {
        switch (p[0])
        {
            case 'n': _text.Append('\n'); return 1;
            case 'm': _text.Append('>'); return 1;
            case 'e' or 'N': return 1;   // ni encodage déclaré, ni notes
            case 'H': Painted(id.Hex); return 1;
            case 'h': Painted(id.Short); return 1;
            case 'T': _text.Append(commit.Tree.Hex); return 1;
            case 't': _text.Append(commit.Tree.Short); return 1;
            case 'P': _text.Append(string.Join(' ', commit.Parents.Select(x => x.Hex))); return 1;
            case 'p': _text.Append(string.Join(' ', commit.Parents.Select(x => x.Short))); return 1;
            case 's': _text.Append(Subject(commit.Message)); return 1;
            case 'f': _text.Append(FileName(Subject(commit.Message))); return 1;
            case 'b': _text.Append(Body(commit.Message)); return 1;
            case 'B': _text.Append(commit.Message); return 1;
            case 'd':
                var shown = GitCli.Decorations(repo, id);
                _text.Append(_autoColor ? shown : Ansi.Plain(shown));
                return 1;
            case 'D':
                var names = GitCli.DecorationNames(repo, id);
                _text.Append(_autoColor ? names : Ansi.Plain(names));
                return 1;
            case 'x' when p.Length >= 3 && byte.TryParse(p.AsSpan(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code):
                _text.Append((char)code);
                return 3;
            case 'C': return Color(p);
            case 'a' or 'c' when p.Length >= 2: return Person(p[0] == 'a' ? commit.Author : commit.Committer, p[1], p[..2]);
            case 'G' or 'g' or 'S' or '<' or '>' or 'w' or '(':
                throw new LogFormatException("%" + (p[0] is '<' or '>' or 'w' or '(' && p.IndexOf(')') is > 0 and var close ? p[..(close + 1)] : p[..Math.Min(2, p.Length)]), unsupported: true);
            default: return 0;
        }
    }

    private void Painted(string identifier) => _text.Append(_autoColor ? Ansi.Paint(Ansi.Yellow, identifier) : identifier);

    private int Person(Signature who, char what, string typed)
    {
        var culture = CultureInfo.InvariantCulture;
        string? value = what switch
        {
            'n' or 'N' => who.Name,
            'e' or 'E' => who.Email,
            'l' or 'L' => who.Email.Split('@')[0],
            'd' => who.LogDate,
            'D' => who.When.ToString("ddd, d MMM yyyy HH:mm:ss ", culture) + Signature.Zone(who.When.Offset),
            'r' => Ago(who.When, now),
            't' => who.When.ToUnixTimeSeconds().ToString(culture),
            'i' => who.When.ToString("yyyy-MM-dd HH:mm:ss ", culture) + Signature.Zone(who.When.Offset),
            'I' => who.When.Offset == TimeSpan.Zero ? who.When.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", culture) : who.When.ToString("yyyy-MM-dd'T'HH:mm:sszzz", culture),
            's' => who.When.ToString("yyyy-MM-dd", culture),
            'h' => throw new LogFormatException("%" + typed, unsupported: true),
            _ => null
        };
        if (value is null) return 0;
        _text.Append(value);
        return 2;
    }

    /// <summary>« 42 minutes ago », arrondi comme show_date_relative de Git.</summary>
    internal static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var diff = now.ToUnixTimeSeconds() - when.ToUnixTimeSeconds();
        static string Plural(long n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
        if (diff < 0) return "in the future";
        if (diff < 90) return Plural(diff, "second") + " ago";
        diff = (diff + 30) / 60;
        if (diff < 90) return Plural(diff, "minute") + " ago";
        diff = (diff + 30) / 60;
        if (diff < 36) return Plural(diff, "hour") + " ago";
        diff = (diff + 12) / 24;
        if (diff < 14) return Plural(diff, "day") + " ago";
        if (diff < 70) return Plural((diff + 3) / 7, "week") + " ago";
        if (diff < 365) return Plural((diff + 15) / 30, "month") + " ago";
        if (diff >= 1825) return Plural((diff + 183) / 365, "year") + " ago";
        var months = (diff * 12 * 2 + 365) / (365 * 2);
        return Plural(months / 12, "year") + (months % 12 > 0 ? ", " + Plural(months % 12, "month") : "") + " ago";
    }

    /// <summary>Le sujet : les lignes du premier paragraphe, réunies par une espace.</summary>
    internal static string Subject(string message) =>
        string.Join(' ', message.TrimStart('\n').Split('\n').TakeWhile(l => l.Trim().Length > 0).Select(l => l.TrimEnd()));

    private static string Body(string message)
    {
        var lines = message.TrimStart('\n').Split('\n').SkipWhile(l => l.Trim().Length > 0).SkipWhile(l => l.Trim().Length == 0);
        return string.Join('\n', lines);
    }

    /// <summary>%f : le sujet utilisable comme nom de fichier (« Retire-le-menu »).</summary>
    private static string FileName(string subject)
    {
        var name = new StringBuilder();
        var gap = false;
        for (var i = 0; i < subject.Length; i++)
        {
            var ch = subject[i];
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_')) { gap = true; continue; }
            if (gap && name.Length > 0) name.Append('-');
            gap = false;
            name.Append(ch);
            while (ch == '.' && i + 1 < subject.Length && subject[i + 1] == '.') i++;
        }
        return name.ToString().TrimEnd('.', '-');
    }

    // ── Couleurs ────────────────────────────────────────────────────────────

    private static readonly string[] Colors = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white"];
    private static readonly (string Name, int Code)[] Attributes =
        [("bold", 1), ("dim", 2), ("italic", 3), ("ul", 4), ("blink", 5), ("reverse", 7), ("strike", 9)];

    private int Color(string p)
    {
        foreach (var (name, sequence) in new[] { ("Cred", Ansi.Red), ("Cgreen", Ansi.Green), ("Cblue", "\u001b[34m"), ("Creset", Ansi.Reset) })
            if (p.StartsWith(name, StringComparison.Ordinal))
            {
                _autoColor = false;
                _text.Append(sequence);
                return name.Length;
            }
        if (!p.StartsWith("C(", StringComparison.Ordinal) || p.IndexOf(')') is not (> 0 and var close)) return 0;
        var spec = p[2..close];
        if (spec == "auto")
        {
            if (_text.Length > 0) _text.Append(Ansi.Reset);
            _autoColor = true;
            return close + 1;
        }
        _autoColor = false;
        foreach (var prefix in new[] { "auto,", "always," })
            if (spec.StartsWith(prefix, StringComparison.Ordinal)) { spec = spec[prefix.Length..]; break; }
        _text.Append(Sequence(spec) ?? throw new LogFormatException($"error: invalid color value: {spec}\nfatal: unable to parse --pretty format\n", unsupported: false));
        return close + 1;
    }

    /// <summary>« bold red black » : attributs, couleur du texte, couleur du fond (color_parse de Git) ; null si un mot est inconnu.</summary>
    private static string? Sequence(string spec)
    {
        var codes = new SortedSet<int>();
        var colors = new List<string>();
        foreach (var word in spec.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()))
        {
            if (word == "reset" && spec.Trim() == word) return Ansi.Reset;
            var off = word.StartsWith("no", StringComparison.Ordinal);
            var attribute = Attributes.FirstOrDefault(a => a.Name == (off ? word[2..].TrimStart('-') : word));
            if (attribute.Name is not null)
            {
                codes.Add(!off ? attribute.Code : attribute.Code == 1 ? 22 : 20 + attribute.Code);
                continue;
            }
            if (colors.Count == 2 || ColorCode(word, colors.Count == 0 ? 30 : 40) is not { } color) return null;
            colors.Add(color);
        }
        var all = codes.Select(c => c.ToString(CultureInfo.InvariantCulture)).Concat(colors.Where(c => c.Length > 0)).ToList();
        return all.Count == 0 ? "" : $"\u001b[{string.Join(';', all)}m";
    }

    private static string? ColorCode(string word, int ground)
    {
        if (word == "normal") return "";
        if (word == "default") return (ground + 9).ToString(CultureInfo.InvariantCulture);
        var bright = word.StartsWith("bright", StringComparison.Ordinal);
        if (Array.IndexOf(Colors, bright ? word["bright".Length..] : word) is >= 0 and var at) return (ground + (bright ? 60 : 0) + at).ToString(CultureInfo.InvariantCulture);
        if (word is ['#', ..] && word.Length == 7 && int.TryParse(word[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb))
            return $"{ground + 8};2;{rgb >> 16};{rgb >> 8 & 255};{rgb & 255}";
        if (!int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n > 255) return null;
        return n < 8 ? $"{ground + n}" : n < 16 ? $"{ground + 60 + n - 8}" : $"{ground + 8};5;{n}";
    }
}

/// <summary>
/// Les filtres de « git log » : --author et --grep (plusieurs du même : l'un ou l'autre ; les deux : l'un et l'autre),
/// --merges et --no-merges.
/// </summary>
internal sealed class LogFilter
{
    public List<Regex> Authors { get; } = [];
    public List<Regex> Words { get; } = [];
    public bool Merges { get; set; }
    public bool NoMerges { get; set; }

    public bool IsEmpty => Authors.Count == 0 && Words.Count == 0 && !Merges && !NoMerges;

    public static string Who(Signature who) => $"{who.Name} <{who.Email}>";

    public bool Keeps(Commit commit) =>
        (!Merges || commit.Parents.Count > 1) && (!NoMerges || commit.Parents.Count < 2)
        && (Authors.Count == 0 || Authors.Any(a => a.IsMatch(Who(commit.Author))))
        && (Words.Count == 0 || commit.Message.Split('\n').Any(line => Words.Any(w => w.IsMatch(line))));

    /// <summary>Ce qui a été trouvé, en rouge gras ; de deux motifs, le premier trouvé, puis le plus long.</summary>
    public static string Highlight(string line, List<Regex> patterns)
    {
        if (patterns.Count == 0) return line;
        var text = new StringBuilder();
        var at = 0;
        while (at <= line.Length)
        {
            var match = patterns.Select(p => p.Match(line, at)).Where(m => m.Success).OrderBy(m => m.Index).ThenByDescending(m => m.Length).FirstOrDefault();
            if (match is null || match.Length == 0) break;
            text.Append(line, at, match.Index - at).Append(Ansi.Paint(Ansi.BoldRed, match.Value));
            at = match.Index + match.Length;
        }
        return text.Append(line, at, line.Length - at).ToString();
    }

    /// <summary>
    /// Un motif de « git log --grep » : expression POSIX de base (« \| », « \( » spéciaux, « ( » et « + » littéraux), étendue
    /// avec -E, texte exact avec -F. L'expression rendue ne revient jamais en arrière : aucun motif ne peut bloquer la fenêtre.
    /// </summary>
    public static Regex? Pattern(string typed, bool extended, bool literal, bool ignoreCase, out string? error)
    {
        error = null;
        var options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking | (ignoreCase ? RegexOptions.IgnoreCase : 0);
        try
        {
            return new Regex(literal ? Regex.Escape(typed) : Translate(typed, extended), options);
        }
        catch (RegexParseException e)
        {
            var reason = e.Error is RegexParseError.InsufficientClosingParentheses ? "Unmatched ( or \\("
                : e.Error is RegexParseError.InsufficientOpeningParentheses ? "Unmatched ) or \\)" : "Invalid regular expression";
            error = $"command line, '{typed}': {reason}";
        }
        catch (NotSupportedException) { }   // « \1 » : Git l'accepte, pas le simulateur
        return null;
    }

    private static string Translate(string typed, bool extended)
    {
        var text = new StringBuilder();
        for (var i = 0; i < typed.Length; i++)
        {
            var ch = typed[i];
            var atStart = text.Length == 0 || text[^1] is '(' or '|' && !(text.Length > 1 && text[^2] == '\\');
            if (ch == '[')
            {
                // Entre crochets, « \ » est une barre ordinaire, et un « ] » placé en tête fait partie du choix
                var from = i + 1;
                if (from < typed.Length && typed[from] == '^') from++;
                var end = from < typed.Length && typed[from] == ']' ? from + 1 : from;
                while (end < typed.Length && typed[end] != ']')
                    end = typed[end] == '[' && end + 1 < typed.Length && typed[end + 1] == ':' && typed.IndexOf(":]", end + 2, StringComparison.Ordinal) is > 0 and var close ? close + 2 : end + 1;
                if (end >= typed.Length) { text.Append('['); continue; }
                text.Append(from > i + 1 ? "[^" : "[").Append(Classes(typed[from..end])).Append(']');
                i = end;
            }
            else if (ch == '\\' && i + 1 < typed.Length)
            {
                var next = typed[++i];
                if (!extended && next is '(' or ')' or '{' or '}' or '|' or '+' or '?' && !extended) text.Append(next);
                else if (next is '<' or '>') text.Append("\\b");
                else if (next is 'w' or 'W' or 's' or 'S' or 'b' or 'B' || char.IsAsciiDigit(next)) text.Append('\\').Append(next);
                else text.Append(Regex.Escape(next.ToString()));
            }
            else if (!extended && (ch is '(' or ')' or '{' or '}' or '|' or '+' or '?' || ch == '*' && atStart)) text.Append('\\').Append(ch);
            else if (!extended && (ch == '^' && !atStart || ch == '$' && i + 1 < typed.Length && typed[i + 1] != '\\')) text.Append('\\').Append(ch);
            else if (ch is '#' or ' ') text.Append(ch);
            else text.Append(ch);
        }
        return text.ToString();
    }

    private static string Classes(string inside)
    {
        foreach (var (name, chars) in new[] { ("alpha", "a-zA-Z"), ("digit", "0-9"), ("alnum", "a-zA-Z0-9"), ("upper", "A-Z"), ("lower", "a-z"),
                     ("space", "\u0001"), ("punct", "\u0002"), ("blank", " \t"), ("xdigit", "0-9A-Fa-f") })
            inside = inside.Replace($"[:{name}:]", chars);
        return inside.Replace("\\", "\\\\").Replace("[", "\\[").Replace("]", "\\]").Replace("\u0001", "\\s").Replace("\u0002", "!-/:-@\\[-`{-~");
    }
}
