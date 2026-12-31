using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMAGX.Forge;
using SMAGX.Git;

namespace SMAGX.ViewModels;

/// <summary>Le compte qui agit dans la page du projet (celui du poste affiché), et les comptes à qui assigner une issue.</summary>
public sealed record ForgeActor(string Account, string? Name, string? Email, IReadOnlyList<string> People);

/// <summary>Une issue ou une pull request dans sa liste : son numéro, son titre, son état et ce qui la situe.</summary>
public sealed record WorkRow(int Number, string Reference, string Title, string State, string StateColor, string Details);

/// <summary>Une ligne de la conversation d'une issue ou d'une pull request : qui, quand, son avis, et le texte.</summary>
public sealed record TalkRow(string Who, string When, string Verdict, string VerdictColor, string Text)
{
    public bool HasVerdict => Verdict.Length > 0;
    public bool HasText => Text.Length > 0;
}

/// <summary>Une branche protégée et ce qu'elle demande.</summary>
public sealed record ProtectionRow(string Branch, string Rule);

/// <summary>Une façon de fusionner, telle que le bouton de la forge la propose.</summary>
public sealed record MergeChoice(MergeMethod Method, string Text)
{
    public override string ToString() => Text;
}

/// <summary>Une étiquette ou une personne d'une issue : cochée ou non, enregistrée dès qu'on la change.</summary>
public sealed partial class WorkToggle(string name, bool on, Func<Task> changed) : ObservableObject
{
    public string Name { get; } = name;
    [ObservableProperty] private bool _isOn = on;
    partial void OnIsOnChanged(bool value) => _ = changed();
}

/// <summary>
/// Le travail en commun dans la page du projet : les onglets Issues, Pull requests (Merge requests sur GitLab) et
/// Réglages. Chaque action part à la forge avec le compte du poste affiché ; un refus est dit en clair.
/// </summary>
public sealed partial class ForgeProjectViewModel
{
    private const string Green = "#27AE60", Red = "#C0392B", Purple = "#8957E5", Orange = "#E67E22", Grey = "#7F8C8D";

    private readonly Func<ForgeActor>? _actor;
    private ForgeCollaboration? _work;
    private int? _issueNumber, _requestNumber;
    private bool _loading;

    public bool CanWork => _actor is not null && _work is not null;

    /// <summary>« Vous agissez avec le compte alice. »</summary>
    public string ActorText => _actor?.Invoke() is { } who
        ? Text.T($"Vous agissez avec le compte {who.Account}, celui du poste affiché.", $"You act with the {who.Account} account, the one of the workstation shown.") : "";

    private string RequestWord => IsGitHub ? "pull request" : "merge request";
    private string RequestSign => IsGitHub ? "#" : "!";

    public string IssuesHeader => Text.T("Issues", "Issues") + Count(_work?.Issues.Count(i => !i.Closed));
    public string RequestsHeader => (IsGitHub ? "Pull requests" : "Merge requests") + Count(_work?.PullRequests.Count(p => p.State == PullRequestState.Open));
    public string NewRequestLabel => Text.T($"Nouvelle {RequestWord}", $"New {RequestWord}");
    public string OpenRequestLabel => Text.T($"Ouvrir la {RequestWord}", $"Open the {RequestWord}");
    public string CloseRequestLabel => Text.T($"Fermer la {RequestWord}", $"Close the {RequestWord}");
    private static string Count(int? open) => open is > 0 ? $" ({open})" : "";

    /// <summary>Pourquoi la dernière action a été refusée ; vide si elle est passée.</summary>
    [ObservableProperty] private string _workMessage = "";
    public bool HasWorkMessage => WorkMessage.Length > 0;
    partial void OnWorkMessageChanged(string value) => OnPropertyChanged(nameof(HasWorkMessage));

    // ── Issues ──────────────────────────────────────────────────────────────

    public ObservableCollection<WorkRow> Issues { get; } = [];
    [ObservableProperty] private WorkRow? _selectedIssue;
    [ObservableProperty] private bool _isNewIssue;
    [ObservableProperty] private string _newIssueTitle = "";
    [ObservableProperty] private string _newIssueBody = "";
    [ObservableProperty] private string _issueReply = "";

