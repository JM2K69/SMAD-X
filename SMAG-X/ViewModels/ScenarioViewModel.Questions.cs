using CommunityToolkit.Mvvm.ComponentModel;
using SMADX.Models;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using SMAGX.Labs;

namespace SMAGX.ViewModels;

/// <summary>Le résultat d'un domaine de l'examen blanc : « 7 / 10 », et sa part en pourcentage.</summary>
public sealed record TopicRow(string Topic, string Score, double Percent)
{
    public string Color => Percent >= 80 ? "#27AE60" : Percent >= 60 ? "#E67E22" : "#C0392B";
}

/// <summary>
/// Les questions d'un scénario, comme dans SMAD-X et SMAR-X : « Vérifier mes réponses » ne sert qu'un nombre limité de
/// fois en entraînement (<see cref="SmagxLab.QuestionCheckLimit"/>), puis les réponses sont figées et expliquées.
/// </summary>
public sealed partial class ScenarioViewModel
{
    /// <summary>Les questions à leur dernière vérification ; null avant la première.</summary>
    private IReadOnlyList<LabQuestionResult>? _questionResults;

    /// <summary>Les réponses figées par la dernière vérification permise ; null tant qu'elles se modifient.</summary>
    private Dictionary<string, LabAnswer>? _frozenAnswers;

    /// <summary>Les objectifs à leur dernière vérification ; null avant la première.</summary>
    private SmagxLabResult? _objectiveResult;

    public IReadOnlyList<LabQuestionItem> Questions { get; private set; } = [];
    public bool HasQuestions => Questions.Count > 0;
    public bool HasObjectives => Lab.Objectives.Count > 0;

    /// <summary>« Vérifier » ne regarde que les objectifs : absent d'un scénario qui n'a que des questions.</summary>
    public bool CanCheckObjectives => CanCheck && HasObjectives;

    /// <summary>« Enregistrer ma copie » est le bouton principal quand rien ne se vérifie.</summary>
    public bool IsCopyMain => !CanCheckObjectives && !CanCheckQuestions;

    public string CheckLabel => HasQuestions ? Text.T("Vérifier les objectifs", "Check objectives") : Text["Scenario.Check"];

    /// <summary>Un scénario qui n'a que des questions prend plus de place : il n'y a rien à taper à côté.</summary>
    public double PanelWidth => HasObjectives ? 420 : 640;

    /// <summary>Les réponses telles qu'elles s'enregistrent dans la copie ; celles de la dernière vérification une fois figées.</summary>
    public Dictionary<string, LabAnswer> Answers => _frozenAnswers is not null ? new(_frozenAnswers) : Questions.ToDictionary(q => q.Id, q => q.Answer);

