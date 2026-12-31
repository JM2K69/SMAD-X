using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMAGX.Labs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>
    /// Un objectif d'un scénario SMAG-X dans Studio : son texte, ses points, et la vérification (sur le poste d'un rôle
    /// ou sur la forge), dont seuls les champs utiles au type s'affichent.
    /// </summary>
    public sealed partial class SmagxObjectiveEditItem : ObservableObject
    {
        private static StudioText Text => StudioText.Instance;
        private readonly SmagxStudioViewModel _owner;

        public SmagxObjectiveEditItem(SmagxObjective model, SmagxStudioViewModel owner)
        {
            Model = model;
            _owner = owner;
        }

        public SmagxObjective Model { get; }
        private SmagxCheck Check => Model.Check;
        private string Culture => _owner.EditCulture;

        public string Title
        {
            get => Model.Title.GetValueOrDefault(Culture) ?? "";
            set { Model.Title[Culture] = value; OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); }
        }

        public string Hint
        {
            get => Model.Hint.GetValueOrDefault(Culture) ?? "";
            set { Model.Hint[Culture] = value; OnPropertyChanged(); }
        }

        public int Points
        {
            get => Model.Points;
            set { Model.Points = Math.Max(0, value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); }
        }

        public bool Guard
        {
            get => Model.Guard;
            set
            {
                Model.Guard = value;
                if (value) Model.Points = 0;
                else if (Model.Points == 0) Model.Points = 1;
                OnPropertyChanged(); OnPropertyChanged(nameof(Points)); OnPropertyChanged(nameof(IsScored)); OnPropertyChanged(nameof(Summary));
            }
        }

        public bool IsScored => !Model.Guard;

        // ─── La vérification ─────────────────────────────────────────────────────

        public static IReadOnlyList<Choice<SmagxCheckType>> TypeChoices() =>
            Enum.GetValues<SmagxCheckType>().Select(t => new Choice<SmagxCheckType>(t, Text[$"Smagx.Check.{t}"])).ToList();

        public Choice<SmagxCheckType> TypeChoice
        {
            get => _owner.CheckTypes.First(c => c.Value == Check.Type);
            set
            {
                if (value == null || value.Value == Check.Type) return;
                Check.Type = value.Value;
                Check.State = null;
                // Un type sur la forge seule n'a pas de rôle ; un type sur un poste en a un
                if (!NeedsRole) Check.Role = null;
                else Check.Role ??= _owner.Roles.FirstOrDefault();
                RefreshAll();
            }
        }

        public string? Role { get => Check.Role; set { Check.Role = Clean(value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public string? Repo { get => Check.Repo; set { Check.Repo = Clean(value); OnPropertyChanged(); } }
        public string? Branch { get => Check.Branch; set { Check.Branch = Clean(value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public string? File { get => Check.File; set { Check.File = Clean(value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public string? TextValue { get => Check.Text; set { Check.Text = string.IsNullOrEmpty(value) ? null : value; OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public string? Key { get => Check.Key; set { Check.Key = Clean(value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public string? Value { get => Check.Value; set { Check.Value = Clean(value); OnPropertyChanged(); } }
        public string? Remote { get => Check.Remote; set { Check.Remote = Clean(value); OnPropertyChanged(); } }
        public string? Project { get => Check.Project; set { Check.Project = Clean(value); OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }
        public int Count { get => Check.Count ?? 1; set { Check.Count = Math.Max(1, value); OnPropertyChanged(); } }

        /// <summary>La forge : gitlab.example (par défaut) ou github.example.</summary>
        public string Host
        {
            get => Check.Host ?? "gitlab.example";
            set { Check.Host = value == "gitlab.example" ? null : value; OnPropertyChanged(); }
        }

        /// <summary>Inverse la vérification : « le fichier ne contient pas… », « la branche n'existe plus ».</summary>
        public bool Not { get => Check.Not; set { Check.Not = value; OnPropertyChanged(); OnPropertyChanged(nameof(Summary)); } }

        // Les champs utiles à chaque type
        private SmagxCheckType T => Check.Type;
        private bool IsForgeOnly => T is SmagxCheckType.ForgeBranch or SmagxCheckType.ForgeFile or SmagxCheckType.ForgeMergeCommit or SmagxCheckType.ForgeTag
            or SmagxCheckType.ForgeProtected;
        private bool IsWork => T is SmagxCheckType.ForgeIssue or SmagxCheckType.ForgePullRequest or SmagxCheckType.ForgeReview;
        public bool NeedsRole => !IsForgeOnly;
        public bool ShowRole => NeedsRole;
        public bool ShowRepo => NeedsRole && !IsWork && T is not (SmagxCheckType.Config or SmagxCheckType.KeyOnForge or SmagxCheckType.KnownHost or SmagxCheckType.ForgeAuthor);
        public bool ShowBranch => T is SmagxCheckType.CommitCount or SmagxCheckType.FileInCommit or SmagxCheckType.BranchExists or SmagxCheckType.OnBranch
            or SmagxCheckType.MergeCommit or SmagxCheckType.CommitMessage or SmagxCheckType.HistoryContains or SmagxCheckType.Tracks
            or SmagxCheckType.ForgeBranch or SmagxCheckType.ForgeFile or SmagxCheckType.ForgeAuthor or SmagxCheckType.ForgeMergeCommit or SmagxCheckType.Synced
            or SmagxCheckType.TagExists or SmagxCheckType.ForgeTag or SmagxCheckType.CommitReverted || IsWork || T == SmagxCheckType.ForgeProtected;
        public bool ShowFile => T is SmagxCheckType.FileInCommit or SmagxCheckType.WorkFile or SmagxCheckType.Ignored or SmagxCheckType.ForgeFile;
        public bool ShowText => T is SmagxCheckType.FileInCommit or SmagxCheckType.WorkFile or SmagxCheckType.CommitMessage or SmagxCheckType.HistoryContains or SmagxCheckType.ForgeFile
            or SmagxCheckType.TagExists or SmagxCheckType.ForgeTag or SmagxCheckType.CommitReverted or SmagxCheckType.ForgeIssue or SmagxCheckType.ForgePullRequest;
        public bool ShowKey => T == SmagxCheckType.Config;
        public bool ShowTagMessage => T is SmagxCheckType.TagExists or SmagxCheckType.ForgeTag;
        public bool ShowCount => T == SmagxCheckType.CommitCount;
        public bool ShowRemote => T == SmagxCheckType.Remote;
        public bool ShowProject => T is SmagxCheckType.Remote or SmagxCheckType.ForgeBranch or SmagxCheckType.ForgeFile or SmagxCheckType.ForgeAuthor
            or SmagxCheckType.ForgeMergeCommit or SmagxCheckType.Synced or SmagxCheckType.ForgeTag || IsWork || T == SmagxCheckType.ForgeProtected;
        public bool ShowHost => ShowProject || T is SmagxCheckType.KeyOnForge or SmagxCheckType.KnownHost;

        public bool ShowIssueFields => T == SmagxCheckType.ForgeIssue;
        public bool ShowApprovals => T == SmagxCheckType.ForgeProtected;
        public bool ShowState => IsWork;

        public string? Label { get => Check.Label; set { Check.Label = Clean(value); OnPropertyChanged(); } }
        public string? Milestone { get => Check.Milestone; set { Check.Milestone = Clean(value); OnPropertyChanged(); } }
        public string? Assignee { get => Check.Assignee; set { Check.Assignee = Clean(value); OnPropertyChanged(); } }

        /// <summary>Approbations demandées par la branche protégée ; 0 : une pull request suffit.</summary>
        public int Approvals { get => Check.Count ?? 0; set { Check.Count = value > 0 ? value : null; OnPropertyChanged(); } }

        /// <summary>L'état attendu, selon ce qui est vérifié : une issue, une pull request ou une relecture ; le premier choix n'en demande aucun.</summary>
        public IReadOnlyList<Choice<SmagxForgeState?>> States => new[] { (SmagxForgeState?)null }.Concat(T switch
        {
            SmagxCheckType.ForgeIssue => [SmagxForgeState.Open, SmagxForgeState.Closed],
            SmagxCheckType.ForgePullRequest => [SmagxForgeState.Open, SmagxForgeState.Merged, SmagxForgeState.Closed],
            SmagxCheckType.ForgeReview => [SmagxForgeState.Approved, SmagxForgeState.ChangesRequested, SmagxForgeState.Commented],
            _ => Array.Empty<SmagxForgeState?>()
        }).Select(s => new Choice<SmagxForgeState?>(s, Text[$"Smagx.State.{s?.ToString() ?? "Any"}"])).ToList();

        public Choice<SmagxForgeState?> StateChoice
        {
            get => States.FirstOrDefault(s => s.Value == Check.State) ?? States[0];
            set { if (value != null) { Check.State = value.Value; OnPropertyChanged(); } }
        }

        /// <summary>La ligne de la liste : numéro, points ou garde, ce qui est vérifié.</summary>
        public string Summary => $"{Model.Id} · {(Model.Guard ? "🛡" : $"{Model.Points} pt")} · {(Title.Length > 0 ? Title : Describe())}";

        public string Describe()
        {
            var who = Check.Role is { } r ? $"{r} : " : "";
            var not = Check.Not ? Text.T("non ", "not ") : "";
            return who + not + Text[$"Smagx.Check.{Check.Type}"] + (Check.Branch is { } b ? $" · {b}" : "") + (Check.File is { } f ? $" · {f}" : "") + (Check.Project is { } p ? $" · {p}" : "");
        }

        public void RefreshAll() => OnPropertyChanged(string.Empty);

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>Une copie SMAG-X dans l'onglet « Copies » : note, indices, objectifs et questions, remarques.</summary>
    public sealed record SmagxSubmissionRow(SmagxGradedSubmission Graded, int MaxPoints, string Culture)
    {
        public SmagxSubmission? Submission => Graded.Submission;
        public SmagxLabResult? Result => Graded.Result;
        public string Student => Graded.Student;
        public string FileName => System.IO.Path.GetFileName(Graded.Path);
        public string SavedAt => Submission?.SavedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "";
        public double Points => Graded.Points;
        public string Grade => Result == null ? "—" : $"{SmagxClassGrader.Format(Points, CultureInfo.GetCultureInfo(Culture))} / {MaxPoints}{(Graded.ToReview > 0 ? " *" : "")}";
        public string Percent => Result != null && MaxPoints > 0 ? $"{100.0 * Points / MaxPoints:0} %" : "";
        public int Hints => Graded.HintsUsed;

        /// <summary>Copie corrigée avec un examen : la colonne « Code de remise » est affichée.</summary>
        public bool IsExam { get; init; }

        /// <summary>
        /// Examen : le code de remise tiré du sceau de la copie, à comparer à celui de la feuille d'émargement (« — » sans
        /// sceau lisible) ; vide hors examen.
        /// </summary>
        public string HandInCode => IsExam ? SMADX.Services.Labs.HandInCode.From(Submission?.Seal) ?? "—" : "";

        public IReadOnlyList<ObjectiveMark> Marks => Result is not { } result ? []
            : result.Objectives.Select(o => new ObjectiveMark(o.Passed == true ? MarkState.Met : o.Passed is null ? MarkState.ToReview : MarkState.Missed,
                    $"{o.Objective.Id} · {o.Objective.Title.Resolve(Culture)}{(o.Feedback.Length > 0 ? " : " + o.Feedback : "")}"))
                .Concat(result.Questions.Select(q => new ObjectiveMark(q.NeedsReview ? MarkState.ToReview : q.Passed ? MarkState.Met : q.EarnedPoints > 0 ? MarkState.Partial : MarkState.Missed,
                    $"{q.Question.Id} · {q.Question.Title.Resolve(Culture)}")))
                .ToList();

        public string Remarks => string.Join(" ", Graded.Issues.Select(i => i.Message));
        public string RemarksColor => Graded.Issues.Any(i => i.Level == LabIssueLevel.Error) ? "#E74C3C"
            : Graded.Issues.Any(i => i.Level == LabIssueLevel.Warning) ? "#F39C12" : "#27AE60";
    }

    /// <summary>
    /// Un scénario SMAG-X ouvert dans Studio : ses textes dans la langue éditée, ses rôles et son départ, ses objectifs
    /// vérifiés sur les postes et la forge, sa validation, son sujet (sans les vérifications pour un examen sans
    /// « Vérifier ») et la correction des copies d'une classe. Des questions s'y ajoutent, comme dans un exercice SMAR-X.
    /// </summary>
    public sealed partial class SmagxStudioViewModel : ObservableObject
    {
        private static StudioText Text => StudioText.Instance;
        private readonly IStudioDialogs _dialogs;
        private readonly Action<string> _status;
        private readonly List<string> _submissionPaths = new();

        public SmagxStudioViewModel(SmagxLab lab, string? filePath, IStudioDialogs dialogs, Action<string> status, string culture)
        {
            Lab = lab;
            _filePath = filePath;
            _dialogs = dialogs;
            _status = status;
            _editCulture = culture;
            foreach (var objective in lab.Objectives) Objectives.Add(Watch(new SmagxObjectiveEditItem(objective, this)));
            foreach (var question in lab.Questions) Questions.Add(Watch(new QuestionItem(question, () => EditCulture)));
            SelectedObjective = Objectives.FirstOrDefault();
            SelectedQuestion = Questions.FirstOrDefault();
            if (Project is { } project)
            {
                if (File.Exists(project.NotesPath)) TeacherNotes = File.ReadAllText(project.NotesPath);
                _submissionPaths.AddRange(project.SubmissionFiles());
                if (_submissionPaths.Count > 0) Regrade();
            }
        }

        public SmagxLabProject? Project => FilePath != null ? SmagxLabProject.Of(FilePath) : null;

        public string? TeacherNotes { get; set; }

        public SmagxLab Lab { get; }

        [ObservableProperty] private string? _filePath;

        // ─── Langue des textes édités ────────────────────────────────────────────

        public IReadOnlyList<Choice<string>> EditCultures { get; } = [new("fr-FR", "Français"), new("en-US", "English")];

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LabTitle), nameof(Statement), nameof(EditCultureChoice))]
        private string _editCulture;

        public Choice<string> EditCultureChoice
        {
            get => EditCultures.First(c => c.Value == EditCulture);
            set { if (value != null) EditCulture = value.Value; }
        }

        partial void OnEditCultureChanged(string value)
        {
            foreach (var o in Objectives) o.RefreshAll();
            foreach (var q in Questions) q.Refresh();
        }

        // ─── Champs généraux ─────────────────────────────────────────────────────

        public string LabId { get => Lab.Id; set { Lab.Id = value.Trim(); OnPropertyChanged(); } }

        public string LabTitle
        {
            get => Lab.Title.GetValueOrDefault(EditCulture) ?? "";
            set { Lab.Title[EditCulture] = value; OnPropertyChanged(); }
        }

        public string Statement
        {
            get => Lab.Statement.GetValueOrDefault(EditCulture) ?? "";
            set { Lab.Statement[EditCulture] = value; OnPropertyChanged(); }
        }

        /// <summary>Le départ, au format des scénarios (« @rôle », « $ commande », « write », « forge », « key », « trust »).</summary>
        public string Setup { get => Lab.Setup; set { Lab.Setup = value.ReplaceLineEndings("\n"); OnPropertyChanged(); } }

        public IReadOnlyList<Choice<LabLevel>> Levels =>
        [
            new(LabLevel.Beginner, Text.T("Débutant", "Beginner")),
            new(LabLevel.Intermediate, Text.T("Intermédiaire", "Intermediate")),
            new(LabLevel.Advanced, Text.T("Avancé", "Advanced"))
        ];

        public Choice<LabLevel> Level
        {
            get => Levels.First(l => l.Value == Lab.Level);
            set { if (value != null) { Lab.Level = value.Value; OnPropertyChanged(); } }
        }

        public int Duration { get => Lab.DurationMinutes; set { Lab.DurationMinutes = Math.Max(1, value); OnPropertyChanged(); } }

        public bool IsExam
        {
            get => Lab.Exam;
            set
            {
                Lab.Exam = value;
                if (!value) Lab.ExamCheck = false;
                OnPropertyChanged(); OnPropertyChanged(nameof(ExamCheck)); OnPropertyChanged(nameof(SubjectNote));
                // Un examen qui reprend un scénario fourni : l'élève l'a en entraînement (voir BuiltInExams)
                if (value && BuiltInExams.Warnings(Lab, Text.Culture) is [var builtIn]) _status(builtIn.Message);
            }
        }
        public bool ExamCheck { get => Lab.ExamCheck; set { Lab.ExamCheck = value && Lab.Exam; OnPropertyChanged(); OnPropertyChanged(nameof(SubjectNote)); } }

        /// <summary>
        /// En entraînement, vérifications des questions permises à l'apprenant (2 par défaut, 0 = aucune). Le défaut
        /// n'est pas écrit dans le fichier ; « Sans limite » garde le nombre précédent pour quand on le décoche.
        /// </summary>
        public int QuestionChecks
        {
            get => Lab.QuestionCheckLimit ?? _questionChecksBeforeUnlimited;
            set
            {
                Lab.QuestionChecks = LabQuestionChecks.Setting(Math.Clamp(value, 0, 99));
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuestionChecksUnlimited));
            }
        }

        private int _questionChecksBeforeUnlimited = LabQuestionChecks.Default;

        /// <summary>Vérifications des questions sans limite.</summary>
        public bool QuestionChecksUnlimited
        {
            get => Lab.QuestionCheckLimit == null;
            set
            {
                if (value == QuestionChecksUnlimited) return;
                if (value)
                {
                    _questionChecksBeforeUnlimited = Lab.QuestionCheckLimit ?? LabQuestionChecks.Default;
                    Lab.QuestionChecks = LabQuestionChecks.Unlimited;
                }
                else
                    Lab.QuestionChecks = LabQuestionChecks.Setting(_questionChecksBeforeUnlimited);
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuestionChecks));
            }
        }

        /// <summary>Ce que contiendra le sujet distribué, selon le mode : entraînement, examen avec ou sans « Vérifier ».</summary>
        public string SubjectNote => !Lab.Exam
            ? Text.T("Entraînement : le sujet garde les vérifications et les indices ; « Vérifier » dit à l'élève ce qui manque.",
                     "Practice: the subject keeps the checks and the hints; Check tells the learner what is missing.")
            : Lab.ExamCheck
                ? Text.T("Examen avec « Vérifier » : le sujet garde les vérifications (le bouton en a besoin), sans indices ni score.",
                         "Exam with Check: the subject keeps the checks (the button needs them), without hints or score.")
                : Text.T("Examen sans « Vérifier » : le sujet n'a ni les vérifications, ni les indices ; l'élève ne peut pas corriger sa copie.",
                         "Exam without Check: the subject has neither the checks nor the hints; the learner cannot grade the copy.");

        public int TotalPoints => Lab.Objectives.Where(o => !o.Guard).Sum(o => o.Points) + Lab.Questions.Sum(q => q.Points);

        /// <summary>Les rôles : « moi » (l'élève seul), ou les deux élèves d'un scénario à deux.</summary>
        public string RolesSummary => string.Join(" ; ", Lab.Roles.Select(r => r.Id == "moi"
            ? Text.T("moi : l'élève, sous sa propre identité", "moi: the learner, under their own identity")
            : $"{r.Id} : {r.Name} <{r.Email}>{(r.Serves ? Text.T(" (sert la forge sur deux SMAG-X)", " (serves the forge on two SMAG-X)") : "")}"));

        public IReadOnlyList<string> Roles => Lab.Roles.Select(r => r.Id).ToList();
        public IReadOnlyList<string> Hosts { get; } = ["gitlab.example", "github.example"];
        public IReadOnlyList<Choice<SmagxCheckType>> CheckTypes { get; } = SmagxObjectiveEditItem.TypeChoices();

        // ─── Objectifs ───────────────────────────────────────────────────────────

        public ObservableCollection<SmagxObjectiveEditItem> Objectives { get; } = new();

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RemoveObjectiveCommand), nameof(MoveObjectiveUpCommand), nameof(MoveObjectiveDownCommand))]
        private SmagxObjectiveEditItem? _selectedObjective;

        private bool HasSelectedObjective => SelectedObjective != null;

        [RelayCommand]
        private void AddObjective()
        {
            var objective = new SmagxObjective
            {
                Points = 1, Title = new LocalizedText { [EditCulture] = "" }, Hint = new LocalizedText { [EditCulture] = "" },
                Check = new SmagxCheck { Type = SmagxCheckType.FileInCommit, Role = Roles.FirstOrDefault() }
            };
            Lab.Objectives.Add(objective);
            var item = Watch(new SmagxObjectiveEditItem(objective, this));
            Objectives.Add(item);
            Renumber();
            SelectedObjective = item;
        }

        [RelayCommand(CanExecute = nameof(HasSelectedObjective))]
        private void RemoveObjective()
        {
            var index = Objectives.IndexOf(SelectedObjective!);
            Lab.Objectives.Remove(SelectedObjective!.Model);
            Objectives.Remove(SelectedObjective);
            Renumber();
            SelectedObjective = Objectives.Count == 0 ? null : Objectives[Math.Min(index, Objectives.Count - 1)];
        }

        [RelayCommand(CanExecute = nameof(HasSelectedObjective))]
        private void MoveObjectiveUp() => MoveObjective(-1);

        [RelayCommand(CanExecute = nameof(HasSelectedObjective))]
        private void MoveObjectiveDown() => MoveObjective(1);

        private void MoveObjective(int delta)
        {
            var item = SelectedObjective!;
            var index = Objectives.IndexOf(item);
            var target = index + delta;
            if (target < 0 || target >= Objectives.Count) return;
            Objectives.Move(index, target);
            Lab.Objectives.RemoveAt(index);
            Lab.Objectives.Insert(target, item.Model);
            Renumber();
            SelectedObjective = item;
        }

        /// <summary>Les identifiants des objectifs : ceux des scénarios fournis (« nom », « depot »…) sont gardés ; un nouvel objectif devient oN.</summary>
        private void Renumber()
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < Objectives.Count; i++)
            {
                var model = Objectives[i].Model;
                if (string.IsNullOrWhiteSpace(model.Id) || !used.Add(model.Id))
                {
                    var n = i + 1;
                    while (!used.Add($"o{n}")) n++;
                    model.Id = $"o{n}";
                }
            }
            foreach (var o in Objectives) o.RefreshAll();
            OnPropertyChanged(nameof(TotalPoints));
        }

        // ─── Questions ───────────────────────────────────────────────────────────

        public ObservableCollection<QuestionItem> Questions { get; } = new();

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RemoveQuestionCommand), nameof(MoveQuestionUpCommand), nameof(MoveQuestionDownCommand))]
        private QuestionItem? _selectedQuestion;

        private bool HasSelectedQuestion => SelectedQuestion != null;

        public IReadOnlyList<Choice<LabQuestionKind>> QuestionKinds => QuestionItem.KindChoices();

        [RelayCommand]
        private void AddQuestion()
        {
            var question = new LabQuestion
            {
                Kind = LabQuestionKind.SingleChoice, Points = 1,
                Title = new LocalizedText { [EditCulture] = Text.T("Nouvelle question", "New question") }, Hint = new LocalizedText { [EditCulture] = "" }
            };
            Lab.Questions.Add(question);
            var item = Watch(new QuestionItem(question, () => EditCulture));
            item.AddChoiceCommand.Execute(null);
            item.AddChoiceCommand.Execute(null);
            Questions.Add(item);
            RenumberQuestions();
            SelectedQuestion = item;
        }

        [RelayCommand(CanExecute = nameof(HasSelectedQuestion))]
        private void RemoveQuestion()
        {
            var index = Questions.IndexOf(SelectedQuestion!);
            Lab.Questions.Remove(SelectedQuestion!.Model);
            Questions.Remove(SelectedQuestion);
            RenumberQuestions();
            SelectedQuestion = Questions.Count == 0 ? null : Questions[Math.Min(index, Questions.Count - 1)];
        }

        /// <summary>
        /// Renumérote les paires d'une association aux identifiants devinables (p1↔a…), après confirmation : les copies
        /// faites sur l'ancien sujet ne se corrigeraient plus pour cette question.
        /// </summary>
        [RelayCommand]
        private async Task RenumberPairsAsync(QuestionItem? question)
        {
            if (question == null || !await _dialogs.ConfirmAsync(Text["Question.RenumberPairs.Title"], Text["Question.RenumberPairs.Message"],
                                                                 Text["Question.RenumberPairs.Accept"], Text["Question.RenumberPairs.Cancel"]))
                return;
            question.RenumberPairs();
            _status(string.Format(Text["Status.PairsRenumbered"], question.Id));
        }

        [RelayCommand(CanExecute = nameof(HasSelectedQuestion))]
        private void MoveQuestionUp() => MoveQuestion(-1);

        [RelayCommand(CanExecute = nameof(HasSelectedQuestion))]
        private void MoveQuestionDown() => MoveQuestion(1);

        private void MoveQuestion(int delta)
        {
            var item = SelectedQuestion!;
            var index = Questions.IndexOf(item);
            var target = index + delta;
            if (target < 0 || target >= Questions.Count) return;
            Questions.Move(index, target);
            Lab.Questions.RemoveAt(index);
            Lab.Questions.Insert(target, item.Model);
            RenumberQuestions();
            SelectedQuestion = item;
        }

        private void RenumberQuestions()
        {
            for (var i = 0; i < Questions.Count; i++) Questions[i].Model.Id = $"q{i + 1}";
            foreach (var q in Questions) q.Refresh();
            OnPropertyChanged(nameof(TotalPoints));
        }

        private T Watch<T>(T item) where T : INotifyPropertyChanged
        {
            item.PropertyChanged += (_, e) => { if (e.PropertyName is "Points" or "Guard" or "") OnPropertyChanged(nameof(TotalPoints)); };
            return item;
        }

        // ─── Validation ──────────────────────────────────────────────────────────

        public ObservableCollection<IssueItem> Issues { get; } = new();

        /// <summary>
        /// Le départ se joue sans erreur ; au départ, aucun objectif noté n'est atteint et les gardes tiennent. Un examen
        /// qui reprend un scénario fourni reçoit un avertissement (voir <see cref="BuiltInExams"/>).
        /// </summary>
        [RelayCommand]
        public void Validate()
        {
            Issues.Clear();
            foreach (var issue in SmagxLabValidator.Check(Lab, Text.Culture).Concat(BuiltInExams.Warnings(Lab, Text.Culture))) Issues.Add(new IssueItem(issue));
            var errors = Issues.Count(i => i.Issue.Level == LabIssueLevel.Error);
            var warnings = Issues.Count(i => i.Issue.Level == LabIssueLevel.Warning);
            _status(string.Format(Text["Status.Validated"], errors, warnings));
        }

        // ─── Fichiers ────────────────────────────────────────────────────────────

        public async Task SaveAsync(bool choosePath)
        {
            var path = FilePath;
            if (choosePath || path == null)
            {
                path = await _dialogs.SaveFileAsync(Text["Menu.SaveAs"], (Lab.Id.Length > 0 ? Lab.Id : "scenario") + SmagxLab.FileExtension, Text["File.SmagxLab"], "*" + SmagxLab.FileExtension);
                if (path == null) return;
            }
            Save(path);
        }

        public void Save(string path)
        {
            if (SmagxLabProject.Of(path) is { } project)
                project.Save(Lab, path, TeacherNotes);
            else
                File.WriteAllText(path, SmagxLabService.Serialize(Lab));
            FilePath = path;
            _status(string.Format(Text["Status.Saved"], Path.GetFileName(path)));
        }

        /// <summary>Le sujet à distribuer : sans corrigé ; en examen, sans indices ; sans « Vérifier », sans les vérifications.</summary>
        public async Task ExportSubjectAsync()
        {
            if (Project is { } project && FilePath != null)
            {
                File.WriteAllText(project.SubjectPath(FilePath), SmagxLabService.SerializeSubject(Lab));
                _status(string.Format(Text["Status.SubjectSaved"], project.SubjectPath(FilePath)));
                return;
            }
            var name = Lab.Id + (EditCulture.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? ".subject" : ".sujet") + SmagxLab.FileExtension;
            if (await _dialogs.SaveFileAsync(Text["Menu.ExportSubject"], name, Text["File.SmagxLab"], "*" + SmagxLab.FileExtension) is not { } path) return;
            File.WriteAllText(path, SmagxLabService.SerializeSubject(Lab));
            _status(string.Format(Text["Status.SubjectSaved"], Path.GetFileName(path)));
        }

        // ─── Copies : corriger une classe ────────────────────────────────────────

        public ObservableCollection<SmagxSubmissionRow> Submissions { get; } = new();

        [ObservableProperty] private string _classSummary = "";

        public bool HasSubmissions => Submissions.Count > 0;

        /// <summary>Copies d'un examen : la liste montre la colonne « Code de remise ».</summary>
        public bool ShowHandInCodes => Submissions.Any(s => s.IsExam);

        [RelayCommand]
        private async Task AddSubmissionsAsync()
        {
            var files = await _dialogs.OpenFilesAsync(Text["Submissions.Add"], Text["File.SmagxSubmission"], "*" + SmagxSubmission.FileExtension);
            AddSubmissions(files);
        }

        /// <summary>Ajoute des copies et corrige tout ; pour un scénario rangé, elles sont d'abord rangées dans 3-copies-rendues.</summary>
        public void AddSubmissions(IEnumerable<string> paths)
        {
            foreach (var path in paths.Select(p => Project?.ImportSubmission(p) ?? Path.GetFullPath(p)))
                if (!_submissionPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
                    _submissionPaths.Add(path);
            Regrade();
        }

        /// <summary>Corrige chaque copie avec l'exercice tel qu'il est ouvert ici : les postes et la forge de la copie sont recréés.</summary>
        [RelayCommand]
        public void Regrade()
        {
            foreach (var path in Project?.SubmissionFiles() ?? [])
                if (!_submissionPaths.Contains(path, StringComparer.OrdinalIgnoreCase))
                    _submissionPaths.Add(path);
            var culture = EditCulture;
            var selected = SelectedSubmission?.Graded.Path;
            _graded = SmagxClassGrader.GradeAll(Lab, _submissionPaths, culture, MarksKeyOfLab);
            Submissions.Clear();
            foreach (var graded in _graded) Submissions.Add(new SmagxSubmissionRow(graded, Lab.MaxPoints, culture) { IsExam = Lab.Exam });
            var count = _graded.Count(g => g.Graded);
            var toReview = _graded.Sum(g => g.ToReview);
            ClassSummary = SmagxClassGrader.Average(_graded) is { } average
                ? Text.T($"{count} copie(s) corrigée(s), moyenne {average:0.#} / {Lab.MaxPoints}.", $"{count} copy(ies) graded, average {average:0.#} / {Lab.MaxPoints}.")
                  + (toReview > 0 ? " " + string.Format(Text["Submissions.ToReview"], toReview) : "")
                : Text["Submissions.None"];

            ObjectiveRates.Clear();
            foreach (var (id, title, points) in Lab.Objectives.Select(o => (o.Id, o.Title.Resolve(culture) + (o.Guard ? Text.T(" (garde)", " (guard)") : ""), o.Points))
                         .Concat(Lab.Questions.Select(q => (q.Id, q.Title.Resolve(culture), q.Points))))
            {
                var (met, graded) = SmagxClassGrader.Success(_graded, id);
                ObjectiveRates.Add(new ObjectiveRate($"{id} · {title}", points,
                    graded > 0 ? $"{met} / {graded} ({100.0 * met / graded:0} %)" : "—", graded > 0 ? 100.0 * met / graded : 0));
            }
            OnPropertyChanged(nameof(HasSubmissions));
            OnPropertyChanged(nameof(ShowHandInCodes));
            OnPropertyChanged(nameof(HasUnsignedMarks));
            SignUnsignedMarksCommand.NotifyCanExecuteChanged();
            SelectedSubmission = Submissions.FirstOrDefault(s => string.Equals(s.Graded.Path, selected, StringComparison.OrdinalIgnoreCase));
            _status(ClassSummary);
        }

        public ObservableCollection<ObjectiveRate> ObjectiveRates { get; } = new();

        // ─── Copie sélectionnée : notes à la main et appréciation ────────────────

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSelectedSubmission))]
        [NotifyCanExecuteChangedFor(nameof(SaveMarksCommand))]
        private SmagxSubmissionRow? _selectedSubmission;

        public bool HasSelectedSubmission => SelectedSubmission is { Graded.Graded: true };

        public ObservableCollection<QuestionMarkItem> SelectedAnswers { get; } = new();

        [ObservableProperty] private string _comment = "";

        partial void OnSelectedSubmissionChanged(SmagxSubmissionRow? value)
        {
            SelectedAnswers.Clear();
            OnPropertyChanged(nameof(SelectedHasUnsignedMarks));
            // Des notes non signées sont reprises pour être relues : « Enregistrer la note » les signe, rien n'est perdu
            var unsigned = value?.Graded.UnsignedMarks;
            Comment = value?.Graded.Marks?.Comment ?? unsigned?.Comment ?? "";
            if (value?.Graded.Result is not { } result) return;
            var pending = SignedMarks.PointsFor(unsigned, result.Questions.Select(q => (q.Question.Id, q.Answer?.Signature() ?? string.Empty)));
            foreach (var q in result.Questions)
                SelectedAnswers.Add(new QuestionMarkItem(q, EditCulture,
                    q.Manual && value.Graded.Marks?.Questions.TryGetValue(q.Question.Id, out var mark) == true ? mark.Points
                    : pending.TryGetValue(q.Question.Id, out var points) ? points : null));
        }

        /// <summary>La copie sélectionnée a des notes non signées : reprises dans le panneau pour être relues, elles ne comptent pas.</summary>
        public bool SelectedHasUnsignedMarks => SelectedSubmission?.Graded.UnsignedMarks != null;

        /// <summary>
        /// Clé qui signe les notes à la main de cet exercice : celle de son dossier 1-formateur, ou la clé locale pour un
        /// exercice enregistré seul ou pas encore enregistré.
        /// </summary>
        private MarksKey MarksKeyOfLab => MarksKey.ForLab(FilePath);

        /// <summary>Des copies ont des notes à la main sans signature valide : elles ne comptent pas.</summary>
        public bool HasUnsignedMarks => _graded.Any(r => r.UnsignedMarks != null);

        /// <summary>
        /// Signe, après confirmation, les notes à la main non signées de la liste : celles d'une version de Studio qui ne
        /// signait pas encore, que le formateur reconnaît comme les siennes. Rien n'est perdu ni signé sans qu'il le demande.
        /// </summary>
        [RelayCommand(CanExecute = nameof(HasUnsignedMarks))]
        private async Task SignUnsignedMarksAsync()
        {
            var rows = _graded.Where(r => r.UnsignedMarks != null && r.Submission != null).ToList();
            if (rows.Count == 0) return;
            if (!await _dialogs.ConfirmAsync(Text["Submissions.SignMarks.Title"],
                    string.Format(Text["Submissions.SignMarks.Message"], rows.Count, string.Join(", ", rows.Select(r => r.Student))),
                    Text["Submissions.SignMarks.Accept"], Text["Submissions.SignMarks.Cancel"]))
                return;
            var key = MarksKeyOfLab;
            try
            {
                foreach (var row in rows)
                    SmagxMarksService.Save(row.UnsignedMarks!, row.Path, key);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _status(string.Format(Text["Status.Error"], ex.Message));
                return;
            }
            Regrade();
            _status(string.Format(Text["Submissions.MarksSigned"], rows.Count));
        }


        [RelayCommand(CanExecute = nameof(HasSelectedSubmission))]
        private void SaveMarks()
        {
            if (SelectedSubmission?.Graded is not { Submission: { } submission } row) return;
            var marks = new SubmissionMarks
            {
                LabId = submission.LabId, SessionId = submission.SessionId,
                Comment = string.IsNullOrWhiteSpace(Comment) ? null : Comment.Trim()
            };
            foreach (var item in SelectedAnswers.Where(a => a.Points is not null))
                marks.Questions[item.Result.Question.Id] = new QuestionMark
                {
                    Points = Math.Clamp(item.Points!.Value, 0, item.Max),
                    Answer = item.Result.Answer?.Signature() ?? string.Empty
                };
            try
            {
                SmagxMarksService.Save(marks, row.Path, MarksKeyOfLab);
                Regrade();
                _status(string.Format(Text["Submissions.MarksSaved"], row.Student));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _status(string.Format(Text["Status.Error"], ex.Message));
            }
        }

        private IReadOnlyList<SmagxGradedSubmission> _graded = [];

        [ObservableProperty] private int _scale = SmagxClassGrader.DefaultScale;

        partial void OnScaleChanged(int value)
        {
            if (value < 1) Scale = 1;
        }

        [RelayCommand]
        private void ClearSubmissions()
        {
            _submissionPaths.Clear();
            _graded = [];
            Submissions.Clear();
            ObjectiveRates.Clear();
            SelectedSubmission = null;
            ClassSummary = Text["Submissions.None"];
            OnPropertyChanged(nameof(HasSubmissions));
            OnPropertyChanged(nameof(ShowHandInCodes));
            OnPropertyChanged(nameof(HasUnsignedMarks));
            SignUnsignedMarksCommand.NotifyCanExecuteChanged();
        }

        [RelayCommand]
        private async Task ExportGradesAsync()
        {
            if ((Project?.GradesPath ?? await _dialogs.SaveFileAsync(Text["Submissions.ExportCsv"], Lab.Id + ".notes.csv", Text["File.Csv"], "*.csv")) is not { } path) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, GradesCsv(), new UTF8Encoding(true));
            _status(string.Format(Text["Status.Saved"], Path.GetFileName(path)));
        }

        private MoodleViewModel? _moodle;

        /// <summary>L'aller-retour avec un devoir Moodle : ZIP des travaux remis, feuille d'évaluation, comptes rendus.</summary>
        public MoodleViewModel Moodle => _moodle ??= new MoodleViewModel(_dialogs, new MoodleSource(
            SmagxSubmission.FileExtension, () => Project?.SubmissionsFolder, paths => AddSubmissions(paths),
            () => _graded.Where(r => r.Graded).Select(r => new MoodleCopy(r.Path, r.Student, r.Scaled(Scale), r.Submission?.SavedAt ?? DateTime.MinValue, r.ToReview, r.Marks?.Comment)).ToList(),
            (copy, pdf) => ADDocumentReportService.MarkdownToPdf(SmagxClassGrader.StudentReport(Lab, _graded.First(r => r.Path == copy), EditCulture, Scale), pdf),
            () => Lab.Id, () => Scale, () => EditCulture, message => _status(message)));

        [RelayCommand]
        private async Task ExportMoodleAsync()
        {
            if ((Project?.MoodlePath ?? await _dialogs.SaveFileAsync(Text["Submissions.ExportMoodle"], Lab.Id + ".moodle.csv", Text["File.Csv"], "*.csv")) is not { } path) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, SmagxClassGrader.MoodleCsv(Lab, _graded, EditCulture, Scale), new UTF8Encoding(false));
            _status(string.Format(Text["Status.Saved"], Path.GetFileName(path)));
        }

        public string GradesCsv() => SmagxClassGrader.Csv(Lab, _graded, EditCulture, Scale);
    }
}