    public ForgeIssue? Issue => _issueNumber is { } n ? _work?.Issue(n) : null;
    public bool HasIssue => Issue is not null && !IsNewIssue;
    public bool NoIssuePicked => !HasIssue && !IsNewIssue;
    public string IssueHeading => Issue is { } i ? $"{i.Title} #{i.Number}" : "";
    public string IssueByline => Issue is { } i ? Text.T($"Ouverte par {i.Author}, {When(i.CreatedAt)}", $"Opened by {i.Author}, {When(i.CreatedAt)}") : "";
    public string IssueState => Issue is not { } i ? "" : !i.Closed ? Text.T("Ouverte", "Open")
        : i.ClosedBy is { } by ? Text.T($"Fermée par {RequestSign}{by}", $"Closed by {RequestSign}{by}") : Text.T("Fermée", "Closed");
    public string IssueStateColor => Issue?.Closed == true ? Purple : Green;
    public string IssueToggleLabel => Issue?.Closed == true ? Text.T("Rouvrir l'issue", "Reopen the issue") : Text.T("Fermer l'issue", "Close the issue");
    public IReadOnlyList<TalkRow> IssueTalk { get; private set; } = [];
    public IReadOnlyList<WorkToggle> IssueLabels { get; private set; } = [];
    public IReadOnlyList<WorkToggle> IssuePeople { get; private set; } = [];
    public bool HasLabels => _work?.Labels.Count > 0;

    /// <summary>« Aucun », puis les jalons du projet.</summary>
    public IReadOnlyList<string> MilestoneChoices { get; private set; } = [];
    [ObservableProperty] private string? _issueMilestone;

    partial void OnSelectedIssueChanged(WorkRow? value)
    {
        if (_loading || value is null) return;
        if (value.Number != _issueNumber) IssueReply = "";
        _issueNumber = value.Number;
        IsNewIssue = false;
        ShowIssue();
    }

    partial void OnIsNewIssueChanged(bool value) => Notify(nameof(HasIssue), nameof(NoIssuePicked));

    partial void OnIssueMilestoneChanged(string? value)
    {
        if (_loading || Issue is not { } issue || value is null) return;
        var chosen = value == MilestoneChoices[0] ? null : value;
        if (chosen != issue.Milestone) _ = ActAsync(new ForgeAction { Kind = ForgeActionKind.SetMilestone, Number = issue.Number, Value = chosen });
    }

    [RelayCommand]
    private void NewIssue()
    {
        WorkMessage = "";
        IsNewIssue = true;
    }

    [RelayCommand]
    private void CancelIssue() => IsNewIssue = false;

    [RelayCommand]
    private async Task OpenIssue()
    {
        var outcome = await ActAsync(new ForgeAction { Kind = ForgeActionKind.OpenIssue, Title = NewIssueTitle, Body = NewIssueBody }, o => _issueNumber = o.Number);
        if (!outcome.Ok) return;
        NewIssueTitle = NewIssueBody = "";
        IsNewIssue = false;
    }

    [RelayCommand]
    private async Task CommentIssue()
    {
        if (Issue is { } issue && (await ActAsync(new ForgeAction { Kind = ForgeActionKind.Comment, Number = issue.Number, Body = IssueReply })).Ok) IssueReply = "";
    }

    [RelayCommand]
    private async Task ToggleIssue()
    {
        if (Issue is { } issue)
            await ActAsync(new ForgeAction { Kind = issue.Closed ? ForgeActionKind.ReopenIssue : ForgeActionKind.CloseIssue, Number = issue.Number });
    }

    // ── Pull requests ───────────────────────────────────────────────────────

    public ObservableCollection<WorkRow> Requests { get; } = [];
    [ObservableProperty] private WorkRow? _selectedRequest;
    [ObservableProperty] private bool _isNewRequest;
    [ObservableProperty] private string _newRequestTitle = "";
    [ObservableProperty] private string _newRequestBody = "";
    [ObservableProperty] private string? _newRequestSource;
    [ObservableProperty] private string? _newRequestTarget;
    [ObservableProperty] private string _requestReply = "";
    [ObservableProperty] private MergeChoice? _mergeChoice;

