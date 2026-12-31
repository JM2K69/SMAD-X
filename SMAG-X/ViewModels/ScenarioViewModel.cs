using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using SMAGX.Labs;

namespace SMAGX.ViewModels;

/// <summary>Où se joue un scénario : tous les rôles sur ce SMAG-X, ou un rôle par SMAG-X (celui qui sert la forge, celui qui la rejoint).</summary>
public enum ScenarioMode { Here, Serve, Join }

/// <summary>Un objectif du scénario dans le panneau : texte, rôle, indice, statut après vérification.</summary>
public sealed partial class ScenarioObjectiveItem : ObservableObject
{
    public ScenarioObjectiveItem(SmagxObjective objective, string culture, bool canShowHint, bool showRole)
    {
        Objective = objective;
        Title = objective.Title.Resolve(culture);
        Hint = objective.Hint.Resolve(culture);
        CanShowHint = canShowHint && !string.IsNullOrWhiteSpace(Hint);
        Role = showRole ? objective.Check.Role ?? SmagxText.Instance.T("forge", "forge") : "";
    }

    public SmagxObjective Objective { get; }
    public string Title { get; }
    public string Hint { get; }
    public int Points => Objective.Points;
    public bool IsGuard => Objective.Guard;
    public bool IsScored => !Objective.Guard;
    public bool CanShowHint { get; }

    /// <summary>« alice », « bob », « forge » dans un scénario à deux ; vide sinon.</summary>
    public string Role { get; }

    public bool HasRole => Role.Length > 0;

    [ObservableProperty] private bool _isHintVisible;
    public bool HintSeen { get; set; }
    partial void OnIsHintVisibleChanged(bool value) { if (value) HintSeen = true; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIcon), nameof(StatusColor))]
    private bool? _passed;

    [ObservableProperty] private string _feedback = string.Empty;

    public string StatusIcon => Status.Icon(Passed, false);
    public string StatusColor => Status.Color(Passed, false);

    [RelayCommand]
    private void ToggleHint() { if (CanShowHint) IsHintVisible = !IsHintVisible; }
}

