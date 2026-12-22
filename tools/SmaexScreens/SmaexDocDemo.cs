using SMAEX.Snapshots;

/// <summary>
/// Deux instantanés d'un TP fictif (atelier-boreal.local) pour les captures de la documentation : un partage RH réservé
/// à un groupe de domaine local, une GPO qui connecte un lecteur, un compte désactivé, un stagiaire supprimé.
/// </summary>
static class SmaexDocDemo
{
    private const string M = "DC01";

    private static Fact Ad(string s, string p, string v) => new("ad", "", s, p, v);
    private static Fact F(string area, string s, string p, string v) => new(area, M, s, p, v);

    private static List<Fact> Common()
    {
        var facts = new List<Fact>
        {
            Ad("domain", "exists", "true"), Ad("domain", "policy:minPwdLength", "7"),
            Ad("ou:OU=Lyon", "exists", "true"), Ad("ou:OU=Lyon", "location", "."), Ad("ou:OU=Lyon", "protected", "true"),
            Ad("ou:OU=Utilisateurs,OU=Lyon", "exists", "true"), Ad("ou:OU=Utilisateurs,OU=Lyon", "location", "OU=Lyon"),
            Ad("ou:OU=Groupes,OU=Lyon", "exists", "true"), Ad("ou:OU=Groupes,OU=Lyon", "location", "OU=Lyon"),
            Ad("group:GG-RH", "exists", "true"), Ad("group:GG-RH", "location", "OU=Groupes,OU=Lyon"),
            Ad("group:GG-RH", "scope", "Global"), Ad("group:GG-RH", "category", "Security"),
            new("gpo", "", "Default Domain Policy", "exists", "true"),
            F("share", "Commun", "exists", "true"), F("share", "Commun", "path", @"C:\Partages\Commun"),
        };
        foreach (var (sam, cn) in new[] { ("jdupont", "Jean Dupont"), ("mmartin", "Marie Martin") })
        {
            facts.Add(Ad("user:" + sam, "exists", "true"));
            facts.Add(Ad("user:" + sam, "location", "OU=Utilisateurs,OU=Lyon"));
            facts.Add(Ad("user:" + sam, "cn", cn));
        }
        foreach (var path in new[] { @"C:\Partages", @"C:\Partages\Commun" })
        {
            facts.Add(F("file", path, "exists", "true"));
            facts.Add(F("file", path, "type", "directory"));
            facts.Add(F("ntfs", path, "owner", @"BUILTIN\Administrateurs"));
        }
        return facts;
    }

    private static Snapshot Snap(List<Fact> facts, string when) => new()
    {
        CollectedOn = M, CollectedAt = when, Domain = "atelier-boreal.local", NetBios = "ATELIER",
        AreasCollected = ["ad", "gpo", "share", "file", "ntfs"],
        Folders = new(StringComparer.OrdinalIgnoreCase) { [M] = [@"C:\Partages"] },
        Facts = facts,
    };

    public static Snapshot Initial()
    {
        var facts = Common();
        facts.AddRange([
            Ad("user:stagiaire1", "exists", "true"), Ad("user:stagiaire1", "location", "OU=Utilisateurs,OU=Lyon"),
            F("share", "Commun", "access:Tout le monde", "Allow:Read"),
            F("file", @"C:\Partages\Commun\ancien-planning.xlsx", "exists", "true"),
            F("file", @"C:\Partages\Commun\ancien-planning.xlsx", "type", "file"),
        ]);
        return Snap(facts, "2026-12-17 09:12");
    }

