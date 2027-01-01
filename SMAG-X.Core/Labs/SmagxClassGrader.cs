using System.Globalization;
using System.Text;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMAGX.Git;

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
/// session qu'une autre copie, postes venus d'une autre session, examen rouvert hors mode examen, indices en examen, temps dépassé, réponses à noter.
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

        var rows = copies.Select(copy =>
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

        var sameLab = rows.Where(r => r.Submission != null && string.Equals(r.Submission.LabId, lab.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        var extra = sameLab.ToDictionary(r => r, _ => new List<LabIssue>());
        // Un identifiant (celui de l'ENT) porté par des copies à des noms différents : la note irait au mauvais élève
        foreach (var (row, issue) in StudentIds.SharedIssues(sameLab, r => r.Submission!.StudentId, r => r.Submission!.Student, culture))
            extra[row].Add(issue);

        // Des postes venus d'une autre session : de qui ? Leur identifiant de machine se dérive de sa session.
        foreach (var row in sameLab.Where(r => r.Submission!.SessionId != Guid.Empty))
        {
            var work = row.Submission!.Work;
            if (!SmagxWorkSession.Marks(work, row.Submission.SessionId).Any(m => m.Mark == SessionMark.Foreign)) continue;
            var owners = sameLab.Where(o => o != row && o.Submission!.SessionId != Guid.Empty && o.Submission.SessionId != row.Submission.SessionId
                                            && SmagxWorkSession.Marks(work, o.Submission.SessionId).Any(m => m.Mark == SessionMark.Own))
                .Select(o => o.Student).Distinct().ToList();
            if (owners.Count > 0)
                extra[row].Add(new LabIssue(LabIssueLevel.Error, T(culture, $"Ses postes viennent de la session de {string.Join(", ", owners)}.",
                                                                            $"Its workstations come from {string.Join(", ", owners)}'s session.")));
        }

        // Le travail lui-même : un commit porte l'heure réelle, à la seconde, et son parent. Deux élèves qui travaillent
        // chacun de leur côté ne font pas le même commit ; un binôme (Serve/Join) partage les siens, c'est normal.
        var own = sameLab.Where(r => r.Submission!.Mode == "Here" && r.Submission.SessionId != Guid.Empty)
            .ToDictionary(r => r, r => OwnCommits(r.Submission!));
        foreach (var row in own.Keys)
        {
            var common = own.Keys
                .Where(o => o != row && o.Submission!.SessionId != row.Submission!.SessionId && own[o].Overlaps(own[row]))
                .Select(o => o.Student).ToList();
            if (common.Count > 0)
                extra[row].Add(new LabIssue(LabIssueLevel.Warning, T(culture,
                    $"Travail commun avec la copie de {string.Join(", ", common)} : des commits identiques, faits après le départ (même contenu, même parent, même seconde).",
                    $"Shared work with {string.Join(", ", common)}'s copy: identical commits, made after the start (same content, same parent, same second).")));
        }
        return rows.Select(r => extra.TryGetValue(r, out var more) && more.Count > 0 ? r with { Issues = [.. r.Issues, .. more] } : r).ToList();
    }

    /// <summary>
    /// Le contrôle de session : l'identifiant de machine de chaque poste est dérivé de la session et du rôle au lancement
    /// du scénario (<see cref="SmagxWorkSession"/>). Une copie d'une version antérieure, sans marque, ne donne qu'un
    /// avertissement.
    /// </summary>
    private static IEnumerable<LabIssue> SessionIssues(SmagxSubmission submission, string culture)
    {
        if (submission.SessionId == Guid.Empty)
        {
            yield return new LabIssue(LabIssueLevel.Warning, T(culture, "Copie sans session de travail : impossible de vérifier que les postes sont ceux de l'élève.",
                                                                        "Copy without a work session: the workstations cannot be checked as the learner's own."));
            yield break;
        }
        var marks = SmagxWorkSession.Marks(submission.Work, submission.SessionId);
        if (marks.Count == 0) yield break;
        if (marks.All(m => m.Mark == SessionMark.Missing))
        {
            yield return new LabIssue(LabIssueLevel.Warning, T(culture,
                "Postes sans marque de session (copie d'une version de SMAG-X antérieure à ce contrôle) : impossible de vérifier qu'ils sont ceux de l'élève.",
                "Workstations without a session mark (copy from a SMAG-X version older than this check): they cannot be checked as the learner's own."));
            yield break;
        }
        string Roles(SessionMark mark) => string.Join(", ", marks.Where(m => m.Mark == mark).Select(m => SafeText.Name(m.Role)));
        if (marks.Any(m => m.Mark == SessionMark.Missing))
            yield return new LabIssue(LabIssueLevel.Error, T(culture,
                $"Marque de session retirée sur le poste {Roles(SessionMark.Missing)} : son identifiant de machine manque, alors que SMAG-X l'écrit pour chaque poste, la copie a été retouchée.",
                $"Session mark removed on the {Roles(SessionMark.Missing)} workstation: its machine ID is missing, while SMAG-X writes one for each workstation, the copy was edited."));
        if (marks.Any(m => m.Mark == SessionMark.Foreign))
            yield return new LabIssue(LabIssueLevel.Error, T(culture,
                $"Poste(s) {Roles(SessionMark.Foreign)} venu(s) d'une autre session : leur identifiant de machine n'est pas celui de cette copie, c'est sans doute le travail d'un autre.",
                $"Workstation(s) {Roles(SessionMark.Foreign)} from another session: their machine ID is not this copy's, it is probably someone else's work."));
    }

    /// <summary>
    /// Les serveurs démarrés ou rejoints pendant l'examen, d'après sa trace. À deux sur deux SMAG-X, la connexion prévue est
    /// citée sans alerte (son adresse se compare à celle de la copie du camarade) ; toute autre est un avertissement.
    /// </summary>
    private static IEnumerable<LabIssue> ConnectionIssues(SmagxSubmission submission, string culture)
    {
        var connections = submission.Trail?.Connections?.Where(c => c != null).ToList() ?? [];
        var servers = connections.Where(c => c.Joined).Select(c => c.Address).Distinct().Count();
        foreach (var c in connections)
        {
            var expected = c.Joined ? submission.Mode == "Join" && servers == 1 : submission.Mode == "Serve";
            var at = c.At.ToString(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "HH:mm" : "H' h 'mm", CultureInfo.InvariantCulture);
            var address = SafeText.Name(c.Address);
            yield return new LabIssue(expected ? LabIssueLevel.Ok : LabIssueLevel.Warning, c.Joined
                ? T(culture, $"Serveur d'un autre SMAG-X rejoint pendant l'examen : {address}, à {at}.", $"Another SMAG-X's server joined during the exam: {address}, at {at}.")
                : T(culture, $"Serveur de la forge démarré pendant l'examen : {address}, à {at}.", $"Forge server started during the exam: {address}, at {at}."));
        }
    }

    /// <summary>
    /// Le départ d'un scénario est préparé deux heures avant son ouverture (<c>SmagxLabSetup</c>) : ses commits sont
    /// datés de là. Les commits de l'élève viennent ensuite, à l'heure réelle.
    /// </summary>
    private static readonly TimeSpan SetupLead = TimeSpan.FromHours(2);

    /// <summary>Marge autour de la séance pour l'heure des commits.</summary>
    private static readonly TimeSpan CommitMargin = TimeSpan.FromMinutes(2);

    /// <summary>Les commits de la copie (sur ses postes et ses forges), avec l'heure où ils ont été faits.</summary>
    internal static Dictionary<string, DateTimeOffset> Commits(SmagxWork work)
    {
        var commits = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        var repositories = work.Stations.Where(s => s != null).SelectMany(s => s.Repositories ?? [])
            .Concat(work.Forges.Where(f => f != null).SelectMany(f => f.Projects ?? []));
        foreach (var repo in repositories.Where(r => r != null))
            foreach (var obj in (repo.Objects ?? []).Where(o => o is { Type: "commit" } && !commits.ContainsKey(o.Id)))
            {
                try
                {
                    if (ObjectCodec.Decode(obj.Type, Convert.FromBase64String(obj.Data)) is Commit commit) commits[obj.Id] = commit.Committer.When;
                }
                catch (FormatException) { }
            }
        return commits;
    }

    /// <summary>Les commits faits par l'élève : après l'ouverture du scénario (ceux du départ la précèdent).</summary>
    private static HashSet<string> OwnCommits(SmagxSubmission submission)
    {
        var opened = new DateTimeOffset(submission.StartedOn) - CommitMargin;
        return Commits(submission.Work).Where(c => c.Value >= opened).Select(c => c.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Commits datés hors de la séance : avant la préparation du départ, ou après l'enregistrement de la copie.</summary>
    internal static List<DateTimeOffset> CommitsOutsideSitting(SmagxSubmission submission)
    {
        var from = new DateTimeOffset(submission.StartedOn) - SetupLead - CommitMargin;
        var to = new DateTimeOffset(submission.SavedAt) + CommitMargin;
        return Commits(submission.Work).Values.Where(t => t < from || t > to).Order().ToList();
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
        issues.AddRange(SessionIssues(submission, culture));
        // Examen : copie faite hors mode examen, réglages modifiés, exemplaire au lieu du sujet, indices, temps, et la trace
        // d'examen (autres fenêtres, ouvertures sur le poste, heure changée, nom changé)
        issues.AddRange(ExamIntegrity.CheckTrail(lab.Exam, submission.Trail, submission.SessionId, submission.StartedOn, submission.SavedAt, culture));
        if (lab.Exam) issues.AddRange(ConnectionIssues(submission, culture));
        // Chaque commit porte l'heure réelle : en examen, ceux d'avant le départ ou d'après l'enregistrement viennent d'ailleurs
        if (lab.Exam && submission.Mode == "Here" && CommitsOutsideSitting(submission) is { Count: > 0 } outside)
        {
            var at = outside[0].LocalDateTime.ToString("dd'/'MM HH:mm", CultureInfo.InvariantCulture);
            Add(LabIssueLevel.Warning,
                $"{outside.Count} commit(s) daté(s) hors de la séance de travail de la copie (le premier le {at}) : travail fait ailleurs puis recopié, ou heure du poste changée.",
                $"{outside.Count} commit(s) dated outside the copy's sitting (the first on {at}): work done elsewhere then copied, or the computer's clock changed.");
        }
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

        // Entraînement : le réglage des vérifications des questions, et pas plus de vérifications qu'il n'en permet
        if (!lab.Exam && lab.Questions.Count > 0)
        {
            if (submission.Lab.QuestionCheckLimit != lab.QuestionCheckLimit)
                Add(LabIssueLevel.Warning, "Le nombre de vérifications du QCM de l'exercice reçu n'est pas le vôtre : il a été modifié.",
                    "The number of question checks in the lab received is not yours: it was changed.");
            if (lab.QuestionCheckLimit is { } limit && submission.QuestionChecksUsed > limit)
                Add(LabIssueLevel.Error, $"QCM vérifié {submission.QuestionChecksUsed} fois pour {limit} permises.",
                    $"Questions checked {submission.QuestionChecksUsed} times, {limit} allowed.");
        }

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
        // Un identifiant partagé sous plusieurs noms reste à trancher : il n'est pas exporté
        foreach (var r in StudentIds.ForMoodle(rows.Where(r => r.Graded), r => r.StudentId, r => r.Student, r => r.Submission?.SavedAt ?? DateTime.MinValue))
            sb.AppendLine(string.Join(",", new[] { r.StudentId, r.Student, Format(r.Scaled(scale), CultureInfo.InvariantCulture) }.Select(Cell)));
        return sb.ToString().ReplaceLineEndings("\n");
    }

    /// <summary>
    /// Compte rendu individuel, à remettre à l'élève : sa note, chaque objectif, ses réponses et l'appréciation du
    /// formateur. Sans le corrigé des questions ni les remarques sur la copie (réservées au formateur).
    /// </summary>
    public static string StudentReport(SmagxLab lab, SmagxGradedSubmission row, string culture, int scale = DefaultScale)
    {
        var numbers = Numbers(culture);
        string Cell(string text) => SafeText.Markdown(text).Replace("\n", " ");
        var sb = new StringBuilder();
        sb.Append($"# {Cell(lab.Title.Resolve(culture))}\n\n");
        sb.Append($"- **{T(culture, "Élève", "Learner")}** : {Cell(row.Student)}{(row.StudentId.Length > 0 ? $" ({Cell(row.StudentId)})" : "")}\n");
        if (row.Submission is { } s)
            sb.Append($"- **{T(culture, "Copie enregistrée le", "Copy saved on")}** : {s.SavedAt.ToString("g", numbers)}\n");
        if (lab.Exam && HandInCode.From(row.Submission?.Seal) is { } code)
            sb.Append($"- **{T(culture, "Code de remise", "Hand-in code")}** : {code}\n");
        if (row.Result is not { } result)
            return sb.Append('\n').Append(T(culture, "Cette copie n'a pas pu être corrigée : voyez-le avec votre formateur.", "This copy could not be graded: see your trainer.")).Append("\n\n").ToString();
        sb.Append($"- **{T(culture, "Note", "Grade")}** : {Format(result.Score, numbers)} / {result.MaxPoints}{(result.MaxPoints > 0 ? T(culture, $", soit {Format(row.Scaled(scale), numbers)} / {scale}", $", that is {Format(row.Scaled(scale), numbers)} / {scale}") : "")}\n");
        if (row.ToReview > 0)
            sb.Append($"- **{T(culture, "Note provisoire", "Provisional grade")}** : {T(culture, $"{row.ToReview} réponse(s) reste(nt) à noter par le formateur.", $"{row.ToReview} answer(s) still to be graded by the trainer.")}\n");
        if (row.HintsUsed > 0 && !lab.Exam)
            sb.Append($"- **{T(culture, "Indices consultés", "Hints viewed")}** : {row.HintsUsed}\n");
        if (row.Submission is { QuestionChecksUsed: > 0 and var used } && !lab.Exam)
            sb.Append($"- **{T(culture, "Vérifications du QCM", "Question checks")}** : {used}{(lab.QuestionCheckLimit is { } most ? $" / {most}" : "")}\n");

        if (result.Topics(culture) is { Count: > 0 } topics)
        {
            sb.Append($"\n## {T(culture, "Bilan par domaine", "Result per domain")}\n\n| {T(culture, "Domaine", "Domain")} | {T(culture, "Questions réussies", "Right answers")} | Points |\n|---|---|---|\n");
            foreach (var topic in topics)
                sb.Append($"| {Cell(topic.Topic)} | {topic.Passed} / {topic.Count} | {Format(topic.Points, numbers)} / {topic.MaxPoints} |\n");
        }
        if (result.Objectives.Count > 0)
        {
            sb.Append($"\n## {T(culture, "Objectifs", "Objectives")}\n\n");
            sb.Append($"| | {T(culture, "Objectif", "Objective")} | {T(culture, "Points", "Points")} | {T(culture, "Commentaire", "Comment")} |\n|---|---|---|---|\n");
        }
        foreach (var o in result.Objectives.Where(o => !o.Objective.Guard || o.Passed == false))
        {
            var mark = o.Passed switch { true => "✔", false => "✘", _ => "?" };
            var points = o.Objective.Guard ? T(culture, "garde", "guard") : $"{(o.Passed == true ? o.Objective.Points : 0)} / {o.Objective.Points}";
            sb.Append($"| {mark} | {Cell(o.Objective.Title.Resolve(culture))} | {points} | {Cell(o.Feedback)} |\n");
        }
        if (result.Questions.Count > 0)
        {
            sb.Append($"\n## Questions\n\n| | Question | {T(culture, "Votre réponse", "Your answer")} | Points |\n|---|---|---|---|\n");
            foreach (var q in result.Questions)
            {
                var mark = q.NeedsReview ? "?" : q.Passed ? "✔" : q.EarnedPoints > 0 ? "◐" : "✘";
                var points = q.NeedsReview ? T(culture, "à noter", "to grade") : $"{Format(q.EarnedPoints, numbers)} / {q.Question.Points}";
                sb.Append($"| {mark} | {Cell(q.Question.Title.Resolve(culture))} | {Cell(LabQuestionGrader.AnswerText(q.Question, q.Answer, culture))} | {points} |\n");
            }
        }
        if (!string.IsNullOrWhiteSpace(row.Marks?.Comment))
            // L'espace avant les deux-points devient insécable : le moteur PDF lirait « mot : mot » comme un tableau
            sb.Append($"\n## {T(culture, "Appréciation du formateur", "Trainer's comment")}\n\n").Append(SafeText.Markdown(row.Marks!.Comment!.Trim()).Replace(" :", "\u00A0:")).Append('\n');
        return sb.Append('\n').ToString();
    }

    public static string Format(double points, CultureInfo numbers) => points.ToString("0.##", numbers);

    private static CultureInfo Numbers(string culture) => CultureInfo.GetCultureInfo(culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "fr-FR");

    private static string T(string culture, string fr, string en) => culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr;
}