/// <summary>
/// Le panneau du scénario en cours : énoncé, rôle joué, objectifs vérifiés sur « Vérifier » (comme dans SMAD-X ; en
/// examen, seulement si le formateur l'a permis), indices, score. Les commandes Recommencer et Quitter reviennent à la fenêtre principale.
/// </summary>
public sealed partial class ScenarioViewModel : ObservableObject
{
    private static SmagxText Text => SmagxText.Instance;

    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };

    /// <param name="sessionId">La session de travail, dont dérivent les identifiants de machine des postes (<see cref="SmagxWorkSession"/>) ; tirée au hasard si absente.</param>
    /// <param name="resumed">Copie reprise : son temps, ses indices et son nom.</param>
    /// <param name="recoveredFrom">Nom de la copie de secours reprise, noté dans la trace d'examen.</param>
    /// <param name="restarted">Le même scénario, que l'on recommence : ses réponses et leurs vérifications restent.</param>
    public ScenarioViewModel(SmagxLab lab, ScenarioMode mode, Guid? sessionId = null, SmagxSubmission? resumed = null, string? recoveredFrom = null, ScenarioViewModel? restarted = null)
    {
        StartedOn = resumed?.StartedOn ?? _openedAt;
        _elapsedBefore = Math.Max(0, resumed?.ElapsedMinutes ?? 0);
        _resumedHints = resumed?.HintsUsed ?? [];
        Student = resumed?.Student ?? "";
        StudentId = resumed?.StudentId;
        Lab = lab;
        Mode = mode;
        SessionId = sessionId ?? Guid.NewGuid();
        // Examen : la trace (ouverture notée sur le poste, horloge monotone, autres fenêtres) part dans chaque copie
        Trail = lab.Exam ? new ExamTrailRecorder(SmagxLabService.ExamKey(lab), SessionId, _openedAt, resumed?.Trail, recoveredFrom) : null;
        var answers = resumed?.Answers ?? restarted?.Answers;
        ResumeQuestions(answers, resumed?.QuestionChecksUsed ?? restarted?.QuestionChecksUsed ?? 0, restarted?._questionResults);
        Build(answers);
        _clock.Tick += (_, _) => OnPropertyChanged(nameof(ElapsedLabel));
        _clock.Start();
    }

    public SmagxLab Lab { get; }
    public ScenarioMode Mode { get; }
    public DateTime StartedOn { get; }

    /// <summary>Ouverture de cette séance, et minutes déjà passées lors des précédentes (copie reprise).</summary>
    private readonly DateTime _openedAt = DateTime.Now;
    private readonly int _elapsedBefore;
    private readonly List<string> _resumedHints;

    /// <summary>Le nom et l'identifiant donnés au dernier enregistrement de la copie.</summary>
    public string Student { get; private set; }
    public string? StudentId { get; private set; }

    /// <summary>
    /// La session de travail, écrite dans la copie : deux copies de la même session se repèrent à la correction, et
    /// l'identifiant de machine de chaque poste en est dérivé.
    /// </summary>
    public Guid SessionId { get; }

    /// <summary>Trace d'examen de cette séance ; null en entraînement.</summary>
    public ExamTrailRecorder? Trail { get; }

    public int ElapsedMinutes => Elapsed(DateTime.Now);

    /// <summary>
    /// Temps passé, en minutes. En examen, il compte aussi à l'horloge monotone : reculer l'heure du poste ne le
    /// raccourcit pas.
    /// </summary>
    public int Elapsed(DateTime now) => _elapsedBefore + (Trail?.SittingMinutes(now) ?? (int)Math.Round((now - _openedAt).TotalMinutes));

    /// <summary>
    /// La copie à enregistrer au nom de l'élève : le scénario reçu, son travail, les indices consultés, le temps passé
    /// et, en examen, la trace d'examen.
    /// </summary>
    public SmagxSubmission Copy(string student, string? studentId, SmagxWork work, DateTime now)
    {
        var name = student.Trim();
        return new SmagxSubmission
        {
            Student = name, StudentId = string.IsNullOrWhiteSpace(studentId) ? null : studentId.Trim(),
            LabId = Lab.Id, SessionId = SessionId, StartedOn = StartedOn, SavedAt = now,
            ElapsedMinutes = Elapsed(now), Mode = Mode.ToString(), HintsUsed = HintsUsed,
            Answers = Answers, QuestionChecksUsed = QuestionChecksUsed,
            Lab = Lab, Work = work, Trail = Trail?.Snapshot(name, now)
        };
    }

    /// <summary>Code de remise de la dernière copie d'examen enregistrée, à recopier sur la feuille d'émargement.</summary>
    [ObservableProperty] private string _handInCode = "";

    public bool HasHandInCode => HandInCode.Length > 0;
    partial void OnHandInCodeChanged(string value) => OnPropertyChanged(nameof(HasHandInCode));

    /// <summary>La copie est enregistrée (<paramref name="submission"/>, scellée) : en examen, son code de remise s'affiche.</summary>
    public void Saved(string path, SmagxSubmission submission)
    {
        CopyStatus = Text.T($"Copie enregistrée : {Path.GetFileName(path)}", $"Copy saved: {Path.GetFileName(path)}");
        Trail?.RecordSaved(submission.Trail);
        (Student, StudentId) = (submission.Student, submission.StudentId);
        // Le code de remise change à chaque enregistrement : l'élève recopie le dernier sur la feuille d'émargement
        HandInCode = IsExam ? SMADX.Services.Labs.HandInCode.From(submission.Seal) ?? "" : "";
    }

    /// <summary>« 12 min / 25 » : le temps passé et la durée prévue.</summary>
    public string ElapsedLabel => Text.T($"Temps : {ElapsedMinutes} min / {Lab.DurationMinutes}", $"Time: {ElapsedMinutes} min / {Lab.DurationMinutes}");

    public string ExamNotice => Text.T("Mode examen : ni indice ni score. Enregistrez votre copie, puis rendez le fichier à votre formateur.",
        "Exam mode: no hints and no score. Save your copy, then hand the file to your trainer.");

    /// <summary>« Copie enregistrée : … », après « Enregistrer ma copie ».</summary>
    [ObservableProperty] private string _copyStatus = "";

    public bool HasCopyStatus => CopyStatus.Length > 0;
    partial void OnCopyStatusChanged(string value) => OnPropertyChanged(nameof(HasCopyStatus));

    public void Stop() => _clock.Stop();

    public bool IsExam => Lab.Exam;
    public bool ShowGrading => !Lab.Exam;
    public bool CanCheck => !Lab.Exam || Lab.ExamCheck;

    public string Title => Lab.Title.Resolve(Text.Culture);
    /// <summary>L'énoncé, sans son titre « # … » (le panneau l'affiche déjà au-dessus).</summary>
    public string Statement
    {
        get
        {
            var text = Lab.Statement.Resolve(Text.Culture).TrimStart();
            return text.StartsWith("# ") && text.IndexOf('\n') is var end and > 0 ? text[(end + 1)..].TrimStart() : text;
        }
    }
    public string StepLabel => Lab.Step > 0 && Lab.Track is { Length: > 0 } ? Text.T($"Certification, étape {Lab.Step}", $"Certification, step {Lab.Step}") : Lab.Step > 0 ? Text.T($"Scénario {Lab.Step}", $"Scenario {Lab.Step}") : Text.T("Scénario", "Scenario");

    public string LevelLabel => Lab.Level switch
    {
        LabLevel.Beginner => Text.T("Débutant", "Beginner"),
        LabLevel.Intermediate => Text.T("Intermédiaire", "Intermediate"),
        _ => Text.T("Avancé", "Advanced")
    };

    public string ModeLabel => (Lab.IsPair, Mode) switch
    {
        (false, _) => Text.T("Seul", "Alone"),
        (true, ScenarioMode.Here) => Text.T("À deux sur ce SMAG-X", "By two on this SMAG-X"),
        (true, ScenarioMode.Serve) => Text.T("Deux SMAG-X : vous servez la forge", "Two SMAG-X: you serve the forge"),
        _ => Text.T("Deux SMAG-X : vous rejoignez la forge", "Two SMAG-X: you join the forge")
    };

    public string DurationLabel => Text.T($"{Lab.DurationMinutes} min", $"{Lab.DurationMinutes} min");

    public IReadOnlyList<ScenarioObjectiveItem> Objectives { get; private set; } = [];

    [ObservableProperty] private string _scoreLabel = string.Empty;
    [ObservableProperty] private bool _isCompleted;

    /// <summary>Le rappel du rôle joué sur le poste affiché (« Vous jouez Alice : … »), dans un scénario à deux.</summary>
    [ObservableProperty] private string _roleBrief = string.Empty;

    public bool HasRoleBrief => RoleBrief.Length > 0;
    partial void OnRoleBriefChanged(string value) => OnPropertyChanged(nameof(HasRoleBrief));

    public List<string> HintsUsed => Objectives.Where(o => o.HintSeen).Select(o => o.Objective.Id).Concat(Questions.Where(q => q.HintSeen).Select(q => q.Id))
        .Concat(_resumedHints).Distinct().ToList();

    private void Build(IReadOnlyDictionary<string, LabAnswer>? answers)
    {
        var seen = HintsUsed.ToHashSet();
        Objectives = Lab.Objectives.Select(o => new ScenarioObjectiveItem(o, Text.Culture, !Lab.Exam, Lab.IsPair) { HintSeen = seen.Contains(o.Id) }).ToList();
        _objectiveResult = null;
        OnPropertyChanged(nameof(Objectives));
        BuildQuestions(answers, seen);
        RefreshScore();
    }

    /// <summary>
    /// La langue a changé : les textes suivent. La vérification des objectifs est à refaire ; les réponses et leur dernière
    /// vérification restent (le même résultat, dit dans la nouvelle langue, n'en est pas une de plus).
    /// </summary>
    public void Relabel()
    {
        _questionResults = _questionResults?.Select(r => LabQuestionGrader.Grade(r.Question, r.Answer)).ToList();
        Build(Answers);
        foreach (var name in new[] { nameof(Title), nameof(Statement), nameof(StepLabel), nameof(LevelLabel), nameof(ModeLabel), nameof(DurationLabel), nameof(ElapsedLabel), nameof(ExamNotice),
                     nameof(CheckLabel), nameof(QuestionChecksStatus), nameof(QuestionCheckConfirmation) })
            OnPropertyChanged(name);
    }

    /// <summary>Le rôle du poste affiché, rappelé en haut du panneau.</summary>
    public void ShowRole(string? roleId)
    {
        var role = Lab.Roles.FirstOrDefault(r => r.Id == roleId);
        RoleBrief = Lab.IsPair && role is not null
            ? Text.T($"Vous jouez {role.Name} : ", $"You play {role.Name}: ") + role.Brief.Resolve(Text.Culture)
            : "";
    }

    /// <summary>Le résultat du correcteur : chaque objectif prend son statut ; en examen, seulement atteint ou non.</summary>
    public void Apply(SmagxLabResult result)
    {
        foreach (var item in Objectives)
        {
            var r = result.Objectives.Single(o => o.Objective == item.Objective);
            item.Passed = r.Passed;
            item.Feedback = Lab.Exam || r.Passed == true ? "" : r.Feedback;
        }
        _objectiveResult = result with { Questions = [] };
        RefreshScore();
    }
}
