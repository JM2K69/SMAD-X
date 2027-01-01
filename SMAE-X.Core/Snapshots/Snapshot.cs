using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SMADX.Services.Labs;

namespace SMAEX.Snapshots;

/// <summary>Les domaines relevés : chacun a son onglet dans SMAE-X et son bloc dans la correction Pester.</summary>
public static class Areas
{
    /// <summary>Active Directory : comptes, groupes, OU, liens de GPO, délégations, PSO, sites (machine vide : tout le domaine).</summary>
    public const string Ad = "ad";
    /// <summary>Paramètres et filtrage des GPO (machine vide : tout le domaine).</summary>
    public const string Gpo = "gpo";
    /// <summary>Partages SMB d'une machine.</summary>
    public const string Share = "share";
    /// <summary>Dossiers et fichiers sous les dossiers relevés d'une machine.</summary>
    public const string File = "file";
    /// <summary>Droits NTFS explicites, propriétaire et héritage des mêmes dossiers et fichiers.</summary>
    public const string Ntfs = "ntfs";

    /// <summary>L'ordre d'affichage.</summary>
    public static readonly string[] All = [Ad, Gpo, Share, File, Ntfs];

    public static int Order(string area) => Array.IndexOf(All, area) is var i and >= 0 ? i : All.Length;
}

/// <summary>
/// Un fait relevé sur l'environnement : la valeur d'une propriété d'un sujet (un compte, un partage, un dossier, une
/// GPO…). Les mêmes fonctions PowerShell relèvent les faits pour l'instantané et pour la correction : une vérification
/// compare la valeur relevée sur la VM de l'apprenant à celle attendue.
/// </summary>
/// <param name="Area">Le domaine : voir <see cref="Areas"/>.</param>
/// <param name="Machine">La machine pour les partages, fichiers et NTFS ; vide pour l'AD et les GPO.</param>
/// <param name="Subject">Le sujet : « user:jdupont », « ou:OU=RH,OU=Lyon », « C:\Partages\RH », le nom d'une GPO…</param>
/// <param name="Property">La propriété : « exists », « location », « member:user:jdupont », « ace:ATELIER\GG-RH »…</param>
/// <param name="Value">La valeur, en texte ; « true » pour une propriété booléenne vraie (une fausse n'est pas relevée).</param>
public sealed record Fact(
    [property: JsonPropertyName("area")] string Area,
    [property: JsonPropertyName("machine")] string Machine,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("property")] string Property,
    [property: JsonPropertyName("value")] string Value)
{
    /// <summary>La valeur d'une propriété booléenne vraie, et d'« exists ».</summary>
    public const string True = "true";
}

/// <summary>L'identité d'un sujet : domaine, machine et sujet, sans tenir compte de la casse.</summary>
public readonly record struct SubjectKey(string Area, string Machine, string Subject)
{
    public static readonly IEqualityComparer<SubjectKey> Comparer = new KeyComparer();

    public static SubjectKey Of(Fact f) => new(f.Area, f.Machine, f.Subject);

    private sealed class KeyComparer : IEqualityComparer<SubjectKey>
    {
        public bool Equals(SubjectKey x, SubjectKey y) =>
            string.Equals(x.Area, y.Area, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Machine, y.Machine, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Subject, y.Subject, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(SubjectKey k) => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(k.Area),
            StringComparer.OrdinalIgnoreCase.GetHashCode(k.Machine),
            StringComparer.OrdinalIgnoreCase.GetHashCode(k.Subject));
    }
}

/// <summary>
/// Un instantané : l'état d'un environnement relevé par le script de collecte (Collecter.ps1) à un moment donné.
/// Fichier <c>*.smae-x.json</c>.
/// </summary>
public sealed class Snapshot
{
    public const string FormatName = "smae-x-snapshot";
    public const int CurrentVersion = 1;
    public const string Extension = ".smae-x.json";

