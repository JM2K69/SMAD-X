using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Services.Moodle;
using SMAEX.Snapshots;

namespace SMAEX.Evaluation;

public enum CheckState
{
    Passed,
    Failed,
    /// <summary>Le relevé ne permet pas de le dire : aucun point tant que l'enseignant n'a pas tranché.</summary>
    Unread
}

/// <summary>Le résultat d'une vérification : l'état, la valeur relevée, la raison d'un « non lu », et si l'enseignant a tranché.</summary>
public sealed record CheckOutcome(EvalCheck Check, CheckState State, string? Actual, string? Reason, bool Decided);

/// <summary>Une question du barème, ou les vérifications hors question (Question null) : points obtenus et points possibles.</summary>
public sealed record QuestionOutcome(EvalQuestion? Question, double Earned, double Max);

/// <summary>La note d'un apprenant ; <see cref="Error"/> : son fichier n'a pas pu être lu.</summary>
public sealed record LearnerResult(string Learner, string File, string Fingerprint, IReadOnlyList<CheckOutcome> Checks,
                                   IReadOnlyList<QuestionOutcome> Questions, string? Error = null)
{
    public Snapshot? Snapshot { get; init; }
    public double Earned => Math.Round(Questions.Sum(q => q.Earned), 2);
    public double Max => Questions.Sum(q => q.Max);
    public int Unread => Checks.Count(c => c.State == CheckState.Unread);
    public bool Graded => Error is null;
    public double Grade(double scale) => Max > 0 ? Math.Round(Questions.Sum(q => q.Earned) / Max * scale, 2) : 0;
}

/// <summary>
/// Corrige toute une classe à partir des instantanés des VM : un fichier par apprenant, comparé aux vérifications de
/// l'évaluation. Rien ne s'installe sur les VM, aucune solution n'y est copiée, et le barème peut changer après coup.
/// Un test vérifie que la note est celle de la correction Pester.
/// </summary>
public static class ClassGrader
{
    /// <summary>La note d'un fichier. Quoi qu'il contienne, il ne donne que sa propre ligne « illisible » : les autres se corrigent.</summary>
    public static LearnerResult Grade(EvaluationProject project, string path)
    {
        var file = Path.GetFileName(path);
        try
        {
            if (StrictJson.TooLarge(path, project.French ? "fr-FR" : "en-US") is { } reason) throw new InvalidDataException(reason);
            var bytes = File.ReadAllBytes(path);
            var snapshot = Snapshot.Parse(Encoding.UTF8.GetString(bytes));
            return Grade(project, snapshot, LearnerName(snapshot, path), file, Fingerprint(bytes));
        }
        catch (Exception ex) when (!StrictJson.IsFatal(ex))
        {
            return new LearnerResult(LearnerName(null, path), file, "", [], [], (project.French ? "illisible : " : "unreadable: ") + ex.Message);
        }
    }

    public static LearnerResult Grade(EvaluationProject project, Snapshot snapshot, string learner, string file = "", string fingerprint = "")
    {
        var aligned = SnapshotNames.Align(snapshot, project.Final);
        var index = SnapshotDiff.Index(aligned);
        var coverage = new SnapshotCoverage(aligned);
        var decisions = new Dictionary<string, bool>();
        foreach (var d in project.Decisions.Where(d => string.Equals(d.Learner, learner, StringComparison.OrdinalIgnoreCase)))
            decisions[d.Check] = d.Accepted;

        var outcomes = project.Checks.Select(c =>
        {
            var props = index.GetValueOrDefault(new SubjectKey(c.Area, c.Machine, c.Subject));
            var actual = props?.GetValueOrDefault(c.Property);
            var right = string.Equals(actual ?? "", c.Expected ?? "", StringComparison.OrdinalIgnoreCase);
            var reason = actual is null ? coverage.Unread(c, props is not null, project.French) : null;
            var state = reason is not null ? CheckState.Unread : right ? CheckState.Passed : CheckState.Failed;
            return decisions.TryGetValue(c.Key, out var accepted)
                ? new CheckOutcome(c, accepted ? CheckState.Passed : CheckState.Failed, actual, reason, true)
                : new CheckOutcome(c, state, actual, reason, false);
        }).ToList();
        return new LearnerResult(learner, file, fingerprint, outcomes, Questions(project, outcomes)) { Snapshot = snapshot };
    }

