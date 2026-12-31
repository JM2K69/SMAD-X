using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMARX.ViewModels
{
    /// <summary>Un objectif de l'exercice dans la fenêtre : texte, indice, statut après vérification.</summary>
    public sealed partial class SmarxObjectiveItem : ObservableObject
    {
        public SmarxObjectiveItem(SmarxObjective objective, string culture, bool canShowHint)
        {
            Objective = objective;
            Title = objective.Title.Resolve(culture);
            Hint = objective.Hint.Resolve(culture);
            CanShowHint = canShowHint && !string.IsNullOrWhiteSpace(Hint);
        }

        public SmarxObjective Objective { get; }
        public string Id => Objective.Id;
        public string Title { get; }
        public string Hint { get; }
        public int Points => Objective.Points;
        public bool IsGuard => Objective.Guard;
        public bool IsScored => !Objective.Guard;
        public bool CanShowHint { get; }

        [ObservableProperty] private bool _isHintVisible;
        public bool HintSeen { get; set; }
        partial void OnIsHintVisibleChanged(bool value) { if (value) HintSeen = true; }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusIcon), nameof(StatusColor))]
        private bool? _passed;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusIcon), nameof(StatusColor))]
        private bool _isPartial;

        [ObservableProperty] private string _feedback = string.Empty;

        public string StatusIcon => Status.Icon(Passed, IsPartial);
        public string StatusColor => Status.Color(Passed, IsPartial);

        [RelayCommand]
        private void ToggleHint() { if (CanShowHint) IsHintVisible = !IsHintVisible; }
    }

    /// <summary>
    /// Fenêtre « Exercice » de SMAR-X : énoncé, objectifs, questions, « Vérifier » (le correcteur sur les serveurs de
    /// l'apprenant), indices, « Recommencer » et copie scellée à rendre au formateur. En examen : ni indice, ni
    /// score, ni « Recommencer » ; « Vérifier », si le formateur l'a permis, dit seulement ce qui est atteint.
    /// <para>
    /// Comme dans SMAD-X, les objectifs se vérifient sans limite, et les questions ont leur propre bouton, « Vérifier
    /// mes réponses », qui ne sert qu'un nombre limité de fois en entraînement (<see cref="SmarxLab.QuestionCheckLimit"/>,
    /// 2 par défaut) : après la dernière vérification, les réponses sont figées. Le score ne compte que les réponses
    /// vérifiées, et le compte des vérifications part dans la copie.
    /// </para>
    /// </summary>
    public sealed partial class SmarxLabViewModel : ObservableObject
    {
        private static SmarxText Text => SmarxText.Instance;
        private readonly Func<SmarxDocument> _work;
        private readonly Action _restart;

        /// <summary>Objectifs à leur dernière vérification ; null avant la première, ou à refaire.</summary>
        private IReadOnlyList<SmarxObjectiveResult>? _objectiveResults;

        /// <summary>Questions à leur dernière vérification ; null avant la première.</summary>
        private IReadOnlyList<LabQuestionResult>? _questionResults;

        /// <summary>Réponses figées par la dernière vérification permise ; null tant qu'elles se modifient.</summary>
        private Dictionary<string, LabAnswer>? _frozenAnswers;

        /// <summary>Minutes déjà passées lors des séances précédentes (copie reprise).</summary>
        private int _elapsedBefore;

        /// <summary>Ouverture de cette séance : le temps passé se compte à partir d'elle.</summary>
        private DateTime _openedAt = DateTime.Now;

        /// <summary>Indices consultés dans la copie reprise.</summary>
        private readonly IReadOnlyList<string> _resumedHints;

        /// <param name="resumed">Copie reprise : sa session, son temps, ses réponses, ses indices et ses vérifications.</param>
        /// <param name="recoveredFrom">Nom de la copie de secours reprise, noté dans la trace d'examen.</param>
        public SmarxLabViewModel(SmarxLab lab, Func<SmarxDocument> work, Action restart, SmarxSubmission? resumed = null, string? recoveredFrom = null)
        {
            Lab = lab;
            _work = work;
            _restart = restart;
            _resumedHints = resumed?.HintsUsed ?? [];
            StartedOn = _openedAt;
            if (resumed != null)
            {
                SessionId = resumed.SessionId;
                StartedOn = resumed.StartedOn;
                _elapsedBefore = Math.Max(0, resumed.ElapsedMinutes ?? 0);
                _studentName = resumed.Student;
                _studentId = resumed.StudentId ?? string.Empty;
                _questionChecksUsed = Math.Max(0, resumed.QuestionChecksUsed);
                // Vérifications épuisées : les réponses de la copie restent figées, avec leur résultat
                if (AnswersLocked)
                {
                    _frozenAnswers = new(resumed.Answers);
                    _questionResults = Lab.Questions.Select(q => LabQuestionGrader.Grade(q, _frozenAnswers.GetValueOrDefault(q.Id))).ToList();
                }
            }
            // Examen : la trace (ouverture notée sur le poste, horloge monotone, autres fenêtres) part dans chaque copie
            Trail = lab.Exam ? new ExamTrailRecorder(SmarxLabService.ExamKey(lab), SessionId, _openedAt, resumed?.Trail, recoveredFrom) : null;
            Build(resumed?.Answers);
        }

        public SmarxLab Lab { get; }
        public Guid SessionId { get; } = Guid.NewGuid();
        public DateTime StartedOn { get; private set; }

        /// <summary>Trace d'examen de cette séance ; null en entraînement.</summary>
        public ExamTrailRecorder? Trail { get; }

        /// <summary>
        /// Temps passé, en minutes. En examen, il compte aussi à l'horloge monotone : reculer l'heure du poste ne le
        /// raccourcit pas.
        /// </summary>
        public int ElapsedMinutes(DateTime now) => _elapsedBefore + (Trail?.SittingMinutes(now) ?? (int)Math.Round((now - _openedAt).TotalMinutes));

        public bool IsExam => Lab.Exam;

        /// <summary>Code de remise de la dernière copie d'examen enregistrée, à recopier sur la feuille d'émargement.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasHandInCode))]
        private string _handInCode = string.Empty;

        public bool HasHandInCode => HandInCode.Length > 0;
        /// <summary>Score, explications et « Recommencer » : hors examen.</summary>
        public bool ShowGrading => !Lab.Exam;
        public bool CanCheck => !Lab.Exam || Lab.ExamCheck;

        public string Title => Lab.Title.Resolve(Text.Culture);
        public string Statement => Lab.Statement.Resolve(Text.Culture);
        public string LevelLabel => Level(Lab);
        /// <summary>Le niveau d'un exercice, dans la langue de l'interface.</summary>
        public static string Level(SmarxLab lab) => lab.Level switch
        {
            LabLevel.Beginner => SmarxText.Instance.T("Débutant", "Beginner"),
            LabLevel.Intermediate => SmarxText.Instance.T("Intermédiaire", "Intermediate"),
            _ => SmarxText.Instance.T("Avancé", "Advanced")
        };
        public string DurationLabel => Text.T($"Durée indicative : {Lab.DurationMinutes} min", $"Suggested time: {Lab.DurationMinutes} min");
        public string ExamNotice => Text.T("Mode examen : pas d'indice ni de score. Enregistrez votre copie, puis rendez le fichier à votre formateur.",
                                           "Exam mode: no hints and no score. Save your copy, then hand the file to your trainer.");

        public IReadOnlyList<SmarxObjectiveItem> Objectives { get; private set; } = [];
        public IReadOnlyList<LabQuestionItem> Questions { get; private set; } = [];
        public bool HasQuestions => Questions.Count > 0;

        [ObservableProperty] private string _scoreLabel = string.Empty;
        [ObservableProperty] private bool _isCompleted;
        [ObservableProperty] private string _studentName = string.Empty;
        [ObservableProperty] private string _studentId = string.Empty;
        [ObservableProperty] private string _submissionStatus = string.Empty;

        public bool HasStudentName => !string.IsNullOrWhiteSpace(StudentName);
        partial void OnStudentNameChanged(string value) => OnPropertyChanged(nameof(HasStudentName));

        /// <summary>Les réponses telles qu'elles s'enregistrent dans la copie ; celles de la dernière vérification une fois figées.</summary>
        public Dictionary<string, LabAnswer> Answers => _frozenAnswers != null ? new(_frozenAnswers) : Questions.ToDictionary(q => q.Id, q => q.Answer);

        public List<string> HintsUsed =>
            Objectives.Where(o => o.HintSeen).Select(o => o.Id).Concat(Questions.Where(q => q.HintSeen).Select(q => q.Id))
                      .Concat(_resumedHints).Distinct().ToList();

        // ─── Vérifications des questions ─────────────────────────────────────────

        /// <summary>« Vérifier » ne regarde que les objectifs : quand il y a des questions, le bouton le dit.</summary>
        public string CheckLabel => HasQuestions ? Text.T("Vérifier les objectifs", "Check objectives") : Text["Lab.Check"];

        /// <summary>Vérifications des questions permises par l'exercice ; null = sans limite.</summary>
        public int? QuestionCheckLimit => Lab.QuestionCheckLimit;

        /// <summary>Vérifications des questions déjà faites.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(QuestionChecksLeft), nameof(AnswersLocked), nameof(CanRunQuestionCheck), nameof(QuestionChecksStatus),
                                  nameof(HasQuestionChecksStatus), nameof(QuestionCheckConfirmation))]
        private int _questionChecksUsed;

        /// <summary>Vérifications des questions qui restent ; null = sans limite.</summary>
        public int? QuestionChecksLeft => QuestionCheckLimit is { } most ? Math.Max(0, most - QuestionChecksUsed) : null;

        /// <summary>
        /// « Vérifier mes réponses » : en entraînement, si le formateur le permet et que l'exercice a le corrigé des
        /// questions (le sujet exporté par Studio ne l'a pas : ses réponses sont corrigées par le formateur).
        /// </summary>
        public bool CanCheckQuestions => !Lab.Exam && QuestionCheckLimit != 0 && Lab.Questions.Any(q => q.HasAnswerKey);

        /// <summary>Plus de vérification des questions : les réponses sont figées.</summary>
        public bool AnswersLocked => CanCheckQuestions && QuestionChecksLeft == 0;

        public bool CanRunQuestionCheck => CanCheckQuestions && !AnswersLocked;

        /// <summary>À côté du bouton : vérifications restantes, réponses figées, ou correction par le formateur.</summary>
        public string QuestionChecksStatus =>
            !HasQuestions || Lab.Exam ? string.Empty
            : !CanCheckQuestions ? Text.T("Vos réponses seront corrigées par le formateur.", "Your answers will be graded by the trainer.")
            : QuestionChecksLeft switch
            {
                null => string.Empty,
                0 => Text.T("Vérifications épuisées : vos réponses sont figées.", "No checks left: your answers are locked."),
                1 => Text.T("Dernière vérification : vos réponses seront ensuite figées.", "Last check: your answers will then be locked."),
                var left => Text.T($"{left} vérifications restantes", $"{left} checks left")
            };

        public bool HasQuestionChecksStatus => QuestionChecksStatus.Length > 0;

        public string QuestionCheckConfirmationTitle => Text["Lab.CheckQuestions"];

        /// <summary>La question posée avant une vérification ; null sans limite, où rien n'est demandé.</summary>
        public string? QuestionCheckConfirmation => QuestionChecksLeft switch
        {
            null => null,
            1 => Text.T("C'est votre dernière vérification : ensuite, vos réponses ne pourront plus être modifiées.\n\nVérifier maintenant ?",
                        "This is your last check: after it, your answers can no longer be changed.\n\nCheck now?"),
            var left => Text.T($"Il vous reste {left} vérifications de vos réponses. Après la dernière, vos réponses seront figées.\n\nVérifier maintenant ?",
                               $"You have {left} answer checks left. After the last one, your answers will be locked.\n\nCheck now?")
        };

        /// <summary>Construit les objectifs et les questions dans la langue courante, en gardant les réponses et les indices vus.</summary>
        private void Build(IReadOnlyDictionary<string, LabAnswer>? answers)
        {
            var culture = Text.Culture;
            var seen = HintsUsed.ToHashSet();
            Objectives = Lab.Objectives.Select(o => new SmarxObjectiveItem(o, culture, !Lab.Exam) { HintSeen = seen.Contains(o.Id) }).ToList();
            Questions = Lab.Questions.Select(q => new LabQuestionItem(q, culture, !Lab.Exam, answers?.GetValueOrDefault(q.Id)) { HintSeen = seen.Contains(q.Id) }).ToList();
            OnPropertyChanged(nameof(Objectives));
            OnPropertyChanged(nameof(Questions));
            OnPropertyChanged(nameof(HasQuestions));
            ShowQuestionResults();
            RefreshScore();
        }

        /// <summary>
        /// La langue a changé : les textes de l'exercice suivent. Les réponses et leur dernière vérification restent ;
        /// la vérification des objectifs est à refaire.
        /// </summary>
        public void Relabel()
        {
            _objectiveResults = null;
            // Le même résultat, dit dans la nouvelle langue : ce n'est pas une vérification de plus
            _questionResults = _questionResults?.Select(r => LabQuestionGrader.Grade(r.Question, r.Answer)).ToList();
            Build(Answers);
            foreach (var name in new[] { nameof(Title), nameof(Statement), nameof(LevelLabel), nameof(DurationLabel), nameof(ExamNotice), nameof(CheckLabel),
                                         nameof(QuestionChecksStatus), nameof(QuestionCheckConfirmation), nameof(QuestionCheckConfirmationTitle) })
                OnPropertyChanged(name);
        }

        /// <summary>Vérifie les objectifs, sans limite. Les questions gardent le résultat de leur dernière vérification.</summary>
        [RelayCommand]
        private void Check()
        {
            if (!CanCheck) return;
            _objectiveResults = SmarxLabGrader.Grade(Lab, _work(), null, Text.Culture).Objectives;
            foreach (var item in Objectives)
            {
                var r = _objectiveResults.Single(o => o.Objective == item.Objective);
                item.Passed = r.Passed;
                item.IsPartial = !r.Passed && r.Fraction > 0;
                // En examen, « Vérifier » dit seulement ce qui est atteint
                item.Feedback = Lab.Exam ? string.Empty : r.Feedback;
            }
            RefreshScore();
        }

        /// <summary>
        /// Vérifie les réponses aux questions : une des vérifications permises. La fenêtre demande confirmation avant
        /// (<see cref="QuestionCheckConfirmation"/>). Après la dernière, les réponses sont figées.
        /// </summary>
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

        /// <summary>Montre le résultat de la dernière vérification de chaque question, et fige les réponses s'il le faut.</summary>
        private void ShowQuestionResults()
        {
            foreach (var item in Questions)
            {
                item.IsLocked = _frozenAnswers != null;
                if (_questionResults?.FirstOrDefault(r => r.Question == item.Question) is not { } r) continue;
                item.Passed = r.Fraction == null ? null : r.Passed;
                item.IsPartial = r.Fraction is > 0 and < 1;
                item.Feedback = r.Feedback;
                item.Explain(AnswersLocked);
            }
        }

        /// <summary>Score : objectifs à leur dernière vérification, questions à la leur.</summary>
        private void RefreshScore()
        {
            var score = Math.Round((_objectiveResults?.Sum(o => o.EarnedPoints) ?? 0) + (_questionResults?.Sum(q => q.EarnedPoints) ?? 0), 2);
            ScoreLabel = Text.T($"{score:0.##} / {Lab.MaxPoints} points", $"{score:0.##} / {Lab.MaxPoints} points");
            IsCompleted = !Lab.Exam && _objectiveResults != null && _objectiveResults.All(o => o.Passed)
                          && (!CanCheckQuestions || _questionResults?.All(q => q.Passed) == true);
        }

        /// <summary>Demande confirmation avant « Recommencer » quand le travail a changé ; null : rien n'est demandé.</summary>
        public Func<Task<bool>>? ConfirmRestart { get; init; }

        /// <summary>La copie vient d'être enregistrée.</summary>
        public event Action? CopySaved;

        /// <summary>
        /// Remet les serveurs de départ. Les réponses et leur dernière vérification restent : recommencer ne rend pas
        /// de vérification.
        /// </summary>
        [RelayCommand]
        private async Task Restart()
        {
            if (Lab.Exam || ConfirmRestart != null && !await ConfirmRestart()) return;
            _restart();
            StartedOn = _openedAt = DateTime.Now;
            _elapsedBefore = 0;
            _objectiveResults = null;
            Build(Answers);
        }

        /// <summary>
        /// La copie à enregistrer : l'exercice reçu, les serveurs de l'apprenant, ses réponses, ses indices et, en examen,
        /// la trace d'examen.
        /// </summary>
        public SmarxSubmission Submission(DateTime? at = null)
        {
            var now = at ?? DateTime.Now;
            var student = StudentName.Trim();
            return new SmarxSubmission
            {
                Student = student,
                StudentId = string.IsNullOrWhiteSpace(StudentId) ? null : StudentId.Trim(),
                LabId = Lab.Id,
                SessionId = SessionId,
                StartedOn = StartedOn,
                SavedAt = now,
                ElapsedMinutes = ElapsedMinutes(now),
                HintsUsed = HintsUsed,
                Answers = Answers,
                QuestionChecksUsed = QuestionChecksUsed,
                Lab = Lab,
                Work = SmarxLabGrader.Clone(_work()),
                Trail = Trail?.Snapshot(student, now)
            };
        }

        public string SuggestedFileName => SmarxLabService.SubmissionFileName(Lab.Id, StudentName);

        /// <summary>La copie est enregistrée (<paramref name="submission"/>, scellée) : en examen, son code de remise s'affiche.</summary>
        public void Saved(string fileName, SmarxSubmission submission)
        {
            SubmissionStatus = Text.T($"Copie enregistrée : {fileName}", $"Copy saved: {fileName}");
            Trail?.RecordSaved(submission.Trail);
            CopySaved?.Invoke();
            // Le code de remise change à chaque enregistrement : l'apprenant recopie le dernier sur la feuille d'émargement
            HandInCode = IsExam ? SMADX.Services.Labs.HandInCode.From(submission.Seal) ?? string.Empty : string.Empty;
        }
    }
}
