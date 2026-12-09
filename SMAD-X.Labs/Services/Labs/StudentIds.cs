using System;
using System.Collections.Generic;
using System.Linq;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Identifiant de l'apprenant (Moodle, ENT) d'une copie à l'autre, commun aux trois correcteurs. Un élève peut rendre
    /// une copie sous son nom avec l'identifiant d'un camarade : la note de l'un remplacerait celle de l'autre à l'import.
    /// Un même identifiant sous deux noms est donc signalé, et n'est pas exporté tant que le formateur n'a pas tranché.
    /// </summary>
    public static class StudentIds
    {
        /// <summary>Identifiant comparable : sans espaces autour, casse ignorée ; null s'il est vide.</summary>
        public static string? Key(string? id) => string.IsNullOrWhiteSpace(id) ? null : id.Trim().ToLowerInvariant();

        /// <summary>Nom comparable : espaces multiples réduits, casse ignorée.</summary>
        public static string NameKey(string? name) =>
            string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

        /// <summary>Identifiants portés par des copies à des noms différents.</summary>
        public static IReadOnlySet<string> Shared<T>(IEnumerable<T> rows, Func<T, string?> id, Func<T, string?> name) =>
            rows.Where(r => Key(id(r)) != null).GroupBy(r => Key(id(r))!)
                .Where(g => g.Select(r => NameKey(name(r))).Distinct().Count() > 1)
                .Select(g => g.Key).ToHashSet();

        /// <summary>
        /// Remarques des copies dont l'identifiant est aussi celui d'une copie à un autre nom : « même identifiant que la
        /// copie de X, sous un autre nom ».
        /// </summary>
        public static IEnumerable<(T Row, LabIssue Issue)> SharedIssues<T>(IReadOnlyList<T> rows, Func<T, string?> id, Func<T, string> name, string culture)
        {
            var shared = Shared(rows, id, name);
            foreach (var row in rows.Where(r => Key(id(r)) is { } k && shared.Contains(k)))
            {
                var others = rows.Where(o => !ReferenceEquals(o, row) && Key(id(o)) == Key(id(row)) && NameKey(name(o)) != NameKey(name(row)))
                    .Select(o => SafeText.Name(name(o))).Distinct().ToList();
                var shown = SafeText.Name(id(row)!.Trim());
                var message = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                    ? $"Same ID ({shown}) as {string.Join(", ", others)}'s submission, under another name: settle it before reporting the grade (the Moodle export leaves it out)."
                    : $"Même identifiant ({shown}) que la copie de {string.Join(", ", others)}, sous un autre nom : tranchez avant de reporter la note (l'export Moodle la laisse de côté).";
                yield return (row, new LabIssue(LabIssueLevel.Error, message));
            }
        }

        /// <summary>
        /// Lignes à écrire dans l'export Moodle : une seule par identifiant. Une copie à un identifiant partagé par des noms
        /// différents n'est pas écrite ; plusieurs copies d'un même apprenant donnent la plus récente. Les copies sans
        /// identifiant restent toutes.
        /// </summary>
        public static IEnumerable<T> ForMoodle<T>(IEnumerable<T> rows, Func<T, string?> id, Func<T, string?> name, Func<T, DateTime> savedAt)
        {
            var list = rows.ToList();
            var shared = Shared(list, id, name);
            var latest = list.Where(r => Key(id(r)) is { } k && !shared.Contains(k)).GroupBy(r => Key(id(r))!)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(savedAt).First());
            return list.Where(r => Key(id(r)) is not { } k || (!shared.Contains(k) && ReferenceEquals(latest[k], r)));
        }
    }
}
