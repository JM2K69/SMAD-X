using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SMADX.Models;
using static SMADX.Services.Labs.LabAuthoring;

namespace SMADX.Services.Labs
{
    /// <summary>Une copie corrigée : la note, ou pourquoi elle n'a pas pu être corrigée.</summary>
    public sealed record GradedSubmission(string Path, LabSubmission? Submission, LabResult? Result, IReadOnlyList<LabIssue> Issues)
    {
        /// <summary>Notes du formateur sur cette copie (points donnés à la main, appréciation), s'il y en a.</summary>
        public SubmissionMarks? Marks { get; init; }

        /// <summary>Notes à la main trouvées à côté de la copie sans signature valide : elles ne comptent pas, le formateur peut les signer.</summary>
        public SubmissionMarks? UnsignedMarks { get; init; }

        /// <summary>Nom affiché : celui de la copie, ou son fichier ; sur une ligne, sans caractère de contrôle.</summary>
        public string Student => SafeText.Name(Submission?.Student is { Length: > 0 } s && SafeText.Name(s).Length > 0 ? s : System.IO.Path.GetFileName(Path));
        public string StudentId => SafeText.Name(Submission?.StudentId ?? string.Empty);
        public bool Graded => Result != null;
        public double Points => Result?.Points ?? 0;
        public int HintsUsed => Submission?.HintsUsed.Count ?? 0;
        /// <summary>Vérifications du QCM faites par l'apprenant (entraînement).</summary>
        public int QuestionChecksUsed => Submission?.QuestionChecksUsed ?? 0;
        public int? ElapsedMinutes => Submission?.ElapsedMinutes;
        public bool Passed(LabObjective objective) => Result?.Objectives.FirstOrDefault(o => o.Objective == objective)?.Passed ?? false;
        public bool Passed(LabQuestion question) => Result?.Questions.FirstOrDefault(q => q.Question == question)?.Passed ?? false;
        public double Earned(LabObjective objective) => Result?.Objectives.FirstOrDefault(o => o.Objective == objective)?.EarnedPoints ?? 0;
        public LabQuestionResult? Question(LabQuestion question) => Result?.Questions.FirstOrDefault(q => q.Question == question);

        /// <summary>Questions que le formateur doit encore noter : la note n'est pas définitive.</summary>
        public int ToReview => Result?.Questions.Count(q => q.NeedsReview) ?? 0;

        /// <summary>Note ramenée à un barème (sur 20…), arrondie au centième.</summary>
        public double Scaled(int scale) => Result is { MaxPoints: > 0 } r ? Math.Round(scale * r.Points / r.MaxPoints, 2) : 0;
    }

    /// <summary>
    /// Correction des copies d'une classe avec l'exemplaire de l'exercice du formateur : le domaine de départ
    /// est repréparé à la date où l'apprenant a commencé et la vérification se fait à la date de sa copie,
    /// comme l'aurait fait SMAD-X. Le score que l'apprenant a pu voir n'est jamais repris. Les questions sont
    /// corrigées avec le corrigé de l'exemplaire du formateur, puis avec les points qu'il a donnés à la main
    /// (<see cref="SubmissionMarks"/>).
    /// <para>
    /// Chaque copie est aussi contrôlée : son sceau (modifiée hors de SMAD-X ?), sa session (le domaine
    /// porte-t-il les identifiants de la session de la copie ?) et, sur la classe, les copies qui partagent
    /// une session ou dont le domaine vient de la session d'un autre. Ces contrôles repèrent une copie
    /// recopiée, renommée ou retouchée ; le format étant public, ils n'arrêtent pas un faussaire déterminé.
    /// </para>
    /// </summary>
    public static class SubmissionGrader
    {
        /// <summary>Réglages d'examen d'un exercice SMAD-X, pour le contrôle commun (les outils fermés en plus).</summary>
        private static ExamSettings Settings(LabDefinition lab) =>
            new(lab.Exam, lab.ExamCheck, lab.IsTrainerCopy, lab.ChecksExposed, lab.ExamClosedTools.ToString());

        /// <summary>Barème par défaut des notes exportées.</summary>
        public const int DefaultScale = 20;

        /// <param name="marksKey">Clé des notes du formateur (<see cref="MarksKey.ForLab"/>) ; null : les notes à la main ne sont pas lues.</param>
        public static GradedSubmission Grade(LabDefinition lab, string path, string culture, MarksKey? marksKey = null)
        {
            LabSubmission submission;
            try { submission = new LabSubmissionService().LoadFile(path); }
            catch (Exception ex) when (ex is LabFormatException or IOException or UnauthorizedAccessException)
            {
                return new GradedSubmission(path, null, null, [new LabIssue(LabIssueLevel.Error, ex.Message)]);
            }
            var marks = marksKey != null ? SubmissionMarksService.Load(path, submission, marksKey) : default;
            var row = Grade(lab, submission, path, culture, marks.Marks);
            return marks.Unsigned == null ? row : row with
            {
                UnsignedMarks = marks.Unsigned,
                Issues = [.. row.Issues, new LabIssue(LabIssueLevel.Warning, UnsignedMarksMessage(culture))]
            };
        }

