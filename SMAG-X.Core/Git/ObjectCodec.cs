using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SMAGX.Git;

/// <summary>
/// Les objets Git sous leur forme brute (type et contenu, ceux que Git hache), pour les faire voyager d'un SMAG-X à l'autre :
/// relus, ils redonnent exactement le même identifiant.
/// </summary>
public static partial class ObjectCodec
{
    public static GitObject Decode(string type, byte[] body) => type switch
    {
        "blob" => new Blob(body),
        "tree" => DecodeTree(body),
        "commit" => DecodeCommit(body),
        "tag" => DecodeTag(body),
        _ => throw new FormatException($"type d'objet inconnu : {type}")
    };

    /// <summary>Les modes que SMAG-X écrit : fichier, exécutable, dossier.</summary>
    private static readonly HashSet<string> Modes = [TreeEntry.FileMode, TreeEntry.ExecutableMode, TreeEntry.TreeMode];

    /// <summary>
    /// Un arbre reçu : entrées complètes, modes connus, noms valides (ni vide, ni « . », « .. » ou « .git », sans « / »),
    /// comme le vérifie git fsck à la réception (hasDot, hasDotdot, hasDotgit, fullPathname).
    /// </summary>
    private static Tree DecodeTree(byte[] body)
    {
        var entries = new List<TreeEntry>();
        var i = 0;
        while (i < body.Length)
        {
            var space = Array.IndexOf(body, (byte)' ', i);
            var zero = space < 0 ? -1 : Array.IndexOf(body, (byte)0, space);
            if (space < 0 || zero < 0 || zero + 21 > body.Length) throw new FormatException("arbre tronqué");
            var mode = Encoding.ASCII.GetString(body, i, space - i);
            var name = Encoding.UTF8.GetString(body, space + 1, zero - space - 1);
            if (!Modes.Contains(mode)) throw new FormatException($"mode d'entrée inconnu : {mode}");
            if (name.Length == 0 || name is "." or ".." || name.Equals(".git", StringComparison.OrdinalIgnoreCase) || name.Contains('/'))
                throw new FormatException("nom d'entrée invalide dans un arbre");
            var id = new ObjectId(Convert.ToHexStringLower(body, zero + 1, 20));
            entries.Add(new TreeEntry(mode, name, id));
            i = zero + 21;
        }
        return new Tree(entries);
    }

    private static Commit DecodeCommit(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        var split = text.IndexOf("\n\n", StringComparison.Ordinal);
        if (split < 0) throw new FormatException("commit sans message");
        var header = text[..split].Split('\n');
        var message = text[(split + 2)..];
        ObjectId? tree = null;
        var parents = new List<ObjectId>();
        Signature? author = null, committer = null;
        foreach (var line in header)
        {
            if (line.StartsWith("tree ")) tree = ObjectId.Parse(line[5..]);
            else if (line.StartsWith("parent ")) parents.Add(ObjectId.Parse(line[7..]));
            else if (line.StartsWith("author ")) author = DecodeSignature(line[7..]);
            else if (line.StartsWith("committer ")) committer = DecodeSignature(line[10..]);
        }
        return new Commit(tree ?? throw new FormatException("commit sans arbre"), parents,
            author ?? throw new FormatException("commit sans auteur"), committer ?? author, message);
    }

    /// <summary>Une étiquette annotée reçue : objet visé, type, nom et auteur présents, nom valide.</summary>
    private static Tag DecodeTag(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        var split = text.IndexOf("\n\n", StringComparison.Ordinal);
        if (split < 0) throw new FormatException("étiquette sans message");
        ObjectId? target = null;
        string? type = null, name = null;
        Signature? tagger = null;
        foreach (var line in text[..split].Split('\n'))
        {
            if (line.StartsWith("object ")) target = ObjectId.Parse(line[7..]);
            else if (line.StartsWith("type ")) type = line[5..];
            else if (line.StartsWith("tag ")) name = line[4..];
            else if (line.StartsWith("tagger ")) tagger = DecodeSignature(line[7..]);
        }
        if (type is not ("commit" or "tag" or "tree" or "blob")) throw new FormatException("étiquette au type inconnu");
        if (name is null || !GitCli.ValidBranchName(name)) throw new FormatException("étiquette au nom invalide");
        return new Tag(target ?? throw new FormatException("étiquette sans objet"), type, name,
            tagger ?? throw new FormatException("étiquette sans auteur"), text[(split + 2)..]);
    }

    [GeneratedRegex(@"^(.*) <(.*)> (\d+) ([+-])(\d\d)(\d\d)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SignatureLine();

    internal static Signature DecodeSignature(string text)
    {
        Match m;
        try { m = SignatureLine().Match(text); }
        catch (RegexMatchTimeoutException) { throw new FormatException("signature illisible"); }
        if (!m.Success) throw new FormatException($"signature illisible : {text}");
        var offset = new TimeSpan(int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value), 0);
        if (m.Groups[4].Value == "-") offset = -offset;
        var when = DateTimeOffset.FromUnixTimeSeconds(long.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)).ToOffset(offset);
        return new Signature(m.Groups[1].Value, m.Groups[2].Value, when);
    }
}
