using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;

namespace SMADX.ViewModels
{
    /// <summary>Un objectif de l'exercice dans la fenêtre : texte, indice, statut après vérification.</summary>
    public sealed partial class LabObjectiveItem : ObservableObject
    {
        public LabObjectiveItem(LabObjective objective, string culture, bool canShowHint = true)
        {
            Objective = objective;
            Title = objective.Title.Resolve(culture);
            Hint = objective.Hint.Resolve(culture);
            CanShowHint = canShowHint;
        }

        public LabObjective Objective { get; }
        public string Title { get; }
        public string Hint { get; }
        public int Points => Objective.Points;

        /// <summary>Une garde ne rapporte pas de point : elle est marquée 🛡.</summary>
        public bool IsGuard => Objective.Guard;
        public bool IsScored => !Objective.Guard;

        /// <summary>Faux en mode examen : pas d'indice.</summary>
        public bool CanShowHint { get; }

        [ObservableProperty]
        private bool _isHintVisible;

        /// <summary>Indice consulté au moins une fois, même s'il a été masqué ensuite.</summary>
        public bool HintSeen { get; set; }

        partial void OnIsHintVisibleChanged(bool value)
        {
            if (value) HintSeen = true;
        }

        /// <summary>null = pas encore vérifié.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusIcon))]
        [NotifyPropertyChangedFor(nameof(StatusColor))]
        private bool? _passed;

        /// <summary>Non atteint, mais une part des points est acquise (crédit partiel).</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(StatusIcon))]
        [NotifyPropertyChangedFor(nameof(StatusColor))]
        private bool _isPartial;

        [ObservableProperty]
        private string _feedback = string.Empty;

        public string StatusIcon => Status.Icon(Passed, IsPartial);
        public string StatusColor => Status.Color(Passed, IsPartial);

        [RelayCommand]
        private void ToggleHint()
        {
            if (CanShowHint) IsHintVisible = !IsHintVisible;
        }
    }

    /// <summary>
    /// Fenêtre « Exercice » : énoncé, objectifs, questions, vérification par le correcteur, indices, recommencer,
    /// compte rendu Markdown et copie (.smadx-submission.json) à rendre au formateur. En mode examen,
    /// il n'y a ni indice, ni score, ni « Recommencer » : la copie est enregistrée, et « Vérifier », si le
    /// formateur l'a permis, montre seulement les objectifs atteints. Le temps passé est mesuré.
    /// <para>
    /// Les objectifs se vérifient sans limite. Les questions ont leur propre bouton, « Vérifier mes réponses », qui
    /// ne sert qu'un nombre limité de fois en entraînement (<see cref="LabDefinition.QuestionCheckLimit"/>, 2 par
    /// défaut) : après la dernière vérification, les réponses sont figées. Le compte est gardé dans la copie, et le
    /// score ne reflète que les réponses vérifiées : vérifier les objectifs ne dit rien des réponses changées depuis.
    /// </para>
    /// </summary>
    public sealed partial class LabViewModel : ViewModelBase
    {
        private readonly LabSession _session;
        private readonly LabDefinition _lab;
        private readonly Func<ADRootDocument?> _getCurrent;
        private readonly Func<Task<bool>> _restart;
        private readonly IDialogService _dialogs;
        private readonly Func<DateTime> _clock;
        private readonly LabGrader _grader = new();
        private LabResult? _lastResult;
        private string? _submissionPath;

        /// <summary>Questions à leur dernière vérification ; null avant la première.</summary>
        private IReadOnlyList<LabQuestionResult>? _questionResults;

        /// <summary>Réponses figées par la dernière vérification permise ; null tant qu'elles se modifient.</summary>
        private IReadOnlyDictionary<string, LabAnswer>? _frozenAnswers;

        private static LocalizationService Loc => LocalizationService.Instance;

