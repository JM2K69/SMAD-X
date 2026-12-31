using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMAGX.Labs;
using SMARX.Labs;
using SMARX.Models;

namespace SMADX.Studio
{
    /// <summary>L'exercice fourni (ou le scénario fourni) qu'un examen reprend : son identifiant et son titre.</summary>
    public sealed record BuiltInMatch(string Id, LocalizedText Title)
    {
        /// <summary>« Titre (identifiant) », ou l'identifiant seul s'il n'a pas de titre dans cette langue.</summary>
        public string Name(string culture) => Title.Resolve(culture) is { Length: > 0 } title ? $"{title} ({Id})" : Id;
    }

    /// <summary>
    /// Un examen qui reprend un exercice fourni avec SMAD-X ou SMAR-X, ou un scénario fourni avec SMAG-X : l'apprenant l'a
    /// dans son application en entraînement, avec indices et « Vérifier », et peut le préparer avant l'examen. Studio le
    /// signale par un avertissement, à la création et à la validation ; il ne bloque rien.
    /// <para>
    /// La comparaison se fait sur une empreinte (SHA-256) du départ et des vérifications des objectifs. Le titre, les textes,
    /// les indices, les points, les gardes, la durée, les questions et les réglages d'examen n'y entrent pas, ni l'ordre des
    /// objectifs. Pour SMAD-X, le départ est pris sans les identifiants internes des objets, et ses dates sont comptées
    /// depuis la date de référence : un exercice décalé dans le temps garde la même empreinte. Changer le départ ou une
    /// vérification change l'empreinte, et l'avertissement disparaît.
    /// </para>
    /// </summary>
    public static class BuiltInExams
    {
        private sealed record Known(string Fingerprint, BuiltInMatch Match);

        // Les empreintes des exercices fournis, calculées une fois (lire les exercices SMAD-X prend un moment)
        private static readonly Lazy<IReadOnlyList<Known>> Smadx = new(() =>
        {
            try { return new LabService().BuiltInLabs().Select(l => new Known(Fingerprint(l), new BuiltInMatch(l.Id, l.Title))).ToList(); }
            catch (LabFormatException ex)
            {
                ErrorReporter.Log("Studio", ex);
                return [];
            }
        });

        private static readonly Lazy<IReadOnlyList<Known>> Smarx = new(() =>
            SmarxBuiltInLabs.All().Select(l => new Known(Fingerprint(l), new BuiltInMatch(l.Id, l.Title))).ToList());

        private static readonly Lazy<IReadOnlyList<Known>> Smagx = new(() =>
            SmagxBuiltInLabs.Everything().Select(l => new Known(Fingerprint(l), new BuiltInMatch(l.Id, l.Title))).ToList());

        // ─── Ce qu'un examen reprend ─────────────────────────────────────────────

        /// <summary>L'exercice fourni avec SMAD-X qui a le même départ et les mêmes vérifications, s'il y en a un.</summary>
        public static BuiltInMatch? Match(LabDefinition lab) =>
            lab.Start?.Domain == null ? null : Find(Smadx.Value, Fingerprint(lab));

        /// <summary>L'exercice fourni avec SMAR-X qui a les mêmes serveurs de départ et les mêmes vérifications, s'il y en a un.</summary>
        public static BuiltInMatch? Match(SmarxLab lab) => Find(Smarx.Value, Fingerprint(lab));

        /// <summary>Le scénario fourni avec SMAG-X qui a le même départ, les mêmes rôles et les mêmes vérifications, s'il y en a un.</summary>
        public static BuiltInMatch? Match(SmagxLab lab) => Find(Smagx.Value, Fingerprint(lab));

        private static BuiltInMatch? Find(IReadOnlyList<Known> known, string fingerprint) =>
            known.FirstOrDefault(k => k.Fingerprint == fingerprint)?.Match;

        // ─── L'avertissement de la validation ────────────────────────────────────

        /// <summary>Un avertissement si cet examen reprend un exercice fourni avec SMAD-X ; rien en entraînement.</summary>
        public static IReadOnlyList<LabIssue> Warnings(LabDefinition lab, string culture) =>
            lab.Exam && Match(lab) is { } match ? [Warning(LabMessage(match, "SMAD-X", culture))] : [];

        /// <summary>Un avertissement si cet examen reprend un exercice fourni avec SMAR-X ; rien en entraînement.</summary>
        public static IReadOnlyList<LabIssue> Warnings(SmarxLab lab, string culture) =>
            lab.Exam && Match(lab) is { } match ? [Warning(LabMessage(match, "SMAR-X", culture))] : [];

        /// <summary>Un avertissement si cet examen reprend un scénario fourni avec SMAG-X ; rien en entraînement.</summary>
        public static IReadOnlyList<LabIssue> Warnings(SmagxLab lab, string culture) =>
            lab.Exam && Match(lab) is { } match ? [Warning(ScenarioMessage(match, culture))] : [];