    public ForgePullRequest? Request => _requestNumber is { } n ? _work?.PullRequest(n) : null;
    public bool HasRequest => Request is not null && !IsNewRequest;
    public bool NoRequestPicked => !HasRequest && !IsNewRequest;
    public bool IsRequestOpen => Request?.State == PullRequestState.Open;
    public string RequestHeading => Request is { } p ? $"{p.Title} {RequestSign}{p.Number}" : "";
    public string RequestByline => Request is { } p ? Text.T($"Ouverte par {p.Author}, {When(p.CreatedAt)}", $"Opened by {p.Author}, {When(p.CreatedAt)}") : "";
    public string RequestBranches => Request is { } p ? $"{p.Source} → {p.Target}" : "";
    public string RequestState => Request is { } p ? StateOf(p).Text : "";
    public string RequestStateColor => Request is { } p ? StateOf(p).Color : Grey;

    /// <summary>« Sa fusion fermera l'issue #1 » : les mots-clés de la description et des commits, vers la branche par défaut.</summary>
    public string RequestLinks { get; private set; } = "";
    public bool HasRequestLinks => RequestLinks.Length > 0;
    public IReadOnlyList<string> RequestCommits { get; private set; } = [];
    public string RequestPatch { get; private set; } = "";
    public IReadOnlyList<TalkRow> RequestTalk { get; private set; } = [];

    /// <summary>Prête à être fusionnée, ou ce qui bloque.</summary>
    public string MergeText { get; private set; } = "";
    public string MergeColor { get; private set; } = Grey;
    public bool CanMerge { get; private set; }
    public IReadOnlyList<MergeChoice> MergeChoices { get; private set; } = [];

    /// <summary>Approuver ou demander des changements : pas sur sa propre pull request.</summary>
    public bool CanJudge => IsRequestOpen && Request!.Author != _actor?.Invoke().Account;
    public bool IsOwnRequest => IsRequestOpen && !CanJudge;
    public string OwnRequestText => Text.T($"C'est votre {RequestWord} : quelqu'un d'autre doit l'approuver.", $"This is your {RequestWord}: someone else must approve it.");

    /// <summary>« Supprimer la branche contact », une fois la pull request fusionnée ou fermée.</summary>
    public bool CanDeleteBranch => Request is { State: not PullRequestState.Open } p && _repo is { } repo && PullRequests.Tip(repo, p.Source) is not null
        && repo.CurrentBranch != p.Source && _work!.Protection(p.Source) is null;
    public string DeleteBranchLabel => Request is { } p ? Text.T($"Supprimer la branche {p.Source}", $"Delete the {p.Source} branch") : "";

    partial void OnSelectedRequestChanged(WorkRow? value)
    {
        if (_loading || value is null) return;
        if (value.Number != _requestNumber) RequestReply = "";
        _requestNumber = value.Number;
        IsNewRequest = false;
        ShowRequest();
    }

    partial void OnIsNewRequestChanged(bool value) => Notify(nameof(HasRequest), nameof(NoRequestPicked));

    [RelayCommand]
    private void NewRequest()
    {
        WorkMessage = "";
        // Comme la forge : la branche par défaut reçoit, la branche affichée (ou la première autre) est proposée
        NewRequestTarget ??= _repo?.CurrentBranch is { } main && Branches.Contains(main) ? main : Branches.FirstOrDefault();
        NewRequestSource ??= SelectedBranch != NewRequestTarget ? SelectedBranch : Branches.FirstOrDefault(b => b != NewRequestTarget);
        IsNewRequest = true;
    }

    [RelayCommand]
    private void CancelRequest() => IsNewRequest = false;

    [RelayCommand]
    private async Task OpenRequest()
    {
        var outcome = await ActAsync(new ForgeAction
        {
            Kind = ForgeActionKind.OpenPullRequest, Title = NewRequestTitle, Body = NewRequestBody, Source = NewRequestSource, Target = NewRequestTarget
        }, o => _requestNumber = o.Number);
        if (!outcome.Ok) return;
        NewRequestTitle = NewRequestBody = "";
        NewRequestSource = null;
        IsNewRequest = false;
    }

    [RelayCommand] private Task CommentRequest() => Review(ReviewVerdict.Comment);
    [RelayCommand] private Task ApproveRequest() => Review(ReviewVerdict.Approve);
    [RelayCommand] private Task RequestChanges() => Review(ReviewVerdict.RequestChanges);

