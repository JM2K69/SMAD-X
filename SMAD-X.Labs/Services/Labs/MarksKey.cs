using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Clé qui signe les notes à la main du formateur (HMAC-SHA256) : 32 octets tirés au hasard, créés à la première
    /// note enregistrée. Pour un exercice rangé dans son dossier, elle est dans 1-formateur (ou 1-trainer), qui n'est
    /// jamais distribué et qui la garde avec l'exercice si le formateur change de poste ; pour un exercice enregistré
    /// seul ou fourni, elle est dans le profil local du formateur (%LOCALAPPDATA%\SMAD-X\Studio). L'apprenant ne l'a
    /// jamais : un fichier de notes qu'il poserait à côté de sa copie n'a pas de signature valide.
    /// </summary>
    public sealed class MarksKey
    {
        /// <summary>Taille de la clé, en octets.</summary>
        public const int Length = 32;

        public const string FileNameFr = "cle-des-notes.key";
        public const string FileNameEn = "marks.key";

        private static readonly (string Fr, string En) Trainer = ("1-formateur", "1-trainer");

        /// <summary>Dossier de la clé locale ; les tests le remplacent par un dossier temporaire.</summary>
        public static string LocalFolder { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SMAD-X", "Studio");

        private byte[]? _bytes;

        private MarksKey(string? filePath, byte[]? bytes)
        {
            FilePath = filePath;
            _bytes = bytes;
        }

        /// <summary>Fichier de la clé ; null pour une clé gardée en mémoire.</summary>
        public string? FilePath { get; }

        /// <summary>Une clé en mémoire (tests, ou clé déjà lue).</summary>
        public static MarksKey FromBytes(byte[] bytes) =>
            bytes.Length >= Length ? new MarksKey(null, (byte[])bytes.Clone()) : throw new ArgumentException($"Clé de {Length} octets attendue.", nameof(bytes));

        /// <summary>La clé du fichier donné (créée à la première signature).</summary>
        public static MarksKey InFile(string path) => new(Path.GetFullPath(path), null);

        /// <summary>La clé des notes d'un exercice : dans son dossier 1-formateur s'il y est rangé, sinon la clé locale.</summary>
        /// <param name="labPath">L'exemplaire ouvert dans Studio ; null pour un exercice fourni ou pas encore enregistré.</param>
        public static MarksKey ForLab(string? labPath)
        {
            if (labPath != null && Path.GetDirectoryName(Path.GetFullPath(labPath)) is { } folder)
            {
                var name = Path.GetFileName(folder);
                if (string.Equals(name, Trainer.Fr, StringComparison.OrdinalIgnoreCase)) return InFile(Path.Combine(folder, FileNameFr));
                if (string.Equals(name, Trainer.En, StringComparison.OrdinalIgnoreCase)) return InFile(Path.Combine(folder, FileNameEn));
            }
            return Local();
        }

        /// <summary>La clé du profil local du formateur.</summary>
        public static MarksKey Local() => InFile(Path.Combine(LocalFolder, FileNameEn));

        /// <summary>Signature du contenu (sans sa clé « Mac »), sous forme compacte ; la clé est créée si besoin.</summary>
        /// <exception cref="IOException">Clé illisible ou impossible à créer.</exception>
        public string Sign(JsonObject content) => Convert.ToHexString(HMACSHA256.HashData(ReadOrCreate(), Content(content)));

        /// <summary>Le contenu porte une signature faite avec cette clé ; faux sans signature, ou si la clé n'existe pas.</summary>
        public bool Verify(JsonObject content)
        {
            if (!content.TryGetPropertyValue("Mac", out var node) || node is not JsonValue value || !value.TryGetValue<string>(out var mac)) return false;
            byte[] expected;
            try { expected = Convert.FromHexString(mac); }
            catch (FormatException) { return false; }
            byte[]? key;
            try { key = Read(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Clé des notes", ex);
                return false;
            }
            return key != null && CryptographicOperations.FixedTimeEquals(expected, HMACSHA256.HashData(key, Content(content)));
        }

        private static byte[] Content(JsonObject content)
        {
            var copy = (JsonObject)content.DeepClone();
            copy.Remove("Mac");
            return Encoding.UTF8.GetBytes(copy.ToJsonString());
        }

        /// <summary>La clé, ou null si son fichier n'existe pas encore.</summary>
        private byte[]? Read()
        {
            if (_bytes != null || FilePath == null || !File.Exists(FilePath)) return _bytes;
            var bytes = File.ReadAllBytes(FilePath);
            if (bytes.Length < Length)
                throw new IOException($"Clé des notes abîmée ({FilePath}) : {bytes.Length} octets au lieu de {Length}.");
            return _bytes = bytes;
        }

        private byte[] ReadOrCreate()
        {
            if (Read() is { } key) return key;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath!)!);
            try
            {
                using var file = new FileStream(FilePath!, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(RandomNumberGenerator.GetBytes(Length));
            }
            catch (IOException) when (File.Exists(FilePath))
            {
                // Créée au même moment par un autre Studio : on prend la sienne
            }
            return Read() ?? throw new IOException($"Clé des notes impossible à créer : {FilePath}.");
        }
    }

    /// <summary>
    /// Notes lues à côté d'une copie : <see cref="Marks"/> si elles sont signées avec la clé du formateur ; sinon
    /// <see cref="Unsigned"/>, qui ne comptent pas (notes d'une version de Studio antérieure à la 0.20, faites avec une
    /// autre clé, ou fichier posé là par quelqu'un d'autre). Le formateur peut les relire et les signer.
    /// </summary>
    public readonly record struct MarksRead(SubmissionMarks? Marks, SubmissionMarks? Unsigned);

    /// <summary>Lecture et écriture des notes signées, communes à SMAD-X, SMAR-X et SMAG-X (seuls le format et les options changent).</summary>
    public static class SignedMarks
    {
        /// <summary>
        /// Notes de la copie. Un fichier absent, illisible, d'un autre format ou d'une autre copie (exercice, session)
        /// ne donne rien ; un fichier sans signature valide donne <see cref="MarksRead.Unsigned"/>.
        /// </summary>
        public static MarksRead Load(string marksPath, string format, string labId, Guid sessionId, JsonSerializerOptions options, MarksKey key)
        {
            if (!File.Exists(marksPath)) return default;
            try
            {
                var node = StrictJson.ParseObject(StrictJson.ReadFile(marksPath, System.Globalization.CultureInfo.CurrentUICulture.Name));
                var marks = node.Deserialize<SubmissionMarks>(options);
                if (marks == null || marks.Format != format || marks.FormatVersion > SubmissionMarks.CurrentFormatVersion
                    || !string.Equals(marks.LabId, labId, StringComparison.OrdinalIgnoreCase) || marks.SessionId != sessionId)
                    return default;
                if (marks.Questions == null || marks.Questions.Any(q => q.Value == null))
                    throw new JsonException("Notes à la main : « Questions » null.");
                foreach (var mark in marks.Questions.Values)
                    mark.Answer ??= string.Empty;
                return key.Verify(node) ? new MarksRead(marks, null) : new MarksRead(null, marks);
            }
            catch (Exception ex) when (!StrictJson.IsFatal(ex))
            {
                ErrorReporter.Log("Notes du formateur", ex);
                return default;
            }
        }

        /// <summary>Écrit les notes, signées avec la clé du formateur.</summary>
        /// <exception cref="IOException">Écriture impossible, ou clé illisible.</exception>
        public static void Save(SubmissionMarks marks, string marksPath, JsonSerializerOptions options, MarksKey key)
        {
            marks.FormatVersion = SubmissionMarks.CurrentFormatVersion;
            marks.Mac = null;
            var node = JsonNode.Parse(JsonSerializer.Serialize(marks, options))!.AsObject();
            var mac = key.Sign(node);
            node["Mac"] = mac;
            File.WriteAllText(marksPath, node.ToJsonString(options));
            marks.Mac = mac;
        }

        /// <summary>
        /// Notes non signées à présenter au formateur : les points d'une question ne sont repris que si la réponse notée
        /// est toujours celle de la copie.
        /// </summary>
        public static IReadOnlyDictionary<string, double> PointsFor(SubmissionMarks? marks, IEnumerable<(string QuestionId, string Answer)> answers) =>
            marks == null ? new Dictionary<string, double>()
            : answers.Where(a => marks.Questions.TryGetValue(a.QuestionId, out var m) && m.Answer == a.Answer)
                .ToDictionary(a => a.QuestionId, a => marks.Questions[a.QuestionId].Points);
    }
}
