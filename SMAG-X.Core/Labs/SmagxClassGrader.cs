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

    /// <summary>Notes à la main trouvées à côté de la copie sans signature valide : elles ne comptent pas, le formateur peut les signer.</summary>
    public SubmissionMarks? UnsignedMarks { get; init; }

    public string Student => SafeText.Name(Submission?.Student is { Length: > 0 } s ? s : System.IO.Path.GetFileName(Path));
    public string StudentId => SafeText.Name(Submission?.StudentId ?? "");
    public bool Graded => Result != null;
    public double Points => Result?.Score ?? 0;
    public int HintsUsed => Submission?.HintsUsed.Count ?? 0;
    public int ToReview => Result?.Questions.Count(q => q.NeedsReview) ?? 0;
    public double Scaled(int scale) => Result is { MaxPoints: > 0 } r ? Math.Round(scale * r.Score / r.MaxPoints, 2) : 0;
}

/// <summary>
/// Les notes du formateur sur une copie SMAG-X (.smagx-marks.json, à côté d'elle), signées comme celles de SMAD-X
/// (<see cref="MarksKey"/>) ; la copie, scellée, n'est jamais modifiée.
/// </summary>
public static class SmagxMarksService
{
    public const string FileExtension = ".smagx-marks.json";
    public const string Format = "smagx-marks";

    public static string MarksPath(string submissionPath) =>
        (submissionPath.EndsWith(SmagxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase)
            ? submissionPath[..^SmagxSubmission.FileExtension.Length]
            : submissionPath) + FileExtension;

    /// <summary>Notes de la copie : signées, non signées (ignorées), ou aucune (absentes, illisibles, d'une autre copie).</summary>
    public static MarksRead Load(string submissionPath, SmagxSubmission submission, MarksKey key) =>
        SignedMarks.Load(MarksPath(submissionPath), Format, submission.LabId, submission.SessionId, SmagxLabService.Options, key);