    private async Task Review(ReviewVerdict verdict)
    {
        if (Request is not { } request) return;
        // Un commentaire sur sa propre pull request, ou une fois fermée, est un simple message
        var action = verdict == ReviewVerdict.Comment && !CanJudge
            ? new ForgeAction { Kind = ForgeActionKind.Comment, OnPullRequest = true, Number = request.Number, Body = RequestReply }
            : new ForgeAction { Kind = ForgeActionKind.Review, OnPullRequest = true, Number = request.Number, Body = RequestReply, Verdict = verdict };
        if ((await ActAsync(action)).Ok) RequestReply = "";
    }

    [RelayCommand]
    private async Task MergeRequest()
    {
        if (Request is { } request)
            await ActAsync(new ForgeAction { Kind = ForgeActionKind.Merge, OnPullRequest = true, Number = request.Number, Method = MergeChoice?.Method ?? MergeMethod.Merge });
    }

    [RelayCommand]
    private async Task CloseRequest()
    {
        if (Request is { } request) await ActAsync(new ForgeAction { Kind = ForgeActionKind.ClosePullRequest, OnPullRequest = true, Number = request.Number });
    }

    [RelayCommand]
    private async Task DeleteBranch()
    {
        if (Request is { } request) await ActAsync(new ForgeAction { Kind = ForgeActionKind.DeleteBranch, Value = request.Source });
    }

    // ── Réglages : étiquettes, jalons, branches protégées ───────────────────

    public ObservableCollection<string> Labels { get; } = [];
    public ObservableCollection<string> Milestones { get; } = [];
    public ObservableCollection<ProtectionRow> Protections { get; } = [];
    public bool NoProtection => Protections.Count == 0;
    public IReadOnlyList<int> ApprovalChoices { get; } = Enumerable.Range(0, PullRequests.MaxApprovals + 1).ToList();
    [ObservableProperty] private string _newLabel = "";
    [ObservableProperty] private string _newMilestone = "";
    [ObservableProperty] private string? _branchToProtect;
    [ObservableProperty] private int _approvalsToRequire = 1;

    [RelayCommand]
    private async Task AddLabel()
    {
        if ((await ActAsync(new ForgeAction { Kind = ForgeActionKind.CreateLabel, Value = NewLabel })).Ok) NewLabel = "";
    }

    [RelayCommand]
    private async Task AddMilestone()
    {
        if ((await ActAsync(new ForgeAction { Kind = ForgeActionKind.CreateMilestone, Value = NewMilestone })).Ok) NewMilestone = "";
    }

    [RelayCommand]
    private Task Protect() => ActAsync(new ForgeAction { Kind = ForgeActionKind.Protect, Value = BranchToProtect, Approvals = ApprovalsToRequire });

    [RelayCommand]
    private Task Unprotect(ProtectionRow row) => ActAsync(new ForgeAction { Kind = ForgeActionKind.Unprotect, Value = row.Branch });

    // ── Forge ───────────────────────────────────────────────────────────────

    private async Task<ForgeOutcome> ActAsync(ForgeAction action, Action<ForgeOutcome>? done = null)
    {
        if (_actor?.Invoke() is not { } who) return new ForgeOutcome("unreachable");
        (action.Account, action.Name, action.Email) = (who.Account, who.Name, who.Email);
        ForgeOutcome outcome;
        try
        {
            outcome = _forge() is { } forge ? await Task.Run(() => forge.Act(Project, action)) : new ForgeOutcome("unreachable");
        }
        catch (ForgeUnavailableException)
        {
            outcome = new ForgeOutcome("unreachable");
        }
        if (outcome.Ok) done?.Invoke(outcome);
        await RefreshAsync();
        WorkMessage = outcome.Ok ? "" : Refusal(outcome.Error!);
        return outcome;
    }

