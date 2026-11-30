using System.Globalization;
using System.Text;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;

namespace SMAGX.Labs;

/// <summary>Une copie SMAG-X corrigée : la copie (null si illisible), son résultat et les remarques pour le formateur.</summary>
public sealed record SmagxGradedSubmission(string Path, SmagxSubmission? Submission, SmagxLabResult? Result, IReadOnlyList<LabIssue> Issues)
{
    /// <summary>Notes du formateur sur cette copie (points donnés à la main, appréciation), s'il y en a.</summary>
    public SubmissionMarks? Marks { get; init; }

    public string Student => SafeText.Name(Submission?.Student is { Length: > 0 } s ? s : System.IO.Path.GetFileName(Path));
    public string StudentId => SafeText.Name(Submission?.StudentId ?? "");
    public bool Graded => Result != null;
    public double Points => Result?.Score ?? 0;
    public int HintsUsed => Submission?.HintsUsed.Count ?? 0;
    public int ToReview => Result?.Questions.Count(q => q.NeedsReview) ?? 0;
    public double Scaled(int scale) => Result is { MaxPoints: > 0 } r ? Math.Round(scale * r.Score / r.MaxPoints, 2) : 0;
}

/// <summary>Les notes du formateur sur une copie SMAG-X (.smagx-marks.json, à côté d'elle) ; la copie, scellée, n'est jamais modifiée.</summary>
public static class SmagxMarksService
{
    public const string FileExtension = ".smagx-marks.json";
    public const string Format = "smagx-marks";

    public static string MarksPath(string submissionPath) =>
        (submissionPath.EndsWith(SmagxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase)
            ? submissionPath[..^SmagxSubmission.FileExtension.Length]
            : submissionPath) + FileExtension;

    public static SubmissionMarks? Load(string submissionPath, SmagxSubmission submission)
    {
        var path = MarksPath(submissionPath);
        if (!File.Exists(path)) return null;
        try
        {
            var marks = JsonSerializer.Deserialize<SubmissionMarks>(File.ReadAllText(path), SmagxLabService.Options);
            return marks is { Format: Format } && marks.FormatVersion <= SubmissionMarks.CurrentFormatVersion
                   && string.Equals(marks.LabId, submission.LabId, StringComparison.OrdinalIgnoreCase) && marks.SessionId == submission.SessionId
                ? marks : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            ErrorReporter.Log("Notes du formateur (SMAG-X)", ex);
            return null;
        }
    }

    public static void Save(SubmissionMarks marks, string submissionPath)
    {
        marks.Format = Format;
        File.WriteAllText(MarksPath(submissionPath), JsonSerializer.Serialize(marks, SmagxLabService.Options));
    }
}

/// <summary>
/// La correction des copies SMAG-X d'une classe avec l'exemplaire du formateur : les postes et la forge de chaque copie
/// sont recréés, puis vérifiés objectif par objectif. Les remarques : sceau rompu ou absent, autre exercice, même
/// session qu'une autre copie, examen rouvert hors mode examen, indices en examen, temps dépassé, réponses à noter.
/// </summary>
public static class SmagxClassGrader
{
    public const int DefaultScale = 20;