    /// <summary>Les points par question ; les vérifications hors question comptent chacune pour elle-même, réunies à la fin.</summary>
    private static List<QuestionOutcome> Questions(EvaluationProject project, IReadOnlyList<CheckOutcome> outcomes)
    {
        var list = new List<QuestionOutcome>();
        foreach (var q in project.UsedQuestions)
        {
            var mine = outcomes.Where(o => o.Check.Question == q.Id).ToList();
            list.Add(new QuestionOutcome(q, q.Earn(Share(mine)), q.Points));
        }
        var free = outcomes.Where(o => project.QuestionOf(o.Check) is null).ToList();
        if (free.Count > 0)
            list.Add(new QuestionOutcome(null, free.Where(o => o.State == CheckState.Passed).Sum(o => o.Check.Points), free.Sum(o => o.Check.Points)));
        return list;
    }

    /// <summary>La part juste d'une question, chaque vérification pesant ses points ; à égalité si toutes sont à zéro.</summary>
    private static double Share(IReadOnlyList<CheckOutcome> outcomes)
    {
        var total = outcomes.Sum(o => o.Check.Points);
        return total > 0
            ? outcomes.Where(o => o.State == CheckState.Passed).Sum(o => o.Check.Points) / total
            : (double)outcomes.Count(o => o.State == CheckState.Passed) / outcomes.Count;
    }

    /// <summary>Le nom de l'apprenant : celui de Moodle, celui donné à la collecte (-Apprenant), ou à défaut celui du fichier.</summary>
    public static string LearnerName(Snapshot? snapshot, string path)
    {
        if (MoodleParticipant.OfFile(path) is { } participant)
            return participant.Name.Equals("Participant", StringComparison.OrdinalIgnoreCase) ? $"Participant {participant.Id}" : participant.Name;
        if (!string.IsNullOrWhiteSpace(snapshot?.Learner)) return SafeText.Name(snapshot.Learner);
        var name = Path.GetFileName(path);
        return name.EndsWith(Snapshot.Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Snapshot.Extension.Length] : Path.GetFileNameWithoutExtension(name);
    }

    /// <summary>Le début du SHA-256 du fichier, que la collecte affiche : noté sur place, il montre qu'un fichier rendu est bien celui du relevé.</summary>
    public static string Fingerprint(byte[] file)
    {
        var hex = Convert.ToHexString(SHA256.HashData(file));
        return $"{hex[..4]}-{hex[4..8]}-{hex[8..12]}";
    }

    public static double? Average(IReadOnlyList<LearnerResult> results, double scale) =>
        results.Where(r => r.Graded).ToList() is { Count: > 0 } graded ? Math.Round(graded.Average(r => r.Grade(scale)), 2) : null;

    public static double? Median(IReadOnlyList<LearnerResult> results, double scale)
    {
        var grades = results.Where(r => r.Graded).Select(r => r.Grade(scale)).Order().ToList();
        return grades.Count == 0 ? null : grades.Count % 2 == 1 ? grades[grades.Count / 2] : Math.Round((grades[grades.Count / 2 - 1] + grades[grades.Count / 2]) / 2, 2);
    }

    /// <summary>La part des apprenants corrigés qui ont réussi une vérification (0 à 1).</summary>
    public static double Success(IReadOnlyList<LearnerResult> results, string checkKey)
    {
        var outcomes = results.Where(r => r.Graded).Select(r => r.Checks.FirstOrDefault(c => c.Check.Key == checkKey)).OfType<CheckOutcome>().ToList();
        return outcomes.Count == 0 ? 0 : (double)outcomes.Count(o => o.State == CheckState.Passed) / outcomes.Count;
    }

    // ─── Sorties ─────────────────────────────────────────────────────────