    private string Refusal(string error) => error switch
    {
        "title" => Text.T("Il manque un titre.", "A title is missing."),
        "body" => Text.T("Écrivez d'abord votre message : une demande de changement doit dire quoi changer.", "Write your message first: a change request must say what to change."),
        "too-long" => Text.T("Ce texte est trop long.", "This text is too long."),
        "too-many" => Text.T("Il y en a déjà trop dans ce projet.", "There are already too many in this project."),
        "name" => Text.T("Ce nom ne convient pas : ni vide, ni trop long.", "This name is not valid: neither empty nor too long."),
        "exists" => Text.T("Il existe déjà.", "It already exists."),
        "own" => OwnRequestText,
        "same-branch" => Text.T("Choisissez deux branches différentes.", "Choose two different branches."),
        "missing-branch" => Text.T("Cette branche n'est pas sur la forge : poussez-la d'abord (git push).", "This branch is not on the forge: push it first (git push)."),
        "no-commits" => Text.T("Rien à fusionner : la branche cible a déjà tous ces commits. Avez-vous poussé les vôtres ?",
            "Nothing to merge: the target branch already has all these commits. Did you push yours?"),
        "protected" => Text.T("Cette branche est protégée, ou c'est la branche par défaut : elle ne se supprime pas.", "This branch is protected, or it is the default branch: it cannot be deleted."),
        "in-use" => Text.T($"Une {RequestWord} ouverte utilise cette branche.", $"An open {RequestWord} uses this branch."),
        "conflict" => MergeState(MergeReadiness.Conflict).Text,
        "needs-approval" => MergeState(MergeReadiness.NeedsApproval).Text,
        "changes-requested" => MergeState(MergeReadiness.ChangesRequested).Text,
        "not-open" => Text.T($"Cette {RequestWord} n'est plus ouverte.", $"This {RequestWord} is no longer open."),
        "missing" => Text.T("Cet élément n'existe plus sur la forge.", "This item no longer exists on the forge."),
        _ => Text["Forge.Unreachable"]
    };

    private (string Text, string Color) MergeState(MergeReadiness readiness) => readiness switch
    {
        MergeReadiness.Ready => (Text.T("Prête à être fusionnée : aucun conflit.", "Ready to be merged: no conflict."), Green),
        MergeReadiness.Conflict => (Text.T($"Conflit : les deux branches ont changé les mêmes lignes. Fusionnez {Request?.Target} dans {Request?.Source} sur un poste, réglez le conflit, puis poussez.",
            $"Conflict: both branches changed the same lines. Merge {Request?.Target} into {Request?.Source} on a workstation, resolve the conflict, then push."), Red),
        MergeReadiness.NeedsApproval => (Text.T($"Bloquée : {Request?.Target} est protégée et demande {_work?.Protection(Request?.Target ?? "")?.RequiredApprovals} approbation(s) ; il y en a {Request?.Approvals}.",
            $"Blocked: {Request?.Target} is protected and requires {_work?.Protection(Request?.Target ?? "")?.RequiredApprovals} approval(s); there are {Request?.Approvals}."), Orange),
        MergeReadiness.ChangesRequested => (Text.T("Bloquée : un relecteur a demandé des changements. Poussez-les, puis demandez-lui une nouvelle relecture.",
            "Blocked: a reviewer requested changes. Push them, then ask for a new review."), Orange),
        MergeReadiness.NothingToMerge => (Text.T("Rien à fusionner : la branche cible a déjà tous ces commits.", "Nothing to merge: the target branch already has all these commits."), Grey),
        MergeReadiness.BranchMissing => (Text.T("Une des deux branches n'existe plus sur la forge.", "One of the two branches no longer exists on the forge."), Red),
        _ => ("", Grey)
    };

    private (string Text, string Color) StateOf(ForgePullRequest p) => p.State switch
    {
        PullRequestState.Merged => (Text.T("Fusionnée", "Merged"), Purple),
        PullRequestState.Closed => (Text.T("Fermée", "Closed"), Red),
        _ => (Text.T("Ouverte", "Open"), Green)
    };

    private static string When(DateTimeOffset at) => at.ToString("g", Text.CurrentCulture);

    // ── Affichage ───────────────────────────────────────────────────────────

    private void Notify(params string[] names)
    {
        foreach (var name in names) OnPropertyChanged(name);
    }

    private static void Fill<T>(ObservableCollection<T> list, IReadOnlyList<T> items)
    {
        if (items.SequenceEqual(list)) return;
        list.Clear();
        foreach (var item in items) list.Add(item);
    }

