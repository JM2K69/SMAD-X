using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;

namespace SMAGX.Labs;

/// <summary>
/// La validation d'un scénario dans Studio : identifiant, textes dans les deux langues, rôles, objectifs ; son départ
/// se joue sans erreur ; au départ, aucun objectif noté n'est atteint et toutes les gardes tiennent.
/// </summary>
public static class SmagxLabValidator
{
    public static IReadOnlyList<LabIssue> Check(SmagxLab lab, string culture)
    {
        var issues = new List<LabIssue>();
        void Add(LabIssueLevel level, string fr, string en, string? id = null) => issues.Add(new LabIssue(level, T(culture, fr, en), id));

        if (lab.ChecksWithheld)
        {
            Add(LabIssueLevel.Error, "C'est le sujet distribué aux élèves : les vérifications des objectifs n'y sont pas. Ouvrez votre exemplaire de l'exercice.",
                "This is the subject handed out to learners: the objective checks are not in it. Open your copy of the lab.");
            return issues;
        }
        if (string.IsNullOrWhiteSpace(lab.Id)) Add(LabIssueLevel.Error, "L'exercice n'a pas d'identifiant.", "The lab has no ID.");
        else if (!LabIds.IsValid(lab.Id)) Add(LabIssueLevel.Error, LabIds.InvalidMessage.Fr, LabIds.InvalidMessage.En);
        foreach (var (language, code) in new[] { ("français", "fr-FR"), ("anglais", "en-US") })
        {
            if (string.IsNullOrWhiteSpace(lab.Title.GetValueOrDefault(code))) Add(LabIssueLevel.Warning, $"Pas de titre en {language}.", $"No title in {language}.");
            if (string.IsNullOrWhiteSpace(lab.Statement.GetValueOrDefault(code))) Add(LabIssueLevel.Warning, $"Pas d'énoncé en {language}.", $"No statement in {language}.");
        }
        if (lab.Roles.Count is 0 or > 2) Add(LabIssueLevel.Error, "Un scénario a un ou deux rôles.", "A scenario has one or two roles.");
        if (lab.IsPair && lab.Roles.Count(r => r.Serves) != 1)
            Add(LabIssueLevel.Error, "À deux, un seul rôle sert la forge (sur deux SMAG-X).", "By two, exactly one role serves the forge (on two SMAG-X).");
        if (lab.Objectives.Count + lab.Questions.Count == 0) Add(LabIssueLevel.Error, "L'exercice n'a ni objectif ni question.", "The lab has neither objective nor question.");
        foreach (var id in lab.Objectives.GroupBy(o => o.Id).Where(g => g.Count() > 1).Select(g => g.Key))
            Add(LabIssueLevel.Error, $"Identifiant d'objectif en double : {id}.", $"Duplicate objective ID: {id}.", id);
        foreach (var o in lab.Objectives.Where(o => o.Check.Role is { } role && lab.Roles.All(r => r.Id != role)))
            Add(LabIssueLevel.Error, $"Rôle inconnu : {o.Check.Role}.", $"Unknown role: {o.Check.Role}.", o.Id);

        // Le départ, joué sur des postes neufs : sans erreur, et aucun objectif noté déjà atteint
        if (lab.Roles.Count > 0 && issues.All(i => i.Level != LabIssueLevel.Error))
        {
            var forges = new List<SMAGX.Forge.Forge> { new("gitlab.example"), new("github.example", ForgeKind.GitHub) };
            var stations = lab.Roles.ToDictionary(r => r.Id, r => SmagxLabSetup.NewStation(r, forges, "Alice Martin", "alice@lycee.example", "alice"));
            foreach (var failure in SmagxLabSetup.Apply(lab, stations, forges, DateTimeOffset.Now.AddHours(-2)))
                Add(LabIssueLevel.Error, $"Le départ échoue : {failure.Split('\n')[0]}", $"The start fails: {failure.Split('\n')[0]}");
            foreach (var r in SmagxLabGrader.Grade(lab, stations, forges, null, culture).Objectives)
            {
                if (!r.Objective.Guard && r.Passed == true)
                    Add(LabIssueLevel.Error, "Déjà atteint au départ.", "Already met at the start.", r.Objective.Id);
                if (r.Objective.Guard && r.Passed == false)
                    Add(LabIssueLevel.Error, $"Garde violée dès le départ : {r.Feedback}", $"Guard broken at the start: {r.Feedback}", r.Objective.Id);
            }
        }
        foreach (var id in lab.Questions.GroupBy(q => q.Id).Where(g => g.Count() > 1).Select(g => g.Key))
            Add(LabIssueLevel.Error, $"Identifiant de question en double : {id}.", $"Duplicate question ID: {id}.", id);
        foreach (var question in lab.Questions)
        {
            if (!question.HasAnswerKey)
                Add(LabIssueLevel.Warning, "Pas de corrigé : la réponse sera à noter à la main.", "No answer key: the answer will be graded by hand.", question.Id);
            if (lab.Exam && MatchingIds.IsGuessable(question))
                issues.Add(new LabIssue(LabIssueLevel.Warning, MatchingIds.GuessableWarning(culture), question.Id));
        }
        return issues;
    }

    private static string T(string culture, string fr, string en) => culture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? en : fr;
}
