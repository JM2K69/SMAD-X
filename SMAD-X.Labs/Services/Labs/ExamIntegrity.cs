using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Réglages d'examen d'un exercice, vus par le correcteur : ceux de l'exemplaire du formateur, ou ceux de l'exercice
    /// reçu par l'apprenant, scellé dans sa copie.
    /// </summary>
    /// <param name="Exam">Mode examen.</param>
    /// <param name="ExamCheck">« Vérifier » autorisé pendant l'examen.</param>
    /// <param name="IsTrainerCopy">Examen qui contient encore les indices ou le corrigé : l'exemplaire du formateur.</param>
    /// <param name="ChecksExposed">Examen sans « Vérifier » qui contient encore les vérifications des objectifs.</param>
    /// <param name="Tools">Autres réglages à comparer (les outils fermés de SMAD-X) ; null s'il n'y en a pas.</param>
    public readonly record struct ExamSettings(bool Exam, bool ExamCheck, bool IsTrainerCopy, bool ChecksExposed, string? Tools = null);

    /// <summary>
    /// Contrôles d'examen d'une copie, communs aux correcteurs : copie faite hors mode examen, réglages d'examen
    /// modifiés, exemplaire du formateur au lieu du sujet, indices consultés, temps dépassé. Rien n'est bloquant : la
    /// copie est corrigée, les remarques disent au formateur ce qu'il doit regarder.
    /// </summary>
    public static class ExamIntegrity
    {
        /// <param name="trainer">Réglages de l'exemplaire du formateur, qui corrige.</param>
        /// <param name="received">Réglages de l'exercice reçu, dans la copie.</param>
        /// <param name="hintsUsed">Indices consultés, d'après la copie.</param>
        /// <param name="elapsedMinutes">Temps passé, d'après la copie (null si inconnu).</param>
        /// <param name="durationMinutes">Durée prévue par le formateur.</param>
        public static IReadOnlyList<LabIssue> Check(ExamSettings trainer, ExamSettings received, IReadOnlyCollection<string> hintsUsed,
                                                    int? elapsedMinutes, int durationMinutes, string culture)
        {
            var issues = new List<LabIssue>();
            if (!trainer.Exam) return issues;
            void Add(LabIssueLevel level, string fr, string en) =>
                issues.Add(new LabIssue(level, culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr));

            if (!received.Exam)
                Add(LabIssueLevel.Error, "Copie d'examen faite hors mode examen : l'exercice reçu a été modifié pour retrouver la vérification et « Recommencer ».",
                    "Exam copy made outside exam mode: the lab received was changed to get Check and Restart back.");
            else if (received.ExamCheck != trainer.ExamCheck || !string.Equals(received.Tools, trainer.Tools, StringComparison.Ordinal))
                Add(LabIssueLevel.Error, "Les réglages d'examen de l'exercice reçu ne sont pas les vôtres : il a été modifié.",
                    "The exam settings of the lab received are not yours: it was changed.");
            if (received.IsTrainerCopy)
                Add(LabIssueLevel.Error, "Copie faite sur un exercice qui contenait les indices ou le corrigé : l'apprenant a reçu votre exemplaire au lieu du sujet.",
                    "Copy made on a lab that held the hints or the answer key: the learner received your copy instead of the subject.");
            else if (received.ChecksExposed)
                Add(LabIssueLevel.Warning, "Copie faite sur un sujet qui contenait les vérifications des objectifs (exporté par une version plus ancienne de Studio) : l'apprenant pouvait corriger sa copie avant de la rendre.",
                    "Copy made on a subject that contained the objective checks (exported by an older version of Studio): the learner could grade the copy before handing it in.");
            if (hintsUsed.Count > 0)
                Add(LabIssueLevel.Error, $"Indices consultés pendant l'examen : {SafeText.Name(string.Join(", ", hintsUsed))}.",
                    $"Hints viewed during the exam: {SafeText.Name(string.Join(", ", hintsUsed))}.");
            if (elapsedMinutes is { } elapsed && elapsed > durationMinutes)
                Add(LabIssueLevel.Warning, $"Temps dépassé : {elapsed} min pour {durationMinutes} prévues.",
                    $"Time exceeded: {elapsed} min for {durationMinutes} planned.");
            return issues;
        }

        /// <summary>Écart toléré entre l'heure du poste et l'horloge monotone sur une séance, en minutes.</summary>
        public const int ClockTolerance = 2;

        /// <summary>
        /// Remarques tirées de la trace d'examen d'une copie (<see cref="ExamTrail"/>) : autre instance ouverte, examen
        /// ouvert plusieurs fois sur le poste, heure du poste changée, nom changé dans la même session. Rien de bloquant.
        /// </summary>
        /// <param name="trail">Trace scellée dans la copie (null pour une copie plus ancienne).</param>
        /// <param name="sessionId">Session de la copie.</param>
        /// <param name="startedOn">Début de la session, d'après la copie.</param>
        /// <param name="savedAt">Enregistrement de la copie, d'après la copie.</param>
        public static IReadOnlyList<LabIssue> CheckTrail(bool exam, ExamTrail? trail, Guid sessionId, DateTime startedOn, DateTime savedAt, string culture)
        {
            var issues = new List<LabIssue>();
            if (!exam) return issues;
            var en = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            void Add(LabIssueLevel level, string fr, string english) => issues.Add(new LabIssue(level, en ? english : fr));
            string At(DateTime at) => en ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : at.ToString("H' h 'mm", CultureInfo.InvariantCulture);

            if (savedAt.Date < startedOn.Date)
                Add(LabIssueLevel.Warning, "Copie enregistrée avant le début de sa session : l'heure du poste a été reculée.",
                    "Copy saved before its session started: the computer's clock was set back.");
            if (trail is null) return issues;

            foreach (var seen in trail.OtherInstances.Where(s => s != null))
            {
                var tool = SafeText.Name(seen.Tool);
                Add(LabIssueLevel.Warning, $"Une autre fenêtre {tool} était ouverte pendant l'examen (vue à {At(seen.At)}) : l'apprenant pouvait s'en servir pour s'aider.",
                    $"Another {tool} window was open during the exam (seen at {At(seen.At)}): the learner could use it for help.");
            }

            var openings = trail.Openings.Where(o => o != null).OrderBy(o => o.OpenedAt).ToList();
            var others = openings.Where(o => o.SessionId != sessionId).Select(o => o.SessionId).Distinct().Count();
            if (others > 0)
                Add(LabIssueLevel.Warning,
                    $"Examen ouvert {openings.Count} fois sur ce poste, la première à {At(openings[0].OpenedAt)} le {openings[0].OpenedAt.ToString("dd'/'MM", CultureInfo.InvariantCulture)}, dont {others} autre(s) session(s) : sujet lu puis recommencé, ou poste partagé.",
                    $"Exam opened {openings.Count} times on this computer, first at {At(openings[0].OpenedAt)} on {openings[0].OpenedAt.ToString("MM'/'dd", CultureInfo.InvariantCulture)}, including {others} other session(s): subject read then restarted, or a shared computer.");

            foreach (var sitting in trail.Sittings.Where(s => s != null))
            {
                var wall = (sitting.SavedAt - sitting.OpenedAt).TotalMinutes;
                if (wall < 0)
                    Add(LabIssueLevel.Warning, $"Séance ouverte à {At(sitting.OpenedAt)} et enregistrée avant : l'heure du poste a été reculée.",
                        $"Sitting opened at {At(sitting.OpenedAt)} and saved before that: the computer's clock was set back.");
                else if (Math.Abs(wall - sitting.MonotonicMinutes) > ClockTolerance + 1)
                    Add(LabIssueLevel.Warning,
                        $"L'heure du poste a changé pendant la séance de {At(sitting.OpenedAt)} : {Math.Round(wall)} min à l'heure du poste, {sitting.MonotonicMinutes} min mesurées.",
                        $"The computer's clock changed during the sitting of {At(sitting.OpenedAt)}: {Math.Round(wall)} min by the computer's clock, {sitting.MonotonicMinutes} min measured.");
            }

            var names = trail.Names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(SafeText.Name).ToList();
            if (names.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() > 1)
                Add(LabIssueLevel.Error, $"Nom changé dans la même session : {string.Join(", puis ", names)}. La copie est peut-être passée d'un apprenant à l'autre.",
                    $"Name changed in the same session: {string.Join(", then ", names)}. The copy may have passed from one learner to another.");
            foreach (var recovered in trail.Sittings.Where(s => s?.RecoveredFrom != null).Select(s => SafeText.Name(s.RecoveredFrom!)).Distinct())
                Add(LabIssueLevel.Warning, $"Copie reprise d'une copie de secours au nom de {recovered} : le poste s'était arrêté sans enregistrer.",
                    $"Copy resumed from a recovery copy in the name of {recovered}: the computer had stopped without saving.");
            return issues;
        }
    }
}
