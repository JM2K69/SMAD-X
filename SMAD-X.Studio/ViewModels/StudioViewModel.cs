using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMARX.Models;
using SMARX.Labs;
using SMARX.Samples;
using SMARX.Services.Labs;
using SMAGX.Labs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Recettes choisies dans la fenêtre « Nouvel exercice à partir d'une recommandation » : une seule, ou plusieurs à combiner.</summary>
    public sealed record RecipeRequest(IReadOnlyList<LabRecipe> Recipes, string Culture, string DomainName,
        WindowsServerVersion Version = WindowsServerProfile.DefaultVersion);

    /// <summary>Un exercice récent, sur l'écran d'accueil : son titre et son dossier (ou son fichier, s'il est enregistré seul).</summary>
    public sealed record RecentLabItem(string Title, string Path)
    {
        /// <summary>Un exercice SMAR-X (son dossier ou son .smarx-lab.json) : l'accueil montre l'icône de SMAR-X.</summary>
        public bool IsSmarx => Path.EndsWith(SmarxLab.FileExtension, StringComparison.OrdinalIgnoreCase) || SmarxLabProject.OfRoot(Path) != null;

        /// <summary>Un scénario SMAG-X (son dossier ou son .smagx-lab.json) : l'accueil montre l'icône de SMAG-X.</summary>
        public bool IsSmagx => Path.EndsWith(SmagxLab.FileExtension, StringComparison.OrdinalIgnoreCase) || SmagxLabProject.OfRoot(Path) != null;
        public bool IsSmadx => !IsSmarx && !IsSmagx;
    }

    /// <summary>Un domaine (.smad-x.json) qui n'a pas pu être lu ; le message dit pourquoi, en clair.</summary>
    public sealed class DomainLoadException(string message) : Exception(message);

    /// <summary>Fenêtres de Studio vues par le ViewModel : sélecteurs de fichiers et choix de la recette.</summary>
    public interface IStudioDialogs
    {
        Task<string?> OpenFileAsync(string title, string filterName, string pattern);
        /// <summary>Plusieurs fichiers (les copies d'une classe) ; liste vide si l'utilisateur annule.</summary>
        Task<IReadOnlyList<string>> OpenFilesAsync(string title, string filterName, string pattern);
        /// <param name="startFolder">Dossier où s'ouvre la fenêtre (null : celui du système).</param>
        Task<string?> PickFolderAsync(string title, string? startFolder = null);
        Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern);
        Task<RecipeRequest?> ChooseRecipeAsync();
        /// <summary>Une recette SMAR-X, l'entreprise et la plateforme ; null si l'utilisateur annule.</summary>
        Task<SmarxRecipeRequest?> ChooseSmarxRecipeAsync();
        /// <summary>Un scénario fourni avec SMAG-X, point de départ d'un exercice ou d'un examen ; null si l'utilisateur annule.</summary>
        Task<SmagxLab?> ChooseSmagxScenarioAsync();
        /// <summary>Avant de fermer, l'exercice a des modifications non enregistrées.</summary>
        Task<UnsavedChoice> AskUnsavedAsync();
        /// <summary>Montre le dossier dans l'explorateur de fichiers.</summary>
        Task ShowFolderAsync(string folder);
        /// <summary>Une question à confirmer ; faux si le formateur annule ou ferme la fenêtre.</summary>
        Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
        /// <summary>
        /// Les exercices à réunir dans un vrai domaine AD (l'exercice ouvert coché d'office) ; null si le formateur annule.
        /// Sans fenêtre (tests, outils), aucun.
        /// </summary>
        Task<IReadOnlyList<LabDefinition>?> ChooseRealAdLabsAsync(LabDefinition? current, IReadOnlyList<LabDefinition> builtIn) =>
            Task.FromResult<IReadOnlyList<LabDefinition>?>(null);
    }

    /// <summary>
    /// SMAD-X Studio : un exercice ouvert, ses textes dans la langue éditée, ses objectifs, sa validation et
    /// la fiche du formateur. Les notes du formateur (la solution) sont enregistrées à côté de l'exercice,
    /// jamais dedans.
    /// </summary>
    public sealed partial class StudioViewModel : ObservableObject
    {
        private readonly IStudioDialogs _dialogs;
        private readonly LabService _labs = new();
        private readonly ADDataService _data = new();

        /// <summary>Domaine corrigé choisi par le formateur (enregistré depuis SMAD-X), utilisé tel quel.</summary>
        private ADObject? _solution;

        /// <summary>
        /// Domaine corrigé de l'exercice, aux dates du départ : généré à partir des recommandations, ou relu à côté
        /// de l'exercice (.solution.smad-x.json). Il est décalé à aujourd'hui, comme le départ, pour la validation.
        /// </summary>
        private ADRootDocument? _fixedDomain;

        public StudioViewModel(IStudioDialogs dialogs, Func<DateTime>? clock = null)
        {
            _dialogs = dialogs;
            Clock = clock ?? (() => DateTime.Now);
            _editCulture = Text.Culture;
            _status = Text["Status.Ready"];
            _classSummary = Text["Submissions.None"];
            LoadRecentLabs();
        }

        public static StudioText Text => StudioText.Instance;
        public Func<DateTime> Clock { get; }

        // ─── Exercice ouvert ─────────────────────────────────────────────────────

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasLab), nameof(IsEmpty), nameof(LabId), nameof(LabTitle), nameof(Statement), nameof(Level), nameof(Duration), nameof(IsExam), nameof(ExamCheck),
            nameof(ExamCloseAudit), nameof(ExamCloseFixGuidance), nameof(ExamCloseAttackPaths), nameof(ExamCloseComparison), nameof(ExamCloseResultantPolicy), nameof(ExamClosePowerShell), nameof(QuestionChecks), nameof(QuestionChecksUnlimited),
                                  nameof(LanguageChoice), nameof(CategoryChoice), nameof(DomainSummary), nameof(TotalPoints))]
        [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(SaveAsCommand), nameof(ExportSheetCommand), nameof(ExportSubjectCommand), nameof(ValidateCommand),
                                    nameof(SuggestCommand), nameof(AddObjectiveCommand), nameof(AddQuestionCommand), nameof(InsertTemplateCommand), nameof(ChooseSolutionCommand), nameof(ProposeSolutionCommand),
                                    nameof(AddSubmissionsCommand), nameof(AddSubmissionFolderCommand), nameof(RegradeSubmissionsCommand))]
        private LabDefinition? _lab;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(Project), nameof(HasProject))]
        [NotifyCanExecuteChangedFor(nameof(ShowProjectFolderCommand))]
        private string? _filePath;
        [ObservableProperty] private string _status;
        [ObservableProperty] private string _notes = "";
        [ObservableProperty] private string _sheetPreview = "";
        [ObservableProperty] private string _solutionLabel = "";

        public bool HasLab => Lab != null;

        /// <summary>L'exercice SMAD-X ouvert, tel qu'il est à l'écran ; null sinon.</summary>
        internal LabDefinition? OpenLab => HasLab ? CurrentLab() : null;

        // ─── Exercice SMAR-X ouvert (à la place d'un exercice SMAD-X) ────────────

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSmarxLab), nameof(IsEmpty))]
        [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(SaveAsCommand), nameof(ExportSubjectCommand))]
        private SmarxStudioViewModel? _smarx;

        public bool HasSmarxLab => Smarx != null;

        // ─── Scénario SMAG-X ouvert ──────────────────────────────────────────────

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasSmagxLab), nameof(IsEmpty))]
        [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(SaveAsCommand), nameof(ExportSubjectCommand))]
        private SmagxStudioViewModel? _smagx;

        public bool HasSmagxLab => Smagx != null;

        /// <summary>Aucun exercice ouvert : l'écran d'accueil.</summary>
        public bool IsEmpty => !HasLab && !HasSmarxLab && !HasSmagxLab;

        /// <summary>Enregistrer et exporter le sujet : l'exercice ouvert, SMAD-X, SMAR-X ou SMAG-X.</summary>
        private bool CanSave => HasLab || HasSmarxLab || HasSmagxLab;

        /// <summary>Ouvre un exercice SMAR-X : il remplace l'exercice ouvert.</summary>
        public void LoadSmarx(SmarxLab lab, string? path)
        {
            Lab = null;
            FilePath = null;
            Smagx = null;
            Smarx = new SmarxStudioViewModel(lab, path, _dialogs, s => Status = s, EditCulture);
        }

        /// <summary>Ouvre un scénario SMAG-X : il remplace l'exercice ouvert.</summary>
        public void LoadSmagx(SmagxLab lab, string? path)
        {
            Lab = null;
            FilePath = null;
            Smarx = null;
            Smagx = new SmagxStudioViewModel(lab, path, _dialogs, s => Status = s, EditCulture);
        }

        /// <summary>
        /// Un nouvel exercice ou examen SMAG-X à partir d'un scénario fourni (son départ, ses objectifs, ses textes), rangé
        /// aussitôt dans son dossier par rôle : on l'adapte, on le marque examen si besoin, puis on distribue le sujet.
        /// </summary>
        [RelayCommand]
        private async Task NewSmagxFromScenarioAsync()
        {
            if (!await ConfirmCloseAsync()) return;
            if (await _dialogs.ChooseSmagxScenarioAsync() is not { } lab) return;
            LoadSmagx(lab, null);
            Smagx!.Validate();
            var settings = StudioSettings.Load();
            var start = settings.LabsFolder is { } last && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (await _dialogs.PickFolderAsync(Text["Create.PickFolder"], start) is not { } chosen)
            {
                Status = Text["Status.CreatedNotSaved"];
                return;
            }
            await RunAsync(() =>
            {
                var project = SmagxLabProject.Create(SmagxLabProject.RootForNew(chosen, Smagx.Lab.Id), Text.Culture);
                Smagx.Save(project.LabPath(Smagx.Lab.Id));
                settings.LabsFolder = Path.GetDirectoryName(project.Root);
                settings.Save();
                RememberSmagxRecent();
                Status = string.Format(Text["Status.CreatedProject"], project.Root);
                return Task.CompletedTask;
            });
        }

        [RelayCommand]
        private async Task OpenSmagxAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.OpenSmagx"], Text["File.SmagxLab"], "*" + SmagxLab.FileExtension) is not { } path) return;
            await OpenSmagxFileAsync(path);
        }

        /// <summary>Ouvre un scénario SMAG-X par son fichier ; rangé par rôle, Studio y retrouve ses notes et ses copies.</summary>
        public async Task OpenSmagxFileAsync(string path)
        {
            if (!await ConfirmCloseAsync()) return;
            await RunAsync(async () =>
            {
                var lab = SmagxLabService.Parse(await File.ReadAllTextAsync(path));
                LoadSmagx(lab, path);
                Status = string.Format(Text["Status.Opened"], Path.GetFileName(path));
                // Le sujet d'un examen sans « Vérifier » n'a pas les vérifications : on corrige avec l'exemplaire
                if (lab.ChecksWithheld) Status = Text["Status.OpenedSubject"];
                else RememberSmagxRecent();
            });
        }

        private void RememberSmagxRecent()
        {
            if (Smagx is not { FilePath: { } path } smagx) return;
            var location = smagx.Project?.Root ?? path;
            var title = smagx.Lab.Title.Resolve(EditCulture) is { Length: > 0 } t ? t : smagx.Lab.Id;
            var settings = StudioSettings.Load();
            settings.RecentLabs.RemoveAll(r => string.Equals(r.Path, location, StringComparison.OrdinalIgnoreCase)
                                                || !Directory.Exists(r.Path) && !File.Exists(r.Path));
            settings.RecentLabs.Insert(0, new RecentLab { Path = location, Title = title });
            if (settings.RecentLabs.Count > MaxRecentLabs)
                settings.RecentLabs.RemoveRange(MaxRecentLabs, settings.RecentLabs.Count - MaxRecentLabs);
            settings.Save();
            LoadRecentLabs();
        }

        /// <summary>Un nouvel exercice SMAR-X sur les serveurs d'exemple de SMAR-X (Linux et Windows).</summary>
        [RelayCommand]
        private void NewSmarxSample()
        {
            LoadSmarx(NewSmarxLab(new SmarxDocument { Linux = [LinuxSamples.FileServer()], Windows = [WindowsSamples.FileServer()] }), null);
            Status = Text["Status.SmarxCreated"];
        }

        /// <summary>
        /// Un nouvel exercice SMAR-X à partir d'une recette : l'exercice, ses serveurs corrigés et les notes du formateur,
        /// rangés aussitôt dans leur dossier par rôle (Studio demande où, comme pour un exercice SMAD-X).
        /// </summary>
        [RelayCommand]
        private async Task NewSmarxFromRecipeAsync()
        {
            if (!await ConfirmCloseAsync()) return;
            if (await _dialogs.ChooseSmarxRecipeAsync() is not { } request) return;
            await RunAsync(() =>
            {
                var created = SmarxRecipes.Create(request.Recipe, request.Organization, request.Culture);
                EditCulture = request.Culture;
                LoadSmarx(created.Lab, null);
                Smarx!.Solution = created.Solution;
                Smarx.SolutionLabel = Text.T("générée avec l'exercice", "generated with the lab");
                Smarx.TeacherNotes = created.TeacherNotes.Resolve(request.Culture);
                Smarx.Validate();
                return Task.CompletedTask;
            });
            if (Smarx == null) return;
            var settings = StudioSettings.Load();
            var start = settings.LabsFolder is { } last && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (await _dialogs.PickFolderAsync(Text["Create.PickFolder"], start) is not { } chosen)
            {
                Status = Text["Status.CreatedNotSaved"];
                return;
            }
            await RunAsync(() =>
            {
                var project = SmarxLabProject.Create(SmarxLabProject.RootForNew(chosen, Smarx.Lab.Id), Text.Culture);
                Smarx.Save(project.LabPath(Smarx.Lab.Id));
                settings.LabsFolder = Path.GetDirectoryName(project.Root);
                settings.Save();
                RememberSmarxRecent();
                Status = string.Format(Text["Status.CreatedProject"], project.Root);
                return Task.CompletedTask;
            });
        }

        /// <summary>Un nouvel exercice SMAR-X sur des serveurs préparés dans SMAR-X (.smar-x.json).</summary>
        [RelayCommand]
        private async Task NewSmarxFromServersAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.NewSmarxFromServers"], Text["File.SmarxServers"], "*" + SmarxDocument.FileExtension) is not { } path) return;
            await RunAsync(async () =>
            {
                LoadSmarx(NewSmarxLab(SmarxDocument.Parse(await File.ReadAllTextAsync(path))), null);
                Status = Text["Status.SmarxCreated"];
            });
        }

        [RelayCommand]
        private async Task OpenSmarxAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.OpenSmarx"], Text["File.SmarxLab"], "*" + SmarxLab.FileExtension) is not { } path) return;
            await OpenSmarxFileAsync(path);
        }

        /// <summary>Ouvre un exercice SMAR-X par son fichier ; rangé par rôle, Studio y retrouve sa solution, ses notes et ses copies.</summary>
        public async Task OpenSmarxFileAsync(string path)
        {
            if (!await ConfirmCloseAsync()) return;
            await RunAsync(async () =>
            {
                var lab = SmarxLabService.Parse(await File.ReadAllTextAsync(path));
                LoadSmarx(lab, path);
                Status = string.Format(Text["Status.Opened"], Path.GetFileName(path));
                // Le sujet d'un examen sans « Vérifier » n'a pas les vérifications : on corrige avec l'exemplaire
                if (lab.ChecksWithheld) Status = Text["Status.OpenedSubject"];
                else RememberSmarxRecent();
            });
        }

        /// <summary>L'exercice SMAR-X ouvert passe en tête des récents : son dossier, ou son fichier s'il est enregistré seul.</summary>
        private void RememberSmarxRecent()
        {
            if (Smarx is not { FilePath: { } path } smarx) return;
            var location = smarx.Project?.Root ?? path;
            var title = smarx.Lab.Title.Resolve(EditCulture) is { Length: > 0 } t ? t : smarx.Lab.Id;
            var settings = StudioSettings.Load();
            settings.RecentLabs.RemoveAll(r => string.Equals(r.Path, location, StringComparison.OrdinalIgnoreCase)
                                                || !Directory.Exists(r.Path) && !File.Exists(r.Path));
            settings.RecentLabs.Insert(0, new RecentLab { Path = location, Title = title });
            if (settings.RecentLabs.Count > MaxRecentLabs)
                settings.RecentLabs.RemoveRange(MaxRecentLabs, settings.RecentLabs.Count - MaxRecentLabs);
            settings.Save();
            LoadRecentLabs();
        }

        private SmarxLab NewSmarxLab(SmarxDocument start) => new()
        {
            Id = "nouvel-exercice",
            Title = new LocalizedText { [EditCulture] = Text.T("Nouvel exercice SMAR-X", "New SMAR-X lab") },
            Statement = new LocalizedText
            {
                [EditCulture] = Text.T("# Titre\n\nLe contexte.\n\n## Le besoin\n\n- qui doit pouvoir faire quoi, sur quoi ;\n- ce que personne d'autre ne doit pouvoir faire.\n",
                                       "# Title\n\nThe context.\n\n## The need\n\n- who must be able to do what, on what;\n- what nobody else must be able to do.\n")
            },
            Start = start
        };

        public ObservableCollection<ObjectiveItem> Objectives { get; } = new();
        public ObservableCollection<QuestionItem> Questions { get; } = new();
        public ObservableCollection<SuggestionItem> Suggestions { get; } = new();
        public ObservableCollection<IssueItem> Issues { get; } = new();

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RemoveObjectiveCommand), nameof(MoveUpCommand), nameof(MoveDownCommand))]
        private ObjectiveItem? _selectedObjective;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RemoveQuestionCommand), nameof(MoveQuestionUpCommand), nameof(MoveQuestionDownCommand))]
        private QuestionItem? _selectedQuestion;

        [ObservableProperty] private bool _showSuggestions;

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
            foreach (var o in Objectives) o.Refresh();
            foreach (var q in Questions) q.Refresh();
            RefreshSheet();
        }

        // ─── Champs généraux ─────────────────────────────────────────────────────

        public string LabId
        {
            get => Lab?.Id ?? "";
            set { if (Lab == null) return; Lab.Id = value.Trim(); OnPropertyChanged(); }
        }

        public string LabTitle
        {
            get => Lab?.Title.GetValueOrDefault(EditCulture) ?? "";
            set { if (Lab == null) return; Lab.Title[EditCulture] = value; OnPropertyChanged(); }
        }

        public string Statement
        {
            get => Lab?.Statement.GetValueOrDefault(EditCulture) ?? "";
            set { if (Lab == null) return; Lab.Statement[EditCulture] = value; OnPropertyChanged(); }
        }

        public IReadOnlyList<Choice<LabLevel>> Levels => Enum.GetValues<LabLevel>()
            .Select(l => new Choice<LabLevel>(l, LocalizationService.Instance.Translate($"Lab.Level.{l}", Text.Culture))).ToList();

        public Choice<LabLevel>? Level
        {
            get => Lab == null ? null : Levels.First(l => l.Value == Lab.Level);
            set { if (Lab == null || value == null) return; Lab.Level = value.Value; OnPropertyChanged(); }
        }

        public int Duration
        {
            get => Lab?.DurationMinutes ?? 0;
            set { if (Lab == null) return; Lab.DurationMinutes = Math.Max(1, value); OnPropertyChanged(); }
        }

        /// <summary>
        /// Mode examen : dans SMAD-X, ni indice, ni score, ni « Recommencer ». Un examen qui reprend un exercice fourni est
        /// signalé dans la barre d'état (voir <see cref="BuiltInExams"/>).
        /// </summary>
        public bool IsExam
        {
            get => Lab?.Exam ?? false;
            set
            {
                if (Lab == null) return;
                Lab.Exam = value;
                OnPropertyChanged();
                RefreshSheet();
                if (value && BuiltInExams.Warnings(CurrentLab(), Text.Culture) is [var builtIn]) Status = builtIn.Message;
            }
        }

        /// <summary>En examen, « Vérifier » montre les objectifs atteints, sans score ni explication.</summary>
        public bool ExamCheck
        {
            get => Lab?.ExamCheck ?? false;
            set { if (Lab == null) return; Lab.ExamCheck = value; OnPropertyChanged(); RefreshSheet(); }
        }

        /// <summary>
        /// En entraînement, vérifications du QCM permises à l'apprenant (2 par défaut, 0 = aucune). Le défaut n'est pas
        /// écrit dans le fichier ; une valeur affichée sans limite garde le nombre précédent pour quand on la remet.
        /// </summary>
        public int QuestionChecks
        {
            get => Lab?.QuestionCheckLimit ?? _questionChecksBeforeUnlimited;
            set
            {
                if (Lab == null) return;
                var checks = Math.Clamp(value, 0, 99);
                Lab.QuestionChecks = checks == LabDefinition.DefaultQuestionChecks ? null : checks;
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuestionChecksUnlimited));
            }
        }

        /// <summary>Nombre affiché quand « Sans limite » est coché, et repris quand on le décoche.</summary>
        private int _questionChecksBeforeUnlimited = LabDefinition.DefaultQuestionChecks;

        /// <summary>Vérifications du QCM sans limite.</summary>
        public bool QuestionChecksUnlimited
        {
            get => Lab != null && Lab.QuestionCheckLimit == null;
            set
            {
                if (Lab == null || value == QuestionChecksUnlimited) return;
                if (value)
                {
                    _questionChecksBeforeUnlimited = Lab.QuestionCheckLimit ?? LabDefinition.DefaultQuestionChecks;
                    Lab.QuestionChecks = LabDefinition.UnlimitedQuestionChecks;
                }
                else
                    Lab.QuestionChecks = _questionChecksBeforeUnlimited == LabDefinition.DefaultQuestionChecks ? null : _questionChecksBeforeUnlimited;
                OnPropertyChanged();
                OnPropertyChanged(nameof(QuestionChecks));
            }
        }

        public bool ExamCloseAudit { get => IsClosedInExam(LabTools.Audit); set => CloseInExam(LabTools.Audit, value); }
        public bool ExamCloseFixGuidance { get => IsClosedInExam(LabTools.FixGuidance); set => CloseInExam(LabTools.FixGuidance, value); }
        public bool ExamCloseAttackPaths { get => IsClosedInExam(LabTools.AttackPaths); set => CloseInExam(LabTools.AttackPaths, value); }
        public bool ExamCloseComparison { get => IsClosedInExam(LabTools.Comparison); set => CloseInExam(LabTools.Comparison, value); }
        public bool ExamCloseResultantPolicy { get => IsClosedInExam(LabTools.ResultantPolicy); set => CloseInExam(LabTools.ResultantPolicy, value); }
        public bool ExamClosePowerShell { get => IsClosedInExam(LabTools.PowerShell); set => CloseInExam(LabTools.PowerShell, value); }

        private bool IsClosedInExam(LabTools tool) => Lab?.ExamClosedTools.HasFlag(tool) ?? false;

        private void CloseInExam(LabTools tool, bool closed, [System.Runtime.CompilerServices.CallerMemberName] string? property = null)
        {
            if (Lab == null) return;
            Lab.ExamClosedTools = closed ? Lab.ExamClosedTools | tool : Lab.ExamClosedTools & ~tool;
            OnPropertyChanged(property);
            RefreshSheet();
        }

        public IReadOnlyList<Choice<string?>> Languages =>
            [new(null, Text["Lab.Language.Both"]), new("fr-FR", "Français"), new("en-US", "English")];

        public Choice<string?>? LanguageChoice
        {
            get => Lab == null ? null : Languages.First(l => l.Value == Lab.Language);
            set
            {
                if (Lab == null || value == null) return;
                Lab.Language = value.Value;
                if (value.Value != null) EditCulture = value.Value;
                OnPropertyChanged();
            }
        }

        public IReadOnlyList<Choice<string?>> Categories =>
            [new(null, Text["Lab.Category.General"]), new(DiscoveryCategory, Text["Lab.Category.Discovery"]), new(PolicyCategory, Text["Lab.Category.Policy"]), new(AttackPathCategory, Text["Lab.Category.AttackPaths"])];

        public Choice<string?>? CategoryChoice
        {
            get => Lab == null ? null : Categories.FirstOrDefault(c => c.Value == Lab.Category) ?? Categories[0];
            set { if (Lab == null || value == null) return; Lab.Category = value.Value; OnPropertyChanged(); }
        }

        public int TotalPoints => Objectives.Where(o => !o.IsGuard).Sum(o => o.Points) + Questions.Sum(q => q.Points);

        public string DomainSummary => Lab == null ? "" : string.Format(Text.T(
            "{0} : {1} objets, {2} chemin(s) d'attaque hors Tier 0, score d'audit {3} / 100",
            "{0}: {1} objects, {2} attack path(s) outside Tier 0, audit score {3} / 100"),
            WindowsServerProfile.NameOf(Lab.Start.Domain.ServerVersion) is { } server ? $"{Lab.Start.Domain.Name} ({server})" : Lab.Start.Domain.Name,
            LabAuthoring.AllObjects(Lab.Start.Domain).Count(),
            new AttackPathService(Lab.Start.Domain, Clock()).PathsOutsideTier0().Count,
            new ADSecurityAuditService().Run(Lab.Start.Domain, Clock()).Score);

        // ─── Listes des champs de vérification ───────────────────────────────────

        public IReadOnlyList<LabCheckType> CheckTypes { get; } = Enum.GetValues<LabCheckType>();
        public IReadOnlyList<AuditSeverity> Severities { get; } = Enum.GetValues<AuditSeverity>();
        public IReadOnlyList<ADObjectType> ObjectTypes { get; } = Enum.GetValues<ADObjectType>();
        public IReadOnlyList<RightCategory> RightCategories { get; } = Enum.GetValues<RightCategory>();
        public IReadOnlyList<ADGroupScope> Scopes { get; } = Enum.GetValues<ADGroupScope>();
        public IReadOnlyList<ADGroupCategory> GroupCategories { get; } = Enum.GetValues<ADGroupCategory>();
        public IReadOnlyList<ADAccountFlags> Flags { get; } = Enum.GetValues<ADAccountFlags>().Where(f => f != ADAccountFlags.None).ToList();
        public IReadOnlyList<string> RuleIds { get; } = AuditRules.All.Select(r => r.Id).ToList();

        /// <summary>
        /// Formes des questions, pour la liste de l'éditeur : une seule liste pour toutes les questions (une liste propre
        /// à chacune, changée avec la question sélectionnée, ferait repousser l'ancienne forme dans la nouvelle question).
        /// </summary>
        public IReadOnlyList<Choice<LabQuestionKind>> QuestionKinds => _questionKinds ??= QuestionItem.KindChoices();
        private IReadOnlyList<Choice<LabQuestionKind>>? _questionKinds;

        /// <summary>Noms des objets du domaine de départ, pour les champs Objet, Groupe, Mandataire et Cible.</summary>
        public ObservableCollection<string> ObjectNames { get; } = new();

        // ─── Créer, ouvrir, enregistrer ──────────────────────────────────────────

        [RelayCommand]
        private async Task NewFromRecipeAsync()
        {
            if (await _dialogs.ChooseRecipeAsync() is not { } request) return;
            await CreateAsync(() =>
            {
                var created = LabRecipes.CreateLab(request.Recipes, request.Culture, request.DomainName, Clock().Date, request.Version);
                Load(created.Lab, null, created.TeacherNotes);
                SetFixedDomain(created.Solution, Text["Validation.FixedDomain.Generated"]);
                EditCulture = request.Culture;
                return Task.CompletedTask;
            });
        }

        /// <summary>
        /// Crée un exercice, puis le range aussitôt dans son dossier : Studio demande où (en proposant le dossier du
        /// précédent), y crée les quatre dossiers par rôle et y enregistre tout. Sans dossier choisi, l'exercice reste
        /// ouvert, à enregistrer plus tard.
        /// </summary>
        private async Task CreateAsync(Func<Task> create)
        {
            if (!await ConfirmCloseAsync()) return;
            var before = Lab;
            await RunAsync(create);
            if (Lab == null || ReferenceEquals(Lab, before)) return;
            Status = await PlaceInFolderAsync()
                ? string.Format(Text["Status.CreatedProject"], Project!.Root)
                : Text["Status.CreatedNotSaved"];
        }

        /// <summary>
        /// Range l'exercice, jamais enregistré, dans un nouveau dossier d'exercice, dans le dossier choisi (proposé : celui
        /// du dernier exercice rangé). Faux si l'utilisateur annule ou si l'écriture échoue.
        /// </summary>
        private async Task<bool> PlaceInFolderAsync()
        {
            var settings = StudioSettings.Load();
            var start = settings.LabsFolder is { } last && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (await _dialogs.PickFolderAsync(Text["Create.PickFolder"], start) is not { } chosen) return false;
            await RunAsync(() =>
            {
                var project = LabProject.Create(LabProject.RootForNew(chosen, LabId), Text.Culture);
                Save(project.LabPath(LabId));
                settings.LabsFolder = Path.GetDirectoryName(project.Root);
                settings.Save();
            });
            return Project != null;
        }

        [RelayCommand]
        private async Task NewFromDomainAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.NewFromDomain"], Text["File.Domain"], "*.smad-x.json") is not { } path) return;
            await NewFromDomainFileAsync(path);
        }

        /// <summary>Nouvel exercice dont le domaine de départ est ce fichier ; le titre vient de son nom.</summary>
        public Task NewFromDomainFileAsync(string path) =>
            CreateAsync(async () =>
            {
                // Un export réel non pseudonymisé : Studio propose de le pseudonymiser (StudioViewModel.Privacy.cs)
                var (document, title) = await ProtectRealDomainAsync(await LoadDocumentAsync(path), Path.GetFileName(path).Split('.')[0]);
                var culture = EditCulture;
                var objectives = LabAuthoring.Suggest(document.Domain, Clock()).Where(s => s.Recommended).Select(s => s.Objective).ToList();
                LabAuthoring.Renumber(objectives);
                var lab = new LabDefinition
                {
                    Id = title, Language = culture, ReferenceDate = Clock().Date,
                    Title = new LocalizedText { [culture] = title },
                    Statement = new LocalizedText { [culture] = LabAuthoring.StatementTemplate(culture, title) },
                    Start = document, Objectives = objectives
                };
                Load(lab, null, "");
            });

        /// <summary>
        /// Fichier donné au lancement : un exercice s'ouvre (ou son dossier), un domaine (envoyé par SMAD-X) devient le
        /// domaine de départ d'un nouvel exercice, la copie d'un exercice fourni avec SMAD-X ouvre cet exercice et se corrige.
        /// Un autre fichier (un projet .csproj passé par « dotnet run », par exemple) n'est pas lu comme un domaine : la barre
        /// d'état dit que rien n'est ouvert.
        /// </summary>
        public Task OpenPathAsync(string path)
        {
            if (Directory.Exists(path))
                return OpenFolderPathAsync(path);
            if (path.EndsWith(LabService.FileExtension, StringComparison.OrdinalIgnoreCase))
                return OpenLabFileAsync(path);
            if (path.EndsWith(SmarxLab.FileExtension, StringComparison.OrdinalIgnoreCase))
                return OpenSmarxFileAsync(path);
            if (path.EndsWith(SmagxLab.FileExtension, StringComparison.OrdinalIgnoreCase))
                return OpenSmagxFileAsync(path);
            if (path.EndsWith(LabSubmissionService.FileExtension, StringComparison.OrdinalIgnoreCase))
                return DropAsync([path]);
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                Status = string.Format(Text["Status.StartupIgnored"], path);
                return Task.CompletedTask;
            }
            return NewFromDomainFileAsync(path);
        }

        [RelayCommand]
        private async Task ConvertScenarioAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.Convert"], Text["File.Domain"], "*.smad-x.json") is not { } path) return;
            await CreateAsync(async () =>
            {
                var document = await LoadDocumentAsync(path);
                var (lab, notes) = LabAuthoring.ConvertScenario(document, EditCulture, Path.GetFileName(path).Split('.')[0], Clock().Date);
                Load(lab, null, notes);
            });
        }

        [RelayCommand]
        private async Task OpenAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Menu.Open"], Text["File.Lab"], "*" + LabService.FileExtension) is not { } path) return;
            await OpenLabFileAsync(path);
        }

        /// <summary>
        /// Ouvre un exercice par son dossier : Studio y retrouve tout ce que la création a rangé (l'exemplaire, le sujet, le
        /// domaine corrigé, les notes) et corrige les copies de 3-copies-rendues.
        /// </summary>
        [RelayCommand]
        private async Task OpenFolderAsync()
        {
            var start = Project is { } project ? Path.GetDirectoryName(project.Root) : StudioSettings.Load().LabsFolder;
            if (await _dialogs.PickFolderAsync(Text["Menu.OpenFolder"], start) is not { } folder) return;
            await OpenFolderPathAsync(folder);
        }

        /// <summary>
        /// Le dossier d'un exercice, ou l'un de ses dossiers par rôle ; un dossier qui ne contient qu'un exercice enregistré
        /// seul (par une version précédente) l'ouvre aussi.
        /// </summary>
        public Task OpenFolderPathAsync(string folder)
        {
            // Un exercice SMAR-X rangé par rôle : son dossier, ou l'un de ses dossiers par rôle
            foreach (var candidate in new[] { folder, Path.GetDirectoryName(Path.GetFullPath(folder)) })
            {
                if (candidate != null && SmarxLabProject.OfRoot(candidate)?.FindLab() is { } smarxLab) return OpenSmarxFileAsync(smarxLab);
                if (candidate != null && SmagxLabProject.OfRoot(candidate)?.FindLab() is { } smagxLab) return OpenSmagxFileAsync(smagxLab);
            }
            if (LabProject.Find(folder)?.FindLab() is { } lab) return OpenLabFileAsync(lab);
            if (Directory.Exists(folder) && Directory.GetFiles(folder, "*" + LabService.FileExtension) is [var single]) return OpenLabFileAsync(single);
            Status = string.Format(Text["Status.NotALabFolder"], folder);
            return Task.CompletedTask;
        }

        // ─── Exercices récents ───────────────────────────────────────────────────

        /// <summary>Les derniers exercices ouverts ou enregistrés, sur l'écran d'accueil : un clic les rouvre.</summary>
        public ObservableCollection<RecentLabItem> RecentLabs { get; } = new();

        public bool HasRecentLabs => RecentLabs.Count > 0;

        private const int MaxRecentLabs = 8;

        private void LoadRecentLabs()
        {
            RecentLabs.Clear();
            foreach (var recent in StudioSettings.Load().RecentLabs.Where(r => Directory.Exists(r.Path) || File.Exists(r.Path)))
                RecentLabs.Add(new RecentLabItem(recent.Title, recent.Path));
            OnPropertyChanged(nameof(HasRecentLabs));
        }

        /// <summary>L'exercice ouvert passe en tête des récents : son dossier, ou son fichier s'il est enregistré seul.</summary>
        private void RememberRecent()
        {
            if (Lab == null || FilePath == null) return;
            var location = Project?.Root ?? FilePath;
            var title = Lab.Title.Resolve(EditCulture) is { Length: > 0 } t ? t : Lab.Id;
            var settings = StudioSettings.Load();
            settings.RecentLabs.RemoveAll(r => string.Equals(r.Path, location, StringComparison.OrdinalIgnoreCase)
                                                || !Directory.Exists(r.Path) && !File.Exists(r.Path));
            settings.RecentLabs.Insert(0, new RecentLab { Path = location, Title = title });
            if (settings.RecentLabs.Count > MaxRecentLabs)
                settings.RecentLabs.RemoveRange(MaxRecentLabs, settings.RecentLabs.Count - MaxRecentLabs);
            settings.Save();
            LoadRecentLabs();
        }

        [RelayCommand]
        private Task OpenRecentAsync(RecentLabItem? recent)
        {
            if (recent == null) return Task.CompletedTask;
            if (Directory.Exists(recent.Path)) return OpenFolderPathAsync(recent.Path);
            if (File.Exists(recent.Path)) return recent.IsSmarx ? OpenSmarxFileAsync(recent.Path) : recent.IsSmagx ? OpenSmagxFileAsync(recent.Path) : OpenLabFileAsync(recent.Path);
            Status = string.Format(Text["Status.NotALabFolder"], recent.Path);
            LoadRecentLabs();
            return Task.CompletedTask;
        }

        // ─── Glisser-déposer ─────────────────────────────────────────────────────

        /// <summary>
        /// Fichiers glissés sur la fenêtre : le dossier d'un exercice (ou son exemplaire) l'ouvre, un domaine crée un exercice,
        /// les copies et les dossiers de copies sont rangés dans 3-copies-rendues de l'exercice ouvert et corrigés. Sans
        /// exercice ouvert, les copies d'un exercice fourni avec SMAD-X ouvrent cet exercice, puis sont corrigées.
        /// </summary>
        public async Task DropAsync(IReadOnlyList<string> paths)
        {
            var labFolder = paths.FirstOrDefault(p => Directory.Exists(p) && (LabProject.Find(p)?.FindLab() != null || SmarxLabProject.OfRoot(p) != null || SmagxLabProject.OfRoot(p) != null) && !IsOpenProject(p));
            var open = labFolder
                ?? paths.FirstOrDefault(p => File.Exists(p) && p.EndsWith(LabService.FileExtension, StringComparison.OrdinalIgnoreCase))
                ?? paths.FirstOrDefault(p => File.Exists(p) && p.EndsWith(SmarxLab.FileExtension, StringComparison.OrdinalIgnoreCase))
                ?? paths.FirstOrDefault(p => File.Exists(p) && p.EndsWith(SmagxLab.FileExtension, StringComparison.OrdinalIgnoreCase))
                ?? paths.FirstOrDefault(p => File.Exists(p) && p.EndsWith(".smad-x.json", StringComparison.OrdinalIgnoreCase));
            if (open != null) await OpenPathAsync(open);

            // Les copies SMAG-X vont au scénario SMAG-X ouvert, corrigées avec lui
            var smagxCopies = paths.Where(p => File.Exists(p) && p.EndsWith(SmagxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase)).ToList();
            if (smagxCopies.Count > 0 && Smagx != null)
            {
                Smagx.AddSubmissions(smagxCopies);
                return;
            }

            var submissions = paths.Where(p => File.Exists(p) && p.EndsWith(LabSubmissionService.FileExtension, StringComparison.OrdinalIgnoreCase)).ToList();
            var folders = paths.Where(p => Directory.Exists(p) && p != labFolder).ToList();
            if (submissions.Count == 0 && folders.Count == 0) return;

            // Les copies de plusieurs exercices (un dossier de devoirs) sont rangées par exercice : voir DropBatchAsync
            var dropped = submissions.Select(p => (Path: Path.GetFullPath(p), From: (string?)null))
                .Concat(folders.SelectMany(f => SubmissionsIn(f).Select(p => (Path: Path.GetFullPath(p), From: (string?)f)))).ToList();
            var batch = new SubmissionBatch(dropped.Select(d => d.Path));
            if (batch.HasSeveralLabs)
            {
                await DropBatchAsync(batch, dropped);
                return;
            }
            _batch = null;
            RefreshBatch();

            string? builtIn = null;
            if (Lab == null)
            {
                // Rien d'ouvert : les copies d'un exercice fourni avec SMAD-X l'ouvrent (un exercice SMAR-X ouvert reste ouvert)
                if (!IsEmpty || dropped.Count == 0)
                {
                    Status = Text["Submissions.OpenLabFirst"];
                    return;
                }
                if (!await OpenBuiltInLabForAsync(dropped.Select(d => d.Path).ToList())) return;
                builtIn = BuiltInTitle(Lab!);
            }
            await RunAsync(() =>
            {
                if (submissions.Count > 0) AddSubmissions(submissions);
                foreach (var folder in folders)
                {
                    var files = Directory.GetFiles(folder, "*" + LabSubmissionService.FileExtension, SearchOption.AllDirectories);
                    if (files.Length > 0) AddSubmissions(files, folder);
                    else Status = string.Format(Text["Status.NotALabFolder"], folder);
                }
            });
            if (builtIn != null)
                Status = string.Format(Text["Submissions.OpenedBuiltIn"], builtIn) + " " + Status;
            SelectedTab = SubmissionsTab;
        }

        /// <summary>Le dossier glissé est dans le dossier de l'exercice déjà ouvert (ses copies, par exemple).</summary>
        private bool IsOpenProject(string folder) =>
            Project is { } project && string.Equals(LabProject.Find(folder)?.Root, project.Root, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// De retour dans Studio : les copies déposées entre-temps dans 3-copies-rendues (depuis l'explorateur, l'ENT ou une
        /// clé USB) sont ajoutées et corrigées, sans « Recorriger ».
        /// </summary>
        public void PickUpNewSubmissions()
        {
            if (Lab == null || Project is not { } project) return;
            if (project.SubmissionFiles().Any(p => !_submissionPaths.Contains(p, StringComparer.OrdinalIgnoreCase)))
                RegradeSubmissions();
        }

        /// <summary>
        /// Ouvre un exercice, avec ses notes et son domaine corrigé. Rangé dans son dossier d'exercice, il retrouve
        /// aussi les copies déposées dans 3-copies-rendues, aussitôt corrigées.
        /// </summary>
        public async Task OpenLabFileAsync(string path)
        {
            if (!await ConfirmCloseAsync()) return;
            await RunAsync(async () =>
            {
                var project = LabProject.Of(path);
                var notesPath = project?.NotesPath ?? NotesPath(path);
                Load(_labs.LoadFile(path), path, File.Exists(notesPath) ? File.ReadAllText(notesPath) : "");
                var solutionPath = project?.SolutionPath ?? SolutionPath(path);
                if (File.Exists(solutionPath))
                {
                    SetFixedDomain(await LoadDocumentAsync(solutionPath), Path.GetFileName(solutionPath));
                    MarkSaved(); // relu avec l'exercice : rien de neuf à enregistrer
                }
                if (Lab!.Language is { } lang) EditCulture = lang;
                Status = string.Format(Text["Status.Opened"], path);
                if (project?.SubmissionFiles() is { Count: > 0 } submissions)
                    AddSubmissions(submissions);
                // Un lot déposé avant a des copies de cet exercice : elles s'y ajoutent
                if (_batch?.Find(Lab.Id) != null)
                {
                    AddBatchCopies();
                    Status = BatchStatus();
                }
                // Le sujet n'a ni indices d'examen ni corrigé, ni (examen sans « Vérifier ») vérifications : on corrige avec l'exemplaire
                if (LabProject.IsHandOut(path) || Lab.ChecksWithheld)
                    Status = Text["Status.OpenedSubject"];
                else
                    RememberRecent();
            });
        }

        /// <summary>Dossier de l'exercice (rangé par rôle), ou null pour un exercice enregistré seul.</summary>
        public LabProject? Project => FilePath != null ? LabProject.Of(FilePath) : null;

        public bool HasProject => Project != null;

        [RelayCommand(CanExecute = nameof(HasProject))]
        private Task ShowProjectFolderAsync() => Project is { } project ? _dialogs.ShowFolderAsync(project.Root) : Task.CompletedTask;

        /// <summary>Jamais enregistré, l'exercice est d'abord rangé dans son dossier (Studio demande où).</summary>
        [RelayCommand(CanExecute = nameof(CanSave))]
        private async Task SaveAsync()
        {
            if (Smarx != null) { await RunAsync(() => Smarx.SaveAsync(false)); RememberSmarxRecent(); return; }
            if (Smagx != null) { await RunAsync(() => Smagx.SaveAsync(false)); RememberSmagxRecent(); return; }
            if (FilePath == null) { await PlaceInFolderAsync(); return; }
            await RunAsync(() => Save(FilePath));
        }

        /// <summary>Range l'exercice dans un dossier choisi : un sous-dossier à son nom, sauf si le dossier est vide.</summary>
        [RelayCommand(CanExecute = nameof(CanSave))]
        private async Task SaveAsAsync()
        {
            if (Smarx != null) { await RunAsync(() => Smarx.SaveAsync(true)); RememberSmarxRecent(); return; }
            if (Smagx != null) { await RunAsync(() => Smagx.SaveAsync(true)); RememberSmagxRecent(); return; }
            var start = Project is { } project ? Path.GetDirectoryName(project.Root) : StudioSettings.Load().LabsFolder;
            if (await _dialogs.PickFolderAsync(Text["Menu.SaveAs"], start) is not { } folder) return;
            await RunAsync(() => SaveToFolder(folder));
        }

        /// <summary>Enregistre l'exercice dans un dossier d'exercice rangé par rôle ; renvoie le chemin de l'exemplaire.</summary>
        public string SaveToFolder(string folder)
        {
            var project = LabProject.Create(LabProject.RootFor(folder, LabId), Text.Culture);
            var path = project.LabPath(LabId);
            Save(path);
            return path;
        }

        /// <summary>
        /// Enregistre l'exercice. Rangé dans son dossier d'exercice, Studio y écrit tout : l'exemplaire, les notes du
        /// formateur, le domaine corrigé, la fiche formateur, le sujet à distribuer et le LISEZMOI. Enregistré seul,
        /// il écrit à côté les notes (.notes.md) et le domaine corrigé (.solution.smad-x.json).
        /// </summary>
        public void Save(string path)
        {
            if (Lab == null) return;
            CurrentLab();
            if (LabProject.Of(path) is { } project)
            {
                // Renommé, l'exercice change de nom de fichier, et son dossier aussi s'il portait l'ancien
                var saved = project.Save(Lab, path, Notes, _fixedDomain, Clock());
                FilePath = saved;
                if (LabProject.Of(saved) is { } moved && moved.Root != project.Root)
                    MoveSubmissions(project.Root, moved.Root);
                Status = string.Format(Text["Status.SavedProject"], Project!.Root);
                MarkSaved();
                RememberRecent();
                return;
            }
            _labs.SaveFile(Lab, path);
            var notesPath = NotesPath(path);
            if (!string.IsNullOrWhiteSpace(Notes))
                File.WriteAllText(notesPath, Notes.ReplaceLineEndings("\n"));
            else if (File.Exists(notesPath))
                File.Delete(notesPath);
            if (_fixedDomain != null)
                File.WriteAllText(SolutionPath(path), System.Text.Json.JsonSerializer.Serialize(_fixedDomain, ADDataService.SerializerOptions));
            FilePath = path;
            Status = string.Format(Text["Status.Saved"], path);
            MarkSaved();
            RememberRecent();
        }

        /// <summary>Exercice et notes au dernier enregistrement (ou à l'ouverture).</summary>
        private string? _savedSnapshot;

        /// <summary>Change avec le domaine corrigé : en proposer ou en choisir un est une modification à enregistrer.</summary>
        private int _solutionVersion;

        private string Snapshot() => Lab == null ? string.Empty
            : System.Text.Json.JsonSerializer.Serialize(CurrentLab(), ADDataService.SerializerOptions) + "\n" + Notes + "\n" + _solutionVersion;

        private void MarkSaved() => _savedSnapshot = Snapshot();

        public bool HasUnsavedChanges => Lab != null && Snapshot() != _savedSnapshot;

        /// <summary>Avant de fermer Studio : vrai si la fenêtre peut se fermer (rien à perdre, enregistré, ou abandonné).</summary>
        public async Task<bool> ConfirmCloseAsync()
        {
            if (!HasUnsavedChanges) return true;
            switch (await _dialogs.AskUnsavedAsync())
            {
                case UnsavedChoice.Discard:
                    return true;
                case UnsavedChoice.Save:
                    await SaveCommand.ExecuteAsync(null);
                    return !HasUnsavedChanges;
                default:
                    return false;
            }
        }

        /// <summary>« X.smadx-lab.json » → « X.smadx-lab.notes.md ».</summary>
        public static string NotesPath(string labPath) => WithoutJson(labPath) + ".notes.md";

        /// <summary>« X.smadx-lab.json » → « X.smadx-lab.solution.smad-x.json » : un domaine, qui s'ouvre dans SMAD-X.</summary>
        public static string SolutionPath(string labPath) => WithoutJson(labPath) + ".solution.smad-x.json";

        private static string WithoutJson(string path) =>
            path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? path[..^".json".Length] : path;

        /// <summary>
        /// Sujet à distribuer : l'exercice sans le corrigé des questions et, pour un examen, sans les indices. L'exemplaire
        /// ouvert dans Studio, lui, garde tout : c'est avec lui que les copies se corrigent.
        /// </summary>
        /// <remarks>
        /// Rangé dans son dossier, l'exercice est enregistré et le sujet écrit dans 2-a-distribuer, sans rien demander :
        /// le sujet et l'exemplaire qui corrigera les copies restent ainsi identiques.
        /// </remarks>
        [RelayCommand(CanExecute = nameof(CanSave))]
        private async Task ExportSubjectAsync()
        {
            if (Smarx != null) { await RunAsync(() => Smarx.ExportSubjectAsync()); return; }
            if (Smagx != null) { await RunAsync(() => Smagx.ExportSubjectAsync()); return; }
            if (FilePath == null && !await PlaceInFolderAsync()) return;
            if (Project != null)
            {
                await RunAsync(() =>
                {
                    Save(FilePath!);
                    Status = string.Format(Text["Status.SubjectInProject"], Project!.SubjectPath(FilePath!));
                });
                return;
            }
            if (await _dialogs.SaveFileAsync(Text["Menu.ExportSubject"], LabService.SubjectFileName(LabId, EditCulture), Text["File.Lab"], "*" + LabService.FileExtension) is not { } path) return;
            await RunAsync(() => ExportSubject(path));
        }

        public void ExportSubject(string path)
        {
            if (Lab == null) return;
            if (FilePath != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(FilePath), StringComparison.OrdinalIgnoreCase))
            {
                Status = Text["Status.SubjectOverMaster"];
                return;
            }
            _labs.SaveSubject(CurrentLab(), path);
            Status = string.Format(Text["Status.SubjectSaved"], path);
        }

        /// <remarks>Rangé dans son dossier, l'exercice est enregistré et la fiche écrite dans 1-formateur, sans rien demander.</remarks>
        [RelayCommand(CanExecute = nameof(HasLab))]
        private async Task ExportSheetAsync()
        {
            if (FilePath == null && !await PlaceInFolderAsync()) return;
            if (Project != null)
            {
                await RunAsync(() =>
                {
                    Save(FilePath!);
                    Status = string.Format(Text["Status.SheetInProject"], Project!.SheetPath);
                });
                return;
            }
            var suggested = LabId + Text.T(".formateur.md", ".trainer.md");
            if (await _dialogs.SaveFileAsync(Text["Menu.ExportSheet"], suggested, Text["File.Markdown"], "*.md") is not { } path) return;
            await RunAsync(() =>
            {
                File.WriteAllText(path, LabValidator.TeacherSheet(CurrentLab(), EditCulture, Notes, Clock(), SolutionDomain()));
                Status = string.Format(Text["Status.Saved"], path);
            });
        }

        private Task<ADRootDocument> LoadDocumentAsync(string path) => LoadDomainAsync(path);

        /// <summary>Lit un domaine ; une erreur dit pourquoi, dans la langue de Studio (<see cref="DomainLoadException"/>).</summary>
        internal static async Task<ADRootDocument> LoadDomainAsync(string path)
        {
            var result = await new ADDataService().LoadDocumentAsync(path);
            return result.Document ?? throw new DomainLoadException(LoadFailureMessage(result, path, StudioText.Instance.French));
        }

        /// <summary>
        /// Pourquoi un domaine (.smad-x.json) n'a pas pu être lu, en clair et avec le fichier en cause : introuvable (le
        /// chemin complet), illisible, d'une version plus récente, ou pas un domaine SMAD-X (avec le détail technique).
        /// La ligne de commande l'écrit en anglais.
        /// </summary>
        public static string LoadFailureMessage(DocumentLoadResult result, string path, bool french)
        {
            string T(string fr, string en) => french ? fr : en;
            var name = Path.GetFileName(path);
            var detail = string.IsNullOrWhiteSpace(result.Error) ? "" : T($" Détail : {result.Error}", $" Detail: {result.Error}");
            return result.Status switch
            {
                DocumentLoadStatus.NotFound => string.Format(T("Fichier introuvable : {0}. A-t-il été déplacé, renommé ou supprimé ?",
                                                               "File not found: {0}. Was it moved, renamed or deleted?"), path),
                DocumentLoadStatus.Unreadable => string.Format(T("Impossible de lire {0} : il est peut-être ouvert dans un autre programme, ou protégé.",
                                                                 "Cannot read {0}: it may be open in another program, or protected."), name) + detail,
                DocumentLoadStatus.TooNew => string.Format(T("{0} vient d'une version plus récente de SMAD-X (format v{1} ; cette version lit jusqu'au format v{2}). Mettez Studio à jour pour l'ouvrir.",
                                                             "{0} comes from a newer version of SMAD-X (format v{1}; this version reads up to format v{2}). Update Studio to open it."),
                                                           name, result.FileVersion, ADRootDocument.CurrentVersion),
                _ => string.Format(T("{0} n'est pas un domaine SMAD-X : choisissez un fichier .smad-x.json enregistré par SMAD-X.",
                                     "{0} is not a SMAD-X domain: choose a .smad-x.json file saved by SMAD-X."), name) + detail
            };
        }

        /// <summary>Affiche un exercice : objectifs, noms d'objets du domaine, aperçu de la fiche.</summary>
        public void Load(LabDefinition lab, string? path, string notes)
        {
            // Copie d'abord : l'aperçu de la fiche, rafraîchi par Notes, réécrit lab.Objectives depuis la liste affichée
            var objectives = lab.Objectives.ToList();
            var questions = lab.Questions.ToList();
            Objectives.Clear();
            Questions.Clear();
            Smarx = null;
            Smagx = null;
            Lab = lab;
            FilePath = path;
            Notes = notes;
            _solution = null;
            _fixedDomain = null;
            SolutionLabel = Text["Validation.NoSolution"];
            foreach (var o in objectives)
                Objectives.Add(NewItem(o));
            lab.Objectives = objectives;
            foreach (var q in questions)
                Questions.Add(NewQuestion(q));
            lab.Questions = questions;
            ObjectNames.Clear();
            ObjectNames.Add(AttackPathService.AnyUserId);
            foreach (var name in LabAuthoring.AllObjects(lab.Start.Domain).Select(o => o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
                ObjectNames.Add(name);
            Suggestions.Clear();
            ShowSuggestions = false;
            Issues.Clear();
            ResetSubmissions();
            SelectedObjective = Objectives.FirstOrDefault();
            SelectedQuestion = Questions.FirstOrDefault();
            OnPropertyChanged(nameof(TotalPoints));
            RefreshSheet();
            // Un exercice tout juste créé (recette, conversion) n'est pas encore enregistré
            if (path != null) MarkSaved();
            else _savedSnapshot = string.Empty;
        }

        private ObjectiveItem NewItem(LabObjective o)
        {
            var item = new ObjectiveItem(o, () => EditCulture);
            item.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ObjectiveItem.Points)) OnPropertyChanged(nameof(TotalPoints)); };
            return item;
        }

        private QuestionItem NewQuestion(LabQuestion q)
        {
            var item = new QuestionItem(q, () => EditCulture);
            item.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(QuestionItem.Points)) OnPropertyChanged(nameof(TotalPoints)); };
            return item;
        }

        private LabDefinition CurrentLab()
        {
            Lab!.Objectives = Objectives.Select(o => o.Model).ToList();
            Lab.Questions = Questions.Select(q => q.Model).ToList();
            return Lab;
        }

        // ─── Questions ───────────────────────────────────────────────────────────

        [RelayCommand(CanExecute = nameof(HasLab))]
        private void AddQuestion()
        {
            var question = new LabQuestion
            {
                Kind = LabQuestionKind.SingleChoice, Points = 1,
                Title = new LocalizedText { [EditCulture] = Text.T("Nouvelle question", "New question") }, Hint = new LocalizedText { [EditCulture] = "" }
            };
            var item = NewQuestion(question);
            item.AddChoiceCommand.Execute(null);
            item.AddChoiceCommand.Execute(null);
            Questions.Add(item);
            RenumberQuestions();
            SelectedQuestion = item;
        }

        private bool HasSelectedQuestion => SelectedQuestion != null;

        [RelayCommand(CanExecute = nameof(HasSelectedQuestion))]
        private void RemoveQuestion()
        {
            var index = Questions.IndexOf(SelectedQuestion!);
            Questions.Remove(SelectedQuestion!);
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
            Status = string.Format(Text["Status.PairsRenumbered"], question.Id);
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
            RenumberQuestions();
            SelectedQuestion = item;
        }

        /// <summary>Questions numérotées q1, q2… dans l'ordre.</summary>
        private void RenumberQuestions()
        {
            for (var i = 0; i < Questions.Count; i++)
                Questions[i].Model.Id = $"q{i + 1}";
            foreach (var q in Questions) q.Refresh();
            OnPropertyChanged(nameof(TotalPoints));
        }

        // ─── Énoncé ──────────────────────────────────────────────────────────────

        [RelayCommand(CanExecute = nameof(HasLab))]
        private void InsertTemplate() => Statement = LabAuthoring.StatementTemplate(EditCulture, LabTitle);

        // ─── Objectifs ───────────────────────────────────────────────────────────

        [RelayCommand(CanExecute = nameof(HasLab))]
        private void AddObjective()
        {
            var objective = new LabObjective
            {
                Points = 1, Title = new LocalizedText { [EditCulture] = Text.T("Nouvel objectif", "New objective") }, Hint = new LocalizedText { [EditCulture] = "" },
                Check = new LabCheck { Type = LabCheckType.NoAttackPath }
            };
            var item = NewItem(objective);
            Objectives.Add(item);
            Renumber();
            SelectedObjective = item;
        }

        private bool HasSelection => SelectedObjective != null;

        [RelayCommand(CanExecute = nameof(HasSelection))]
        private void RemoveObjective()
        {
            var index = Objectives.IndexOf(SelectedObjective!);
            Objectives.Remove(SelectedObjective!);
            Renumber();
            SelectedObjective = Objectives.Count == 0 ? null : Objectives[Math.Min(index, Objectives.Count - 1)];
        }

        [RelayCommand(CanExecute = nameof(HasSelection))]
        private void MoveUp() => Move(-1);

        [RelayCommand(CanExecute = nameof(HasSelection))]
        private void MoveDown() => Move(1);

        private void Move(int delta)
        {
            var item = SelectedObjective!;
            var index = Objectives.IndexOf(item);
            var target = index + delta;
            if (target < 0 || target >= Objectives.Count) return;
            Objectives.Move(index, target);
            Renumber();
            SelectedObjective = item;
        }

        private void Renumber()
        {
            var models = Objectives.Select(o => o.Model).ToList();
            LabAuthoring.Renumber(models);
            foreach (var o in Objectives) o.Refresh();
            OnPropertyChanged(nameof(TotalPoints));
        }

        [RelayCommand(CanExecute = nameof(HasLab))]
        private void Suggest()
        {
            Suggestions.Clear();
            var existing = Objectives.Select(o => System.Text.Json.JsonSerializer.Serialize(o.Model.Check)).ToHashSet();
            foreach (var s in LabAuthoring.Suggest(_labs.PrepareStart(Lab!, Clock()).Domain, Clock())
                         .Where(s => !existing.Contains(System.Text.Json.JsonSerializer.Serialize(s.Objective.Check))))
                Suggestions.Add(new SuggestionItem(s, EditCulture));
            ShowSuggestions = true;
        }

        [RelayCommand]
        private void AddSelectedSuggestions()
        {
            var selected = Suggestions.Where(s => s.IsSelected).ToList();
            foreach (var s in selected)
            {
                var o = s.Suggestion.Objective;
                // L'exercice ne garde que ses langues
                if (Lab!.Language is { } lang)
                {
                    o.Title = new LocalizedText { [lang] = o.Title.Resolve(lang) };
                    o.Hint = new LocalizedText { [lang] = o.Hint.Resolve(lang) };
                }
                Objectives.Add(NewItem(o));
                Suggestions.Remove(s);
            }
            Renumber();
            ShowSuggestions = Suggestions.Count > 0;
            Status = string.Format(Text["Status.Added"], selected.Count);
        }

        [RelayCommand]
        private void CloseSuggestions() => ShowSuggestions = false;

        // ─── Validation et fiche ─────────────────────────────────────────────────

        [RelayCommand(CanExecute = nameof(HasLab))]
        private void Validate()
        {
            var report = LabValidator.Validate(CurrentLab(), EditCulture, Clock(), SolutionDomain());
            // Un examen qui reprend un exercice fourni : l'apprenant l'a en entraînement (avertissement, voir BuiltInExams)
            var builtIn = BuiltInExams.Warnings(Lab!, EditCulture);
            Issues.Clear();
            foreach (var issue in report.Issues.Concat(builtIn).OrderByDescending(i => i.Level))
                Issues.Add(new IssueItem(issue));
            Status = string.Format(Text["Status.Validated"], report.Issues.Count(i => i.Level == LabIssueLevel.Error), report.Warnings + builtIn.Count);
            RefreshSheet();
        }

        [RelayCommand(CanExecute = nameof(HasLab))]
        private async Task ChooseSolutionAsync()
        {
            if (await _dialogs.OpenFileAsync(Text["Validation.Solution"], Text["File.Domain"], "*.smad-x.json") is not { } path) return;
            await RunAsync(async () =>
            {
                // Fait dans SMAD-X, il a les dates du jour où l'exercice y a été ouvert : on le ramène à celles du départ
                ChooseSolution(await LoadDocumentAsync(path), Path.GetFileName(path));
                Validate();
            });
        }

        /// <summary>Domaine corrigé à la main : ramené aux dates du départ, il devient celui de l'exercice et se garde avec lui.</summary>
        public void ChooseSolution(ADRootDocument solution, string label)
        {
            if (Lab == null) return;
            SetFixedDomain(_labs.NormalizeSolution(Lab, solution), string.Format(Text["Validation.FixedDomain.Chosen"], label));
        }

        /// <summary>
        /// Propose une solution : la correction de chaque constat de l'audit du départ (voir <see cref="LabSolver"/>), puis la
        /// validation, qui dit ce qui reste à faire à la main.
        /// </summary>
        [RelayCommand(CanExecute = nameof(HasLab))]
        private void ProposeSolution()
        {
            var lab = CurrentLab();
            var proposed = LabSolver.Propose(lab);
            SetFixedDomain(proposed.Solution, Text["Validation.FixedDomain.Proposed"]);
            Validate();
            var now = Clock();
            var missed = new LabGrader().Grade(lab, _labs.PrepareStart(lab, now).Domain, _labs.PrepareSolution(lab, proposed.Solution, now).Domain, now)
                .Objectives.Count(o => !o.Passed);
            Status = missed == 0
                ? string.Format(Text["Status.SolutionProposed"], proposed.Fixes)
                : string.Format(Text["Status.SolutionPartial"], proposed.Fixes, missed);
        }

        /// <summary>Domaine corrigé par le formateur, utilisé tel quel par la validation (il remplace celui de l'exercice).</summary>
        public void SetSolution(ADObject? solution, string label)
        {
            _solution = solution;
            _fixedDomain = null;
            _solutionVersion++;
            SolutionLabel = label;
            RefreshSheet();
        }

        /// <summary>Domaine corrigé de l'exercice, aux dates du départ : enregistré avec lui, et décalé comme lui pour la validation.</summary>
        public void SetFixedDomain(ADRootDocument fixedDomain, string label)
        {
            _fixedDomain = fixedDomain;
            _solution = null;
            _solutionVersion++;
            SolutionLabel = string.Format(Text["Validation.FixedDomain"], label);
            RefreshSheet();
        }

        public bool HasFixedDomain => _fixedDomain != null;

        /// <summary>Domaine corrigé utilisé par la validation et la fiche : celui de l'exercice, ou celui choisi.</summary>
        private ADObject? SolutionDomain() =>
            _fixedDomain != null && Lab != null ? _labs.PrepareSolution(Lab, _fixedDomain, Clock()).Domain : _solution;

        partial void OnNotesChanged(string value) => RefreshSheet();

        [RelayCommand]
        private void RefreshSheet()
        {
            if (Lab == null) { SheetPreview = ""; return; }
            try { SheetPreview = LabValidator.TeacherSheet(CurrentLab(), EditCulture, Notes, Clock(), SolutionDomain()); }
            catch (Exception ex) { SheetPreview = ex.Message; }
        }

        // ─── Thème de l'interface ────────────────────────────────────────────────

        /// <summary>Thème clair ou sombre, retenu pour la prochaine session.</summary>
        [RelayCommand]
        private void SetTheme(string theme)
        {
            var chosen = theme == nameof(AppTheme.Light) ? AppTheme.Light : AppTheme.Dark;
            ThemeService.Instance.ApplyTheme(chosen);
            var settings = StudioSettings.Load();
            settings.Theme = chosen.ToString();
            settings.Save();
        }

        // ─── Langue de l'interface ───────────────────────────────────────────────

        [RelayCommand]
        private void SetLanguage(string culture)
        {
            var ready = Status == Text["Status.Ready"];
            Text.Culture = culture;
            if (ready) Status = Text["Status.Ready"];
            _questionKinds = null;
            foreach (var name in new[] { nameof(Levels), nameof(Level), nameof(Languages), nameof(LanguageChoice), nameof(Categories), nameof(CategoryChoice), nameof(DomainSummary), nameof(QuestionKinds),
                                         nameof(BuiltInLabs), nameof(FrenchDiscoveryLabs), nameof(EnglishDiscoveryLabs), nameof(FrenchPolicyLabs), nameof(EnglishPolicyLabs), nameof(FrenchAttackPathLabs), nameof(EnglishAttackPathLabs) })
                OnPropertyChanged(name);
            foreach (var q in Questions) q.Refresh();
            if (Lab?.Language == null) EditCulture = culture;
        }

        private async Task RunAsync(Func<Task> action)
        {
            try { await action(); }
            // Un fichier introuvable ou qui n'est pas un domaine : le message dit pourquoi, ce n'est pas une erreur de Studio
            catch (DomainLoadException ex) { Status = ex.Message; }
            catch (Exception ex) { Status = string.Format(Text["Status.Error"], ex.Message); ErrorReporter.Log("Studio", ex); }
        }

        private Task RunAsync(Action action) => RunAsync(() => { action(); return Task.CompletedTask; });
    }
}
