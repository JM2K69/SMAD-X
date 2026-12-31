using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;
using SMAGX.Labs;

namespace SMAGX.Tests;

/// <summary>
/// Le parcours de certification : chaque étape démarre sans rien d'atteint et une solution (commandes et gestes sur la
/// forge, ici et pas dans les scénarios) atteint tout ; les questions ont un corrigé, une explication et deux langues ;
/// l'examen blanc suit les poids du programme.
/// </summary>
public class CertificationTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 31, 8, 0, 0, TimeSpan.FromHours(1));

    /// <summary>Un geste sur la forge : ce que l'élève fait dans la fenêtre du projet.</summary>
    private sealed record Do(string Project, Func<ForgeCollaboration, ForgeAction> Action);

    private static Do Open(string project, string source, string title, Func<ForgeCollaboration, string>? body = null) =>
        new(project, w => new ForgeAction { Kind = ForgeActionKind.OpenPullRequest, Source = source, Target = "main", Title = title, Body = body?.Invoke(w) ?? "" });
    private static int Of(ForgeCollaboration work, string source) => work.PullRequests.Single(p => p.Source == source).Number;
    private static int Issue(ForgeCollaboration work, string title) => work.Issues.Single(i => i.Title.Contains(title)).Number;
    private static Do Merge(string project, string source) => new(project, w => new ForgeAction { Kind = ForgeActionKind.Merge, Number = Of(w, source) });
    private static Do Approve(string project, string source) =>
        new(project, w => new ForgeAction { Kind = ForgeActionKind.Review, Number = Of(w, source), Verdict = ReviewVerdict.Approve });
    private static Do Act(string project, ForgeAction action) => new(project, _ => action);

    private static readonly Dictionary<string, object[]> Solutions = new()
    {
        ["certification-git-et-github"] =
        [
            """
            $ git init
            write README.md # Club photo\n
            $ git add .
            $ git commit -m "Présentation"
            $ git remote add origin git@github.example:classe/club-photo.git
            $ git push -u origin main
            $ git switch -c a-propos
            write a-propos.md # À propos\n
            $ git add .
            $ git commit -m "À propos"
            $ git push -u origin a-propos
            """
        ],
        ["certification-github-flow"] =
        [
            """
            $ git clone git@github.example:classe/mediatheque.git
            $ cd mediatheque
            $ git switch -c horaires
            append horaires.md Samedi : 9 h - 17 h\n
            $ git commit -am "Horaires du samedi"
            $ git push -u origin horaires
            """,
            Open("mediatheque", "horaires", "Horaires du samedi"),
            Merge("mediatheque", "horaires"),
            """
            $ cd ~/projet/mediatheque
            $ git switch main
            $ git pull
            $ git push origin --delete ete
            """
        ],
        ["certification-depot-bien-tenu"] =
        [
            """
            $ git clone git@github.example:classe/meteo.git
            $ cd meteo
            $ mkdir .github
            write README.md # Station météo\n\n- température\n- vent\n
            write LICENSE MIT License\n
            write CONTRIBUTING.md # Contribuer\n
            write SECURITY.md # Sécurité\n
            write .github/CODEOWNERS * @camille\n
            $ git add .
            $ git commit -m "Fichiers de présentation"
            $ git push
            """
        ],
        ["certification-collaborer"] =
        [
            Act("randonnee", new ForgeAction { Kind = ForgeActionKind.OpenIssue, Title = "Lien Contact cassé" }),
            """
            $ git clone git@github.example:classe/randonnee.git
            $ cd randonnee
            $ git switch -c lien-contact
            write index.html <h1>Club de randonnée</h1>\n<a href="contact.html">Contact</a>\n
            $ git commit -am "Lien contact corrigé"
            $ git push -u origin lien-contact
            """,
            Open("randonnee", "lien-contact", "Lien contact", w => $"Closes #{Issue(w, "Contact")}"),
            Merge("randonnee", "lien-contact"),
            Approve("randonnee", "sortie-avril"),
            Merge("randonnee", "sortie-avril")
        ],
        ["certification-projets-et-communaute"] =
        [
            Act("festival", new ForgeAction { Kind = ForgeActionKind.CreateLabel, Value = "bug" }),
            Act("festival", new ForgeAction { Kind = ForgeActionKind.CreateMilestone, Value = "ouverture" }),
            new Do("festival", w => new ForgeAction { Kind = ForgeActionKind.SetLabels, Number = Issue(w, "La carte"), Values = ["bug"] }),
            new Do("festival", w => new ForgeAction { Kind = ForgeActionKind.SetMilestone, Number = Issue(w, "Billetterie"), Value = "ouverture" }),
            new Do("festival", w => new ForgeAction { Kind = ForgeActionKind.SetAssignees, Number = Issue(w, "Programme"), Values = ["alice"] }),
            new Do("festival", w => new ForgeAction { Kind = ForgeActionKind.Comment, Number = Issue(w, "Plan"), Body = $"Doublon de #{Issue(w, "La carte")}" }),
            new Do("festival", w => new ForgeAction { Kind = ForgeActionKind.CloseIssue, Number = Issue(w, "Plan") })
        ],
        ["certification-automatiser"] =
        [
            """
            $ git clone git@github.example:classe/calculatrice.git
            $ cd calculatrice
            $ git switch -c automatisation
            $ mkdir -p .github/workflows .devcontainer
            write .github/workflows/tests.yml name: Tests\non: pull_request\njobs:\n  tests:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: actions/checkout@v4\n      - run: python -m unittest\n
            write .devcontainer/devcontainer.json {\n  "name": "Calculatrice",\n  "image": "mcr.microsoft.com/devcontainers/python:3"\n}\n
            $ git add .
            $ git commit -m "Tests et dev container"
            $ git push -u origin automatisation
            """,
            Open("calculatrice", "automatisation", "Automatiser les tests"),
            Merge("calculatrice", "automatisation")
        ],
        ["certification-securite-et-administration"] =
        [
            Act("association", new ForgeAction { Kind = ForgeActionKind.Protect, Value = "main", Approvals = 1 }),
            """
            $ git clone git@github.example:classe/association.git
            $ cd association
            append charte.md Respecter chacun.\n
            $ git commit -am "Charte"
            $ git push
            $ git switch -c charte
            $ git push -u origin charte
            """,
            Open("association", "charte", "Charte"),
            Approve("association", "double-facteur"),
            Merge("association", "double-facteur")
        ],
        ["certification-examen-blanc"] = []
    };

    public static TheoryData<string> Labs() => new(SmagxBuiltInLabs.Certification().Select(l => l.Id));

    private static SmagxLab Lab(string id) => SmagxBuiltInLabs.Certification().Single(l => l.Id == id);

    /// <summary>La réponse juste, prise dans le corrigé.</summary>
    internal static LabAnswer Right(LabQuestion question) => question.Kind == LabQuestionKind.Matching
        ? new LabAnswer { Matches = question.Prompts!.ToDictionary(p => p.Id, p => p.Match!) }
        : new LabAnswer { Choices = question.Choices.Where(c => c.Correct).Select(c => c.Id).ToList() };

    [Theory]
    [MemberData(nameof(Labs))]
    public void Step_StartsUnsolved_AndItsSolutionReachesEverything(string id)
    {
        var lab = Lab(id);
        var forges = LabsTests.Forges();
        var stations = lab.Roles.ToDictionary(r => r.Id, r => LabsTests.Station(r, forges));
        Assert.Empty(SmagxLabSetup.Apply(lab, stations, forges, Start));

        var start = SmagxLabGrader.Grade(lab, stations, forges, null, "fr-FR");
        Assert.All(start.Objectives, r => Assert.Equal(r.Objective.Guard, r.Passed));
        Assert.Equal(0, start.Score);

        foreach (var step in Solutions[id])
        {
            if (step is string commands) { LabsTests.Play(lab, commands, stations); continue; }
            var (project, action) = (Do)step;
            var asked = action(forges[1].Collaboration("classe/" + project)!);
            (asked.Account, asked.Name, asked.Email) = ("alice", "Alice Martin", "alice@lycee.example");
            var outcome = forges[1].Act("classe/" + project, asked);
            Assert.True(outcome.Ok, $"{asked.Kind} : {outcome.Error}");
        }

        var answers = lab.Questions.ToDictionary(q => q.Id, Right);
        var end = SmagxLabGrader.Grade(lab, stations, forges, answers, "fr-FR");
        Assert.All(end.Objectives, r => Assert.True(r.Passed, $"{r.Objective.Id} : {r.Feedback}"));
        Assert.All(end.Questions, q => Assert.True(q.Passed, q.Question.Id));
        Assert.True(end.Completed);
        Assert.Equal(lab.MaxPoints, end.Score);
    }

    /// <summary>Une vérification inversée dit ce qui reste à enlever, pas ce qui manque.</summary>
    [Fact]
    public void InvertedForgeBranch_SaysTheBranchStillExists()
    {
        var lab = Lab("certification-github-flow");
        var forges = LabsTests.Forges();
        var stations = lab.Roles.ToDictionary(r => r.Id, r => LabsTests.Station(r, forges));
        SmagxLabSetup.Apply(lab, stations, forges, Start);
        var result = SmagxLabGrader.Grade(lab, stations, forges, null, "fr-FR").Objectives.Single(o => o.Objective.Id == "menage");
        Assert.False(result.Passed);
        Assert.Equal("La branche ete existe encore sur la forge.", result.Feedback);
    }

    [Theory]
    [MemberData(nameof(Labs))]
    public void Step_RoundTrips_AndValidatesWithoutWarning(string id)
    {
        var lab = Lab(id);
        var json = SmagxLabService.Serialize(lab);
        Assert.Equal(json, SmagxLabService.Serialize(SmagxLabService.Parse(json)));
        Assert.Equal(2, lab.RequiredFormatVersion);
        foreach (var culture in new[] { "fr-FR", "en-US" })
            Assert.Empty(SmagxLabValidator.Check(lab, culture).Where(i => i.Level is LabIssueLevel.Error or LabIssueLevel.Warning).Select(i => i.Message));
    }

    [Fact]
    public void Questions_AreCompleteInBothLanguages()
    {
        var titles = new HashSet<string>();
        foreach (var lab in SmagxBuiltInLabs.Certification())
        {
            Assert.Equal(lab.Questions.Count, lab.Questions.Select(q => q.Id).Distinct().Count());
            foreach (var q in lab.Questions)
            {
                var where = $"{lab.Id} {q.Id}";
                foreach (var culture in new[] { "fr-FR", "en-US" })
                {
                    Assert.True(q.Title.GetValueOrDefault(culture)?.Length > 10, where);
                    Assert.True(q.Explanation!.GetValueOrDefault(culture)?.Length > 20, where);
                    Assert.All(q.Choices, c => Assert.False(string.IsNullOrWhiteSpace(c.Text.GetValueOrDefault(culture)), where));
                    Assert.Equal(q.Choices.Count, q.Choices.Select(c => c.Text[culture]).Distinct().Count());
                }
                Assert.True(titles.Add(q.Title["en-US"]) || q.Kind == LabQuestionKind.Matching, "posée deux fois : " + where);
                Assert.True(q.HasAnswerKey, where);
                if (q.Kind == LabQuestionKind.MultipleChoice) Assert.InRange(q.Choices.Count(c => c.Correct), 2, q.Choices.Count - 1);
                else if (q.IsChoice) Assert.Single(q.Choices, c => c.Correct);
            }
        }
    }

    [Fact]
    public void MockExam_FollowsTheWeightsOfTheSyllabus()
    {
        var exam = Lab("certification-examen-blanc");
        Assert.Equal((40, 40, 100, 1), (exam.Questions.Count, exam.MaxPoints, exam.DurationMinutes, exam.QuestionCheckLimit));
        (int Low, int High)[] weights = [(25, 30), (10, 15), (10, 15), (10, 15), (5, 10), (10, 15), (5, 10)];
        var shares = exam.Questions.GroupBy(q => q.Topic!["fr-FR"]).Select(g => 100.0 * g.Count() / exam.Questions.Count).ToList();
        Assert.Equal(weights.Length, shares.Count);
        Assert.All(shares.Zip(weights), s => Assert.InRange(s.First, s.Second.Low, s.Second.High));

        // La place de la bonne réponse ne se devine pas : aucune n'en porte plus du tiers
        var places = exam.Questions.Where(q => q.Kind == LabQuestionKind.SingleChoice).GroupBy(q => q.Choices.FindIndex(c => c.Correct)).ToList();
        Assert.Equal(4, places.Count);
        Assert.All(places, p => Assert.InRange(p.Count(), 7, 12));
    }

    [Fact]
    public void Path_IsApartFromTheGitPath()
    {
        var steps = SmagxBuiltInLabs.Certification();
        Assert.Equal(Enumerable.Range(1, 8), steps.Select(l => l.Step));
        Assert.All(steps, l => Assert.Equal(SmagxBuiltInLabs.CertificationTrack, l.Track));
        Assert.All(SmagxBuiltInLabs.All(), l => Assert.Null(l.Track));
        var everything = SmagxBuiltInLabs.Everything();
        Assert.Equal(everything.Count, everything.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void Subject_HasNeitherAnswersNorExplanations()
    {
        var subject = SmagxLabService.SerializeSubject(Lab("certification-examen-blanc"));
        Assert.DoesNotContain("explanation", subject, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"correct\"", subject, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GitHub community", subject);
    }
}
