using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace SMADX.Services.Moodle
{
    /// <summary>
    /// Un participant d'un devoir Moodle : le nom et le numéro que Moodle met devant chaque travail rendu
    /// (« Nom Prénom_123456_assignsubmission_file_ »). Le numéro est propre au devoir ; il ne vient pas de l'élève, qui
    /// ne peut donc pas s'y tromper.
    /// </summary>
    public sealed record MoodleParticipant(string Name, string Id)
    {
        private static readonly Regex Pattern = new(@"^(?<name>.+?)_(?<id>\d+)_assignsubmission_(?:file|onlinetext)(?:_(?<file>.*))?$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>Le préfixe que Moodle met devant les fichiers de ce participant.</summary>
        public string SubmissionPrefix => $"{Name}_{Id}_assignsubmission_file_";

        /// <summary>Le nom d'un fichier de retour, tel que l'attend « Télécharger des fichiers de feedback multiples dans un zip ».</summary>
        public string FeedbackName(string file) => $"{Name}_{Id}_assignfeedback_file_{file}";

        /// <summary>Le participant d'un nom de fichier ou de dossier de Moodle, et le nom du fichier rendu (vide pour un dossier) ; null sinon.</summary>
        public static MoodleParticipant? Parse(string name, out string file)
        {
            var m = Pattern.Match(name);
            file = m.Success ? m.Groups["file"].Value : name;
            return m.Success ? new MoodleParticipant(m.Groups["name"].Value.Trim(), m.Groups["id"].Value) : null;
        }

        /// <summary>Le participant d'une copie : d'après le nom du fichier, ou celui de son dossier.</summary>
        public static MoodleParticipant? OfFile(string path) =>
            Parse(Path.GetFileName(path), out _) ?? (Path.GetDirectoryName(path) is { Length: > 0 } folder ? Parse(Path.GetFileName(folder), out _) : null);
    }

    /// <summary>Ce qu'a donné un ZIP de travaux rendus : les fichiers extraits, et ce qui a été laissé de côté, avec la raison.</summary>
    public sealed record MoodleZipResult(IReadOnlyList<string> Files, IReadOnlyList<string> Skipped);

    /// <summary>
    /// Lit le ZIP « Télécharger tous les travaux remis » d'un devoir Moodle. Le ZIP vient des élèves : chaque nom est
    /// nettoyé, rien ne s'écrit hors du dossier demandé, et le nombre comme la taille des fichiers sont bornés.
    /// </summary>
    public static class MoodleZip
    {
        public const int MaxFiles = 2000;
        public const long MaxFileBytes = 64L * 1024 * 1024;
        public const long MaxTotalBytes = 1024L * 1024 * 1024;

        /// <summary>
        /// Extrait à plat les fichiers acceptés : « Nom Prénom_123456_assignsubmission_file_copie.json », que Moodle les ait
        /// rangés dans un dossier par élève ou non. Un fichier du même nom reçoit un numéro.
        /// </summary>
        /// <exception cref="InvalidDataException">Le fichier n'est pas un ZIP lisible, ou il dépasse les limites.</exception>
        public static MoodleZipResult Extract(string zipPath, string folder, Func<string, bool> accept)
        {
            var files = new List<string>();
            var skipped = new List<string>();
            using var archive = ZipFile.OpenRead(zipPath);
            if (archive.Entries.Count > MaxFiles * 5) throw new InvalidDataException($"ZIP : {archive.Entries.Count} > {MaxFiles * 5}");
            Directory.CreateDirectory(folder);
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                var parts = entry.FullName.Split('/', '\\').Where(p => p.Length > 0).ToArray();
                if (parts.Length == 0 || entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                var name = FlatName(parts);
                if (!accept(name)) { skipped.Add(entry.FullName); continue; }
                if (files.Count >= MaxFiles) throw new InvalidDataException($"ZIP : > {MaxFiles}");
                var path = Free(Path.Combine(folder, name));
                var written = Copy(entry, path);
                if (written < 0) { File.Delete(path); skipped.Add(entry.FullName); continue; }
                if ((total += written) > MaxTotalBytes) { File.Delete(path); throw new InvalidDataException($"ZIP : > {MaxTotalBytes >> 20} Mo"); }
                files.Add(path);
            }
            return new MoodleZipResult(files, skipped);
        }

        /// <summary>
        /// Range les fichiers acceptés dans un dossier qui dure (celui des copies d'un exercice). Rejouer le même ZIP n'y
        /// ajoute rien ; un fichier du même nom mais au contenu différent (travail remis de nouveau) reçoit un numéro.
        /// </summary>
        public static MoodleZipResult ExtractInto(string zipPath, string folder, Func<string, bool> accept)
        {
            var temp = Directory.CreateTempSubdirectory("smadx-moodle-").FullName;
            try
            {
                var extracted = Extract(zipPath, temp, accept);
                if (extracted.Files.Count > 0) Directory.CreateDirectory(folder);
                var files = new List<string>();
                foreach (var file in extracted.Files)
                {
                    var bytes = File.ReadAllBytes(file);
                    var target = Path.Combine(folder, Path.GetFileName(file));
                    for (var i = 2; File.Exists(target) && !File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes); i++)
                        target = Numbered(Path.Combine(folder, Path.GetFileName(file)), i);
                    if (!File.Exists(target)) File.WriteAllBytes(target, bytes);
                    files.Add(target);
                }
                return extracted with { Files = files };
            }
            finally { Directory.Delete(temp, recursive: true); }
        }

        /// <summary>Le nom à plat d'une entrée : le dossier du participant devient le préfixe du fichier.</summary>
        private static string FlatName(string[] parts)
        {
            var file = parts[^1];
            if (MoodleParticipant.Parse(file, out var rest) is not null && rest.Length > 0) return Clean(file);
            for (var i = parts.Length - 2; i >= 0; i--)
                if (MoodleParticipant.Parse(parts[i], out _) is { } participant)
                    return Clean(participant.SubmissionPrefix + file);
            return Clean(file);
        }

        /// <summary>Compte ce qui est vraiment écrit : la taille annoncée par un ZIP peut mentir. -1 si le fichier est trop gros.</summary>
        private static long Copy(ZipArchiveEntry entry, string path)
        {
            using var source = entry.Open();
            using var target = File.Create(path);
            var buffer = new byte[81920];
            long written = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                if ((written += read) > MaxFileBytes) return -1;
                target.Write(buffer, 0, read);
            }
            return written;
        }

        /// <summary>Un nom de fichier que Windows accepte : ni séparateur, ni flux, ni nom réservé.</summary>
        public static string Clean(string name)
        {
            var text = new string(name.Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '-' : c).ToArray()).TrimEnd('.', ' ');
            if (text.Length > 200)
            {
                // L'extension (« .smadx-submission.json ») dit de quel outil vient la copie : elle reste entière
                var end = text[^60..];
                text = text[..140] + end;
            }
            return text.Length == 0 || text.All(c => c == '.') ? "fichier" : Reserved.IsMatch(text) ? "_" + text : text;
        }

        private static readonly Regex Reserved = new(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string Free(string path)
        {
            var free = path;
            for (var i = 2; File.Exists(free); i++) free = Numbered(path, i);
            return free;
        }

        /// <summary>« copie.smadx-submission.json » → « copie (2).smadx-submission.json » : l'extension double reste entière.</summary>
        private static string Numbered(string path, int number)
        {
            var name = Path.GetFileName(path);
            var end = Path.GetExtension(name).Length;
            if (end > 0 && Path.GetExtension(name[..^end]) is { Length: > 1 } first && first.StartsWith(".sma", StringComparison.OrdinalIgnoreCase)) end += first.Length;
            return Path.Combine(Path.GetDirectoryName(path)!, $"{name[..^end]} ({number}){name[^end..]}");
        }

        /// <summary>
        /// Écrit le ZIP des retours (un PDF par élève), à déposer dans Moodle par « Télécharger des fichiers de feedback
        /// multiples dans un zip ». Rend le nombre de fichiers écrits.
        /// </summary>
        public static int WriteFeedback(string zipPath, IEnumerable<(MoodleParticipant Participant, string File)> feedback)
        {
            var count = 0;
            using var stream = File.Create(zipPath);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false, Encoding.UTF8);
            foreach (var (participant, file) in feedback)
            {
                // Moodle coupe le nom à chaque « _ » : le numéro doit rester le deuxième morceau
                var safe = participant with { Name = participant.Name.Replace('_', ' ') };
                archive.CreateEntryFromFile(file, safe.FeedbackName(Path.GetFileName(file)), CompressionLevel.Optimal);
                count++;
            }
            return count;
        }
    }

    /// <summary>La note d'un participant, sur un barème, et le commentaire à lui montrer.</summary>
    public sealed record MoodleGrade(string ParticipantId, string Name, double Grade, double Scale, string Comment = "");

    /// <summary>Ce qu'a donné la feuille : les lignes remplies, les notes sans ligne, les lignes sans note.</summary>
    public sealed record MoodleWorksheetResult(string Text, int Filled, IReadOnlyList<string> NotInSheet, IReadOnlyList<string> WithoutGrade);

    /// <summary>
    /// La feuille d'évaluation hors ligne d'un devoir (« Télécharger la feuille d'évaluation »). Remplir la feuille de
    /// Moodle est le plus sûr : ses en-têtes suivent la langue du site, et Moodle refuse une note plus ancienne que la
    /// sienne d'après la colonne « Dernière modification (note) », gardée telle quelle. Sans elle, une feuille neuve est écrite.
    /// </summary>
    public static class MoodleWorksheet
    {
        private static readonly string[] GradeHeaders = ["Note", "Grade"];
        private static readonly string[] MaximumHeaders = ["Note maximale", "Maximum grade", "Maximum Grade"];
        private static readonly string[] CommentHeaders = ["Feedback par commentaires", "Feedback comments", "Commentaires de feedback"];
        private static readonly Regex Identifier = new(@"^\D*?(\d+)$", RegexOptions.CultureInvariant);

        /// <exception cref="InvalidDataException">Ce n'est pas une feuille d'évaluation de Moodle : une colonne manque.</exception>
        public static MoodleWorksheetResult Fill(string worksheet, IReadOnlyList<MoodleGrade> grades)
        {
            var text = worksheet.TrimStart('\uFEFF');
            var separator = Separator(text);
            var rows = Read(text, separator);
            if (rows.Count == 0) throw new InvalidDataException("0");
            var header = rows[0].Select(h => h.Trim()).ToList();
            var id = 0;
            var grade = Find(header, GradeHeaders);
            var maximum = Find(header, MaximumHeaders);
            var comment = Find(header, CommentHeaders);
            if (grade < 0 || rows.Count > 1 && !rows.Skip(1).All(r => r.Count > 0 && Identifier.IsMatch(r[id].Trim())))
                throw new InvalidDataException(string.Join(" · ", header));

            var byId = new Dictionary<string, MoodleGrade>();
            foreach (var g in grades) byId[g.ParticipantId] = g;
            var filled = 0;
            var without = new List<string>();
            var seen = new HashSet<string>();
            foreach (var row in rows.Skip(1))
            {
                var key = Identifier.Match(row[id].Trim()).Groups[1].Value;
                while (row.Count < header.Count) row.Add("");
                if (!byId.TryGetValue(key, out var g))
                {
                    without.Add(row.Count > 1 && row[1].Trim().Length > 0 ? row[1].Trim() : row[id].Trim());
                    continue;
                }
                seen.Add(key);
                var scale = maximum >= 0 && Number(row[maximum]) is { } max and > 0 ? max : g.Scale;
                row[grade] = Format(g.Scale > 0 ? g.Grade / g.Scale * scale : 0);
                if (comment >= 0 && g.Comment.Length > 0) row[comment] = Html(g.Comment);
                filled++;
            }
            return new MoodleWorksheetResult(Write(rows, separator), filled,
                grades.Where(g => !seen.Contains(g.ParticipantId)).Select(g => g.Name).ToList(), without);
        }

        /// <summary>Une feuille neuve, dans la langue donnée : elle doit être celle du site Moodle, qui reconnaît ses en-têtes.</summary>
        public static MoodleWorksheetResult Create(IReadOnlyList<MoodleGrade> grades, bool french)
        {
            var rows = new List<List<string>>
            {
                (french
                    ? new[] { "Identifiant", "Nom complet", "Note", "Note maximale", "Dernière modification (note)", "Feedback par commentaires" }
                    : ["Identifier", "Full name", "Grade", "Maximum Grade", "Last modified (grade)", "Feedback comments"]).ToList()
            };
            rows.AddRange(grades.Select(g => new List<string>
                { "Participant " + g.ParticipantId, g.Name, Format(g.Grade), Format(g.Scale), "-", Html(g.Comment) }));
            return new MoodleWorksheetResult(Write(rows, ','), grades.Count, [], []);
        }

        /// <summary>Le point décimal : Moodle le lit quelle que soit la langue du site, la virgule seulement dans certaines.</summary>
        private static string Format(double value) => Math.Round(value, 2).ToString("0.00", CultureInfo.InvariantCulture);

        private static double? Number(string text) =>
            double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;

        /// <summary>Le commentaire est du HTML dans Moodle : le texte y est échappé, les sauts de ligne deviennent des &lt;br&gt;.</summary>
        private static string Html(string text) =>
            text.Replace("\r\n", "\n").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\n", "<br>");

        private static int Find(List<string> header, string[] names) =>
            header.FindIndex(h => names.Any(n => string.Equals(h, n, StringComparison.OrdinalIgnoreCase)));

        /// <summary>Moodle écrit des virgules ; un tableur français réenregistre avec des points-virgules.</summary>
        private static char Separator(string text)
        {
            var line = text.Split('\n', 2)[0];
            return line.Count(c => c == ';') > line.Count(c => c == ',') ? ';' : line.Contains('\t') && !line.Contains(',') ? '\t' : ',';
        }

        /// <summary>Lit un CSV : guillemets doublés, séparateurs et sauts de ligne entre guillemets.</summary>
        public static List<List<string>> Read(string text, char separator)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            void EndRow()
            {
                row.Add(cell.ToString());
                cell.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n') EndRow();
                else if (c != '\r') cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) EndRow();
            return rows;
        }

        private static string Write(IEnumerable<List<string>> rows, char separator) =>
            string.Concat(rows.Select(r => string.Join(separator, r.Select(c => Cell(c, separator))) + "\r\n"));

        private static string Cell(string text, char separator) =>
            text.IndexOfAny([separator, '"', '\n', '\r', ' ']) >= 0 ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;

        /// <summary>Enregistre la feuille en UTF-8 avec BOM : Moodle le lit, et un tableur y voit les accents.</summary>
        public static void Save(string path, MoodleWorksheetResult result) =>
            File.WriteAllText(path, result.Text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }
}
