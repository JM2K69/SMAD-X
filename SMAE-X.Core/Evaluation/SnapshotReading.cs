using System.Text.RegularExpressions;
using SMAEX.Snapshots;

namespace SMAEX.Evaluation;

/// <summary>
/// Lit l'instantané d'un apprenant avec les noms de l'enseignant. Un apprenant qui a créé son domaine sous un autre nom
/// (LAB\GG-RH au lieu d'ATELIER\GG-RH) a fait le même travail : les noms de son domaine sont remplacés par ceux de
/// l'état final, et sa machine par celle de l'enseignant s'il n'y en a qu'une en jeu.
/// </summary>
public static class SnapshotNames
{
    public static Snapshot Align(Snapshot learner, Snapshot reference)
    {
        var rules = Rules(learner, reference);
        var machine = MachineRename(learner, reference);
        if (rules.Count == 0 && machine is null) return learner;

        string Names(string text) => rules.Aggregate(text, (t, r) => r.Pattern.Replace(t, _ => r.Name));
        // Le serveur d'un chemin réseau (« \\SRV-AD\Perso$ », « \\srv-ad.labo.local\Perso$ ») : même travail, autre nom de machine
        var unc = machine is { } u ? new Regex(@"(?<!\\)\\\\" + Regex.Escape(u.From) + @"(?=[\\.])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) : null;
        string Value(string text) => unc is null ? Names(text) : unc.Replace(Names(text), _ => @"\\" + machine!.Value.To);
        string Machine(string name) => machine is { } m && string.Equals(name, m.From, StringComparison.OrdinalIgnoreCase) ? m.To : name;
        return new Snapshot
        {
            CollectedAt = learner.CollectedAt, CollectedOn = learner.CollectedOn, Domain = learner.Domain, NetBios = learner.NetBios,
            Learner = learner.Learner, MaxItems = learner.MaxItems, AreasCollected = learner.AreasCollected,
            Folders = learner.Folders.ToDictionary(f => Machine(f.Key), f => f.Value, StringComparer.OrdinalIgnoreCase),
            Warnings = learner.Warnings.Select(w => w.Split('|') is { Length: >= 2 } p && MachineWarnings.Contains(p[0])
                ? string.Join('|', p.Select((part, i) => i == 1 ? Machine(part) : part)) : w).ToList(),
            // Un chemin garde son nom : « D:\LAB\notes.txt » ne parle pas du domaine
            Facts = learner.Facts.Select(f => f with
            {
                Machine = Machine(f.Machine),
                Subject = f.Area == Areas.Ad ? Names(f.Subject) : f.Subject,
                Property = Names(f.Property),
                Value = Value(f.Value)
            }).ToList()
        };
    }

    private static readonly HashSet<string> MachineWarnings = ["truncated", "unreachable", "list", "acl", "hash"];

    /// <summary>Les noms du domaine de l'apprenant et ceux qui les remplacent : NetBIOS devant « \ », nom DNS, DN.</summary>
    private static List<(Regex Pattern, string Name)> Rules(Snapshot from, Snapshot to)
    {
        var rules = new List<(Regex, string)>();
        void Add(string? a, string? b, Func<string, string> pattern, Func<string, string> name)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b) || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return;
            rules.Add((new Regex(pattern(a), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), name(b)));
        }
        static string Dn(string dns) => "DC=" + dns.Replace(".", ",DC=");
        Add(from.Domain, to.Domain, a => Regex.Escape(Dn(a)) + @"(?![\w-])", Dn);
        Add(from.Domain, to.Domain, a => @"(?<![\w-])" + Regex.Escape(a) + @"(?![\w-])", b => b);
        Add(from.NetBios, to.NetBios, a => @"(?<![\w.\-\\])" + Regex.Escape(a) + @"(?=\\)", b => b);
        return rules;
    }

    /// <summary>
    /// La machine de l'apprenant qui tient la place de celle de l'enseignant : seulement quand chacun n'en a relevé qu'une,
    /// sinon rien ne dit laquelle est laquelle.
    /// </summary>
    private static (string From, string To)? MachineRename(Snapshot learner, Snapshot reference)
    {
        var mine = Machines(reference);
        var theirs = Machines(learner);
        return mine.Count == 1 && theirs.Count == 1 && !mine.SetEquals(theirs) ? (theirs.First(), mine.First()) : null;
    }

    public static HashSet<string> Machines(Snapshot s)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in s.Facts) if (f.Machine.Length > 0) set.Add(f.Machine);
        set.UnionWith(s.Folders.Keys);
        if (set.Count == 0 && !string.IsNullOrEmpty(s.CollectedOn)) set.Add(s.CollectedOn);
        return set;
    }
}

