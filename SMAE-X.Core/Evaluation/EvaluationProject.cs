using System.Text.Json;
using System.Text.Json.Serialization;
using SMADX.Services.Labs;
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
    /// <summary>Les points de la vérification ; dans une question, sa part des points de la question.</summary>
    [JsonPropertyName("points")] public double Points { get; set; } = 1;
    /// <summary>La question du barème où elle est rangée (<see cref="EvalQuestion.Id"/>) ; null : elle compte pour elle-même.</summary>
    [JsonPropertyName("question")] public string? Question { get; set; }

    [JsonIgnore]
    public string Key => KeyOf(Area, Machine, Subject, Property);

    public static string KeyOf(string area, string machine, string subject, string property) =>
        $"{area}|{machine}|{subject}|{property}".ToLowerInvariant();
}

/// <summary>Une question du barème (« 3. Partage RH », 4 points), où se rangent des vérifications.</summary>
public sealed class EvalQuestion
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("points")] public double Points { get; set; } = 1;
    /// <summary>Tout ou rien : les points seulement si toutes ses vérifications sont justes. Sinon, au prorata.</summary>
    [JsonPropertyName("allOrNothing")] public bool AllOrNothing { get; set; }

    /// <summary>Les points obtenus, pour une part juste (0 à 1) des vérifications de la question.</summary>
    public double Earn(double share) => AllOrNothing ? share >= 1 - 1e-9 ? Points : 0 : Points * share;
}

/// <summary>Une décision de l'enseignant sur une vérification d'un apprenant : elle l'emporte sur le relevé.</summary>
public sealed class EvalDecision
{
    [JsonPropertyName("learner")] public string Learner { get; set; } = "";
    /// <summary>La vérification (<see cref="EvalCheck.Key"/>).</summary>
    [JsonPropertyName("check")] public string Check { get; set; } = "";
    [JsonPropertyName("accepted")] public bool Accepted { get; set; }
}

/// <summary>
/// Une évaluation : les deux instantanés (initial et final) et les vérifications cochées. Fichier
/// <c>*.smae-x-eval.json</c>, qui contient tout ce qu'il faut pour la rouvrir ailleurs.
/// </summary>
public sealed class EvaluationProject
{
    public const string FormatName = "smae-x-evaluation";
    /// <summary>2 : le barème par question et les décisions de l'enseignant.</summary>
    public const int CurrentVersion = 2;
    public const string Extension = ".smae-x-eval.json";
    private const double MaxPoints = 100;

    [JsonPropertyName("format")] public string Format { get; set; } = FormatName;
    [JsonPropertyName("version")] public int Version { get; set; } = CurrentVersion;
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    /// <summary>« fr » ou « en » : la langue des scripts générés.</summary>
    [JsonPropertyName("language")] public string Language { get; set; } = "fr";
    [JsonPropertyName("initial")] public Snapshot Initial { get; set; } = new();
    [JsonPropertyName("final")] public Snapshot Final { get; set; } = new();
    [JsonPropertyName("checks")] public List<EvalCheck> Checks { get; set; } = [];
    [JsonPropertyName("questions")] public List<EvalQuestion> Questions { get; set; } = [];
    [JsonPropertyName("decisions")] public List<EvalDecision> Decisions { get; set; } = [];

    [JsonIgnore] public bool French => Language != "en";

    /// <summary>La question d'une vérification, si elle existe toujours.</summary>
    public EvalQuestion? QuestionOf(EvalCheck check) => check.Question is null ? null : Questions.FirstOrDefault(q => q.Id == check.Question);

    /// <summary>Les questions qui ont au moins une vérification : les autres ne comptent pas dans le total.</summary>
    [JsonIgnore] public IReadOnlyList<EvalQuestion> UsedQuestions => Questions.Where(q => Checks.Any(c => c.Question == q.Id)).ToList();

    /// <summary>Les points des questions, et ceux des vérifications qui ne sont dans aucune.</summary>
    [JsonIgnore] public double TotalPoints => UsedQuestions.Sum(q => q.Points) + Checks.Where(c => QuestionOf(c) is null).Sum(c => c.Points);

    /// <summary>Un fichier sans question ni décision reste en version 1, lisible par un SMAE-X plus ancien.</summary>
    public string Serialize()
    {
        Version = Questions.Count > 0 || Decisions.Count > 0 ? 2 : 1;
        return JsonSerializer.Serialize(this, Snapshot.JsonOptions);
    }

    /// <exception cref="InvalidDataException">Ce n'est pas une évaluation de SMAE-X, ou elle vient d'une version plus récente.</exception>
    public static EvaluationProject Parse(string json)
    {
        try
        {
            return Read(json);
        }
        catch (Exception ex) when (ex is not InvalidDataException && !StrictJson.IsFatal(ex))
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    private static EvaluationProject Read(string json)
    {
        var project = JsonSerializer.Deserialize<EvaluationProject>(json.TrimStart('﻿'), Snapshot.JsonOptions);
        if (project is null || project.Format != FormatName)
            throw new InvalidDataException("not a SMAE-X evaluation");
        if (project.Version > CurrentVersion)
            throw new InvalidDataException($"evaluation version {project.Version} is newer than this SMAE-X ({CurrentVersion})");
        project.Checks = (project.Checks ?? []).Where(c => c is { Area: not null, Machine: not null, Subject: not null, Property: not null }).DistinctBy(c => c.Key).ToList();
        project.Questions = (project.Questions ?? []).Where(q => q is { Id: not null, Title: not null }).DistinctBy(q => q.Id).ToList();
        // Les bornes de l'écran : au-delà, le barème ne pourrait pas s'afficher
        foreach (var c in project.Checks) c.Points = Math.Clamp(c.Points, 0, MaxPoints);
        foreach (var q in project.Questions) q.Points = Math.Clamp(q.Points, 0, MaxPoints);
        project.Decisions = (project.Decisions ?? []).Where(d => d is { Learner: not null, Check: not null }).ToList();
        // Les instantanés passent par la même lecture qu'un fichier .smae-x.json
        project.Initial = Snapshot.Parse(project.Initial.Serialize());
        project.Final = Snapshot.Parse(project.Final.Serialize());
        return project;
    }

    public static EvaluationProject Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Remplace le fichier d'un coup : une écriture interrompue laisse l'évaluation précédente.</summary>
    public void Save(string path) => SafeFile.WriteAllText(path, Serialize(), new System.Text.UTF8Encoding(false));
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
