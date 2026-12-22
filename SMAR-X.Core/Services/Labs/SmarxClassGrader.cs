using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMARX.Models;

namespace SMARX.Services.Labs
{
    /// <summary>Une copie SMAR-X corrigée : la copie (null si illisible), son résultat et les remarques pour le formateur.</summary>
    public sealed record SmarxGradedSubmission(string Path, SmarxSubmission? Submission, SmarxLabResult? Result, IReadOnlyList<LabIssue> Issues)
    {
        /// <summary>Notes du formateur sur cette copie (points donnés à la main, appréciation), s'il y en a.</summary>
        public SubmissionMarks? Marks { get; init; }

        /// <summary>Notes à la main trouvées à côté de la copie sans signature valide : elles ne comptent pas, le formateur peut les signer.</summary>
        public SubmissionMarks? UnsignedMarks { get; init; }

        public string Student => SafeText.Name(Submission?.Student is { Length: > 0 } s ? s : System.IO.Path.GetFileName(Path));
        public string StudentId => SafeText.Name(Submission?.StudentId ?? "");
        public bool Graded => Result != null;
        public double Points => Result?.Score ?? 0;
        public int HintsUsed => Submission?.HintsUsed.Count ?? 0;
        /// <summary>Réponses écrites à noter à la main (sans corrigé).</summary>
        public int ToReview => Result?.Questions.Count(q => q.NeedsReview) ?? 0;
        public double Scaled(int scale) => Result is { MaxPoints: > 0 } r ? Math.Round(scale * r.Score / r.MaxPoints, 2) : 0;
    }

    /// <summary>
    /// Correction des copies SMAR-X d'une classe avec l'exemplaire du formateur (le corrigé des questions compris), pour
    /// Studio et sa ligne de commande : la note de chacun, les remarques (sceau rompu ou absent, autre exercice, même
    /// session de travail qu'une autre copie, serveurs venus d'une autre session, contrôles d'examen, notes à la main non
    /// signées, réponses à noter à la main), et les exports CSV, Moodle et Markdown. Une copie illisible ou piégée donne
    /// sa ligne, sans arrêter les autres.
    /// </summary>
    public static class SmarxClassGrader
    {
        public const int DefaultScale = 20;

        /// <param name="marksKey">Clé des notes du formateur (<see cref="MarksKey.ForLab"/>) ; null : les notes à la main ne sont pas lues.</param>
        public static IReadOnlyList<SmarxGradedSubmission> GradeAll(SmarxLab lab, IEnumerable<string> paths, string culture, MarksKey? marksKey = null)
        {
            var copies = paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path =>
            {
                try { return (path, Submission: (SmarxSubmission?)SmarxLabService.ParseSubmission(StrictJson.ReadFile(path, culture)), Error: (string?)null); }
                catch (Exception ex) when (!StrictJson.IsFatal(ex)) { return (path, Submission: null, Error: ex.Message); }
            }).ToList();

            var rows = copies.Select(copy =>
            {
                try { return Grade(lab, copy.path, copy.Submission, copy.Error, copies, culture, marksKey); }
                catch (Exception ex) when (!StrictJson.IsFatal(ex))
                {
                    // Une copie qui fait échouer la correction ne bloque pas le reste de la classe
                    ErrorReporter.Log("Correction des copies SMAR-X", ex);
                    var file = SafeText.Name(System.IO.Path.GetFileName(copy.path));
                    return new SmarxGradedSubmission(copy.path, null, null,
                        [new LabIssue(LabIssueLevel.Error, T(culture, $"Copie illisible : {file} : {ex.Message}", $"Unreadable copy: {file}: {ex.Message}"))]);
                }
            }).ToList();

