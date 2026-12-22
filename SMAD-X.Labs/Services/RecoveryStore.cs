using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SMADX.Services
{
    /// <summary>
    /// Les copies de secours d'un outil : un dossier privé du profil, un fichier par session de travail. Elles servent à
    /// reprendre un exercice quand le programme s'est fermé sans que l'apprenant enregistre sa copie.
    /// </summary>
    public sealed class RecoveryStore(string folder, string extension)
    {
        /// <summary>Copies de secours gardées au plus : au-delà, un poste partagé garderait le travail de chacun.</summary>
        public static readonly TimeSpan MaxAge = TimeSpan.FromDays(14);

        /// <summary>Le dossier habituel : « %LocalAppData%\SMAR-X\Recovery ».</summary>
        public static string DefaultFolder(string tool) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), tool, "Recovery");

        public string Folder { get; } = folder;

        private static string Safe(string labId) => string.Concat(labId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        public string PathFor(string labId, Guid sessionId) => Path.Combine(Folder, $"{Safe(labId)}_{sessionId:N}{extension}");

        /// <summary>Écrit la copie de secours de cette session ; un échec est noté dans le journal, sans gêner l'apprenant.</summary>
        public bool Write(string labId, Guid sessionId, string content)
        {
            try
            {
                PrivateFolder.Create(Folder);
                // Écrite à côté puis renommée : une coupure ne laisse pas une copie à moitié écrite à la place de la bonne
                var path = PathFor(labId, sessionId);
                File.WriteAllText(path + ".tmp", content);
                File.Move(path + ".tmp", path, overwrite: true);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Copie de secours", ex);
                return false;
            }
        }

        public void Delete(string labId, Guid sessionId) => Delete(PathFor(labId, sessionId));

        public void Delete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Copie de secours", ex);
            }
        }

        /// <summary>Les copies de secours de cet exercice, après avoir supprimé celles de plus de deux semaines.</summary>
        public IReadOnlyList<string> For(string labId)
        {
            try
            {
                if (!Directory.Exists(Folder)) return [];
                foreach (var old in Directory.GetFiles(Folder, "*" + extension).Where(f => DateTime.Now - File.GetLastWriteTime(f) > MaxAge))
                    Delete(old);
                return Directory.GetFiles(Folder, $"{Safe(labId)}_*{extension}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Copie de secours", ex);
                return [];
            }
        }
    }
}
