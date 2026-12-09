using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Lecture des fichiers rendus par les apprenants (copies, notes posées à côté) : une clé en double est refusée dès
    /// la lecture, au lieu de faire échouer plus loin, hors de tout filtre, la correction de toute la classe.
    /// </summary>
    public static class StrictJson
    {
        private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false };

        /// <summary>
        /// Taille maximale d'un fichier rendu (copie, notes posées à côté) : une vraie copie pèse quelques centaines de Ko.
        /// Au-delà, le fichier n'est pas lu, pour qu'une copie piégée ne sature pas la mémoire pendant la correction.
        /// </summary>
        public const long MaxFileBytes = 50L * 1024 * 1024;

        /// <summary>Raison du refus d'un fichier plus gros que <see cref="MaxFileBytes"/> ; null s'il ne l'est pas.</summary>
        /// <exception cref="IOException">Fichier absent ou inaccessible.</exception>
        public static string? TooLarge(string path, string culture)
        {
            var length = new FileInfo(path).Length;
            if (length <= MaxFileBytes) return null;
            const double mb = 1024 * 1024;
            var (size, max) = (Math.Ceiling(length / mb), MaxFileBytes / mb);
            return culture.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                ? $"file too large ({size:0} MB, {max:0} MB at most)"
                : $"fichier trop volumineux ({size:0} Mo, {max:0} Mo au plus)";
        }

        /// <summary>Le texte d'un fichier rendu ; refusé sans être lu s'il dépasse <see cref="MaxFileBytes"/>.</summary>
        /// <exception cref="IOException">Fichier absent, inaccessible ou trop volumineux.</exception>
        public static string ReadFile(string path, string culture) =>
            TooLarge(path, culture) is { } reason ? throw new IOException(reason) : File.ReadAllText(path);

        /// <summary>Un objet JSON sans clé en double.</summary>
        /// <exception cref="JsonException">JSON invalide, clé en double, ou pas un objet.</exception>
        public static JsonObject ParseObject(string json) =>
            JsonNode.Parse(json, null, Options) as JsonObject ?? throw new JsonException("Le fichier ne contient pas un objet JSON.");

        /// <summary>
        /// Erreur à ne jamais avaler : le processus n'est plus fiable. Toutes les autres viennent d'un fichier abîmé ou
        /// piégé, et ne doivent pas arrêter la correction des autres copies.
        /// </summary>
        public static bool IsFatal(Exception ex) => ex is OutOfMemoryException or StackOverflowException or AccessViolationException;
    }
}