        /// <param name="session">Exercice en cours et son domaine de départ préparé, référence de la comparaison.</param>
        /// <param name="getCurrent">Document de l'apprenant dans son état actuel.</param>
        /// <param name="restart">Recharge le domaine de départ dans la fenêtre principale ; faux si l'apprenant annule.</param>
        /// <param name="resumed">Copie reprise : nom de l'apprenant, indices déjà consultés et réponses.</param>
        /// <param name="submissionPath">Fichier de la copie reprise, réécrit par « Enregistrer ma copie ».</param>
        public LabViewModel(LabSession session, Func<ADRootDocument?> getCurrent, Func<Task<bool>> restart, IDialogService dialogs,
                            LabSubmission? resumed = null, string? submissionPath = null, Func<DateTime>? clock = null)
        {
            _session = session;
            _lab = session.Lab;
            _getCurrent = getCurrent;
            _restart = restart;
            _dialogs = dialogs;
            _clock = clock ?? (() => DateTime.Now);
            _submissionPath = submissionPath;
            var culture = Loc.CurrentCulture.Name;
            Title = _lab.Title.Resolve(culture);
            Statement = _lab.Statement.Resolve(culture);
            foreach (var objective in _lab.Objectives)
                Objectives.Add(new LabObjectiveItem(objective, culture, canShowHint: !_lab.Exam)
                {
                    HintSeen = resumed?.HintsUsed.Contains(objective.Id) == true
                });
            foreach (var question in _lab.Questions)
                Questions.Add(new LabQuestionItem(question, culture, canShowHint: !_lab.Exam, resumed?.Answers.GetValueOrDefault(question.Id))
                {
                    HintSeen = resumed?.HintsUsed.Contains(question.Id) == true
                });
            _studentName = resumed?.Student ?? string.Empty;
            _studentId = resumed?.StudentId ?? string.Empty;
            _questionChecksUsed = Math.Max(0, resumed?.QuestionChecksUsed ?? 0);
            // Copie reprise après la dernière vérification : les réponses restent figées, avec le résultat déjà vu
            if (AnswersLocked)
            {
                ShowQuestionResults();
                Lock();
                RefreshScore();
            }
        }

        public string Title { get; }
        public string Statement { get; }
        public string LevelLabel => Loc[$"Lab.Level.{_lab.Level}"];
        public string DurationLabel => string.Format(Loc["Lab.Duration"], _lab.DurationMinutes);
        public ObservableCollection<LabObjectiveItem> Objectives { get; } = new();
        public ObservableCollection<LabQuestionItem> Questions { get; } = new();
        public bool HasQuestions => Questions.Count > 0;

        public LabDefinition Lab => _lab;

        public Guid SessionId => _session.SessionId;

        /// <summary>Après chaque enregistrement réussi de la copie.</summary>
        public event Action? Saved;

        /// <summary>Réponses actuelles, par question ; celles de la dernière vérification une fois figées.</summary>
        public IReadOnlyDictionary<string, LabAnswer> Answers() => _frozenAnswers ?? Questions.ToDictionary(q => q.Id, q => q.Answer);

        /// <summary>
        /// Réponses, vérifications du QCM et identité en une ligne : sert à savoir si la copie a des modifications non
        /// enregistrées. Une vérification compte : fermer sans enregistrer ne doit pas la faire oublier sans prévenir.
        /// </summary>
        public string AnswersState() =>
            string.Join("\u001f", Answers().Select(a => $"{a.Key}={a.Value.Signature()}")) + "\u001f" + QuestionChecksUsed + "\u001f" + StudentName + "\u001f" + StudentId;

        private IEnumerable<string> HintsSeen() =>
            Objectives.Where(o => o.HintSeen).Select(o => o.Objective.Id).Concat(Questions.Where(q => q.HintSeen).Select(q => q.Id));

        /// <summary>La copie dans son état actuel (copie de secours), sans l'écrire dans le fichier de l'apprenant.</summary>
        public LabSubmission Snapshot(ADRootDocument work, DateTime now) =>
            _session.ToSubmission(StudentName, work, HintsSeen(), now, Answers(), StudentId, QuestionChecksUsed);

        public bool IsExam => _lab.Exam;

        /// <summary>Code de remise de la dernière copie d'examen enregistrée, à recopier sur la feuille d'émargement.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasHandInCode))]
        private string _handInCode = string.Empty;

        public bool HasHandInCode => HandInCode.Length > 0;

        /// <summary>Score, « Recommencer » et compte rendu : tout sauf en examen.</summary>
        public bool ShowGrading => !IsExam;

        /// <summary>« Vérifier » : hors examen, ou en examen si le formateur l'a permis (objectifs atteints, sans score ni explication).</summary>
        public bool CanCheck => !IsExam || _lab.ExamCheck;

        /// <summary>« Vérifier » ne regarde que les objectifs : quand il y a des questions, le bouton le dit.</summary>
        public string CheckLabel => HasQuestions ? Loc["Lab.CheckObjectives"] : Loc["Lab.Check"];

        /// <summary>Vérifications du QCM permises par l'exercice ; null = sans limite.</summary>
        public int? QuestionCheckLimit => _lab.QuestionCheckLimit;