            // Un identifiant (celui de l'ENT) porté par des copies à des noms différents : la note irait au mauvais apprenant
            var sameLab = rows.Where(r => r.Submission != null && string.Equals(r.Submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            var extra = sameLab.ToDictionary(r => r, _ => new List<LabIssue>());
            foreach (var (row, issue) in StudentIds.SharedIssues(sameLab, r => r.Submission!.StudentId, r => r.Submission!.Student, culture))
                extra[row].Add(issue);

            // Des serveurs venus d'une autre session : de qui ? Leurs SID ou leur identifiant de machine se dérivent de sa session.
            foreach (var row in sameLab.Where(r => r.Submission!.SessionId != Guid.Empty))
            {
                var work = row.Submission!.Work;
                if (!SmarxWorkSession.Marks(work, row.Submission.SessionId).Any(m => m.Mark == SessionMark.Foreign)) continue;
                var owners = sameLab.Where(o => o != row && o.Submission!.SessionId != Guid.Empty && o.Submission.SessionId != row.Submission.SessionId
                                                && SmarxWorkSession.Marks(work, o.Submission.SessionId).Any(m => m.Mark == SessionMark.Own))
                    .Select(o => o.Student).Distinct().ToList();
                if (owners.Count > 0)
                    extra[row].Add(new(LabIssueLevel.Error, T(culture, $"Ses serveurs viennent de la session de {string.Join(", ", owners)}.",
                                                                       $"Its servers come from {string.Join(", ", owners)}'s session.")));
            }
            return rows.Select(r => extra.TryGetValue(r, out var more) && more.Count > 0 ? r with { Issues = [.. r.Issues, .. more] } : r).ToList();
        }

        private static SmarxGradedSubmission Grade(SmarxLab lab, string path, SmarxSubmission? submission, string? error,
                                                   IReadOnlyList<(string path, SmarxSubmission? Submission, string? Error)> copies, string culture, MarksKey? marksKey)
        {
            var issues = new List<LabIssue>();
            // Le sujet distribué n'a pas les vérifications : seul l'exemplaire du formateur corrige
            if (lab.ChecksWithheld)
            {
                issues.Add(new(LabIssueLevel.Error, T(culture,
                    "Vous corrigez avec le sujet distribué aux apprenants : il n'a pas les vérifications des objectifs. Ouvrez votre exemplaire de l'exercice, dans le dossier 1-formateur.",
                    "You are grading with the subject handed out to learners: it has no objective checks. Open your copy of the lab, in the 1-trainer folder.")));
                return new SmarxGradedSubmission(path, submission, null, issues);
            }
            if (submission == null)
            {
                var file = SafeText.Name(System.IO.Path.GetFileName(path));
                issues.Add(new(LabIssueLevel.Error, T(culture, $"Copie illisible : {file} : {error}", $"Unreadable copy: {file}: {error}")));
                return new SmarxGradedSubmission(path, null, null, issues);
            }
            if (submission.SealCheck == SubmissionSeal.Broken)
                issues.Add(new(LabIssueLevel.Error, T(culture, "Copie modifiée après son enregistrement (sceau rompu).", "Copy edited after it was saved (broken seal).")));
            else if (submission.SealCheck == SubmissionSeal.Missing)
                issues.Add(new(LabIssueLevel.Warning, T(culture, "Copie sans sceau.", "Copy without a seal.")));
            if (!string.Equals(submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase))
                issues.Add(new(LabIssueLevel.Error, T(culture, $"Copie d'un autre exercice ({SafeText.Name(submission.LabId)}).", $"Copy of another lab ({SafeText.Name(submission.LabId)}).")));
            // Examen : copie faite hors mode examen, réglages modifiés, exemplaire au lieu du sujet, indices, temps, et la
            // trace d'examen (autres fenêtres, ouvertures sur le poste, heure changée, nom changé)
            issues.AddRange(ExamIntegrity.CheckTrail(lab.Exam, submission.Trail, submission.SessionId, submission.StartedOn, submission.SavedAt, culture));
            issues.AddRange(ExamIntegrity.Check(Settings(lab), Settings(submission.Lab), submission.HintsUsed, submission.ElapsedMinutes, lab.DurationMinutes, culture));
            var twins = copies.Where(c => c.Submission != null && c.Submission != submission && c.Submission.SessionId == submission.SessionId)
                .Select(c => SafeText.Name(c.Submission!.Student)).ToList();
            if (twins.Count > 0)
                issues.Add(new(LabIssueLevel.Error, T(culture, $"Même session de travail que la copie de {string.Join(", ", twins)} : l'une est la copie de l'autre.",
                                                               $"Same work session as the copy of {string.Join(", ", twins)}: one is a copy of the other.")));
            issues.AddRange(SessionIssues(submission, culture));
            var result = SmarxLabGrader.Grade(lab, submission.Work, submission.Answers, culture);
            // Les points donnés à la main, signés par le formateur, tant que la réponse notée est celle de la copie
            var read = marksKey != null ? SmarxMarksService.Load(path, submission, marksKey) : default;
            var marks = read.Marks;
            if (read.Unsigned != null)
                issues.Add(new(LabIssueLevel.Warning, T(culture,
                    "Notes à la main non signées par votre Studio : elles ne comptent pas. Si c'est vous qui les avez saisies, signez-les ; sinon, elles ont été posées à côté de la copie.",
                    "Hand grades not signed by your Studio: they do not count. If you entered them, sign them; otherwise, they were placed next to the copy.")));
            if (marks != null)
                result = result with
                {
                    Questions = result.Questions.Select(q =>
                    {
                        if (!marks.Questions.TryGetValue(q.Question.Id, out var mark)) return q;
                        if (mark.Answer == (q.Answer?.Signature() ?? string.Empty)) return LabQuestionGrader.Marked(q, mark.Points);
                        issues.Add(new(LabIssueLevel.Warning, T(culture, $"La réponse à {q.Question.Id} a changé depuis votre note : à noter de nouveau.",
                                                                         $"The answer to {q.Question.Id} changed since you graded it: grade it again.")));
                        return q;
                    }).ToList()
                };
            // Entraînement : le réglage des vérifications des questions, et pas plus de vérifications qu'il n'en permet
            if (!lab.Exam && lab.Questions.Count > 0)
            {
                if (submission.Lab.QuestionCheckLimit != lab.QuestionCheckLimit)
                    issues.Add(new(LabIssueLevel.Warning, T(culture, "Le nombre de vérifications du QCM de l'exercice reçu n'est pas le vôtre : il a été modifié.",
                                                                     "The number of question checks in the lab received is not yours: it was changed.")));
                if (lab.QuestionCheckLimit is { } limit && submission.QuestionChecksUsed > limit)
                    issues.Add(new(LabIssueLevel.Error, T(culture, $"QCM vérifié {submission.QuestionChecksUsed} fois pour {limit} permises.",
                                                                   $"Questions checked {submission.QuestionChecksUsed} times, {limit} allowed.")));
            }
            var toReview = result.Questions.Count(q => q.NeedsReview);
            if (toReview > 0)
                issues.Add(new(LabIssueLevel.Warning, T(culture, $"{toReview} réponse(s) à noter à la main.", $"{toReview} answer(s) to grade by hand.")));
            return new SmarxGradedSubmission(path, submission, result, issues) { Marks = marks, UnsignedMarks = read.Unsigned };
        }

        /// <summary>
        /// Le contrôle de session : les SID des serveurs Windows et l'identifiant de machine des serveurs Linux sont dérivés
        /// de la session à l'ouverture de l'exercice (<see cref="SmarxWorkSession"/>). Une copie d'une version antérieure,
        /// sans marque, ne donne qu'un avertissement.
        /// </summary>
        private static IEnumerable<LabIssue> SessionIssues(SmarxSubmission submission, string culture)
        {
            if (submission.SessionId == Guid.Empty)
            {
                yield return new(LabIssueLevel.Warning, T(culture, "Copie sans session de travail : impossible de vérifier que les serveurs sont ceux de l'apprenant.",
                                                                   "Copy without a work session: the servers cannot be checked as the learner's own."));
                yield break;
            }
            var marks = SmarxWorkSession.Marks(submission.Work, submission.SessionId);
            if (marks.Count == 0) yield break;
            if (marks.All(m => m.Mark == SessionMark.Missing))
            {
                yield return new(LabIssueLevel.Warning, T(culture,
                    "Serveurs sans marque de session (copie d'une version de SMAR-X antérieure à ce contrôle) : impossible de vérifier qu'ils sont ceux de l'apprenant.",
                    "Servers without a session mark (copy from a SMAR-X version older than this check): they cannot be checked as the learner's own."));
                yield break;
            }
            string Names(Func<SessionMark, bool> which) =>
                string.Join(", ", marks.Where(m => which(m.Mark)).Select(m => SafeText.Name(m.Server)));
            if (marks.Any(m => m.Mark is SessionMark.Missing or SessionMark.Partial))
                yield return new(LabIssueLevel.Error, T(culture,
                    $"Marque de session retirée sur {Names(m => m is SessionMark.Missing or SessionMark.Partial)} : un SID ou l'identifiant de machine manque, alors que SMAR-X les écrit tous, la copie a été retouchée.",
                    $"Session mark removed on {Names(m => m is SessionMark.Missing or SessionMark.Partial)}: a SID or the machine ID is missing, while SMAR-X writes them all, the copy was edited."));
            if (marks.Any(m => m.Mark == SessionMark.Foreign))
                yield return new(LabIssueLevel.Error, T(culture,
                    $"Serveur(s) {Names(m => m == SessionMark.Foreign)} venu(s) d'une autre session : leurs SID ou leur identifiant de machine ne sont pas ceux de cette copie, c'est sans doute le travail d'un autre.",
                    $"Server(s) {Names(m => m == SessionMark.Foreign)} from another session: their SIDs or machine ID are not this copy's, it is probably someone else's work."));
        }

        /// <summary>Réglages d'examen d'un exercice SMAR-X, pour le contrôle commun.</summary>
        private static ExamSettings Settings(SmarxLab lab) => new(lab.Exam, lab.ExamCheck, lab.IsTrainerCopy, lab.ChecksExposed, lab.ExamCommands ? "commands" : null);

        /// <summary>
        /// Compte rendu individuel, à remettre à l'apprenant : sa note, chaque objectif avec son explication, ses réponses
        /// et l'appréciation du formateur. Sans le corrigé des questions ni les remarques sur la copie (réservées au formateur).
        /// </summary>
        public static string StudentReport(SmarxLab lab, SmarxGradedSubmission row, string culture, int scale = DefaultScale)
        {
            var numbers = Numbers(culture);
            string Cell(string text) => SafeText.Markdown(text).Replace("\n", " ");
            var sb = new StringBuilder();
            sb.Append($"# {Cell(lab.Title.Resolve(culture))}\n\n");
            sb.Append($"- **{T(culture, "Apprenant", "Learner")}** : {Cell(row.Student)}{(row.StudentId.Length > 0 ? $" ({Cell(row.StudentId)})" : "")}\n");
            if (row.Submission is { } s)
                sb.Append($"- **{T(culture, "Copie enregistrée le", "Copy saved on")}** : {s.SavedAt.ToString("g", numbers)}\n");
            // Examen : le code de remise, celui que l'apprenant a recopié sur la feuille d'émargement
            if (lab.Exam && HandInCode.From(row.Submission?.Seal) is { } code)
                sb.Append($"- **{T(culture, "Code de remise", "Hand-in code")}** : {code}\n");
            if (row.Result is not { } result)
            {
                sb.Append('\n').Append(T(culture, "Cette copie n'a pas pu être corrigée : voyez-le avec votre formateur.", "This copy could not be graded: see your trainer.")).Append("\n\n");
                return sb.ToString();
            }
            sb.Append($"- **{T(culture, "Note", "Grade")}** : {Format(result.Score, numbers)} / {result.MaxPoints}{(result.MaxPoints > 0 ? T(culture, $", soit {Format(row.Scaled(scale), numbers)} / {scale}", $", that is {Format(row.Scaled(scale), numbers)} / {scale}") : "")}\n");
            if (row.ToReview > 0)
                sb.Append($"- **{T(culture, "Note provisoire", "Provisional grade")}** : {T(culture, $"{row.ToReview} réponse(s) reste(nt) à noter par le formateur.", $"{row.ToReview} answer(s) still to be graded by the trainer.")}\n");
            if (row.HintsUsed > 0 && !lab.Exam)
                sb.Append($"- **{T(culture, "Indices consultés", "Hints viewed")}** : {row.HintsUsed}\n");
            if (row.Submission is { QuestionChecksUsed: > 0 and var used } && !lab.Exam)
                sb.Append($"- **{T(culture, "Vérifications du QCM", "Question checks")}** : {used}{(lab.QuestionCheckLimit is { } most ? $" / {most}" : "")}\n");
            sb.Append('\n');

            sb.Append($"## {T(culture, "Objectifs", "Objectives")}\n\n");
            sb.Append($"| | {T(culture, "Objectif", "Objective")} | {T(culture, "Points", "Points")} | {T(culture, "Commentaire", "Comment")} |\n");
            sb.Append("|---|---|---|---|\n");
            foreach (var o in result.Objectives.Where(o => !o.Objective.Guard || !o.Passed))
            {
                var mark = o.Passed ? "✔" : o.EarnedPoints > 0 ? "◐" : "✘";
                var points = o.Objective.Guard ? T(culture, "garde", "guard") : $"{Format(o.EarnedPoints, numbers)} / {o.Objective.Points}";
                sb.Append($"| {mark} | {Cell(o.Objective.Title.Resolve(culture))} | {points} | {Cell(o.Feedback)} |\n");
            }
            sb.Append('\n');

            if (result.Questions.Count > 0)
            {
                sb.Append($"## {T(culture, "Questions", "Questions")}\n\n");
                sb.Append($"| | {T(culture, "Question", "Question")} | {T(culture, "Votre réponse", "Your answer")} | {T(culture, "Points", "Points")} |\n");
                sb.Append("|---|---|---|---|\n");
                foreach (var q in result.Questions)
                {
                    var mark = q.NeedsReview ? "?" : q.Passed ? "✔" : q.EarnedPoints > 0 ? "◐" : "✘";
                    var points = q.NeedsReview ? T(culture, "à noter", "to grade") : $"{Format(q.EarnedPoints, numbers)} / {q.Question.Points}";
                    sb.Append($"| {mark} | {Cell(q.Question.Title.Resolve(culture))} | {Cell(LabQuestionGrader.AnswerText(q.Question, q.Answer, culture))} | {points} |\n");
                }
                sb.Append('\n');
            }

            if (!string.IsNullOrWhiteSpace(row.Marks?.Comment))
            {
                // L'espace avant les deux-points devient insécable : le moteur PDF lirait « mot : mot » comme un tableau
                sb.Append($"## {T(culture, "Appréciation du formateur", "Trainer's comment")}\n\n");
                sb.Append(SafeText.Markdown(row.Marks!.Comment!.Trim()).Replace(" :", " :")).Append("\n\n");
            }
            return sb.ToString();
        }

        /// <summary>Nom proposé pour le compte rendu d'une copie : « id_Prénom Nom.pdf », sans caractère interdit.</summary>
        public static string StudentReportFileName(SmarxLab lab, SmarxGradedSubmission row, string extension)
        {
            var name = row.Student;
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return $"{LabIds.ForFileName(lab.Id)}_{name}{extension}";
        }

        /// <summary>Réussite de la classe sur un objectif ou une question : combien de copies corrigées l'atteignent.</summary>
        public static (int Met, int Graded) Success(IReadOnlyList<SmarxGradedSubmission> rows, string id)
        {
            var graded = rows.Where(r => r.Result != null).ToList();
            var met = graded.Count(r => r.Result!.Objectives.Any(o => o.Objective.Id == id && o.Passed)
                                        || r.Result.Questions.Any(q => q.Question.Id == id && q.Passed));
            return (met, graded.Count);
        }

        /// <summary>Copie à regarder : non corrigée, ou avec une remarque grave.</summary>
        public static bool NeedsAttention(SmarxGradedSubmission row) => !row.Graded || row.Issues.Any(i => i.Level == LabIssueLevel.Error);

        public static double? Average(IReadOnlyList<SmarxGradedSubmission> rows) =>
            rows.Any(r => r.Graded) ? rows.Where(r => r.Graded).Average(r => r.Points) : null;

        public static double? Median(IReadOnlyList<SmarxGradedSubmission> rows)
        {
            var points = rows.Where(r => r.Graded).Select(r => r.Points).Order().ToList();
            if (points.Count == 0) return null;
            var middle = points.Count / 2;
            return points.Count % 2 == 1 ? points[middle] : (points[middle - 1] + points[middle]) / 2;
        }

        /// <summary>« ++-~ +? » : un signe par objectif, puis par question (+ atteint, ~ en partie, - non atteint, ? à noter).</summary>
        public static string Marks(SmarxGradedSubmission row) => row.Result is not { } result ? ""
            : string.Concat(result.Objectives.Select(o => o.Passed ? "+" : o.EarnedPoints > 0 ? "~" : "-"))
              + (result.Questions.Count > 0 ? " " + string.Concat(result.Questions.Select(q => q.NeedsReview ? "?" : q.Passed ? "+" : q.EarnedPoints > 0 ? "~" : "-")) : "");

        /// <summary>Les notes de la classe, une copie par ligne : point-virgule en français, virgule en anglais.</summary>
        public static string Csv(SmarxLab lab, IReadOnlyList<SmarxGradedSubmission> rows, string culture, int scale = DefaultScale)
        {
            var separator = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "," : ";";
            var numbers = Numbers(culture);
            string Cell(string value) => SafeText.CsvCell(value, separator);
            var sb = new StringBuilder();
            var header = new List<string>
            {
                T(culture, "Apprenant", "Learner"), T(culture, "Identifiant", "ID"), T(culture, "Fichier", "File"), T(culture, "Enregistrée le", "Saved at"),
                T(culture, "Points", "Points"), T(culture, "Sur", "Out of"), T(culture, $"Note sur {scale}", $"Grade out of {scale}"),
                T(culture, "Pourcentage", "Percentage"), T(culture, "Indices", "Hints"), T(culture, "Temps (min)", "Time (min)"), T(culture, "À noter", "To grade")
            };
            header.AddRange(lab.Objectives.Select(o => o.Id));
            header.AddRange(lab.Questions.Select(q => q.Id));
            header.Add(T(culture, "Remarques", "Remarks"));
            sb.AppendLine(string.Join(separator, header.Select(Cell)));
            foreach (var r in rows)
            {
                var cells = new List<string>
                {
                    r.Student, r.StudentId, SafeText.Name(System.IO.Path.GetFileName(r.Path)),
                    r.Submission?.SavedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                    r.Graded ? Format(r.Points, numbers) : "", lab.MaxPoints.ToString(numbers), r.Graded ? Format(r.Scaled(scale), numbers) : "",
                    r.Graded && lab.MaxPoints > 0 ? (100.0 * r.Points / lab.MaxPoints).ToString("0.#", numbers) : "", r.HintsUsed.ToString(numbers),
                    r.Submission?.ElapsedMinutes?.ToString(numbers) ?? "", r.Graded ? r.ToReview.ToString(numbers) : ""
                };
                cells.AddRange(lab.Objectives.Select(o => r.Result?.Objectives.FirstOrDefault(x => x.Objective.Id == o.Id) is { } x ? Format(x.EarnedPoints, numbers) : ""));
                cells.AddRange(lab.Questions.Select(q => r.Result?.Questions.FirstOrDefault(x => x.Question.Id == q.Id) is { } x
                    ? x.NeedsReview ? T(culture, "à noter", "to grade") : Format(x.EarnedPoints, numbers) : ""));
                cells.Add(string.Join(" ", r.Issues.Select(i => i.Message)));
                sb.AppendLine(string.Join(separator, cells.Select(Cell)));
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>Notes pour l'import de Moodle : virgule, point décimal, l'identifiant, l'apprenant et la note sur le barème.</summary>
        public static string MoodleCsv(SmarxLab lab, IReadOnlyList<SmarxGradedSubmission> rows, string culture, int scale = DefaultScale)
        {
            string Cell(string value) => SafeText.CsvCell(value, ",");
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", new[] { T(culture, "Identifiant", "ID"), T(culture, "Apprenant", "Learner"), lab.Id }.Select(Cell)));
            // Un identifiant partagé sous plusieurs noms reste à trancher : il n'est pas exporté
            foreach (var r in StudentIds.ForMoodle(rows.Where(r => r.Graded), r => r.StudentId, r => r.Student, r => r.Submission?.SavedAt ?? DateTime.MinValue))
                sb.AppendLine(string.Join(",", new[] { r.StudentId, r.Student, Format(r.Scaled(scale), CultureInfo.InvariantCulture) }.Select(Cell)));
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>Bilan Markdown de la classe : résumé, notes de chacun et réussite par objectif et par question.</summary>
        public static string ClassReport(SmarxLab lab, IReadOnlyList<SmarxGradedSubmission> rows, string culture)
        {
            var numbers = Numbers(culture);
            string N(double value) => value.ToString("0.#", numbers);
            string Cell(string text) => SafeText.Markdown(text);
            var graded = rows.Where(r => r.Graded).ToList();
            var sb = new StringBuilder();
            sb.AppendLine($"# {Cell(lab.Title.Resolve(culture))}{T(culture, " (bilan de la classe)", " (class results)")}").AppendLine();
            sb.AppendLine($"- **{T(culture, "Exercice", "Lab")}** : `{lab.Id}`{(lab.Exam ? T(culture, " (mode examen)", " (exam mode)") : "")}");
            sb.AppendLine($"- **{T(culture, "Corrigé avec", "Graded with")}** : SMAR-X {SmarxLabService.EngineVersion}");
            sb.AppendLine($"- **{T(culture, "Copies corrigées", "Graded submissions")}** : {graded.Count} / {rows.Count}");
            if (Average(rows) is { } average && Median(rows) is { } median)
                sb.AppendLine($"- **{T(culture, "Moyenne", "Average")}** : {N(average)} / {lab.MaxPoints}, **{T(culture, "médiane", "median")}** : {N(median)}");
            sb.AppendLine();
            sb.AppendLine($"## {T(culture, "Notes", "Grades")}").AppendLine();
            sb.AppendLine($"| {T(culture, "Apprenant", "Learner")} | {T(culture, "Note", "Grade")} | {T(culture, "Indices", "Hints")} | {T(culture, "Remarques", "Remarks")} |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var r in rows.OrderBy(r => r.Student, StringComparer.CurrentCulture))
                sb.AppendLine($"| {Cell(r.Student)} | {(r.Graded ? $"{Format(r.Points, numbers)} / {lab.MaxPoints}" : "—")} | {r.HintsUsed} | {Cell(string.Join(" ", r.Issues.Select(i => i.Message)))} |");
            sb.AppendLine();
            sb.AppendLine($"## {T(culture, "Réussite par objectif et par question", "Success per objective and question")}").AppendLine();
            sb.AppendLine($"| | {T(culture, "Intitulé", "Title")} | {T(culture, "Réussite", "Success")} |");
            sb.AppendLine("|---|---|---|");
            foreach (var o in lab.Objectives)
            {
                var met = graded.Count(r => r.Result!.Objectives.Any(x => x.Objective.Id == o.Id && x.Passed));
                sb.AppendLine($"| {o.Id} | {Cell(o.Title.Resolve(culture))}{(o.Guard ? T(culture, " (garde)", " (guard)") : "")} | {met} / {graded.Count} |");
            }
            foreach (var q in lab.Questions)
            {
                var met = graded.Count(r => r.Result!.Questions.Any(x => x.Question.Id == q.Id && x.Passed));
                sb.AppendLine($"| {q.Id} | {Cell(q.Title.Resolve(culture))} | {met} / {graded.Count} |");
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }

        public static string Format(double points, CultureInfo numbers) => points.ToString("0.##", numbers);

        private static CultureInfo Numbers(string culture) => CultureInfo.GetCultureInfo(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "fr-FR");

        private static string T(string culture, string fr, string en) => culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr;
    }
}