        private static LabIssue Warning(string message) => new(LabIssueLevel.Warning, message);

        private static string LabMessage(BuiltInMatch match, string app, string culture) => string.Format(T(culture,
            "Cet examen reprend l'exercice fourni « {0} » : l'apprenant l'a en entraînement dans {1}, avec indices et Vérifier. Modifiez le départ ou les objectifs.",
            "This exam repeats the built-in lab \"{0}\": learners have it for practice in {1}, with hints and Check. Change the start or the objectives."),
            match.Name(culture), app);

        private static string ScenarioMessage(BuiltInMatch match, string culture) => string.Format(T(culture,
            "Cet examen reprend le scénario fourni « {0} » : l'élève l'a en entraînement dans SMAG-X, avec indices et Vérifier. Modifiez le départ ou les objectifs.",
            "This exam repeats the built-in scenario \"{0}\": learners have it for practice in SMAG-X, with hints and Check. Change the setup or the objectives."),
            match.Name(culture));

        private static string T(string culture, string fr, string en) => culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr;

        // ─── Empreintes ──────────────────────────────────────────────────────────

        /// <summary>Dates des objets du domaine que l'ouverture d'un exercice décale (voir LabService.PrepareStart).</summary>
        private static readonly HashSet<string> ShiftedDates = ["CreatedDate", "ModifiedDate", "LastLogonTimestamp", "PwdLastSet", "LapsPasswordExpiration"];

        /// <summary>
        /// Empreinte d'un exercice SMAD-X : le document de départ, sans les identifiants internes des objets, et les dates du
        /// domaine comptées depuis la date de référence (les sites ne se décalent pas : leurs dates restent), puis les
        /// vérifications des objectifs, triées.
        /// </summary>
        public static string Fingerprint(LabDefinition lab)
        {
            var options = ADDataService.SerializerOptions;
            var start = JsonSerializer.SerializeToNode(lab.Start, options);
            if (start is JsonObject document)
                foreach (var (name, value) in document.ToList())
                    Normalize(value, name == nameof(ADRootDocument.Domain) ? lab.ReferenceDate.Date : null);
            return Hash("smadx-lab", start?.ToJsonString() ?? "", lab.Objectives.Select(o => Compact(o.Check, options)));
        }

        /// <summary>Empreinte d'un exercice SMAR-X : les serveurs de départ, puis les vérifications des objectifs, triées.</summary>
        public static string Fingerprint(SmarxLab lab)
        {
            var options = SmarxDocument.SerializerOptions;
            return Hash("smarx-lab", Compact(lab.Start, options), lab.Objectives.Select(o => Compact(o.Check, options)));
        }

        /// <summary>
        /// Empreinte d'un scénario SMAG-X : le départ (les commandes jouées avant l'élève) et les rôles (identifiant, identité,
        /// celui qui sert la forge ; pas leur consigne), puis les vérifications des objectifs, triées.
        /// </summary>
        public static string Fingerprint(SmagxLab lab)
        {
            var options = SmagxLabService.Options;
            var setup = string.Join("\n", lab.Setup.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
            var roles = Compact(lab.Roles.Select(r => new { r.Id, r.Name, r.Email, r.Login, r.Serves }).ToList(), options);
            return Hash("smagx-lab", setup + "\n" + roles, lab.Objectives.Select(o => Compact(o.Check, options)));
        }

        private static string Compact<T>(T value, JsonSerializerOptions options) =>
            JsonSerializer.SerializeToNode(value, options)?.ToJsonString() ?? "null";

        private static string Hash(string kind, string start, IEnumerable<string> checks)
        {
            var text = kind + "\n" + start + "\n" + string.Join("\n", checks.Order(StringComparer.Ordinal));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }

        /// <summary>
        /// Retire les identifiants internes (un « Id » qui est un Guid : la session de l'apprenant les change) et, sous le
        /// domaine (reference donnée), remplace chaque date décalée à l'ouverture par son écart à la date de référence.
        /// </summary>
        private static void Normalize(JsonNode? node, DateTime? reference)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (name, value) in o.ToList())
                    {
                        if (name == "Id" && value is JsonValue id && id.TryGetValue<string>(out var text) && Guid.TryParse(text, out _))
                            o.Remove(name);
                        else if (reference is { } r && ShiftedDates.Contains(name) && value is JsonValue d && d.TryGetValue<DateTime>(out var date))
                            o[name] = (date - r).Ticks;
                        else
                            Normalize(value, reference);
                    }
                    break;
                case JsonArray a:
                    foreach (var item in a) Normalize(item, reference);
                    break;
            }
        }
    }
}