    /// <summary>Relu avec le dépôt : les listes, la sélection gardée par numéro, et les brouillons en cours d'écriture intacts.</summary>
    private void ShowWork(ForgeCollaboration? work)
    {
        _work = work;
        _loading = true;
        try
        {
            Fill(Issues, (work?.Issues ?? []).OrderBy(i => i.Closed).ThenByDescending(i => i.Number)
                .Select(i => new WorkRow(i.Number, "#" + i.Number, i.Title, i.Closed ? Text.T("Fermée", "Closed") : Text.T("Ouverte", "Open"), i.Closed ? Purple : Green,
                    string.Join(" · ", new[] { i.Author, i.Milestone, string.Join(", ", i.Labels), i.Assignees.Count > 0 ? "→ " + string.Join(", ", i.Assignees) : null }
                        .Where(x => !string.IsNullOrEmpty(x))))).ToList());
            Fill(Requests, (work?.PullRequests ?? []).OrderBy(p => p.State != PullRequestState.Open).ThenByDescending(p => p.Number)
                .Select(p => new WorkRow(p.Number, RequestSign + p.Number, p.Title, StateOf(p).Text, StateOf(p).Color, $"{p.Author} · {p.Source} → {p.Target}")).ToList());
            SelectedIssue = Issues.FirstOrDefault(i => i.Number == _issueNumber);
            SelectedRequest = Requests.FirstOrDefault(p => p.Number == _requestNumber);
            Fill(Labels, work?.Labels ?? []);
            Fill(Milestones, work?.Milestones ?? []);
            Fill(Protections, (work?.Protections ?? []).Select(p => new ProtectionRow(p.Branch, p.RequiredApprovals == 0
                ? Text.T($"{RequestWord} obligatoire, sans approbation", $"{RequestWord} required, no approval")
                : Text.T($"{RequestWord} obligatoire, {p.RequiredApprovals} approbation{(p.RequiredApprovals > 1 ? "s" : "")}",
                    $"{RequestWord} required, {p.RequiredApprovals} approval{(p.RequiredApprovals > 1 ? "s" : "")}"))).ToList());
            if (BranchToProtect is null || !Branches.Contains(BranchToProtect))
                BranchToProtect = _repo?.CurrentBranch is { } main && Branches.Contains(main) ? main : Branches.FirstOrDefault();
            if (NewRequestSource is not null && !Branches.Contains(NewRequestSource)) NewRequestSource = null;
            if (NewRequestTarget is not null && !Branches.Contains(NewRequestTarget)) NewRequestTarget = null;
        }
        finally
        {
            _loading = false;
        }
        Notify(nameof(CanWork), nameof(ActorText), nameof(IssuesHeader), nameof(RequestsHeader), nameof(NewRequestLabel), nameof(OpenRequestLabel),
            nameof(CloseRequestLabel), nameof(NoProtection));
        ShowIssue();
        ShowRequest();
    }

    private void ShowIssue()
    {
        var issue = Issue;
        var none = Text.T("Aucun", "None");
        _loading = true;
        try
        {
            IssueTalk = issue is null ? [] : [new TalkRow(issue.Author, When(issue.CreatedAt), "", Grey, issue.Body.Length > 0 ? issue.Body : Text.T("*Pas de description.*", "*No description.*")),
                .. issue.Comments.Select(c => new TalkRow(c.Author, When(c.At), "", Grey, c.Text))];
            IssueLabels = issue is null ? [] : _work!.Labels.Select(l => new WorkToggle(l, issue.Labels.Contains(l),
                () => SetList(ForgeActionKind.SetLabels, issue.Number, IssueLabels))).ToList();
            var people = issue is null ? [] : (_actor?.Invoke().People ?? []).Concat(_work!.Issues.Select(i => i.Author)).Concat(_work.PullRequests.Select(p => p.Author))
                .Concat(issue.Assignees).Distinct(StringComparer.Ordinal).ToList();
            IssuePeople = people.Select(p => new WorkToggle(p, issue!.Assignees.Contains(p), () => SetList(ForgeActionKind.SetAssignees, issue.Number, IssuePeople))).ToList();
            MilestoneChoices = [none, .. _work?.Milestones ?? []];
            OnPropertyChanged(nameof(MilestoneChoices));
            IssueMilestone = issue?.Milestone ?? none;
            OnPropertyChanged(nameof(IssueMilestone));
        }
        finally
        {
            _loading = false;
        }
        Notify(nameof(HasIssue), nameof(NoIssuePicked), nameof(IssueHeading), nameof(IssueByline), nameof(IssueState), nameof(IssueStateColor), nameof(IssueToggleLabel),
            nameof(IssueTalk), nameof(IssueLabels), nameof(IssuePeople), nameof(HasLabels));
    }

    private async Task SetList(ForgeActionKind kind, int number, IReadOnlyList<WorkToggle> toggles) =>
        await ActAsync(new ForgeAction { Kind = kind, Number = number, Values = toggles.Where(t => t.IsOn).Select(t => t.Name).ToList() });

