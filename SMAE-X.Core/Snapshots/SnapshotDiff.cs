namespace SMAEX.Snapshots;

public enum SubjectChangeKind
{
    /// <summary>Le sujet n'existe que dans l'état final : créé.</summary>
    Added,
    /// <summary>Le sujet n'existe que dans l'état initial : supprimé.</summary>
    Removed,
    /// <summary>Le sujet existe des deux côtés, avec des propriétés différentes.</summary>
    Modified
}

/// <summary>Une propriété qui diffère : sa valeur initiale et sa valeur finale (null : absente de ce côté).</summary>
public sealed record PropertyChange(string Property, string? Before, string? After);

/// <summary>Un sujet qui diffère entre les deux instantanés, et ses propriétés qui diffèrent.</summary>
public sealed record SubjectChange(string Area, string Machine, string Subject, SubjectChangeKind Kind, IReadOnlyList<PropertyChange> Properties)
{
    public SubjectKey Key => new(Area, Machine, Subject);
}

/// <summary>
/// Compare deux instantanés, sujet par sujet. Les valeurs se comparent sans tenir compte de la casse, comme les
/// compare Pester (Should -Be). Un sujet supprimé ne garde que sa propriété « exists » : ses autres propriétés
/// disparaissent avec lui.
/// </summary>
public static class SnapshotDiff
{
    public static IReadOnlyList<SubjectChange> Compare(Snapshot initial, Snapshot final)
    {
        var before = Index(initial);
        var after = Index(final);
        var changes = new List<SubjectChange>();
        foreach (var key in before.Keys.Union(after.Keys, SubjectKey.Comparer))
        {
            var a = before.GetValueOrDefault(key);
            var b = after.GetValueOrDefault(key);
            if (a is null && b is not null)
            {
                changes.Add(new SubjectChange(key.Area, key.Machine, key.Subject, SubjectChangeKind.Added,
                    Ordered(b.Select(p => new PropertyChange(p.Key, null, p.Value)))));
            }
            else if (a is not null && b is null)
            {
                // Un dossier ou un fichier disparu : le domaine Fichiers le dit, ses droits NTFS disparaissent avec lui
                if (key.Area == Areas.Ntfs) continue;
                changes.Add(new SubjectChange(key.Area, key.Machine, key.Subject, SubjectChangeKind.Removed,
                    [new PropertyChange(Properties.Exists, a.GetValueOrDefault(Properties.Exists) ?? Fact.True, null)]));
            }
            else if (a is not null && b is not null)
            {
                var props = a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase)
                    .Select(p => new PropertyChange(p, a.GetValueOrDefault(p), b.GetValueOrDefault(p)))
                    .Where(p => !string.Equals(p.Before, p.After, StringComparison.OrdinalIgnoreCase));
                var list = Ordered(props);
                if (list.Count > 0)
                    changes.Add(new SubjectChange(key.Area, key.Machine, key.Subject, SubjectChangeKind.Modified, list));
            }
        }
        return changes
            .OrderBy(c => Areas.Order(c.Area))
            .ThenBy(c => c.Machine, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => SubjectOrder(c), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Les faits d'un instantané, par sujet puis par propriété (la dernière valeur gagne).</summary>
    public static Dictionary<SubjectKey, Dictionary<string, string>> Index(Snapshot snapshot)
    {
        var index = new Dictionary<SubjectKey, Dictionary<string, string>>(SubjectKey.Comparer);
        foreach (var f in snapshot.Facts)
        {
            var key = SubjectKey.Of(f);
            if (!index.TryGetValue(key, out var props))
                index[key] = props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            props[f.Property] = f.Value;
        }
        return index;
    }

    /// <summary>« exists » d'abord, puis l'emplacement, puis le reste par ordre alphabétique.</summary>
    private static List<PropertyChange> Ordered(IEnumerable<PropertyChange> props) => props
        .OrderBy(p => Properties.Order(p.Property))
        .ThenBy(p => p.Property, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>Dans l'AD : le domaine, les OU, puis les comptes par type ; ailleurs, l'ordre des chemins et des noms.</summary>
    private static string SubjectOrder(SubjectChange c)
    {
        if (c.Area != Areas.Ad) return c.Subject;
        var kind = c.Subject.Split(':', 2)[0];
        var rank = Array.IndexOf(AdKinds, kind) is var i and >= 0 ? i : AdKinds.Length;
        // Les OU d'abord par profondeur : l'OU parente avant ses enfants
        var rest = kind == "ou" ? string.Join(",", c.Subject[3..].Split(',').Reverse()) : c.Subject;
        return $"{rank:D2}|{rest}";
    }

    private static readonly string[] AdKinds = ["domain", "ou", "user", "group", "computer", "gmsa", "pso", "site", "subnet", "sitelink"];
}

/// <summary>Les propriétés communes à tous les domaines.</summary>
public static class Properties
{
    public const string Exists = "exists";
    public const string Location = "location";

    public static int Order(string property) => property switch
    {
        Exists => 0,
        Location => 1,
        "type" or "path" or "cn" => 2,
        _ => 3
    };
}