    public static IReadOnlyList<SmagxGradedSubmission> GradeAll(SmagxLab lab, IEnumerable<string> paths, string culture)
    {
        var copies = paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path =>
        {
            try { return (path, Submission: (SmagxSubmission?)SmagxLabService.ParseSubmission(File.ReadAllText(path)), Error: (string?)null); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { return (path, Submission: null, Error: ex.Message); }
        }).ToList();

        return copies.Select(copy =>
        {
            var issues = new List<LabIssue>();
            void Add(LabIssueLevel level, string fr, string en) => issues.Add(new LabIssue(level, T(culture, fr, en)));
            var submission = copy.Submission;
            if (lab.ChecksWithheld)
            {
                Add(LabIssueLevel.Error, "Vous corrigez avec le sujet distribué aux élèves : il n'a pas les vérifications des objectifs. Ouvrez votre exemplaire de l'exercice, dans le dossier 1-formateur.",
                    "You are grading with the subject handed out to learners: it has no objective checks. Open your copy of the lab, in the 1-trainer folder.");
                return new SmagxGradedSubmission(copy.path, submission, null, issues);
            }
            if (submission == null)
            {
                Add(LabIssueLevel.Error, $"Copie illisible : {copy.Error}", $"Unreadable copy: {copy.Error}");
                return new SmagxGradedSubmission(copy.path, null, null, issues);
            }
            if (submission.SealCheck == SubmissionSeal.Broken)
                Add(LabIssueLevel.Error, "Copie modifiée après son enregistrement (sceau rompu).", "Copy edited after it was saved (broken seal).");
            else if (submission.SealCheck == SubmissionSeal.Missing)
                Add(LabIssueLevel.Warning, "Copie sans sceau.", "Copy without a seal.");
            if (!string.Equals(submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase))
            {
                Add(LabIssueLevel.Error, $"Copie d'un autre exercice ({SafeText.Name(submission.LabId)}).", $"Copy of another lab ({SafeText.Name(submission.LabId)}).");
                return new SmagxGradedSubmission(copy.path, submission, null, issues);
            }
            var twins = copies.Where(c => c.Submission != null && c.Submission != submission && c.Submission.SessionId == submission.SessionId)
                .Select(c => SafeText.Name(c.Submission!.Student)).ToList();
            if (twins.Count > 0)
                Add(LabIssueLevel.Error, $"Même session de travail que la copie de {string.Join(", ", twins)} : l'une est la copie de l'autre.",
                    $"Same work session as the copy of {string.Join(", ", twins)}: one is a copy of the other.");
            if (lab.Exam)
            {
                if (!submission.Lab.Exam)
                    Add(LabIssueLevel.Error, "Copie d'examen faite hors mode examen : l'exercice reçu a été modifié.", "Exam copy made outside exam mode: the lab received was changed.");
                else if (submission.Lab.ExamCheck != lab.ExamCheck)
                    Add(LabIssueLevel.Error, "Les réglages d'examen de l'exercice reçu ne sont pas les vôtres : il a été modifié.", "The exam settings of the lab received are not yours: it was changed.");
                if (submission.Lab.IsTrainerCopy)
                    Add(LabIssueLevel.Error, "Copie faite sur votre exemplaire (indices ou corrigé) au lieu du sujet.", "Copy made on your copy (hints or answer key) instead of the subject.");
                else if (submission.Lab.ChecksExposed)
                    Add(LabIssueLevel.Warning, "Copie faite sur un sujet qui contenait les vérifications des objectifs : l'élève pouvait corriger sa copie avant de la rendre.",
                        "Copy made on a subject that contained the objective checks: the learner could grade the copy before handing it in.");
                if (submission.HintsUsed.Count > 0)
                    Add(LabIssueLevel.Error, $"Indices consultés pendant l'examen : {string.Join(", ", submission.HintsUsed)}.", $"Hints viewed during the exam: {string.Join(", ", submission.HintsUsed)}.");
                if (submission.ElapsedMinutes is { } elapsed && elapsed > lab.DurationMinutes)
                    Add(LabIssueLevel.Warning, $"Temps dépassé : {elapsed} min pour {lab.DurationMinutes} prévues.", $"Time exceeded: {elapsed} min for {lab.DurationMinutes} planned.");
            }

            SmagxLabResult result;
            try
            {
                var (stations, forges) = submission.Work.Restore();
                result = SmagxLabGrader.Grade(lab, stations, forges, submission.Answers, culture);
            }
            catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or KeyNotFoundException)
            {
                Add(LabIssueLevel.Error, $"Travail illisible dans la copie : {ex.Message}", $"Unreadable work in the copy: {ex.Message}");
                return new SmagxGradedSubmission(copy.path, submission, null, issues);
            }
            var absent = result.Objectives.Count(o => o.Passed is null);
            if (absent > 0)
                Add(LabIssueLevel.Warning, $"{absent} objectif(s) portent sur un poste qui n'est pas dans cette copie (joué sur l'autre SMAG-X) : non comptés.",
                    $"{absent} objective(s) concern a workstation not in this copy (played on the other SMAG-X): not counted.");

            var marks = SmagxMarksService.Load(copy.path, submission);
            if (marks != null)
                result = result with
                {
                    Questions = result.Questions.Select(q =>
                    {
                        if (!marks.Questions.TryGetValue(q.Question.Id, out var mark)) return q;
                        if (mark.Answer == (q.Answer?.Signature() ?? string.Empty)) return LabQuestionGrader.Marked(q, mark.Points);
                        Add(LabIssueLevel.Warning, $"La réponse à {q.Question.Id} a changé depuis votre note : à noter de nouveau.", $"The answer to {q.Question.Id} changed since you graded it: grade it again.");
                        return q;
                    }).ToList()
                };
            var toReview = result.Questions.Count(q => q.NeedsReview);
            if (toReview > 0)
                Add(LabIssueLevel.Warning, $"{toReview} réponse(s) à noter à la main.", $"{toReview} answer(s) to grade by hand.");
            return new SmagxGradedSubmission(copy.path, submission, result, issues) { Marks = marks };
        }).ToList();
    }

    /// <summary>Réussite de la classe sur un objectif ou une question : combien de copies corrigées l'atteignent.</summary>
    public static (int Met, int Graded) Success(IReadOnlyList<SmagxGradedSubmission> rows, string id)
    {
        var graded = rows.Where(r => r.Result != null).ToList();
        var met = graded.Count(r => r.Result!.Objectives.Any(o => o.Objective.Id == id && o.Passed == true)
                                    || r.Result.Questions.Any(q => q.Question.Id == id && q.Passed));
        return (met, graded.Count);
    }

    public static double? Average(IReadOnlyList<SmagxGradedSubmission> rows) =>
        rows.Any(r => r.Graded) ? rows.Where(r => r.Graded).Average(r => r.Points) : null;

    /// <summary>Les notes de la classe, une copie par ligne : point-virgule en français, virgule en anglais.</summary>
    public static string Csv(SmagxLab lab, IReadOnlyList<SmagxGradedSubmission> rows, string culture, int scale = DefaultScale)
    {
        var separator = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "," : ";";
        var numbers = Numbers(culture);
        string Cell(string value) => SafeText.CsvCell(value, separator);
        var sb = new StringBuilder();
        var header = new List<string>
        {
            T(culture, "Élève", "Learner"), T(culture, "Identifiant", "ID"), T(culture, "Fichier", "File"), T(culture, "Enregistrée le", "Saved at"),
            T(culture, "Points", "Points"), T(culture, "Sur", "Out of"), T(culture, $"Note sur {scale}", $"Grade out of {scale}"),
            T(culture, "Indices", "Hints"), T(culture, "Temps (min)", "Time (min)")
        };
        header.AddRange(lab.Objectives.Select(o => o.Id));
        header.AddRange(lab.Questions.Select(q => q.Id));
        header.Add(T(culture, "Remarques", "Remarks"));
        // L'appréciation du formateur (onglet Copies de Studio) : SMAG-X n'a pas de compte rendu PDF, elle va ici
        header.Add(T(culture, "Appréciation", "Comment"));
        sb.AppendLine(string.Join(separator, header.Select(Cell)));
        foreach (var r in rows)
        {
            var cells = new List<string>
            {
                r.Student, r.StudentId, SafeText.Name(System.IO.Path.GetFileName(r.Path)),
                r.Submission?.SavedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "",
                r.Graded ? Format(r.Points, numbers) : "", lab.MaxPoints.ToString(numbers), r.Graded ? Format(r.Scaled(scale), numbers) : "",
                r.HintsUsed.ToString(numbers), r.Submission?.ElapsedMinutes?.ToString(numbers) ?? ""
            };
            cells.AddRange(lab.Objectives.Select(o => r.Result?.Objectives.FirstOrDefault(x => x.Objective.Id == o.Id) is { } x
                ? x.Passed is null ? "" : Format(x.Passed == true && !o.Guard ? o.Points : 0, numbers) : ""));
            cells.AddRange(lab.Questions.Select(q => r.Result?.Questions.FirstOrDefault(x => x.Question.Id == q.Id) is { } x
                ? x.NeedsReview ? T(culture, "à noter", "to grade") : Format(x.EarnedPoints, numbers) : ""));
            cells.Add(string.Join(" ", r.Issues.Select(i => i.Message)));
            cells.Add(r.Marks?.Comment?.Trim() ?? "");
            sb.AppendLine(string.Join(separator, cells.Select(Cell)));
        }
        return sb.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>Notes pour l'import de Moodle : virgule, point décimal, l'identifiant, l'élève et la note sur le barème.</summary>
    public static string MoodleCsv(SmagxLab lab, IReadOnlyList<SmagxGradedSubmission> rows, string culture, int scale = DefaultScale)
    {
        string Cell(string value) => SafeText.CsvCell(value, ",");
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[] { T(culture, "Identifiant", "ID"), T(culture, "Élève", "Learner"), lab.Id }.Select(Cell)));
        foreach (var r in rows.Where(r => r.Graded))
            sb.AppendLine(string.Join(",", new[] { r.StudentId, r.Student, Format(r.Scaled(scale), CultureInfo.InvariantCulture) }.Select(Cell)));
        return sb.ToString().ReplaceLineEndings("\n");
    }

    public static string Format(double points, CultureInfo numbers) => points.ToString("0.##", numbers);

    private static CultureInfo Numbers(string culture) => CultureInfo.GetCultureInfo(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "fr-FR");

    private static string T(string culture, string fr, string en) => culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr;
}