        /// <summary>Remarque d'une copie dont les notes à la main ne sont pas signées par la clé du formateur.</summary>
        public static string UnsignedMarksMessage(string culture) =>
            T(culture, "Notes à la main non signées par votre Studio : elles ne comptent pas. Si c'est vous qui les avez saisies, signez-les ; sinon, elles ont été posées à côté de la copie.",
                       "Hand grades not signed by your Studio: they do not count. If you entered them, sign them; otherwise, they were placed next to the submission.");

        /// <summary>Une copie qui fait échouer la correction donne une ligne « copie illisible », sans arrêter celle des autres.</summary>
        private static GradedSubmission GradeIsolated(LabDefinition lab, string path, string culture, MarksKey? marksKey)
        {
            try { return Grade(lab, path, culture, marksKey); }
            catch (Exception ex) when (!StrictJson.IsFatal(ex))
            {
                ErrorReporter.Log("Correction des copies", ex);
                var file = SafeText.Name(System.IO.Path.GetFileName(path));
                return new GradedSubmission(path, null, null,
                    [new LabIssue(LabIssueLevel.Error, T(culture, $"Copie illisible : {file} : {ex.Message}", $"Unreadable submission: {file}: {ex.Message}"))]);
            }
        }

        public static GradedSubmission Grade(LabDefinition lab, LabSubmission submission, string path, string culture, SubmissionMarks? marks = null)
        {
            var issues = new List<LabIssue>();
            void Add(LabIssueLevel level, string fr, string en) => issues.Add(new LabIssue(level, T(culture, fr, en)));

            // Le sujet distribué n'a pas les vérifications : seul l'exemplaire du formateur corrige
            if (lab.ChecksWithheld)
            {
                Add(LabIssueLevel.Error, "Vous corrigez avec le sujet distribué aux apprenants : il n'a pas les vérifications des objectifs. Ouvrez votre exemplaire de l'exercice, dans le dossier 1-formateur.",
                                         "You are grading with the subject handed out to learners: it has no objective checks. Open your copy of the lab, in the 1-trainer folder.");
                return new GradedSubmission(path, submission, null, issues);
            }
            if (!string.Equals(submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase))
            {
                Add(LabIssueLevel.Error, $"Copie de l'exercice « {submission.LabId} », pas de « {lab.Id} ».",
                                         $"Submission for lab \"{submission.LabId}\", not \"{lab.Id}\".");
                return new GradedSubmission(path, submission, null, issues);
            }
            if (string.IsNullOrWhiteSpace(submission.Student))
                Add(LabIssueLevel.Warning, "La copie ne porte pas de nom.", "The submission has no name.");
            switch (submission.SealCheck)
            {
                case SubmissionSeal.Broken:
                    Add(LabIssueLevel.Error, "Copie modifiée en dehors de SMAD-X : son sceau ne correspond plus à son contenu.",
                                             "Submission changed outside SMAD-X: its seal no longer matches its content.");
                    break;
                case SubmissionSeal.Missing:
                    Add(LabIssueLevel.Warning, "Copie sans sceau : elle n'a pas été enregistrée par SMAD-X.", "Unsealed submission: it was not saved by SMAD-X.");
                    break;
            }
            // Retouchée hors de SMAD-X puis reprise dedans : le nouveau sceau est valide, la trace reste
            if (submission.AlteredResumes is { Count: > 0 } altered)
                Add(LabIssueLevel.Error, $"Copie retouchée hors de SMAD-X puis reprise dans SMAD-X ({altered.Count} fois, la dernière le {altered[^1].At:yyyy-MM-dd HH:mm}) : son contenu n'est pas sûr.",
                                         $"Submission edited outside SMAD-X then resumed in SMAD-X ({altered.Count} time(s), last on {altered[^1].At:yyyy-MM-dd HH:mm}): its content cannot be trusted.");
            // L'exercice reçu (dans la copie) remplacé par un autre domaine de départ échapperait au contrôle de session
            var replaced = !Flatten(submission.Lab.Start.Domain).Select(o => o.DistinguishedName)
                .Intersect(Flatten(lab.Start.Domain).Select(o => o.DistinguishedName), StringComparer.OrdinalIgnoreCase).Any();
            if (replaced)
                Add(LabIssueLevel.Error, "Le domaine de départ de la copie n'a rien de commun avec votre exercice : l'exercice reçu a été remplacé.",
                                         "The submission's starting domain has nothing in common with your lab: the lab received was replaced.");
            if (submission.SessionId == Guid.Empty)
                Add(LabIssueLevel.Warning, "Copie sans session de travail : impossible de vérifier que le domaine est celui de l'apprenant.",
                                           "Submission without a work session: the domain cannot be checked as the learner's own.");
            else if (SessionMatch(submission.Work.Domain, StartIds(submission.Lab), submission.SessionId) is not { } match)
                Add(LabIssueLevel.Error, "Contrôle de session impossible : aucun objet du domaine ne vient du départ de l'exercice.",
                                         "Session check impossible: no object of the domain comes from the lab's start.");
            else if (match < SameSession)
                Add(LabIssueLevel.Error, "Le domaine ne vient pas de la session de cette copie : c'est sans doute le travail d'un autre.",
                                         "The domain does not come from this submission's session: it is probably someone else's work.");
            if (!replaced && LabSubmissionService.StartFingerprint(submission.Lab) != LabSubmissionService.StartFingerprint(lab))
                Add(LabIssueLevel.Warning, "Faite sur un autre domaine de départ que votre exemplaire de l'exercice : la note peut être fausse.",
                                           "Done on another starting domain than your copy of the lab: the grade may be wrong.");

            // SMAD-X date chaque objet modifié à l'heure réelle, au tick près : en examen, ces heures tombent dans les séances
            if (submission.Trail is { Sittings.Count: > 0 } && !replaced && OutsideSittings(submission) is { Count: > 0 } outside)
            {
                var first = outside[0];
                var at = first.ModifiedDate.ToString("dd'/'MM HH:mm", CultureInfo.InvariantCulture);
                Add(LabIssueLevel.Warning,
                    $"{outside.Count} objet(s) modifié(s) à une heure hors des séances de travail de la copie (le premier : {SafeText.Name(first.Name)}, le {at}) : travail fait ailleurs puis recopié, ou heure du poste changée.",
                    $"{outside.Count} object(s) modified at a time outside the submission's sittings (the first: {SafeText.Name(first.Name)}, on {at}): work done elsewhere then copied, or the computer's clock changed.");
            }

            // Examen : copie faite hors mode examen, réglages modifiés, exemplaire au lieu du sujet, indices, temps (contrôle
            // commun aux trois correcteurs)
            issues.AddRange(ExamIntegrity.CheckTrail(lab.Exam, submission.Trail, submission.SessionId, submission.StartedOn, submission.SavedAt, culture));
            issues.AddRange(ExamIntegrity.Check(Settings(lab), Settings(submission.Lab), submission.HintsUsed, submission.ElapsedMinutes,
                                                lab.DurationMinutes, culture));
            // Entraînement : les vérifications du QCM sont comptées ; plus que permis, c'est un exercice reçu retouché
            if (!lab.Exam && lab.Questions.Count > 0)
            {
                if (submission.Lab.QuestionCheckLimit != lab.QuestionCheckLimit)
                    Add(LabIssueLevel.Warning, "Le nombre de vérifications du QCM de l'exercice reçu n'est pas le vôtre : il a été modifié.",
                                               "The number of question checks in the lab received is not yours: it was changed.");
                if (lab.QuestionCheckLimit is { } limit && submission.QuestionChecksUsed > limit)
                    Add(LabIssueLevel.Error, $"QCM vérifié {submission.QuestionChecksUsed} fois pour {limit} permises.",
                                             $"Questions checked {submission.QuestionChecksUsed} times, {limit} allowed.");
            }
            foreach (var q in lab.Questions.Where(q => !q.HasAnswerKey && q.Kind != LabQuestionKind.Text))
                Add(LabIssueLevel.Warning, $"La question {q.Id} n'a pas de corrigé dans votre exercice : ouvrez votre exemplaire, pas le sujet.",
                                           $"Question {q.Id} has no answer key in your lab: open your copy, not the subject.");

            // La note dépend des règles d'audit de la version qui corrige
            if (submission.RulesVersion == null)
                Add(LabIssueLevel.Warning, $"Copie faite avec une version de SMAD-X antérieure à la 0.9, corrigée avec la {EngineInfo.Version} : la note peut différer.",
                                           $"Submission made with a SMAD-X version older than 0.9, graded with {EngineInfo.Version}: the grade may differ.");
            else if (submission.RulesVersion != EngineInfo.RulesVersion)
                Add(LabIssueLevel.Warning, $"Copie faite avec SMAD-X {submission.EngineVersion}, dont les règles d'audit diffèrent de celles de la {EngineInfo.Version} qui la corrige : la note peut différer.",
                                           $"Submission made with SMAD-X {submission.EngineVersion}, whose audit rules differ from those of {EngineInfo.Version} grading it: the grade may differ.");

            try
            {
                var start = new LabService().PrepareStart(lab, submission.StartedOn);
                var result = new LabGrader().Grade(lab, start.Domain, submission.Work.Domain, submission.SavedAt, submission.Answers);
                if (marks != null)
                    result = result with
                    {
                        Questions = result.Questions.Select(q =>
                        {
                            if (!marks.Questions.TryGetValue(q.Question.Id, out var mark)) return q;
                            if (mark.Answer == (q.Answer?.Signature() ?? string.Empty)) return LabQuestionGrader.Marked(q, mark.Points);
                            Add(LabIssueLevel.Warning, $"La réponse à {q.Question.Id} a changé depuis votre note : à noter de nouveau.",
                                                       $"The answer to {q.Question.Id} changed since you graded it: grade it again.");
                            return q;
                        }).ToList()
                    };
                return new GradedSubmission(path, submission, result, issues) { Marks = marks };
            }
            catch (Exception ex)
            {
                // Une copie qui fait échouer la correction ne bloque pas le reste de la classe
                Add(LabIssueLevel.Error, $"Copie impossible à corriger : {ex.Message}", $"Submission could not be graded: {ex.Message}");
                return new GradedSubmission(path, submission, null, issues) { Marks = marks };
            }
        }