    private void ShowRequest()
    {
        var request = Request;
        (RequestLinks, RequestCommits, RequestPatch, RequestTalk, MergeText, MergeColor, CanMerge) = ("", [], "", [], "", Grey, false);
        if (request is not null && _repo is { } repo)
        {
            var (into, head) = PullRequests.Ends(repo, request);
            if (into is { } b && head is { } h)
            {
                var commits = PullRequests.Commits(repo, b, h);
                RequestCommits = commits.Select(id => $"{id.Hex[..7]} {repo.GetCommit(id).Subject} · {repo.GetCommit(id).Author.Name}").ToList();
                // Ce que la branche apporte, depuis son point de départ : la comparaison à trois points des forges
                var start = repo.MergeBases(b, h).Cast<ObjectId?>().FirstOrDefault();
                RequestPatch = DiffOutput.Patches(DiffOutput.Pairs(DiffOutput.Of(repo, start is { } s ? repo.Files(s) : []), DiffOutput.Of(repo, repo.Files(h))));
                if (request.State == PullRequestState.Open && request.Target == repo.CurrentBranch)
                {
                    var closes = commits.SelectMany(id => PullRequests.Closes(repo.GetCommit(id).Message)).Concat(PullRequests.Closes(request.Body))
                        .Distinct().Where(n => _work!.Issue(n) is { Closed: false }).Order().Select(n => "#" + n).ToList();
                    if (closes.Count > 0) RequestLinks = Text.T($"Sa fusion fermera : {string.Join(", ", closes)}", $"Merging it will close: {string.Join(", ", closes)}");
                }
            }
            var talk = request.Comments.Select(c => (c.At, Row: new TalkRow(c.Author, When(c.At), "", Grey, c.Text)))
                .Concat(request.Reviews.Select(r => (r.At, Row: new TalkRow(r.Author, When(r.At), r.Verdict switch
                {
                    ReviewVerdict.Approve => Text.T("approuve", "approved"),
                    ReviewVerdict.RequestChanges => Text.T("demande des changements", "requested changes"),
                    _ => Text.T("a relu", "reviewed")
                }, r.Verdict switch { ReviewVerdict.Approve => Green, ReviewVerdict.RequestChanges => Orange, _ => Grey }, r.Text)))).OrderBy(x => x.At).Select(x => x.Row);
            RequestTalk = [new TalkRow(request.Author, When(request.CreatedAt), "", Grey, request.Body.Length > 0 ? request.Body : Text.T("*Pas de description.*", "*No description.*")), .. talk];
            var readiness = PullRequests.Readiness(repo, _work!, request);
            (MergeText, MergeColor) = readiness == MergeReadiness.NotOpen
                ? request.MergedBy is { } by ? (Text.T($"Fusionnée par {by}.", $"Merged by {by}."), Purple) : (StateOf(request).Text + ".", StateOf(request).Color)
                : MergeState(readiness);
            CanMerge = readiness == MergeReadiness.Ready;
        }
        // GitHub propose trois boutons ; GitLab, la fusion ou l'écrasement (la troisième façon est un réglage du projet)
        var method = MergeChoice?.Method ?? MergeMethod.Merge;
        MergeChoices =
        [
            new(MergeMethod.Merge, Text.T("Commit de fusion (merge commit)", "Merge commit")),
            new(MergeMethod.Squash, Text.T("Un seul commit (squash and merge)", "Squash and merge")),
            .. IsGitHub ? new MergeChoice[] { new(MergeMethod.Rebase, Text.T("Commits rejoués (rebase and merge)", "Rebase and merge")) } : []
        ];
        OnPropertyChanged(nameof(MergeChoices));
        MergeChoice = MergeChoices.First(c => c.Method == method);
        Notify(nameof(HasRequest), nameof(NoRequestPicked), nameof(IsRequestOpen), nameof(RequestHeading), nameof(RequestByline), nameof(RequestBranches), nameof(RequestState),
            nameof(RequestStateColor), nameof(RequestLinks), nameof(HasRequestLinks), nameof(RequestCommits), nameof(RequestPatch), nameof(RequestTalk), nameof(MergeText),
            nameof(MergeColor), nameof(CanMerge), nameof(CanJudge), nameof(IsOwnRequest), nameof(OwnRequestText), nameof(CanDeleteBranch), nameof(DeleteBranchLabel));
    }
}