    public int? QuestionCheckLimit => Lab.QuestionCheckLimit;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuestionChecksLeft), nameof(AnswersLocked), nameof(CanRunQuestionCheck), nameof(QuestionChecksStatus),
        nameof(HasQuestionChecksStatus), nameof(QuestionCheckConfirmation))]
    private int _questionChecksUsed;

    public int? QuestionChecksLeft => QuestionCheckLimit is { } most ? Math.Max(0, most - QuestionChecksUsed) : null;

    /// <summary>En entraînement, si le formateur le permet et que le scénario a le corrigé (le sujet d'un examen ne l'a pas).</summary>
    public bool CanCheckQuestions => !Lab.Exam && QuestionCheckLimit != 0 && Lab.Questions.Any(q => q.HasAnswerKey);

    public bool AnswersLocked => CanCheckQuestions && QuestionChecksLeft == 0;
    public bool CanRunQuestionCheck => CanCheckQuestions && !AnswersLocked;

    /// <summary>À côté du bouton : vérifications restantes, réponses figées, ou correction par le formateur.</summary>
    public string QuestionChecksStatus =>
        !HasQuestions || Lab.Exam ? ""
        : !CanCheckQuestions ? Text.T("Vos réponses seront corrigées par le formateur.", "Your answers will be graded by the trainer.")
        : QuestionChecksLeft switch
        {
            null => "",
            0 => Text.T("Vérifications épuisées : vos réponses sont figées.", "No checks left: your answers are locked."),
            1 => Text.T("Dernière vérification : vos réponses seront ensuite figées.", "Last check: your answers will then be locked."),
            var left => Text.T($"{left} vérifications restantes", $"{left} checks left")
        };

    public bool HasQuestionChecksStatus => QuestionChecksStatus.Length > 0;

    /// <summary>La question posée avant une vérification ; null sans limite, où rien n'est demandé.</summary>
    public string? QuestionCheckConfirmation
    {
        get
        {
            if (QuestionChecksLeft is not { } left) return null;
            var empty = Lab.Questions.Count(q => q.HasAnswerKey && IsEmpty(Answers.GetValueOrDefault(q.Id)));
            var missing = empty == 0 ? "" : empty == 1
                ? Text.T("Une question n'a pas de réponse.\n\n", "One question has no answer.\n\n")
                : Text.T($"{empty} questions n'ont pas de réponse.\n\n", $"{empty} questions have no answer.\n\n");
            return missing + (left == 1
                ? Text.T("C'est votre dernière vérification : ensuite, vos réponses ne pourront plus être modifiées.\n\nVérifier maintenant ?",
                    "This is your last check: after it, your answers can no longer be changed.\n\nCheck now?")
                : Text.T($"Il vous reste {left} vérifications de vos réponses. Après la dernière, vos réponses seront figées.\n\nVérifier maintenant ?",
                    $"You have {left} answer checks left. After the last one, your answers will be locked.\n\nCheck now?"));
        }
    }

    private static bool IsEmpty(LabAnswer? answer) => answer is null || answer.Choices is not { Count: > 0 } && answer.Matches is not { Count: > 0 } && string.IsNullOrWhiteSpace(answer.Text);

    /// <summary>L'examen blanc : le résultat par domaine, une fois les réponses vérifiées.</summary>
    public IReadOnlyList<TopicRow> Topics { get; private set; } = [];
    public bool HasTopics => Topics.Count > 0;

    /// <summary>Reprend les réponses et les vérifications d'une copie, ou du même scénario recommencé (qui ne rend pas de vérification).</summary>
    private void ResumeQuestions(IReadOnlyDictionary<string, LabAnswer>? answers, int checksUsed, IReadOnlyList<LabQuestionResult>? results)
    {
        QuestionChecksUsed = Math.Max(0, checksUsed);
        _questionResults = results;
        if (AnswersLocked && answers is not null)
        {
            _frozenAnswers = new(answers);
            _questionResults ??= Lab.Questions.Select(q => LabQuestionGrader.Grade(q, _frozenAnswers.GetValueOrDefault(q.Id))).ToList();
        }
    }

    private void BuildQuestions(IReadOnlyDictionary<string, LabAnswer>? answers, IReadOnlySet<string> hintsSeen)
    {
        Questions = Lab.Questions.Select(q => new LabQuestionItem(q, Text.Culture, !Lab.Exam, answers?.GetValueOrDefault(q.Id)) { HintSeen = hintsSeen.Contains(q.Id) }).ToList();
        OnPropertyChanged(nameof(Questions));
        OnPropertyChanged(nameof(HasQuestions));
        ShowQuestionResults();
    }

    /// <summary>Une des vérifications permises ; la fenêtre demande confirmation avant. Après la dernière, les réponses sont figées.</summary>
    public void CheckQuestions()
    {
        if (!CanRunQuestionCheck) return;
        var answers = Answers;
        _questionResults = Lab.Questions.Select(q => LabQuestionGrader.Grade(q, answers.GetValueOrDefault(q.Id))).ToList();
        QuestionChecksUsed++;
        if (AnswersLocked) _frozenAnswers = answers;
        ShowQuestionResults();
        RefreshScore();
    }

    private void ShowQuestionResults()
    {
        foreach (var item in Questions)
        {
            item.IsLocked = _frozenAnswers is not null;
            if (_questionResults?.FirstOrDefault(r => r.Question == item.Question) is not { } r) continue;
            item.Passed = r.Fraction is null ? null : r.Passed;
            item.IsPartial = r.Fraction is > 0 and < 1;
            item.Feedback = r.Feedback;
            item.Explain(AnswersLocked);
        }
        Topics = TopicScore.Of(_questionResults ?? [], Text.Culture)
            .Select(t => new TopicRow(t.Topic, Text.T($"{t.Points:0.##} / {t.MaxPoints}", $"{t.Points:0.##} / {t.MaxPoints}"), t.Percent)).ToList();
        OnPropertyChanged(nameof(Topics));
        OnPropertyChanged(nameof(HasTopics));
    }

    /// <summary>Le score : objectifs à leur dernière vérification, questions à la leur.</summary>
    private void RefreshScore()
    {
        var score = Math.Round((_objectiveResult?.Score ?? 0) + (_questionResults?.Sum(q => q.EarnedPoints) ?? 0), 2);
        ScoreLabel = $"{score:0.##} / {Lab.MaxPoints} points";
        IsCompleted = !Lab.Exam && (!HasObjectives || _objectiveResult?.Completed == true) && (HasObjectives || HasQuestions)
                      && (!CanCheckQuestions || _questionResults?.All(q => q.Passed) == true);
    }
}
