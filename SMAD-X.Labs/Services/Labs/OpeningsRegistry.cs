using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Registre local des ouvertures d'un examen sur ce poste, dans le profil de l'utilisateur : chaque ouverture y est
    /// notée, même si l'apprenant ferme sans enregistrer. Il est recopié dans la trace de chaque copie, et Studio dit par
    /// exemple « 3 ouvertures sur ce poste, la première à 8 h 02 ». Une erreur de lecture ou d'écriture ne bloque jamais
    /// le travail : le registre est alors ignoré.
    /// </summary>
    public sealed class OpeningsRegistry
    {
        /// <summary>Ouvertures gardées par examen, et leur âge au plus.</summary>
        public const int MaxEntries = 100;
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(60);

        private readonly string _folder;

        public OpeningsRegistry(string folder) => _folder = folder;

        /// <summary>
        /// Registre de l'outil en cours, réglé au démarrage de l'application (<see cref="ExamTrailRecorder.Configure"/>) ;
        /// null dans les tests et les outils en ligne de commande, qui n'écrivent rien.
        /// </summary>
        public static OpeningsRegistry? Default { get; set; }

        /// <summary>Note une ouverture et renvoie toutes celles de cet examen, la plus ancienne d'abord.</summary>
        public IReadOnlyList<TrailOpening> Record(string examKey, Guid sessionId, DateTime openedAt)
        {
            try
            {
                var path = PathFor(examKey);
                var openings = Load(path);
                openings.Add(new TrailOpening { SessionId = sessionId, OpenedAt = openedAt });
                openings = openings.Where(o => openedAt - o.OpenedAt <= MaxAge).OrderBy(o => o.OpenedAt).TakeLast(MaxEntries).ToList();
                PrivateFolder.Create(_folder);
                File.WriteAllText(path, JsonSerializer.Serialize(openings), new UTF8Encoding(false));
                return openings;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return [];
            }
        }

        /// <summary>Ouvertures de cet examen, la plus ancienne d'abord.</summary>
        public IReadOnlyList<TrailOpening> Read(string examKey)
        {
            try { return Load(PathFor(examKey)).OrderBy(o => o.OpenedAt).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
        }

        private static List<TrailOpening> Load(string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024) return [];
            try { return JsonSerializer.Deserialize<List<TrailOpening>>(File.ReadAllText(path))?.Where(o => o != null).ToList() ?? []; }
            catch (JsonException) { return []; } // registre abîmé : on repart d'un registre vide
        }

        // Un fichier par examen : l'empreinte de la clé, sans rien qui vienne de l'exercice dans le chemin
        private string PathFor(string examKey) =>
            Path.Combine(_folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(examKey)))[..24].ToLowerInvariant() + ".json");
    }
}
