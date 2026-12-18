using System.Text.Json;
using System.Text.Json.Serialization;
using SMAEX.Snapshots;

namespace SMAEX.Evaluation;

/// <summary>
/// Une vérification de l'évaluation : la propriété d'un sujet doit avoir la valeur de l'état final (ou être absente).
/// Elle devient un test Pester qui relève la même propriété sur la VM de l'apprenant.
/// </summary>
public sealed class EvalCheck
{
    [JsonPropertyName("area")] public string Area { get; set; } = "";
    [JsonPropertyName("machine")] public string Machine { get; set; } = "";
    [JsonPropertyName("subject")] public string Subject { get; set; } = "";
    [JsonPropertyName("property")] public string Property { get; set; } = "";
    /// <summary>La valeur attendue ; null : la propriété (ou le sujet, pour « exists ») ne doit plus exister.</summary>
    [JsonPropertyName("expected")] public string? Expected { get; set; }
    /// <summary>La valeur de l'état initial, pour l'affichage (null : absente au départ).</summary>
    [JsonPropertyName("initial")] public string? Initial { get; set; }
    [JsonPropertyName("points")] public double Points { get; set; } = 1;

    [JsonIgnore]
    public string Key => KeyOf(Area, Machine, Subject, Property);

    public static string KeyOf(string area, string machine, string subject, string property) =>
        $"{area}|{machine}|{subject}|{property}".ToLowerInvariant();
}

/// <summary>
/// Une évaluation : les deux instantanés (initial et final) et les vérifications cochées. Fichier
/// <c>*.smae-x-eval.json</c>, qui contient tout ce qu'il faut pour la rouvrir ailleurs.
/// </summary>
public sealed class EvaluationProject
{
    public const string FormatName = "smae-x-evaluation";
    public const int CurrentVersion = 1;
    public const string Extension = ".smae-x-eval.json";

    [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
    [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    /// <summary>« fr » ou « en » : la langue des scripts générés.</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "fr";
    [JsonPropertyName("initial")] public Snapshot Initial { get; set; } = new();
    [JsonPropertyName("final")] public Snapshot Final { get; set; } = new();
    [JsonPropertyName("checks")] public List<EvalCheck> Checks { get; set; } = [];

    [JsonIgnore] public bool French => Language != "en";

    [JsonIgnore] public double TotalPoints => Checks.Sum(c => c.Points);

    public string Serialize() => JsonSerializer.Serialize(this, Snapshot.JsonOptions);

    /// <exception cref="InvalidDataException">Ce n'est pas une évaluation de SMAE-X, ou elle vient d'une version plus récente.</exception>
    public static EvaluationProject Parse(string json)
    {
        EvaluationProject? project;
        try
        {
            project = JsonSerializer.Deserialize<EvaluationProject>(json.TrimStart('﻿'), Snapshot.JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(ex.Message, ex);
        }
        if (project is null || project.Format != FormatName)
            throw new InvalidDataException("not a SMAE-X evaluation");
        if (project.Version > CurrentVersion)
            throw new InvalidDataException($"evaluation version {project.Version} is newer than this SMAE-X ({CurrentVersion})");
        // Les instantanés passent par la même lecture qu'un fichier .smae-x.json
        project.Initial = Snapshot.Parse(project.Initial.Serialize());
        project.Final = Snapshot.Parse(project.Final.Serialize());
        return project;
    }

    public static EvaluationProject Load(string path) => Parse(File.ReadAllText(path));

    public void Save(string path) => File.WriteAllText(path, Serialize(), new System.Text.UTF8Encoding(false));
}

/// <summary>Ce que SMAE-X coche d'avance dans les différences ; l'enseignant décoche le reste du bruit.</summary>
public static class EvalDefaults
{
    /// <summary>Propriétés d'un sujet créé laissées décochées : son contenu exact ou ce qui dépend de qui l'a créé.</summary>
    private static readonly HashSet<string> AddedUnchecked = new(StringComparer.OrdinalIgnoreCase)
    {
        "cn", "type", "size", "sha256", "owner", "description",
        // Posé ou non selon l'outil qui crée le compte (New-ADUser sans mot de passe, Utilisateurs et ordinateurs AD)
        "flag:PASSWD_NOTREQD"
    };

    public static bool IsChecked(SubjectChange subject, PropertyChange property)
    {
        switch (subject.Kind)
        {
            case SubjectChangeKind.Removed:
                return true;
            case SubjectChangeKind.Added:
                return !AddedUnchecked.Contains(property.Property) && !property.Property.StartsWith("attr:", StringComparison.OrdinalIgnoreCase);
            default:
                // La taille d'un fichier dont l'empreinte change aussi n'apporte rien de plus
                return !(string.Equals(property.Property, "size", StringComparison.OrdinalIgnoreCase)
                         && subject.Properties.Any(p => string.Equals(p.Property, "sha256", StringComparison.OrdinalIgnoreCase)));
        }
    }

    /// <summary>La vérification qui correspond à une différence : la valeur finale attendue.</summary>
    public static EvalCheck CheckFor(SubjectChange subject, PropertyChange property, double points = 1) => new()
    {
        Area = subject.Area,
        Machine = subject.Machine,
        Subject = subject.Subject,
        Property = property.Property,
        Expected = property.After,
        Initial = property.Before,
        Points = points,
    };
}
