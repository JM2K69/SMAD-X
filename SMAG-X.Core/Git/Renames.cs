namespace SMAGX.Git;

/// <summary>
/// Les renommages que Git reconnaît : un fichier disparu et un fichier apparu au contenu identique (100 %), comme après
/// « mv a.txt b.txt » puis « git add ». Une fusion suit aussi les renommages approchés (contenu modifié en plus du nom, voir
/// <see cref="Close"/>) ; les affichages (status, diff, résumé d'un commit) non : un fichier supprimé et un nouveau fichier.
/// </summary>
public static class Renames
{
    /// <summary>
    /// Les renommages approchés parmi ce qu'<see cref="Exact"/> n'a pas réuni (diffcore-rename de Git) : d'abord un même nom de
    /// fichier dans un autre dossier, ressemblant à 75 %, puis les meilleures ressemblances à partir de 50 %.
    /// </summary>
    public static List<(string From, string To)> Close(IEnumerable<(string Path, byte[] Data)> deleted, IEnumerable<(string Path, byte[] Data)> added)
    {
        var sources = deleted.OrderBy(d => d.Path, StringComparer.Ordinal).Select(d => (d.Path, d.Data.Length, Pieces: Pieces(d.Data))).ToList();
        var targets = added.OrderBy(a => a.Path, StringComparer.Ordinal).Select(a => (a.Path, a.Data.Length, Pieces: Pieces(a.Data))).ToList();
        var scores = (from t in targets from s in sources
            let largest = Math.Max(s.Length, t.Length)
            where s.Length > 0 && t.Length > 0
            let score = s.Pieces.Sum(p => (long)Math.Min(p.Value, t.Pieces.GetValueOrDefault(p.Key))) * 60000 / largest
            where score >= 30000
            select (From: s.Path, To: t.Path, Score: score, SameName: Name(s.Path) == Name(t.Path))).ToList();
        bool Alone(IEnumerable<string> paths, string path) => paths.Count(p => Name(p) == Name(path)) == 1;
        var moved = scores.Where(p => p is { SameName: true, Score: >= 45000 } && Alone(sources.Select(s => s.Path), p.From) && Alone(targets.Select(t => t.Path), p.To));
        var pairs = new List<(string From, string To)>();
        foreach (var p in moved.Concat(scores.OrderByDescending(p => p.Score).ThenByDescending(p => p.SameName)))
            if (pairs.All(x => x.From != p.From && x.To != p.To)) pairs.Add((p.From, p.To));
        return pairs;
    }

    /// <summary>Le poids de chaque morceau d'un contenu, un morceau étant une ligne ou 64 octets (hash_chars de Git).</summary>
    private static Dictionary<string, int> Pieces(byte[] data)
    {
        var pieces = new Dictionary<string, int>(StringComparer.Ordinal);
        var start = 0;
        for (var i = 0; i < data.Length; i++)
        {
            if (data[i] != '\n' && i - start < 63 && i < data.Length - 1) continue;
            var piece = System.Text.Encoding.Latin1.GetString(data, start, i + 1 - start);
            pieces[piece] = pieces.GetValueOrDefault(piece) + piece.Length;
            start = i + 1;
        }
        return pieces;
    }

    /// <summary>
    /// Les paires (ancien chemin, nouveau chemin) de contenu identique. Chaque nouveau chemin, dans l'ordre, prend un
    /// ancien chemin au même contenu, de préférence au même nom de fichier, comme find_exact_renames de Git.
    /// </summary>
    public static List<(string From, string To)> Exact(IEnumerable<(string Path, ObjectId Id)> deleted, IEnumerable<(string Path, ObjectId Id)> added)
    {
        var sources = deleted.OrderBy(d => d.Path, StringComparer.Ordinal).ToList();
        var pairs = new List<(string, string)>();
        foreach (var (to, id) in added.OrderBy(a => a.Path, StringComparer.Ordinal))
        {
            var same = sources.Where(s => s.Id.Equals(id)).ToList();
            if (same.Count == 0) continue;
            var from = same.FirstOrDefault(s => Name(s.Path) == Name(to));
            if (from.Path is null) from = same[0];
            sources.Remove(from);
            pairs.Add((from.Path, to));
        }
        return pairs;
    }

    private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

    /// <summary>
    /// « src/{a.txt => b.txt} », « {a => b}/f.txt », « a.txt => sub/a.txt » : la partie commune des deux chemins,
    /// coupée aux « / », sort des accolades (pprint_rename de Git).
    /// </summary>
    public static string Pretty(string a, string b)
    {
        int lenA = a.Length, lenB = b.Length;
        char At(string s, int i) => i < s.Length ? s[i] : '\0';

        // Le préfixe commun, jusqu'au dernier « / » commun inclus
        var prefix = 0;
        for (var i = 0; i < lenA && i < lenB && a[i] == b[i]; i++)
            if (a[i] == '/') prefix = i + 1;

        // Le suffixe commun, à partir d'un « / » ; il peut reprendre le « / » qui clôt le préfixe
        var suffix = 0;
        var adjust = prefix > 0 ? 1 : 0;
        for (int oa = lenA, ob = lenB; prefix - adjust <= oa && prefix - adjust <= ob && At(a, oa) == At(b, ob); oa--, ob--)
            if (At(a, oa) == '/') suffix = lenA - oa;

        var midA = Math.Max(0, lenA - prefix - suffix);
        var midB = Math.Max(0, lenB - prefix - suffix);
        var middle = a.Substring(prefix, midA) + " => " + b.Substring(prefix, midB);
        return prefix + suffix > 0 ? a[..prefix] + "{" + middle + "}" + a[(lenA - suffix)..] : middle;
    }
}