        /// <summary>Vérifications du QCM déjà faites, séances reprises comprises.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(QuestionChecksLeft), nameof(AnswersLocked), nameof(QuestionChecksStatus), nameof(HasQuestionChecksStatus))]
        [NotifyCanExecuteChangedFor(nameof(CheckQuestionsCommand))]
        private int _questionChecksUsed;

        /// <summary>Vérifications du QCM qui restent ; null = sans limite.</summary>
        public int? QuestionChecksLeft => QuestionCheckLimit is { } most ? Math.Max(0, most - QuestionChecksUsed) : null;

        /// <summary>
        /// « Vérifier mes réponses » : en entraînement, si le formateur le permet et que l'exercice a le corrigé des
        /// questions (un sujet exporté par Studio ne l'a pas : ses réponses sont corrigées par le formateur).
        /// </summary>
        public bool CanCheckQuestions => !IsExam && QuestionCheckLimit != 0 && _lab.Questions.Any(q => q.HasAnswerKey);

        /// <summary>Plus de vérification du QCM : les réponses sont figées.</summary>
        public bool AnswersLocked => CanCheckQuestions && QuestionChecksLeft == 0;

        private bool CanRunQuestionCheck => CanCheckQuestions && !AnswersLocked;

        /// <summary>À côté du bouton : vérifications restantes, réponses figées, ou correction par le formateur.</summary>
        public string QuestionChecksStatus =>
            !HasQuestions || IsExam ? string.Empty
            : !CanCheckQuestions ? Loc["Lab.QuestionChecks.Trainer"]
            : QuestionChecksLeft switch
            {
                null => string.Empty,
                0 => Loc["Lab.QuestionChecks.Spent"],
                1 => Loc["Lab.QuestionChecks.Last"],
                var left => string.Format(Loc["Lab.QuestionChecks.Left"], left)
            };

        public bool HasQuestionChecksStatus => QuestionChecksStatus.Length > 0;

        /// <summary>Temps passé, séances reprises comprises ; rafraîchi par la fenêtre.</summary>
        public int ElapsedMinutes => _session.ElapsedMinutes(_clock());

        public bool IsOverTime => ElapsedMinutes > _lab.DurationMinutes;

        public string ElapsedLabel => string.Format(Loc["Lab.Elapsed"], ElapsedMinutes, _lab.DurationMinutes);