    /// <summary>Le tableau de la classe : une ligne par apprenant, une colonne par question.</summary>
    public static string Csv(EvaluationProject project, IReadOnlyList<LearnerResult> results, double scale)
    {
        var french = project.French;
        var numbers = CultureInfo.GetCultureInfo(french ? "fr-FR" : "en-US");
        var separator = french ? ";" : ",";
        string T(string fr, string en) => french ? fr : en;
        string N(double value) => value.ToString("0.##", numbers);
        string Row(IEnumerable<string> cells) => string.Join(separator, cells.Select(c => SafeText.CsvCell(c, separator))) + "\r\n";
        var sb = new StringBuilder();
        var questions = project.UsedQuestions.Select(q => (Id: (string?)q.Id, q.Title, q.Points)).ToList();
        var free = project.Checks.Where(c => project.QuestionOf(c) is null).Sum(c => c.Points);
        if (project.Checks.Any(c => project.QuestionOf(c) is null)) questions.Add((null, T("Hors question", "Outside questions"), free));
        sb.Append(Row(new[] { T("Apprenant", "Learner"), T($"Note / {N(scale)}", $"Grade / {N(scale)}"), "Points", T("Sur", "Out of"), T("Non lus", "Unread") }
            .Concat(questions.Select(q => $"{q.Title} ({N(q.Points)})")).Append(T("Fichier", "File")).Append(T("Empreinte", "Fingerprint"))));
        foreach (var r in results)
            sb.Append(Row(r.Graded
                ? new[] { r.Learner, N(r.Grade(scale)), N(r.Earned), N(r.Max), r.Unread.ToString(numbers) }
                    .Concat(questions.Select(q => N(r.Questions.FirstOrDefault(o => o.Question?.Id == q.Id)?.Earned ?? 0))).Append(r.File).Append(r.Fingerprint)
                : new[] { r.Learner, "", "", "", "" }.Concat(questions.Select(_ => "")).Append(r.File).Append(r.Error!)));
        return sb.ToString();
    }

    /// <summary>Le compte rendu d'un apprenant : sa note, chaque question, chaque vérification.</summary>
    public static string Report(EvaluationProject project, LearnerResult result, double scale)
    {
        var french = project.French;
        var numbers = CultureInfo.GetCultureInfo(french ? "fr-FR" : "en-US");
        string T(string fr, string en) => french ? fr : en;
        string N(double value) => value.ToString("0.##", numbers);
        string M(string text) => SafeText.Markdown(text);
        var sb = new StringBuilder();
        sb.Append($"# {M(project.Title)}\n\n**{M(result.Learner)}**{T(" : ", ": ")}**{N(result.Grade(scale))} / {N(scale)}** ({N(result.Earned)} / {N(result.Max)} points)\n\n");
        if (result.Unread > 0)
            sb.Append(T($"{result.Unread} vérification(s) n'ont pas pu être lues sur la machine : à voir avec votre enseignant.\n\n",
                $"{result.Unread} check(s) could not be read on the machine: see your teacher.\n\n"));
        foreach (var q in result.Questions)
        {
            sb.Append($"## {(q.Question is null ? T("Autres vérifications", "Other checks") : M(q.Question.Title))}{T(" : ", ": ")}{N(q.Earned)} / {N(q.Max)}\n\n");
            foreach (var c in result.Checks.Where(c => project.QuestionOf(c.Check)?.Id == q.Question?.Id))
            {
                var mark = c.State switch { CheckState.Passed => "✔", CheckState.Failed => "✘", _ => "◐" };
                sb.Append($"- {mark} {M(FactText.Check(c.Check.Area, c.Check.Machine, c.Check.Subject, c.Check.Property, c.Check.Expected, french))}");
                if (c.State == CheckState.Unread) sb.Append($" ({T("non lu", "not read")})");
                else if (c is { State: CheckState.Failed, Actual: not null } && !FactText.IsBoolean(c.Check.Property))
                    sb.Append($" ({T("relevé : ", "found: ")}{M(FactText.Value(c.Check.Area, c.Check.Property, c.Actual, french))})");
                sb.Append('\n');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }
}
