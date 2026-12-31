using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SMADX.Models;
using SMADX.Services.Labs;

namespace SMAGX.Labs;

/// <summary>
/// La copie d'un élève (.smagx-submission.json) : le scénario tel qu'il l'a reçu, son travail (postes et forge), ses
/// réponses et les indices consultés, scellés comme les copies de SMAD-X et de SMAR-X.
/// </summary>
public sealed class SmagxSubmission
{
    public const string FileExtension = ".smagx-submission.json";
    public const int CurrentFormatVersion = 1;

    public string Format { get; set; } = "smagx-submission";
    public int FormatVersion { get; set; } = CurrentFormatVersion;
    public string Student { get; set; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? StudentId { get; set; }
    public string LabId { get; set; } = string.Empty;
    public Guid SessionId { get; set; }
    public DateTime StartedOn { get; set; }
    public DateTime SavedAt { get; set; }
    public int? ElapsedMinutes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? EngineVersion { get; set; }

    /// <summary>Où le scénario a été joué : « Here » (tous les rôles ici), « Serve » ou « Join » (sur deux SMAG-X).</summary>
    public string Mode { get; set; } = "Here";

    public List<string> HintsUsed { get; set; } = [];
    public Dictionary<string, LabAnswer> Answers { get; set; } = [];

    /// <summary>Vérifications des questions déjà faites en entraînement ; les réponses de la copie sont celles de la dernière une fois la limite atteinte.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int QuestionChecksUsed { get; set; }

    public SmagxLab Lab { get; set; } = new();
    public SmagxWork Work { get; set; } = new();

    /// <summary>
    /// Trace d'examen (séances, ouvertures sur le poste, noms successifs, autres fenêtres vues), sous le sceau ; absente
    /// hors examen et dans les copies plus anciennes.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ExamTrail? Trail { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Seal { get; set; }

    /// <summary>État du sceau à la lecture (pas écrit).</summary>
    [JsonIgnore] public SubmissionSeal SealCheck { get; set; }
}

/// <summary>
/// Les fichiers des scénarios SMAG-X : l'exercice (.smagx-lab.json, l'exemplaire du formateur), le sujet à distribuer
/// et la copie scellée de l'élève.
/// </summary>
public static class SmagxLabService
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Version de SMAG-X écrite dans les exercices et les copies.</summary>
    public static string EngineVersion { get; } =
        typeof(SmagxLabService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
        ?? typeof(SmagxLabService).Assembly.GetName().Version?.ToString(3) ?? "0";

    /// <summary>L'exercice complet : l'exemplaire du formateur (vérifications, indices, corrigé des questions).</summary>
    public static string Serialize(SmagxLab lab)
    {
        lab.FormatVersion = lab.RequiredFormatVersion;
        lab.EngineVersion = EngineVersion;
        return JsonSerializer.Serialize(lab, Options);
    }

    /// <exception cref="InvalidDataException">Pas un exercice SMAG-X, ou d'un format plus récent.</exception>
    public static SmagxLab Parse(string json)
    {
        SmagxLab? lab;
        try { lab = JsonSerializer.Deserialize<SmagxLab>(json, Options); }
        catch (JsonException ex) { throw new InvalidDataException(ex.Message, ex); }
        if (lab is not { Format: "smagx-lab" })
            throw new InvalidDataException("Ce fichier n'est pas un exercice SMAG-X (clé \"Format\": \"smagx-lab\" absente).");
        if (lab.FormatVersion > SmagxLab.CurrentFormatVersion)
            throw new InvalidDataException($"Exercice au format v{lab.FormatVersion}, plus récent que le format v{SmagxLab.CurrentFormatVersion} pris en charge.");
        if (lab.Roles.Count == 0)
            throw new InvalidDataException("L'exercice n'a aucun rôle.");
        if (!LabIds.IsHarmless(lab.Id))
            throw new InvalidDataException($"Identifiant d'exercice refusé : « {lab.Id} » sortirait du dossier de l'exercice.");
        return lab;
    }

    /// <summary>
    /// Le sujet à distribuer : sans le corrigé des questions ; pour un examen, sans les indices ; pour un examen sans
    /// « Vérifier », sans les vérifications des objectifs (<see cref="SmagxLab.ChecksWithheld"/>). La copie de l'élève
    /// est alors corrigée dans Studio avec l'exemplaire du formateur.
    /// </summary>
    public static string SerializeSubject(SmagxLab lab)
    {
        var node = JsonNode.Parse(Serialize(lab))!.AsObject();
        foreach (var question in node["Questions"]!.AsArray().OfType<JsonObject>())
        {
            question.Remove("AcceptedAnswers");
            question.Remove("Explanation");
            foreach (var choice in question["Choices"]!.AsArray().OfType<JsonObject>())
                choice.Remove("Correct");
            if (question["Prompts"] is JsonArray prompts)
            {
                foreach (var prompt in prompts.OfType<JsonObject>())
                    prompt.Remove("Match");
                question["Choices"] = Shuffled((JsonArray)question["Choices"]!, $"{lab.Id}|{question["Id"]}");
            }
            if (lab.Exam) question["Hint"] = new JsonObject();
        }
        if (lab.Exam)
            foreach (var objective in node["Objectives"]!.AsArray().OfType<JsonObject>())
                objective["Hint"] = new JsonObject();
        if (lab.Exam && !lab.ExamCheck)
        {
            foreach (var objective in node["Objectives"]!.AsArray().OfType<JsonObject>())
                objective.Remove("Check");
            node["ChecksWithheld"] = true;
        }
        return node.ToJsonString(Options);
    }

    private static JsonArray Shuffled(JsonArray items, string seed)
    {
        var original = items.Select(i => i!.DeepClone()).ToList();
        var order = original.OrderBy(i => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seed + "|" + i!["Id"])))).ToList();
        if (order.Count > 1 && order.Select(i => (string?)i!["Id"]).SequenceEqual(original.Select(i => (string?)i!["Id"])))
            order = [.. order.Skip(1), order[0]];
        return new JsonArray([.. order]);
    }

    /// <summary>
    /// La copie, scellée : le sceau couvre tout son contenu (nom, dates, indices, réponses, travail, trace d'examen). Il
    /// est aussi rendu dans <see cref="SmagxSubmission.Seal"/> : le code de remise en est tiré.
    /// </summary>
    public static string SerializeSubmission(SmagxSubmission submission)
    {
        submission.FormatVersion = SmagxSubmission.CurrentFormatVersion;
        submission.EngineVersion = EngineVersion;
        submission.Seal = null;
        var node = JsonSerializer.SerializeToNode(submission, Options)!.AsObject();
        submission.Seal = SubmissionSealer.Compute(node);
        submission.SealCheck = SubmissionSeal.Valid;
        node["Seal"] = submission.Seal;
        return node.ToJsonString(Options);
    }

    /// <summary>
    /// Empreinte du départ d'un scénario (ses rôles et son script de départ) : la même pour l'exemplaire du formateur et
    /// le sujet distribué.
    /// </summary>
    public static string StartFingerprint(SmagxLab lab) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { lab.Roles, lab.Setup }, Options).ReplaceLineEndings("\n"))));

    /// <summary>Clé d'un examen SMAG-X dans le registre des ouvertures du poste (voir <see cref="ExamTrailRecorder"/>).</summary>
    public static string ExamKey(SmagxLab lab) => ExamTrailRecorder.KeyFor("SMAG-X", lab.Id, StartFingerprint(lab));

    /// <summary>
    /// Lit une copie. Une clé en double, un sceau qui n'est pas une chaîne ou un champ null là où il en faut un rendent la
    /// copie illisible : elle ne fait pas échouer la correction des autres.
    /// </summary>
    /// <exception cref="InvalidDataException">Pas une copie SMAG-X, d'un format plus récent, ou abîmée.</exception>
    public static SmagxSubmission ParseSubmission(string json)
    {
        try
        {
            var node = StrictJson.ParseObject(json);
            var seal = SubmissionSealer.Check(node);
            var submission = node.Deserialize<SmagxSubmission>(Options);
            if (submission is not { Format: "smagx-submission" })
                throw new InvalidDataException("Ce fichier n'est pas une copie SMAG-X (clé \"Format\": \"smagx-submission\" absente).");
            if (submission.FormatVersion > SmagxSubmission.CurrentFormatVersion)
                throw new InvalidDataException($"Copie au format v{submission.FormatVersion}, plus récent que le format v{SmagxSubmission.CurrentFormatVersion} pris en charge.");
            if (submission.Lab?.Objectives == null || submission.Lab.Questions == null || submission.Lab.Objectives.Contains(null!)
                || submission.Work?.Stations == null || submission.Work.Forges == null || submission.Work.Stations.Contains(null!) || submission.Work.Forges.Contains(null!)
                || submission.HintsUsed == null || submission.HintsUsed.Contains(null!)
                || submission.Answers == null || submission.Answers.Values.Contains(null!))
                throw new InvalidDataException("Copie abîmée : un champ obligatoire est null (Lab, Work, HintsUsed ou Answers).");
            submission.SealCheck = seal;
            return submission;
        }
        catch (Exception ex) when (ex is not InvalidDataException && !StrictJson.IsFatal(ex))
        {
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    /// <summary>Nom proposé pour la copie : « id.prénom-nom.smagx-submission.json ».</summary>
    public static string SubmissionFileName(string labId, string student)
    {
        var name = new string(student.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-').ToArray()).Replace(' ', '-');
        while (name.Contains("--")) name = name.Replace("--", "-");
        return $"{LabIds.ForFileName(labId)}.{(name.Trim('-') is { Length: > 0 } n ? n : "copie")}{SmagxSubmission.FileExtension}";
    }
}
