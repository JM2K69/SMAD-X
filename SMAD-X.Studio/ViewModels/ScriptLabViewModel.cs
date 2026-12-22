using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;
using SMADX.Services.ScriptLabs;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Ce que le corrigé fait sur un domaine : un titre, un résumé, et les premières lignes du détail.</summary>
    public sealed record TrialCard(string Title, string Summary, string Details, bool Ok)
    {
        public bool HasDetails => Details.Length > 0;
        public string Mark => Ok ? "✔" : "✘";
    }

    /// <summary>
    /// Fenêtre « Exercice de script PowerShell », en trois étapes : le domaine que les élèves reçoivent (son nom, ses objets),
    /// l'énoncé et le corrigé, puis l'essai sur ce domaine et sur un second, qu'ils ne voient pas. Studio écrit alors le
    /// dossier à distribuer et celui à garder.
    /// </summary>
    public sealed partial class ScriptLabViewModel : ObservableObject
    {
        private const int MaxLines = 14;
        private readonly IStudioDialogs _dialogs;
        private readonly int _seed;
        private readonly LabDefinition? _openLab;
        /// <summary>Un domaine caché choisi ou relu ; null : Studio le fabrique à partir de celui de l'énoncé.</summary>
        private ADRootDocument? _chosenHidden;
        private ScriptLabModel? _loadedModel;
        /// <summary>Le dossier de l'exercice rouvert : l'écriture le met à jour.</summary>
        private string? _folder;
        private bool _loading;

        public ScriptLabViewModel(IStudioDialogs dialogs, LabDefinition? openLab = null, int? seed = null)
        {
            _dialogs = dialogs;
            _openLab = openLab;
            _seed = seed ?? Random.Shared.Next(1, 100000);
            _french = Text.French;
            Models = ScriptLabModels.All(_french);
            _newType = ObjectTypes[0];
            // Le domaine a déjà des OU, des comptes, des groupes et des postes : l'enseignant le nomme et le retouche
            SetDomain(ScriptLabModels.SampleDomain(_french));
        }

        public StudioText Text => StudioText.Instance;
        /// <summary>La langue des fichiers : celle de Studio à l'ouverture, ou celle de l'exercice rouvert.</summary>
        private bool _french;

        public IReadOnlyList<ScriptLabModel> Models { get; }
        public bool HasModels => Models.Count > 0;
        [ObservableProperty] private ScriptLabModel? _selectedModel;
        [ObservableProperty][NotifyCanExecuteChangedFor(nameof(WriteCommand))] private string _title = "";
        [ObservableProperty][NotifyCanExecuteChangedFor(nameof(WriteCommand))][NotifyPropertyChangedFor(nameof(HiddenLabel))] private string _statement = "";
        [ObservableProperty][NotifyCanExecuteChangedFor(nameof(WriteCommand), nameof(TryCommand))] private string _solution = "";
        [ObservableProperty] private int _selectedTab;
        [ObservableProperty][NotifyCanExecuteChangedFor(nameof(WriteCommand), nameof(TryCommand))][NotifyPropertyChangedFor(nameof(IsReady))] private bool _isBusy;
        [ObservableProperty][NotifyPropertyChangedFor(nameof(HasStatus))] private string _status = "";
        [ObservableProperty][NotifyPropertyChangedFor(nameof(HasTrial))] private IReadOnlyList<TrialCard> _trial = [];
        [ObservableProperty] private bool _hasChanges;

        public bool IsReady => !IsBusy;
        public bool HasStatus => Status.Length > 0;
        public bool HasTrial => Trial.Count > 0;
        public bool HasOpenLab => _openLab != null;
        public string WriteLabel => Text[_folder is null ? "Script.Write" : "Script.Update"];

        /// <summary>D'où vient le domaine caché, et les noms de l'énoncé qu'il garde.</summary>
        public string HiddenLabel
        {
            get
            {
                if (_chosenHidden != null) return string.Format(Text["Script.HiddenChosen"], _chosenHidden.Domain.Name);
                var cited = HiddenDomain.CitedNames(Domain, Statement);
                return cited.Count == 0 ? Text["Script.HiddenAuto"] : string.Format(Text["Script.HiddenKept"], string.Join(", ", cited));
            }
        }

        partial void OnTitleChanged(string value) => Edited();
        partial void OnStatementChanged(string value) => Edited();
        partial void OnSolutionChanged(string value) => Edited();

        /// <summary>Le résultat d'un essai ne vaut que pour ce qui a été essayé.</summary>
        private void Edited()
        {
            if (_loading) return;
            HasChanges = true;
            Trial = [];
            Status = "";
        }

        private void Apply(ScriptLabModel model)
        {
            _loading = true;
            (Title, Statement, Solution) = (model.Title, model.Statement, model.Solution);
            _loading = false;
            _loadedModel = model;
            Trial = [];
            Status = "";
        }

        /// <summary>Un modèle remplace l'énoncé et le corrigé : on demande d'abord si vous les avez modifiés.</summary>
        [RelayCommand]
        private async Task UseModelAsync()
        {
            if (SelectedModel is not { } model) return;
            var edited = _loadedModel is { } m ? Statement != m.Statement || Solution != m.Solution : true;
            if (edited && (Statement.Trim().Length > 0 || Solution.Trim().Length > 0)
                && !await _dialogs.ConfirmAsync(Text["Script.Title"], Text["Script.ReplaceText"], Text["Script.Replace"], Text["Recipe.Cancel"])) return;
            Apply(model);
            HasChanges = true;
        }

        // ─── Le domaine caché ────────────────────────────────────────────────────

        [RelayCommand]
        private void BuildHidden() => SetHidden(null);

        [RelayCommand]
        private Task PickHiddenAsync() => GuardAsync(async () =>
        {
            if (await _dialogs.OpenFileAsync(Text["Script.PickHidden"], Text["File.Domain"], "*.smad-x.json") is { } path)
                SetHidden(await StudioViewModel.LoadDomainAsync(path));
        });

        private void SetHidden(ADRootDocument? document)
        {
            _chosenHidden = document;
            OnPropertyChanged(nameof(HiddenLabel));
            Edited();
        }

        private ScriptLab Current() =>
            new(Title.Trim(), Statement, Solution, Domain, _chosenHidden ?? HiddenDomain.Build(Domain, Statement, _french, _seed), _french);

        // ─── Essayer, écrire, rouvrir ────────────────────────────────────────────

        private bool CanTry => !IsBusy && Solution.Trim().Length > 0;
        private bool CanWrite => CanTry && Title.Trim().Length > 0 && Statement.Trim().Length > 0;

        [RelayCommand(CanExecute = nameof(CanTry))]
        private Task TryAsync() => GuardAsync(async () =>
        {
            SelectedTab = 2;
            Trial = [];
            Status = Text["Script.Trying"];
            var lab = Current();
            Show(await Task.Run(() => ScriptLabTrial.RunAsync(lab)));
        });

        internal void Show(TrialResult result)
        {
            if (result.Failure is { } failure)
            {
                Trial = [];
                Status = string.Format(Text["Script.NotTried"], failure);
                return;
            }
            Trial = [Card("Script.OnStatement", result.Statement!), Card("Script.OnHidden", result.Hidden!)];
            Status = result.Passed ? Text["Script.Passed"] : result.SameAnswer ? Text["Script.SameAnswer"] : Text["Script.ToFix"];
        }

        private TrialCard Card(string title, TrialRun run)
        {
            var summary = run.Error is { } error ? string.Format(Text["Script.Stopped"], error)
                : run.DoesNothing ? Text["Script.Nothing"]
                : string.Format(Text["Script.Summary"], run.Output.Count, run.Changes.Count) + (run.Stable ? "" : " " + Text["Script.Unstable"]);
            // Une erreur arrête le corrigé : ce qu'il a fait avant ne dit rien
            var lines = run.Error is null ? run.Output.Select(l => "→ " + l).Concat(run.Changes).ToList() : [];
            var details = string.Join("\n", lines.Take(MaxLines)) + (lines.Count > MaxLines ? "\n" + string.Format(Text["Script.More"], lines.Count - MaxLines) : "");
            return new TrialCard(string.Format(Text[title], run.Domain), summary, details, run is { Error: null, Stable: true, DoesNothing: false });
        }

        [RelayCommand(CanExecute = nameof(CanWrite))]
        private Task WriteAsync() => GuardAsync(async () =>
        {
            var folder = _folder;
            if (folder is null)
            {
                var settings = StudioSettings.Load();
                var start = settings.LabsFolder is { } last && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (await _dialogs.PickFolderAsync(Text["Script.PickFolder"], start) is not { } chosen) return;
                folder = RealAdPackage.FreeFolder(Path.Combine(chosen, ScriptLabPackage.FolderName(Title, _french)));
            }
            await ScriptLabPackage.WriteAsync(Current(), folder);
            _folder = folder;
            HasChanges = false;
            OnPropertyChanged(nameof(WriteLabel));
            Status = string.Format(Text["Script.Written"], folder, ScriptLabPackage.LearnersFolder(_french), ScriptLabPackage.TeacherFolder(_french));
            await _dialogs.ShowFolderAsync(folder);
        });

        [RelayCommand]
        private Task ReopenAsync() => GuardAsync(async () =>
        {
            if (HasChanges && !await _dialogs.ConfirmAsync(Text["Script.Title"], Text["Script.ReplaceText"], Text["Script.Replace"], Text["Recipe.Cancel"])) return;
            if (await _dialogs.PickFolderAsync(Text["Script.PickReopen"], _folder) is not { } folder) return;
            if (await ScriptLabPackage.ReadAsync(folder) is not { } lab)
            {
                Status = Text["Script.NotALab"];
                return;
            }
            _loading = true;
            (Title, Statement, Solution) = (lab.Title, lab.Statement, lab.Solution);
            _loading = false;
            _loadedModel = null;
            (_chosenHidden, _french, _folder) = (lab.Hidden, lab.French, ScriptLabPackage.RootOf(folder));
            SetDomain(lab.Domain);
            Trial = [];
            HasChanges = false;
            OnPropertyChanged(nameof(HiddenLabel));
            OnPropertyChanged(nameof(WriteLabel));
            Status = string.Format(Text["Script.Reopened"], _folder);
        });

        /// <summary>Avant de fermer la fenêtre : un exercice modifié et pas écrit fait demander confirmation.</summary>
        public async Task<bool> ConfirmCloseAsync() =>
            !HasChanges || await _dialogs.ConfirmAsync(Text["Script.Title"], Text["Script.CloseText"], Text["Script.Close"], Text["Recipe.Cancel"]);

        /// <summary>Une erreur attendue (fichier illisible, dossier protégé) s'écrit dans la fenêtre, sans la fermer.</summary>
        private async Task GuardAsync(Func<Task> action)
        {
            IsBusy = true;
            try { await action(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or DomainLoadException or ArgumentException or NotSupportedException or System.Text.Json.JsonException)
            {
                Status = string.Format(Text["Script.Failed"], e.Message);
            }
            finally { IsBusy = false; }
        }
    }
}
