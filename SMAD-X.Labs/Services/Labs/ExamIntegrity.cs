using System;
using System.Collections.Generic;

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
    }
}