        /// <summary>Appelé périodiquement par la fenêtre : temps passé.</summary>
        public void Tick()
        {
            OnPropertyChanged(nameof(ElapsedMinutes));
            OnPropertyChanged(nameof(ElapsedLabel));
            OnPropertyChanged(nameof(IsOverTime));
        }

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasStudentName))]
        [NotifyCanExecuteChangedFor(nameof(SaveSubmissionCommand))]
        private string _studentName = string.Empty;

        /// <summary>Identifiant de l'apprenant (numéro, adresse), facultatif : il sert à l'export des notes vers Moodle ou l'ENT.</summary>
        [ObservableProperty]
        private string _studentId = string.Empty;

        public bool HasStudentName => !string.IsNullOrWhiteSpace(StudentName);

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ScoreLabel))]
        private double _points;

        [ObservableProperty]
        private bool _isCompleted;

        [ObservableProperty]
        private bool _hasBeenChecked;

        /// <summary>Dernier enregistrement de la copie (ou erreur), vide avant le premier.</summary>
        [ObservableProperty]
        private string _submissionStatus = string.Empty;

        public int MaxPoints => _lab.MaxPoints;
        public string ScoreLabel => string.Format(Loc["Lab.Score"], SubmissionGrader.Format(Points, Loc.CurrentCulture), MaxPoints);
        public int HintsUsed => HintsSeen().Count();

        /// <summary>Vérifie les objectifs, sans limite. Les questions gardent le résultat de leur dernière vérification.</summary>
        [RelayCommand(CanExecute = nameof(CanCheck))]
        private void Check()
        {
            if (_getCurrent()?.Domain is not { } current) return;

            _lastResult = _grader.Grade(_lab, _session.Start.Domain, current, _clock()) with { Questions = QuestionResults() };
            foreach (var result in _lastResult.Objectives)
            {
                var item = Objectives.First(o => o.Objective == result.Objective);
                item.Passed = result.Passed;
                // En examen, ni explication (ce serait un indice) ni crédit partiel (ce serait un score)
                item.IsPartial = !IsExam && result.EarnedPoints > 0;
                item.Feedback = IsExam ? string.Empty : result.Feedback;
            }
            HasBeenChecked = true;
            RefreshScore();
        }

        /// <summary>
        /// Vérifie les réponses aux questions : une des vérifications permises, demandée après confirmation. Après la
        /// dernière, les réponses sont figées. Une copie déjà enregistrée est réécrite aussitôt : rouvrir l'ancienne
        /// version ne rendrait pas la vérification.
        /// </summary>
        [RelayCommand(CanExecute = nameof(CanRunQuestionCheck))]
        private async Task CheckQuestions()
        {
            if (!CanRunQuestionCheck) return;
            if (QuestionChecksLeft is { } left)
            {
                var message = left == 1 ? Loc["Lab.QuestionChecks.Confirm.Last"] : string.Format(Loc["Lab.QuestionChecks.Confirm.Message"], left);
                if (!await _dialogs.ConfirmAsync(Loc["Lab.QuestionChecks.Confirm.Title"], message,
                                                 Loc["Lab.QuestionChecks.Confirm.Yes"], Loc["Lab.QuestionChecks.Confirm.No"]))
                    return;
            }

            ShowQuestionResults();
            QuestionChecksUsed++;
            if (AnswersLocked) Lock();
            if (_lastResult != null) _lastResult = _lastResult with { Questions = QuestionResults() };
            RefreshScore();
            if (_submissionPath != null && HasStudentName) await SaveSubmission();
        }

        /// <summary>Corrige les réponses actuelles et montre le résultat de chaque question.</summary>
        private void ShowQuestionResults()
        {
            var answers = Answers();
            _questionResults = _lab.Questions.Select(q => LabQuestionGrader.Grade(q, answers.GetValueOrDefault(q.Id))).ToList();
            foreach (var result in _questionResults)
            {
                var item = Questions.First(q => q.Question == result.Question);
                item.Passed = result.Fraction is null ? null : result.Passed;
                item.IsPartial = result.EarnedPoints > 0;
                item.Feedback = result.Feedback;
                item.Explain(_frozenAnswers != null);
            }
        }

        /// <summary>Fige les réponses telles qu'elles viennent d'être vérifiées.</summary>
        private void Lock()
        {
            _frozenAnswers = Questions.ToDictionary(q => q.Id, q => q.Answer);
            foreach (var item in Questions)
            {
                item.IsLocked = true;
                item.Explain(true);
            }
        }

        /// <summary>Questions à leur dernière vérification, ou « pas encore vérifiée » avec la réponse actuelle.</summary>
        private IReadOnlyList<LabQuestionResult> QuestionResults()
        {
            if (_questionResults != null) return _questionResults;
            var answers = Answers();
            return _lab.Questions.Select(q => new LabQuestionResult(q, answers.GetValueOrDefault(q.Id), null, Loc["Lab.Report.NotChecked"])).ToList();
        }

        /// <summary>Score : objectifs à leur dernière vérification, questions à la leur.</summary>
        private void RefreshScore()
        {
            var objectives = _lastResult?.Objectives.Sum(o => o.EarnedPoints) ?? 0;
            var questions = _questionResults?.Sum(q => q.EarnedPoints) ?? 0;
            Points = Math.Round(objectives + questions, 2);
            IsCompleted = _lastResult is { ObjectivesCompleted: true }
                          && (!CanCheckQuestions || _questionResults?.All(q => q.Passed) == true);
        }

        /// <summary>Recharge le domaine de départ. Les questions gardent leur dernière vérification : recommencer ne rend pas d'essai.</summary>
        [RelayCommand(CanExecute = nameof(ShowGrading))]
        private async Task Restart()
        {
            if (!await _restart()) return;
            foreach (var item in Objectives)
            {
                item.Passed = null;
                item.IsPartial = false;
                item.Feedback = string.Empty;
                item.IsHintVisible = false;
            }
            foreach (var item in Questions)
                item.IsHintVisible = false;
            HasBeenChecked = false;
            _lastResult = null;
            RefreshScore();
        }

        [RelayCommand(CanExecute = nameof(ShowGrading))]
        private async Task ExportResult()
        {
            Check();
            if (_lastResult == null) return;

            var name = string.IsNullOrWhiteSpace(StudentName) ? Loc["Lab.Export.DefaultStudent"] : StudentName.Trim();
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            var path = await _dialogs.PickSaveFileAsync(Loc["Lab.Export.Title"], $"{LabIds.ForFileName(_lab.Id)}_{name}_{_clock():yyyyMMdd_HHmm}.md", "md",
                new FileFilter(Loc["FileType.Markdown"], "*.md"));
            if (path == null) return;

            await File.WriteAllTextAsync(path, BuildReport(_lastResult), new UTF8Encoding(false));
        }

        /// <summary>
        /// Enregistre la copie : l'exercice reçu, le domaine actuel, les réponses et les indices consultés. Le premier
        /// enregistrement demande le fichier, les suivants le réécrivent.
        /// </summary>
        [RelayCommand(CanExecute = nameof(HasStudentName))]
        private async Task SaveSubmission()
        {
            if (_getCurrent() is not { } work) return;
            var path = _submissionPath ?? await _dialogs.PickSaveFileAsync(Loc["Lab.Submission.Title"],
                LabSubmissionService.SuggestedFileName(_lab.Id, StudentName), "smadx-submission.json",
                new FileFilter(Loc["FileType.Submission"], "*" + LabSubmissionService.FileExtension));
            if (path == null) return;

            var now = _clock();
            try
            {
                var submission = _session.ToSubmission(StudentName, work, HintsSeen(), now, Answers(), StudentId, QuestionChecksUsed);
                await File.WriteAllTextAsync(path, new LabSubmissionService().Serialize(submission), new UTF8Encoding(false));
                _submissionPath = path;
                _session.Trail?.RecordSaved(submission.Trail);
                SubmissionStatus = string.Format(Loc["Lab.Submission.Saved"], path, now.ToString("HH:mm"));
                // Le code de remise change à chaque enregistrement : l'apprenant recopie le dernier sur la feuille d'émargement
                HandInCode = IsExam ? SMADX.Services.Labs.HandInCode.From(submission.Seal) ?? string.Empty : string.Empty;
                Saved?.Invoke();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SubmissionStatus = ex.Message;
            }
        }

        /// <summary>Compte rendu Markdown : identité, score, détail par objectif et par question, indices utilisés.</summary>
        public string BuildReport(LabResult result)
        {
            var culture = Loc.CurrentCulture.Name;
            var numbers = Loc.CurrentCulture;
            var sb = new StringBuilder();
            sb.AppendLine($"# {Title}");
            sb.AppendLine();
            sb.AppendLine($"- **{Loc["Lab.Report.Student"]}** : {(string.IsNullOrWhiteSpace(StudentName) ? "—" : StudentName.Trim())}");
            sb.AppendLine($"- **{Loc["Lab.Report.Lab"]}** : `{_lab.Id}` ({LevelLabel})");
            sb.AppendLine($"- **{Loc["Lab.Report.Date"]}** : {result.GradedAt:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"- **{Loc["Lab.Report.Score"]}** : {SubmissionGrader.Format(result.Points, numbers)} / {result.MaxPoints}");
            sb.AppendLine($"- **{Loc["Lab.Report.Hints"]}** : {HintsUsed}");
            sb.AppendLine($"- **{Loc["Lab.Report.Audit"]}** : {result.Audit.Score} / 100");
            sb.AppendLine();
            sb.AppendLine($"| | {Loc["Lab.Report.Objective"]} | {Loc["Lab.Report.Points"]} | {Loc["Lab.Report.Feedback"]} |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var item in Objectives)
            {
                var r = result.Objectives.First(o => o.Objective == item.Objective);
                var hint = item.HintSeen ? $" ({Loc["Lab.Report.HintUsed"]})" : string.Empty;
                sb.AppendLine($"| {Status.Icon(r.Passed, r.EarnedPoints > 0)} | {Escape(item.Title)}{hint} | {SubmissionGrader.Format(r.EarnedPoints, numbers)} / {item.Points} | {Escape(r.Feedback)} |");
            }
            if (Questions.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"| | {Loc["Lab.Report.Question"]} | {Loc["Lab.Report.Answer"]} | {Loc["Lab.Report.Points"]} | {Loc["Lab.Report.Feedback"]} |");
                sb.AppendLine("|---|---|---|---|---|");
                foreach (var item in Questions)
                {
                    var r = result.Questions.First(q => q.Question == item.Question);
                    var points = r.Fraction is null ? "—" : $"{SubmissionGrader.Format(r.EarnedPoints, numbers)} / {item.Points}";
                    sb.AppendLine($"| {Status.Icon(r.Fraction is null ? null : r.Passed, r.EarnedPoints > 0)} | {Escape(item.Title)} | {Escape(SubmissionGrader.AnswerText(item.Question, r.Answer, culture))} | {points} | {Escape(r.Feedback)} |");
                }
            }
            return sb.ToString();
        }

        private static string Escape(string text) => text.Replace("|", "\\|").Replace("\n", " ");
    }
}