    public static Snapshot Final()
    {
        var facts = Common();
        facts.AddRange([
            Ad("domain", "policy:minPwdLength", "12"),
            Ad("user:mmartin", "flag:ACCOUNTDISABLE", "true"),
            Ad("user:jdupont", "attr:homeDirectory", @"\\DC01\Perso$\jdupont"), Ad("user:jdupont", "attr:homeDrive", "P:"),
            Ad("group:DL-RH-Modifier", "exists", "true"), Ad("group:DL-RH-Modifier", "location", "OU=Groupes,OU=Lyon"),
            Ad("group:DL-RH-Modifier", "scope", "DomainLocal"), Ad("group:DL-RH-Modifier", "category", "Security"),
            Ad("group:DL-RH-Modifier", "member:group:GG-RH", "true"),
            Ad("group:GG-RH", "member:user:jdupont", "true"),
            Ad("ou:OU=Lyon", "gpoLink:GPO-Lecteurs", "enabled"),
            new("gpo", "", "GPO-Lecteurs", "exists", "true"),
            new("gpo", "", "GPO-Lecteurs", "apply:NT AUTHORITY\\Authenticated Users", "true"),
            new("gpo", "", "GPO-Lecteurs", "setting:User/Drive Maps/DriveMapSettings/Drive[P:]/Properties/@path", @"\\DC01\Perso$\%LogonUser%"),
            new("gpo", "", "GPO-Lecteurs", "setting:User/Drive Maps/DriveMapSettings/Drive[P:]/Properties/@letter", "P"),
            F("share", "Commun", "access:ATELIER\\Utilisateurs du domaine", "Allow:Read"),
            F("share", "RH", "exists", "true"), F("share", "RH", "path", @"C:\Partages\RH"), F("share", "RH", "abe", "true"),
            F("share", "RH", "access:ATELIER\\DL-RH-Modifier", "Allow:Change"),
            F("share", "RH", "access:BUILTIN\\Administrateurs", "Allow:Full"),
            F("file", @"C:\Partages\RH", "exists", "true"), F("file", @"C:\Partages\RH", "type", "directory"),
            F("ntfs", @"C:\Partages\RH", "owner", @"BUILTIN\Administrateurs"), F("ntfs", @"C:\Partages\RH", "protected", "true"),
            F("ntfs", @"C:\Partages\RH", "ace:ATELIER\\DL-RH-Modifier", "A;0x1301BF;3"),
            F("ntfs", @"C:\Partages\RH", "ace:BUILTIN\\Administrateurs", "A;0x1F01FF;3"),
            F("file", @"C:\Partages\Commun\Lisez-moi.txt", "exists", "true"), F("file", @"C:\Partages\Commun\Lisez-moi.txt", "type", "file"),
            F("file", @"C:\Partages\Commun\Lisez-moi.txt", "sha256", "9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08"),
        ]);
        var final = Snap(facts, "2026-12-17 11:40");
        final.Warnings.Add(@"truncated|DC01|C:\Partages\Archives|5000");
        return final;
    }

    /// <summary>Quatre VM de classe : tout juste, un droit oublié, un dossier illisible, presque rien de fait.</summary>
    public static IReadOnlyList<string> Class(string folder)
    {
        string Write(string learner, Snapshot s)
        {
            s.Learner = learner;
            s.Warnings.RemoveAll(w => w.StartsWith("truncated"));
            var path = Path.Combine(folder, learner + Snapshot.Extension);
            File.WriteAllText(path, s.Serialize());
            return path;
        }
        var partial = Final();
        partial.Facts.RemoveAll(f => f.Property.Contains("DL-RH-Modifier") && f.Area == "ntfs" || f.Subject == "user:mmartin");
        var unread = Final();
        unread.Facts.RemoveAll(f => f.Area == "ntfs" && f.Subject.EndsWith(@"\RH"));
        unread.Facts.Add(F("ntfs", @"C:\Partages\RH", "owner", @"BUILTIN\Administrateurs"));
        unread.Warnings.Add(@"acl|DC01|C:\Partages\RH");
        unread.Facts.RemoveAll(f => f.Property.StartsWith("access:ATELIER\\DL"));
        var little = Initial();
        little.Facts.Add(Ad("group:DL-RH-Modifier", "exists", "true"));
        return [Write("Alix Bernard", Final()), Write("Camille Roy", unread), Write("Dominique Petit", partial), Write("Sacha Morel", little)];
    }
}