    public static void Save(SubmissionMarks marks, string submissionPath, MarksKey key)
    {
        marks.Format = Format;
        SignedMarks.Save(marks, MarksPath(submissionPath), SmagxLabService.Options, key);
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

    /// <param name="marksKey">Clé des notes du formateur (<see cref="MarksKey.ForLab"/>) ; null : les notes à la main ne sont pas lues.</param>
    public static IReadOnlyList<SmagxGradedSubmission> GradeAll(SmagxLab lab, IEnumerable<string> paths, string culture, MarksKey? marksKey = null)
    {
        var copies = paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(path =>
        {
            try { return (path, Submission: (SmagxSubmission?)SmagxLabService.ParseSubmission(StrictJson.ReadFile(path, culture)), Error: (string?)null); }
            catch (Exception ex) when (!StrictJson.IsFatal(ex)) { return (path, Submission: null, Error: ex.Message); }
        }).ToList();

        return copies.Select(copy =>
        {
            try { return Grade(lab, copy.path, copy.Submission, copy.Error, copies, culture, marksKey); }
            catch (Exception ex) when (!StrictJson.IsFatal(ex))
            {
                // Une copie qui fait échouer la correction ne bloque pas le reste de la classe
                ErrorReporter.Log("Correction des copies SMAG-X", ex);
                var file = SafeText.Name(System.IO.Path.GetFileName(copy.path));
                return new SmagxGradedSubmission(copy.path, null, null,
                    [new LabIssue(LabIssueLevel.Error, T(culture, $"Copie illisible : {file} : {ex.Message}", $"Unreadable copy: {file}: {ex.Message}"))]);
            }
        }).ToList();
    }

    private static SmagxGradedSubmission Grade(SmagxLab lab, string path, SmagxSubmission? submission, string? error,
                                               IReadOnlyList<(string path, SmagxSubmission? Submission, string? Error)> copies, string culture, MarksKey? marksKey)
    {
        var issues = new List<LabIssue>();
        void Add(LabIssueLevel level, string fr, string en) => issues.Add(new LabIssue(level, T(culture, fr, en)));
        if (lab.ChecksWithheld)
        {
            Add(LabIssueLevel.Error, "Vous corrigez avec le sujet distribué aux élèves : il n'a pas les vérifications des objectifs. Ouvrez votre exemplaire de l'exercice, dans le dossier 1-formateur.",
                "You are grading with the subject handed out to learners: it has no objective checks. Open your copy of the lab, in the 1-trainer folder.");
            return new SmagxGradedSubmission(path, submission, null, issues);
        }
        if (submission == null)
        {
            var file = SafeText.Name(System.IO.Path.GetFileName(path));
            Add(LabIssueLevel.Error, $"Copie illisible : {file} : {error}", $"Unreadable copy: {file}: {error}");
            return new SmagxGradedSubmission(path, null, null, issues);
        }
        if (submission.SealCheck == SubmissionSeal.Broken)
            Add(LabIssueLevel.Error, "Copie modifiée après son enregistrement (sceau rompu).", "Copy edited after it was saved (broken seal).");
        else if (submission.SealCheck == SubmissionSeal.Missing)
            Add(LabIssueLevel.Warning, "Copie sans sceau.", "Copy without a seal.");
        if (!string.Equals(submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase))
        {
            Add(LabIssueLevel.Error, $"Copie d'un autre exercice ({SafeText.Name(submission.LabId)}).", $"Copy of another lab ({SafeText.Name(submission.LabId)}).");
            return new SmagxGradedSubmission(path, submission, null, issues);
        }
        var twins = copies.Where(c => c.Submission != null && c.Submission != submission && c.Submission.SessionId == submission.SessionId)
            .Select(c => SafeText.Name(c.Submission!.Student)).ToList();
        if (twins.Count > 0)
            Add(LabIssueLevel.Error, $"Même session de travail que la copie de {string.Join(", ", twins)} : l'une est la copie de l'autre.",
                $"Same work session as the copy of {string.Join(", ", twins)}: one is a copy of the other.");
        // Examen : copie faite hors mode examen, réglages modifiés, exemplaire au lieu du sujet, indices, temps
        issues.AddRange(ExamIntegrity.Check(Settings(lab), Settings(submission.Lab), submission.HintsUsed, submission.ElapsedMinutes, lab.DurationMinutes, culture));

        SmagxLabResult result;
        try
        {
            var (stations, forges) = submission.Work.Restore();
            result = SmagxLabGrader.Grade(lab, stations, forges, submission.Answers, culture);
        }
        catch (Exception ex) when (!StrictJson.IsFatal(ex))
        {
            Add(LabIssueLevel.Error, $"Travail illisible dans la copie : {ex.Message}", $"Unreadable work in the copy: {ex.Message}");
            return new SmagxGradedSubmission(path, submission, null, issues);
        }
        var absent = result.Objectives.Count(o => o.Passed is null);
        if (absent > 0)
            Add(LabIssueLevel.Warning, $"{absent} objectif(s) portent sur un poste qui n'est pas dans cette copie (joué sur l'autre SMAG-X) : non comptés.",
                $"{absent} objective(s) concern a workstation not in this copy (played on the other SMAG-X): not counted.");

        // Les points donnés à la main, signés par le formateur, tant que la réponse notée est celle de la copie
        var read = marksKey != null ? SmagxMarksService.Load(path, submission, marksKey) : default;
        var marks = read.Marks;
        if (read.Unsigned != null)
            Add(LabIssueLevel.Warning, "Notes à la main non signées par votre Studio : elles ne comptent pas. Si c'est vous qui les avez saisies, signez-les ; sinon, elles ont été posées à côté de la copie.",
                "Hand grades not signed by your Studio: they do not count. If you entered them, sign them; otherwise, they were placed next to the copy.");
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
        return new SmagxGradedSubmission(path, submission, result, issues) { Marks = marks, UnsignedMarks = read.Unsigned };
    }

    /// <summary>Réglages d'examen d'un exercice SMAG-X, pour le contrôle commun.</summary>
    private static ExamSettings Settings(SmagxLab lab) => new(lab.Exam, lab.ExamCheck, lab.IsTrainerCopy, lab.ChecksExposed);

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