/// <summary>
/// Ce qu'un instantané ne permet pas de dire. « Absent du relevé » n'est pas « absent de la VM » : un domaine non relevé, une
/// machine injoignable, un dossier interdit ou tronqué laissent la question ouverte, à trancher par l'enseignant.
/// </summary>
public sealed class SnapshotCoverage(Snapshot snapshot)
{
    private readonly List<string[]> _warnings = snapshot.Warnings.Select(w => w.Split('|')).ToList();
    private readonly HashSet<string> _machines = SnapshotNames.Machines(snapshot);

    /// <summary>
    /// Pourquoi la propriété, absente du relevé, n'a peut-être simplement pas été lue ; null : elle est bien absente.
    /// <paramref name="subjectRead"/> : le sujet, lui, figure dans le relevé.
    /// </summary>
    public string? Unread(EvalCheck c, bool subjectRead, bool french)
    {
        string T(string fr, string en) => french ? fr : en;
        if (!snapshot.AreasCollected.Contains(c.Area, StringComparer.OrdinalIgnoreCase))
            return T($"{FactText.AreaShort(c.Area, true)} : non relevé sur cette VM", $"{FactText.AreaShort(c.Area, false)}: not collected on this VM");
        switch (c.Area)
        {
            case Areas.Ad:
                var kind = c.Subject.Split(':')[0];
                return kind is "site" or "subnet" or "sitelink" ? First("sites") : null;
            case Areas.Gpo:
                return subjectRead && (c.Property.StartsWith("apply:", StringComparison.OrdinalIgnoreCase) || c.Property.StartsWith("setting:", StringComparison.OrdinalIgnoreCase))
                    ? First("gpo", c.Subject) : null;
        }

        if (First("unreachable", c.Machine) is { } unreachable) return unreachable;
        if (!_machines.Contains(c.Machine))
            return T($"machine {c.Machine} non relevée", $"computer {c.Machine} not collected");
        if (c.Area == Areas.Share) return null;

        if (subjectRead)
            return c.Area == Areas.Ntfs ? First("acl", c.Machine, c.Subject)
                : string.Equals(c.Property, "sha256", StringComparison.OrdinalIgnoreCase) ? First("hash", c.Machine, c.Subject) : null;
        var roots = snapshot.Folders.GetValueOrDefault(c.Machine) ?? [];
        if (!roots.Any(r => Inside(c.Subject, r)))
            return T("dossier non relevé (-Dossiers)", "folder not collected (-Folders)");
        // Un dossier interdit ou tronqué au-dessus du fichier cherché
        return Match(w => w.Length >= 3 && w[0] is "list" or "truncated" && Same(w[1], c.Machine)
                          && Inside(c.Subject, w[0] == "list" ? string.Join('|', w.Skip(2)) : w[2]));

        string? First(string code, params string[] parts) =>
            Match(w => w[0] == code && w.Length > parts.Length && parts.Select((p, i) => Same(w[i + 1], p)).All(same => same));
        string? Match(Func<string[], bool> test) =>
            _warnings.FirstOrDefault(test) is { } w ? FactText.Warning(string.Join('|', w), french) : null;
    }

    private static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static bool Inside(string path, string folder) =>
        Same(path, folder) || path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}