        /// <summary>Part minimale des objets du départ qui portent les identifiants de la session pour dire « même session ».</summary>
        private const double SameSession = 0.5;

        /// <summary>
        /// Identifiants des objets du domaine de départ, par DN. On prend l'exercice reçu par l'apprenant (scellé
        /// avec sa copie) : un exercice régénéré par le formateur ne fait pas passer toutes les copies pour étrangères.
        /// </summary>
        private static Dictionary<string, Guid> StartIds(LabDefinition lab) =>
            Flatten(lab.Start.Domain)
                .GroupBy(o => o.DistinguishedName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Part des objets du domaine, présents au départ (même DN), dont l'identifiant est celui de la session :
        /// 1 pour le domaine de cette session, 0 pour un domaine venu d'une autre session ; null si aucun objet
        /// ne vient du départ, et que le contrôle est donc impossible.
        /// </summary>
        public static double? SessionMatch(ADObject work, IReadOnlyDictionary<string, Guid> startIds, Guid sessionId)
        {
            var candidates = Flatten(work).Where(o => startIds.ContainsKey(o.DistinguishedName)).ToList();
            if (candidates.Count == 0) return null;
            return candidates.Count(o => o.Id == WorkSession.ObjectId(sessionId, startIds[o.DistinguishedName])) / (double)candidates.Count;
        }

        /// <summary>
        /// Corrige toutes les copies et compare les copies entre elles : un apprenant qui a rendu plusieurs copies,
        /// une même session sur plusieurs copies, un domaine qui vient de la session d'un autre apprenant.
        /// </summary>
        /// <param name="marksKey">Clé des notes du formateur (<see cref="MarksKey.ForLab"/>) ; null : les notes à la main ne sont pas lues.</param>
        public static IReadOnlyList<GradedSubmission> GradeAll(LabDefinition lab, IEnumerable<string> paths, string culture, MarksKey? marksKey = null)
        {
            var rows = paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(p => GradeIsolated(lab, p, culture, marksKey)).ToList();
            var extra = rows.ToDictionary(r => r, _ => new List<LabIssue>());
            void Add(GradedSubmission row, LabIssueLevel level, string fr, string en) => extra[row].Add(new LabIssue(level, T(culture, fr, en)));
            var sameLab = rows.Where(r => r.Graded).ToList();

            foreach (var group in sameLab.Where(r => r.Submission is { Student.Length: > 0 })
                         .GroupBy(r => r.Submission!.Student.Trim(), StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1))
                foreach (var row in group)
                    Add(row, LabIssueLevel.Warning, "Cet apprenant a rendu plusieurs copies.", "This learner handed in several submissions.");

            // Un même identifiant (Moodle, ENT) sous plusieurs noms : à l'import, la note de l'un remplacerait celle de l'autre
            foreach (var (row, issue) in StudentIds.SharedIssues(sameLab, r => r.Submission!.StudentId, r => r.Submission!.Student, culture))
                extra[row].Add(issue);

            // Une même session sur plusieurs copies : une copie rendue sous plusieurs noms
            foreach (var group in sameLab.Where(r => r.Submission!.SessionId != Guid.Empty).GroupBy(r => r.Submission!.SessionId).Where(g => g.Count() > 1))
                foreach (var row in group)
                {
                    var others = string.Join(", ", group.Where(o => o != row).Select(o => o.Student));
                    Add(row, LabIssueLevel.Error, $"Même session de travail que la copie de {others} : l'une est la copie de l'autre.",
                                                  $"Same work session as {others}'s submission: one is a copy of the other.");
                }

            // Un domaine venu d'une autre session : de qui ?
            foreach (var row in sameLab.Where(r => r.Submission!.SessionId != Guid.Empty))
            {
                var startIds = StartIds(row.Submission!.Lab);
                if (SessionMatch(row.Submission.Work.Domain, startIds, row.Submission.SessionId) is not { } own || own >= SameSession) continue;
                var owners = sameLab.Where(o => o != row && o.Submission!.SessionId != Guid.Empty && o.Submission.SessionId != row.Submission.SessionId
                                                && SessionMatch(row.Submission.Work.Domain, startIds, o.Submission.SessionId) >= SameSession)
                    .Select(o => o.Student).ToList();
                if (owners.Count > 0)
                    Add(row, LabIssueLevel.Error, $"Son domaine vient de la session de {string.Join(", ", owners)}.",
                                                  $"Its domain comes from {string.Join(", ", owners)}'s session.");
            }

            // Le travail lui-même : deux apprenants ne modifient pas un objet au même dix-millionième de seconde, et un objet
            // créé reçoit un identifiant tiré au hasard. Ces traces restent quand le copieur a recalculé les identifiants
            // de session de la copie d'un autre.
            var traces = sameLab.Where(r => r.Submission!.SessionId != Guid.Empty)
                .ToDictionary(r => r, r => WorkTraces(r.Submission!));
            foreach (var row in traces.Keys)
            {
                var common = traces.Keys
                    .Where(o => o != row && o.Submission!.SessionId != row.Submission!.SessionId && traces[o].Overlaps(traces[row]))
                    .Select(o => o.Student).ToList();
                if (common.Count > 0)
                    Add(row, LabIssueLevel.Error,
                        $"Travail commun avec la copie de {string.Join(", ", common)} : des objets modifiés au même instant, au dix-millionième de seconde près, ou créés avec le même identifiant.",
                        $"Shared work with {string.Join(", ", common)}'s submission: objects modified at the same instant, to the ten-millionth of a second, or created with the same identifier.");
            }

            return rows
                .Select(r => extra[r].Count > 0 ? r with { Issues = [.. r.Issues, .. extra[r]] } : r)
                .OrderBy(r => r.Student, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        /// <summary>Marge autour d'une séance pour les heures de modification.</summary>
        private static readonly TimeSpan SittingMargin = TimeSpan.FromMinutes(2);

        /// <summary>
        /// Objets que l'apprenant a modifiés (ou créés) : absents du départ préparé à sa date, ou d'une autre date de
        /// modification.
        /// </summary>
        private static List<ADObject> Edited(LabSubmission submission)
        {
            var start = new LabService().PrepareStart(submission.Lab, submission.StartedOn);
            var dates = Flatten(start.Domain).GroupBy(o => o.DistinguishedName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().ModifiedDate, StringComparer.OrdinalIgnoreCase);
            return Flatten(submission.Work.Domain)
                .Where(o => !dates.TryGetValue(o.DistinguishedName, out var date) || o.ModifiedDate != date).ToList();
        }

        /// <summary>Objets modifiés à une heure qui ne tombe dans aucune séance de la trace d'examen, le plus ancien d'abord.</summary>
        internal static List<ADObject> OutsideSittings(LabSubmission submission)
        {
            var sittings = submission.Trail?.Sittings.Where(s => s != null).ToList() ?? [];
            if (sittings.Count == 0) return [];
            return Edited(submission)
                .Where(o => !sittings.Any(s => o.ModifiedDate >= s.OpenedAt - SittingMargin && o.ModifiedDate <= s.SavedAt + SittingMargin))
                .OrderBy(o => o.ModifiedDate).ToList();
        }

        /// <summary>
        /// Traces propres à un travail : l'instant exact de chaque modification (avec le DN de l'objet) et l'identifiant
        /// de chaque objet créé.
        /// </summary>
        private static HashSet<string> WorkTraces(LabSubmission submission)
        {
            var startDns = Flatten(submission.Lab.Start.Domain).Select(o => o.DistinguishedName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var traces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var obj in Edited(submission))
            {
                traces.Add($"t:{obj.DistinguishedName}|{obj.ModifiedDate.Ticks}");
                if (!startDns.Contains(obj.DistinguishedName)) traces.Add($"id:{obj.Id}");
            }
            return traces;
        }

        /// <summary>Copie à revoir : non corrigée, ou avec une erreur (modifiée, recopiée, autre exercice…).</summary>
        public static bool NeedsAttention(GradedSubmission row) => !row.Graded || row.Issues.Any(i => i.Level == LabIssueLevel.Error);

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));

        public static double? Average(IReadOnlyList<GradedSubmission> rows) =>
            rows.Any(r => r.Graded) ? rows.Where(r => r.Graded).Average(r => r.Points) : null;

        public static double? Median(IReadOnlyList<GradedSubmission> rows)
        {
            var points = rows.Where(r => r.Graded).Select(r => r.Points).Order().ToList();
            if (points.Count == 0) return null;
            var middle = points.Count / 2;
            return points.Count % 2 == 1 ? points[middle] : (points[middle - 1] + points[middle]) / 2;
        }

        /// <summary>Part des copies corrigées qui atteignent l'objectif (0 à 1), null sans copie corrigée.</summary>
        public static double? SuccessRate(LabObjective objective, IReadOnlyList<GradedSubmission> rows)
        {
            var graded = rows.Where(r => r.Graded).ToList();
            return graded.Count == 0 ? null : graded.Count(r => r.Passed(objective)) / (double)graded.Count;
        }

        /// <summary>Part des copies corrigées qui répondent juste à la question (0 à 1), null sans copie corrigée.</summary>
        public static double? SuccessRate(LabQuestion question, IReadOnlyList<GradedSubmission> rows)
        {
            var graded = rows.Where(r => r.Graded).ToList();
            return graded.Count == 0 ? null : graded.Count(r => r.Passed(question)) / (double)graded.Count;
        }

        /// <summary>Nombre de points, au centième : « 7,5 », « 12 ».</summary>
        public static string Format(double points, CultureInfo numbers) => points.ToString("0.##", numbers);

        private static CultureInfo Numbers(string culture) => CultureInfo.GetCultureInfo(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "fr-FR");

        /// <summary>Points d'une question pour un tableau : les points, « à noter » si le formateur doit la relire.</summary>
        private static string QuestionCell(GradedSubmission row, LabQuestion question, CultureInfo numbers, string culture) =>
            !row.Graded || row.Question(question) is not { } q ? ""
            : q.NeedsReview ? T(culture, "à noter", "to grade")
            : Format(q.EarnedPoints, numbers);

        /// <summary>
        /// Notes au format CSV, avec « ; » et la virgule décimale en français pour Excel : points, note sur le barème
        /// (à copier dans l'ENT), points de chaque objectif et de chaque question.
        /// </summary>
        public static string Csv(LabDefinition lab, IReadOnlyList<GradedSubmission> rows, string culture, int scale = DefaultScale)
        {
            var french = !culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            var separator = french ? ";" : ",";
            var numbers = Numbers(culture);
            string Cell(string value) => SafeText.CsvCell(value, separator);

            var sb = new StringBuilder();
            var header = new List<string>
            {
                T(culture, "Apprenant", "Learner"), T(culture, "Identifiant", "ID"), T(culture, "Fichier", "File"), T(culture, "Enregistrée le", "Saved at"),
                T(culture, "Points", "Points"), T(culture, "Sur", "Out of"), T(culture, $"Note sur {scale}", $"Grade out of {scale}"),
                T(culture, "Pourcentage", "Percentage"), T(culture, "Indices", "Hints"), T(culture, "Temps (min)", "Time (min)"),
                T(culture, "À noter", "To grade")
            };
            header.AddRange(lab.Objectives.Select(o => o.Id));
            header.AddRange(lab.Questions.Select(q => q.Id));
            header.Add(T(culture, "Remarques", "Remarks"));
            sb.AppendLine(string.Join(separator, header.Select(Cell)));

            foreach (var r in rows)
            {
                var cells = new List<string>
                {
                    r.Student, r.StudentId, SafeText.Name(Path.GetFileName(r.Path)), r.Submission?.SavedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                    r.Graded ? Format(r.Points, numbers) : "", lab.MaxPoints.ToString(numbers), r.Graded ? Format(r.Scaled(scale), numbers) : "",
                    r.Graded && lab.MaxPoints > 0 ? (100.0 * r.Points / lab.MaxPoints).ToString("0.#", numbers) : "", r.HintsUsed.ToString(numbers),
                    r.Submission?.ElapsedMinutes?.ToString(numbers) ?? "", r.Graded ? r.ToReview.ToString(numbers) : ""
                };
                cells.AddRange(lab.Objectives.Select(o => !r.Graded ? "" : Format(r.Earned(o), numbers)));
                cells.AddRange(lab.Questions.Select(q => QuestionCell(r, q, numbers, culture)));
                cells.Add(string.Join(" ", r.Issues.Select(i => i.Message)));
                sb.AppendLine(string.Join(separator, cells.Select(Cell)));
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>
        /// Notes pour l'import de Moodle (Notes > Importer > Fichier CSV) : virgule, point décimal, une ligne par copie
        /// corrigée, l'identifiant de l'apprenant (à associer à son adresse ou à son numéro d'identification) et la
        /// note sur le barème de l'élément d'évaluation.
        /// </summary>
        public static string MoodleCsv(LabDefinition lab, IReadOnlyList<GradedSubmission> rows, string culture, int scale = DefaultScale)
        {
            string Cell(string value) => SafeText.CsvCell(value, ",");
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", new[] { T(culture, "Identifiant", "ID"), T(culture, "Apprenant", "Learner"), lab.Id }.Select(Cell)));
            // Une ligne par identifiant : la copie la plus récente ; rien pour un identifiant partagé par deux noms
            foreach (var r in StudentIds.ForMoodle(rows.Where(r => r.Graded), r => r.StudentId, r => r.Student, r => r.Submission?.SavedAt ?? DateTime.MinValue))
                sb.AppendLine(string.Join(",", new[] { r.StudentId, r.Student, Format(r.Scaled(scale), CultureInfo.InvariantCulture) }.Select(Cell)));
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>Bilan Markdown de la classe : résumé, notes de chacun et réussite par objectif et par question.</summary>
        public static string ClassReport(LabDefinition lab, IReadOnlyList<GradedSubmission> rows, string culture)
        {
            var numbers = Numbers(culture);
            string N(double value) => value.ToString("0.#", numbers);
            string Pct(double rate) => (100 * rate).ToString("0", numbers) + " %";
            // Le nom vient de la copie : ni lien, ni image, ni balise dans le bilan
            string Cell(string text) => SafeText.Markdown(text);
            var graded = rows.Where(r => r.Graded).ToList();
            var items = lab.Objectives.Select(o => o.Id).Concat(lab.Questions.Select(q => q.Id)).ToList();

            var sb = new StringBuilder();
            sb.AppendLine($"# {Cell(lab.Title.Resolve(culture))}{T(culture, " (bilan de la classe)", " (class results)")}").AppendLine();
            sb.AppendLine($"- **{T(culture, "Exercice", "Lab")}** : `{lab.Id}`{(lab.Exam ? T(culture, " (mode examen)", " (exam mode)") : "")}");
            sb.AppendLine($"- **{T(culture, "Corrigé avec", "Graded with")}** : SMAD-X {EngineInfo.Version}");
            sb.AppendLine($"- **{T(culture, "Copies corrigées", "Graded submissions")}** : {graded.Count} / {rows.Count}");
            if (Average(rows) is { } average && Median(rows) is { } median)
            {
                sb.AppendLine($"- **{T(culture, "Moyenne", "Average")}** : {N(average)} / {lab.MaxPoints}{(lab.MaxPoints > 0 ? $" ({Pct(average / lab.MaxPoints)})" : "")}");
                sb.AppendLine($"- **{T(culture, "Médiane", "Median")}** : {N(median)} / {lab.MaxPoints}");
                sb.AppendLine($"- **{T(culture, "Plus basse, plus haute", "Lowest, highest")}** : {Format(graded.Min(r => r.Points), numbers)}, {Format(graded.Max(r => r.Points), numbers)}");
            }
            if (graded.Sum(r => r.ToReview) is > 0 and var toReview)
                sb.AppendLine($"- **{T(culture, "Réponses à noter", "Answers to grade")}** : {toReview}");
            sb.AppendLine();

            sb.AppendLine($"## {T(culture, "Notes", "Grades")}").AppendLine();
            sb.AppendLine($"| {T(culture, "Apprenant", "Learner")} | {T(culture, "Note", "Grade")} | {T(culture, "Indices", "Hints")} | {T(culture, "Temps", "Time")} | {string.Join(" | ", items)} | {T(culture, "Remarques", "Remarks")} |");
            sb.AppendLine($"|---|---|---|---|{string.Concat(items.Select(_ => "---|"))}---|");
            foreach (var r in rows)
            {
                var marks = lab.Objectives.Select(o => !r.Graded ? "—" : r.Passed(o) ? "✔" : r.Earned(o) > 0 ? "◐" : "✘")
                    .Concat(lab.Questions.Select(q => r.Question(q) is not { } a ? "—" : a.NeedsReview ? "?" : a.Passed ? "✔" : a.EarnedPoints > 0 ? "◐" : "✘"));
                var time = r.ElapsedMinutes is { } minutes ? $"{minutes} min" : "—";
                sb.AppendLine($"| {Cell(r.Student)} | {(r.Graded ? $"{Format(r.Points, numbers)} / {lab.MaxPoints}" : "—")} | {r.HintsUsed} | {time} | {string.Join(" | ", marks)} | {Cell(string.Join(" ", r.Issues.Select(i => i.Message)))} |");
            }
            sb.AppendLine();

            sb.AppendLine($"## {T(culture, "Réussite par objectif", "Success per objective")}").AppendLine();
            sb.AppendLine($"| {T(culture, "Objectif", "Objective")} | {T(culture, "Points", "Points")} | {T(culture, "Atteint par", "Met by")} |");
            sb.AppendLine("|---|---|---|");
            foreach (var o in lab.Objectives)
            {
                var rate = SuccessRate(o, rows);
                sb.AppendLine($"| {o.Id} · {Cell(o.Title.Resolve(culture))} | {o.Points} | {(rate is { } value ? $"{graded.Count(r => r.Passed(o))} / {graded.Count} ({Pct(value)})" : "—")} |");
            }
            foreach (var q in lab.Questions)
            {
                var rate = SuccessRate(q, rows);
                sb.AppendLine($"| {q.Id} · {Cell(q.Title.Resolve(culture))} | {q.Points} | {(rate is { } value ? $"{graded.Count(r => r.Passed(q))} / {graded.Count} ({Pct(value)})" : "—")} |");
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>
        /// Compte rendu individuel, à remettre à l'apprenant : sa note, ce qu'il a atteint et pourquoi, ses réponses et
        /// l'appréciation du formateur. Sans le corrigé des questions ni les contrôles de la copie (réservés au formateur).
        /// </summary>
        public static string StudentReport(LabDefinition lab, GradedSubmission row, string culture, int scale = DefaultScale)
        {
            var numbers = Numbers(culture);
            string Cell(string text) => SafeText.Markdown(text).Replace("\n", " ");
            var sb = new StringBuilder();
            sb.AppendLine($"# {Cell(lab.Title.Resolve(culture))}").AppendLine();
            sb.AppendLine($"- **{T(culture, "Apprenant", "Learner")}** : {Cell(row.Student)}{(row.StudentId.Length > 0 ? $" ({Cell(row.StudentId)})" : "")}");
            if (row.Submission is { } s)
                sb.AppendLine($"- **{T(culture, "Copie enregistrée le", "Submission saved on")}** : {s.SavedAt.ToString("g", numbers)}{(s.ElapsedMinutes is { } m ? T(culture, $", après {m} min", $", after {m} min") : "")}");
            // Examen : le code de remise, celui que l'apprenant a recopié sur la feuille d'émargement
            if (lab.Exam && HandInCode.From(row.Submission?.Seal) is { } code)
                sb.AppendLine($"- **{T(culture, "Code de remise", "Hand-in code")}** : {code}");
            if (row.Result is not { } result)
            {
                sb.AppendLine().AppendLine(T(culture, "Cette copie n'a pas pu être corrigée\u00A0: voyez-le avec votre formateur.", "This submission could not be graded: see your trainer.")).AppendLine();
                return sb.ToString().ReplaceLineEndings("\n");
            }
            sb.AppendLine($"- **{T(culture, "Note", "Grade")}** : {Format(result.Points, numbers)} / {result.MaxPoints}{(result.MaxPoints > 0 ? T(culture, $", soit {Format(row.Scaled(scale), numbers)} / {scale}", $", that is {Format(row.Scaled(scale), numbers)} / {scale}") : "")}");
            if (row.ToReview > 0)
                sb.AppendLine($"- **{T(culture, "Note provisoire", "Provisional grade")}** : {T(culture, $"{row.ToReview} réponse(s) reste(nt) à noter par le formateur.", $"{row.ToReview} answer(s) still to be graded by the trainer.")}");
            if (row.HintsUsed > 0 && !lab.Exam)
                sb.AppendLine($"- **{T(culture, "Indices consultés", "Hints viewed")}** : {row.HintsUsed}");
            if (row.QuestionChecksUsed > 0 && !lab.Exam)
                sb.AppendLine($"- **{T(culture, "Vérifications du QCM", "Question checks")}** : {row.QuestionChecksUsed}{(lab.QuestionCheckLimit is { } most ? $" / {most}" : "")}");
            sb.AppendLine();

            sb.AppendLine($"## {T(culture, "Objectifs", "Objectives")}").AppendLine();
            sb.AppendLine($"| | {T(culture, "Objectif", "Objective")} | {T(culture, "Points", "Points")} | {T(culture, "Commentaire", "Comment")} |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var o in result.Objectives.Where(o => !o.Objective.Guard || !o.Passed))
            {
                var mark = o.Passed ? "✔" : o.EarnedPoints > 0 ? "◐" : "✘";
                var points = o.Objective.Guard ? T(culture, "garde", "guard") : $"{Format(o.EarnedPoints, numbers)} / {o.Objective.Points}";
                sb.AppendLine($"| {mark} | {Cell(o.Objective.Title.Resolve(culture))} | {points} | {Cell(o.Feedback)} |");
            }
            sb.AppendLine();

            // Un tableau, comme les objectifs : le PDF prendrait une ligne « mot : mot » pour une ligne de tableau
            if (result.Questions.Count > 0)
            {
                sb.AppendLine($"## {T(culture, "Questions", "Questions")}").AppendLine();
                sb.AppendLine($"| | {T(culture, "Question", "Question")} | {T(culture, "Votre réponse", "Your answer")} | {T(culture, "Points", "Points")} |");
                sb.AppendLine("|---|---|---|---|");
                foreach (var q in result.Questions)
                {
                    var mark = q.NeedsReview ? "?" : q.Passed ? "✔" : q.EarnedPoints > 0 ? "◐" : "✘";
                    var points = q.NeedsReview ? T(culture, "à noter", "to grade") : $"{Format(q.EarnedPoints, numbers)} / {q.Question.Points}";
                    sb.AppendLine($"| {mark} | {Cell(q.Question.Title.Resolve(culture))} | {Cell(AnswerText(q.Question, q.Answer, culture))} | {points} |");
                }
                sb.AppendLine();
            }

            if (!string.IsNullOrWhiteSpace(row.Marks?.Comment))
            {
                sb.AppendLine($"## {T(culture, "Appréciation du formateur", "Trainer's comment")}").AppendLine();
                sb.AppendLine(Prose(SafeText.Markdown(row.Marks!.Comment!.Trim()))).AppendLine();
            }
            return sb.ToString().ReplaceLineEndings("\n");
        }

        /// <summary>
        /// Texte libre d'un paragraphe : l'espace avant les deux-points devient insécable (la typographie française), sans quoi
        /// le moteur PDF lit « mot : mot » comme une ligne de tableau et coupe le paragraphe en deux colonnes.
        /// </summary>
        private static string Prose(string text) => text.Replace(" :", "\u00A0:");

        /// <summary>La réponse en clair : le texte des choix cochés, les associations faites, ou le texte écrit.</summary>
        public static string AnswerText(LabQuestion question, LabAnswer? answer, string culture) =>
            LabQuestionGrader.AnswerText(question, answer, culture);

        /// <summary>Nom proposé pour le compte rendu d'une copie : « id_Prénom Nom.pdf », sans caractère interdit.</summary>
        public static string StudentReportFileName(LabDefinition lab, GradedSubmission row, string extension)
        {
            var name = row.Student;
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return $"{LabIds.ForFileName(lab.Id)}_{name}{extension}";
        }
    }
}
