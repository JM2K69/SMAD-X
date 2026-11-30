namespace SMAGX.Git;

/// <summary>
/// Les renommages que Git reconnaît : un fichier disparu et un fichier apparu au contenu identique (100 %), comme après
/// « mv a.txt b.txt » puis « git add ». Les renommages approchés (contenu modifié en plus du nom) ne sont pas détectés :
/// ils restent un fichier supprimé et un nouveau fichier.
/// </summary>
public static class Renames
{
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