    [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
    [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
    /// <summary>Quand le relevé a été fait (heure de la machine).</summary>
    [JsonPropertyName("collectedAt")] public string? CollectedAt { get; set; }
    /// <summary>La machine où le script de collecte a tourné.</summary>
    [JsonPropertyName("collectedOn")] public string? CollectedOn { get; set; }
    /// <summary>Le domaine (nom DNS), s'il a été relevé.</summary>
    [JsonPropertyName("domain")] public string? Domain { get; set; }
    /// <summary>Le nom NetBIOS du domaine.</summary>
    [JsonPropertyName("netbios")] public string? NetBios { get; set; }
    /// <summary>L'apprenant dont la VM est relevée (paramètre -Apprenant de la collecte), pour la correction d'une classe.</summary>
    [JsonPropertyName("learner")] public string? Learner { get; set; }
    /// <summary>Le nombre maximal d'éléments relevés sous chaque dossier ; null : un relevé d'avant la 0.25 (5000 par défaut).</summary>
    [JsonPropertyName("maxItems")] public int? MaxItems { get; set; }
    /// <summary>Les domaines relevés (voir <see cref="Areas"/>).</summary>
    [JsonPropertyName("areas")] public List<string> AreasCollected { get; set; } = [];
    /// <summary>Les dossiers relevés par machine (fichiers et NTFS) : la correction relève les mêmes.</summary>
    [JsonPropertyName("folders")] public Dictionary<string, List<string>> Folders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Les avertissements du relevé (dossier tronqué, machine injoignable…).</summary>
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = [];
    [JsonPropertyName("facts")] public List<Fact> Facts { get; set; } = [];

    /// <summary>Un nom court pour l'affichage : la machine et la date du relevé.</summary>
    [JsonIgnore]
    public string Label => $"{CollectedOn ?? "?"} · {CollectedAt ?? "?"}";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Les chemins Windows et les accents restent lisibles dans le fichier
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Lit un instantané ; le script de collecte l'écrit en UTF-8, avec ou sans BOM.</summary>
    /// <exception cref="InvalidDataException">Ce n'est pas un instantané de SMAE-X, il est abîmé, ou il vient d'une version plus récente.</exception>
    public static Snapshot Parse(string json)
    {
        try
        {
            return Read(json);
        }
        // Un fichier abîmé échoue de bien des façons (liste nulle, machine en double) : une seule erreur pour l'appelant
        catch (Exception ex) when (ex is not InvalidDataException && !StrictJson.IsFatal(ex))
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    private static Snapshot Read(string json)
    {
        var snapshot = JsonSerializer.Deserialize<Snapshot>(json.TrimStart('\uFEFF'), JsonOptions);
        if (snapshot is null || snapshot.Format != FormatName)
            throw new InvalidDataException("not a SMAE-X snapshot");
        if (snapshot.Version > CurrentVersion)
            throw new InvalidDataException($"snapshot version {snapshot.Version} is newer than this SMAE-X ({CurrentVersion})");
        // Un fait incomplet (valeur nulle d'un vieux PowerShell) ne compte pas
        snapshot.Facts = (snapshot.Facts ?? throw new InvalidDataException("the snapshot has no facts"))
            .Where(f => f is { Area: not null, Subject: not null, Property: not null, Value: not null })
            .Select(f => f with { Machine = f.Machine ?? "" })
            .ToList();
        snapshot.AreasCollected = (snapshot.AreasCollected ?? []).Where(a => a is not null).ToList();
        snapshot.Warnings = (snapshot.Warnings ?? []).Where(w => w is not null).ToList();
        snapshot.Folders = new Dictionary<string, List<string>>((snapshot.Folders ?? [])
            .Select(f => KeyValuePair.Create(f.Key, (f.Value ?? []).Where(p => p is not null).ToList())), StringComparer.OrdinalIgnoreCase);
        return snapshot;
    }

    public static Snapshot Load(string path) => Parse(System.IO.File.ReadAllText(path));

    public string Serialize() => JsonSerializer.Serialize(this, JsonOptions);
}
