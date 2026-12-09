using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Lecture et écriture des copies .smadx-submission.json. Chaque enregistrement scelle la copie
    /// (<see cref="SubmissionSealer"/>) : nom, dates, indices ou domaine modifiés à la main se voient à la correction.
    /// </summary>
    public sealed class LabSubmissionService
    {
        public const string FileExtension = ".smadx-submission.json";

        private static JsonSerializerOptions Options => ADDataService.SerializerOptions;

        private static string T(string fr, string en) =>
            LocalizationService.Instance.CurrentCulture.TwoLetterISOLanguageName == "fr" ? fr : en;

        /// <summary>Écrit la copie et son sceau.</summary>
        public string Serialize(LabSubmission submission)
        {
            submission.Seal = null;
            var node = JsonNode.Parse(JsonSerializer.Serialize(submission, Options))!.AsObject();
            submission.Seal = SubmissionSealer.Compute(node);
            submission.SealCheck = SubmissionSeal.Valid;
            node["Seal"] = submission.Seal;
            return node.ToJsonString(Options);
        }

        public void SaveFile(LabSubmission submission, string path) => File.WriteAllText(path, Serialize(submission));

        /// <summary>Lit une copie ; au-delà de <see cref="StrictJson.MaxFileBytes"/>, elle est refusée sans être lue.</summary>
        public LabSubmission LoadFile(string path) =>
            StrictJson.TooLarge(path, LocalizationService.Instance.CurrentCulture.Name) is { } reason
                ? throw new LabFormatException(T($"Copie illisible : {reason}.", $"Unreadable submission: {reason}."))
                : Parse(File.ReadAllText(path));

        /// <summary>
        /// Lit une copie ; l'exercice et le domaine sont migrés vers le format courant. Une clé en double ou un champ
        /// null là où il en faut un rendent la copie illisible : elle ne fait pas échouer la correction des autres.
        /// </summary>
        /// <exception cref="LabFormatException">Pas une copie SMAD-X, format plus récent, ou copie abîmée.</exception>
        public LabSubmission Parse(string json)
        {
            try
            {
                if (StrictJson.ParseObject(json) is not { } root || root["Format"] is not JsonValue format
                    || !format.TryGetValue<string>(out var name) || name != "smadx-submission")
                    throw new LabFormatException(T("Ce fichier n'est pas une copie SMAD-X (clé \"Format\": \"smadx-submission\" absente).",
                                                   "This file is not a SMAD-X submission (key \"Format\": \"smadx-submission\" missing)."));

                var version = root["FormatVersion"]?.GetValue<int>() ?? 0;
                if (version > LabSubmission.CurrentFormatVersion)
                    throw new LabFormatException(T($"Copie au format v{version}, plus récent que le format v{LabSubmission.CurrentFormatVersion} pris en charge. Mettez SMAD-X à jour.",
                                                   $"Submission in format v{version}, newer than the supported format v{LabSubmission.CurrentFormatVersion}. Update SMAD-X."));

                if (root["Lab"] is not JsonObject labNode)
                    throw new LabFormatException(T("La copie ne contient pas l'exercice (clé \"Lab\").", "The submission does not contain the lab (key \"Lab\")."));
                if (root["Work"] is not JsonObject work)
                    throw new LabFormatException(T("La copie ne contient pas le domaine de l'apprenant (clé \"Work\").", "The submission does not contain the learner's domain (key \"Work\")."));

                // Le sceau se vérifie sur le fichier tel qu'il a été lu, avant toute migration
                var sealCheck = SubmissionSealer.Check(root);

                var lab = new LabService().Parse(labNode.ToJsonString());
                root.Remove("Lab");
                root["Work"] = ADDocumentMigrator.MigrateToCurrent((JsonObject)work.DeepClone(), out _);

                var submission = root.Deserialize<LabSubmission>(Options)
                                 ?? throw new LabFormatException(T("Copie vide.", "Empty submission."));
                submission.Lab = lab;
                submission.SealCheck = sealCheck;
                if (submission.Work?.Domain == null)
                    throw new LabFormatException(T("Le domaine de la copie est vide.", "The submission's domain is empty."));
                RequireValues(submission);
                ADDataService.RestoreParentReferences(submission.Work.Domain, null);
                return submission;
            }
            catch (Exception ex) when (ex is not LabFormatException && !StrictJson.IsFatal(ex))
            {
                throw new LabFormatException(T($"Copie illisible : {ex.Message}", $"Unreadable submission: {ex.Message}"), ex);
            }
        }

        /// <summary>Les listes de la copie et les enfants de son domaine ne sont jamais null : un null vient d'une copie retouchée.</summary>
        private static void RequireValues(LabSubmission submission)
        {
            string? missing = submission.HintsUsed == null || submission.HintsUsed.Contains(null!) ? "HintsUsed"
                : submission.Answers == null || submission.Answers.Values.Contains(null!) ? "Answers"
                : submission.Lab.Objectives == null || submission.Lab.Questions == null ? "Lab"
                : HasNullChild(submission.Work.Domain) ? "Children"
                : null;
            if (missing != null)
                throw new LabFormatException(T($"Copie illisible : « {missing} » est null.", $"Unreadable submission: \"{missing}\" is null."));
        }

        private static bool HasNullChild(ADObject root)
        {
            var pending = new Stack<ADObject>([root]);
            while (pending.TryPop(out var current))
            {
                if (current.Children == null) return true;
                foreach (var child in current.Children)
                {
                    if (child == null) return true;
                    pending.Push(child);
                }
            }
            return false;
        }

        /// <summary>
        /// Identifiant de l'exercice d'une copie, lu sans charger la copie (ni son domaine, ni son sceau) ; null si le fichier
        /// est illisible ou n'est pas une copie SMAD-X.
        /// </summary>
        public static string? ReadLabId(string path)
        {
            try
            {
                if (new FileInfo(path).Length > StrictJson.MaxFileBytes) return null;
                using var stream = File.OpenRead(path);
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                return root.ValueKind == JsonValueKind.Object
                       && root.TryGetProperty("Format", out var format) && format.ValueKind == JsonValueKind.String && format.GetString() == "smadx-submission"
                       && root.TryGetProperty("LabId", out var id) && id.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(id.GetString())
                    ? id.GetString()!.Trim()
                    : null;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Empreinte du domaine de départ d'un exercice : une copie faite sur un autre domaine de départ
        /// que celui du formateur ne peut pas être corrigée de façon fiable.
        /// </summary>
        public static string StartFingerprint(LabDefinition lab) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(lab.Start, Options).ReplaceLineEndings("\n"))));

        /// <summary>Nom de fichier proposé : « id_Prénom Nom.smadx-submission.json », sans caractère interdit.</summary>
        public static string SuggestedFileName(string labId, string student)
        {
            var name = string.IsNullOrWhiteSpace(student) ? "copie" : student.Trim();
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return $"{LabIds.ForFileName(labId)}_{name}{FileExtension}";
        }
    }
}
