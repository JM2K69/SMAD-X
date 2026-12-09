using System;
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
