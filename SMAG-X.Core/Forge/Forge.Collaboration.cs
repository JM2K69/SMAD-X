using SMAGX.Git;

namespace SMAGX.Forge;

public sealed partial class Forge
{
    public ForgeCollaboration? Collaboration(string project)
    {
        lock (_sync)
            return !_repositories.ContainsKey(project) ? null : _work.TryGetValue(project, out var work) ? work.Copy() : new ForgeCollaboration();
    }

    public ForgeOutcome Act(string project, ForgeAction action)
    {
        ForgeOutcome outcome;
        lock (_sync)
        {
            if (!_repositories.TryGetValue(project, out var repo)) return new ForgeOutcome("missing");
            if (!_work.TryGetValue(project, out var work)) work = new ForgeCollaboration();
            outcome = Apply(project, repo, work, action);
            if (outcome.Ok) _work[project] = work;
        }
        if (outcome.Ok) Changed?.Invoke();
        return outcome;
    }

    // Une valeur reçue du réseau est bornée comme une valeur tapée ici : la forge ne garde ni texte sans fin, ni nom vide
    private static bool IsName(string? value) =>
        value is { Length: > 0 and <= PullRequests.MaxName } && value.Trim().Length == value.Length && !value.Any(char.IsControl);

    private ForgeOutcome Apply(string project, Repository repo, ForgeCollaboration work, ForgeAction a)
    {
        if (!IsName(a.Account)) return new ForgeOutcome("account");
        var title = (a.Title ?? "").Trim();
        var body = (a.Body ?? "").ReplaceLineEndings("\n").Trim();
        if (title.Length > PullRequests.MaxTitle || title.Any(char.IsControl) || body.Length > PullRequests.MaxBody) return new ForgeOutcome("too-long");
        var now = a.At ?? DateTimeOffset.Now;
        var issue = a.OnPullRequest ? null : work.Issue(a.Number);
        var pr = work.PullRequest(a.Number);

        switch (a.Kind)
        {
            case ForgeActionKind.OpenIssue:
                if (title.Length == 0) return new ForgeOutcome("title");
                if (work.Issues.Count >= PullRequests.MaxItems) return new ForgeOutcome("too-many");
                var number = NextNumber(work, false);
                work.Issues.Add(new ForgeIssue { Number = number, Title = title, Body = body, Author = a.Account, CreatedAt = now });
                return new ForgeOutcome(null, number);

            case ForgeActionKind.Comment:
            {
                if (body.Length == 0) return new ForgeOutcome("body");
                if ((a.OnPullRequest ? pr?.Comments : issue?.Comments) is not { } comments) return new ForgeOutcome("missing");
                if (comments.Count >= PullRequests.MaxItems) return new ForgeOutcome("too-many");
                comments.Add(new ForgeComment(a.Account, now, body));
                return new ForgeOutcome(null, a.Number);
            }

            case ForgeActionKind.CloseIssue or ForgeActionKind.ReopenIssue:
                if (issue is null) return new ForgeOutcome("missing");
                issue.Closed = a.Kind == ForgeActionKind.CloseIssue;
                issue.ClosedBy = null;
                return new ForgeOutcome(null, issue.Number);

            case ForgeActionKind.SetLabels or ForgeActionKind.SetAssignees:
            {
                if (issue is null) return new ForgeOutcome("missing");
                var values = (a.Values ?? []).Distinct(StringComparer.Ordinal).ToList();
                if (values.Count > PullRequests.MaxList || values.Any(v => !IsName(v))) return new ForgeOutcome("name");
                if (a.Kind == ForgeActionKind.SetAssignees) issue.Assignees = values;
                else if (values.Any(v => !work.Labels.Contains(v))) return new ForgeOutcome("name");
                else issue.Labels = values;
                return new ForgeOutcome(null, issue.Number);
            }

            case ForgeActionKind.SetMilestone:
                if (issue is null) return new ForgeOutcome("missing");
                if (!string.IsNullOrEmpty(a.Value) && !work.Milestones.Contains(a.Value)) return new ForgeOutcome("name");
                issue.Milestone = string.IsNullOrEmpty(a.Value) ? null : a.Value;
                return new ForgeOutcome(null, issue.Number);

            case ForgeActionKind.CreateLabel or ForgeActionKind.CreateMilestone:
            {
                var list = a.Kind == ForgeActionKind.CreateLabel ? work.Labels : work.Milestones;
                var name = a.Value?.Trim();
                if (!IsName(name)) return new ForgeOutcome("name");
                if (list.Contains(name!, StringComparer.OrdinalIgnoreCase)) return new ForgeOutcome("exists");
                if (list.Count >= PullRequests.MaxList) return new ForgeOutcome("too-many");
                list.Add(name!);
                return new ForgeOutcome(null);
            }

            case ForgeActionKind.OpenPullRequest:
                return OpenPullRequest(repo, work, a, title, body, now);

            case ForgeActionKind.Review:
                if (pr is null) return new ForgeOutcome("missing");
                if (pr.State != PullRequestState.Open) return new ForgeOutcome("not-open");
                if (!Enum.IsDefined(a.Verdict)) return new ForgeOutcome("verdict");
                // On n'approuve pas son propre travail : c'est tout l'intérêt d'une relecture
                if (a.Verdict != ReviewVerdict.Comment && pr.Author == a.Account) return new ForgeOutcome("own");
                if (a.Verdict != ReviewVerdict.Approve && body.Length == 0) return new ForgeOutcome("body");
                if (pr.Reviews.Count >= PullRequests.MaxItems) return new ForgeOutcome("too-many");
                pr.Reviews.Add(new ForgeReview(a.Account, now, a.Verdict, body, PullRequests.Tip(repo, pr.Source)?.Hex ?? ""));
                return new ForgeOutcome(null, pr.Number);

            case ForgeActionKind.Merge:
                return pr is null ? new ForgeOutcome("missing") : MergePullRequest(project, repo, work, pr, a, now);

            case ForgeActionKind.ClosePullRequest:
                if (pr is null) return new ForgeOutcome("missing");
                if (pr.State != PullRequestState.Open) return new ForgeOutcome("not-open");
                (pr.Base, pr.Head) = (PullRequests.Tip(repo, pr.Target)?.Hex, PullRequests.Tip(repo, pr.Source)?.Hex);
                pr.State = PullRequestState.Closed;
                return new ForgeOutcome(null, pr.Number);

            case ForgeActionKind.DeleteBranch:
            {
                var name = "refs/heads/" + a.Value;
                if (!repo.Refs.ContainsKey(name)) return new ForgeOutcome("missing-branch");
                if (name == repo.HeadRef || work.Protection(a.Value!) is not null) return new ForgeOutcome("protected");
                if (work.PullRequests.Any(p => p.State == PullRequestState.Open && (p.Source == a.Value || p.Target == a.Value))) return new ForgeOutcome("in-use");
                repo.Refs.Remove(name);
                repo.Reflogs.Remove(name);
                return new ForgeOutcome(null);
            }

            case ForgeActionKind.Protect:
            {
                if (a.Value is not { } branch || !IsBranchRef("refs/heads/" + branch)) return new ForgeOutcome("missing-branch");
                if (a.Approvals is < 0 or > PullRequests.MaxApprovals) return new ForgeOutcome("approvals");
                if (work.Protection(branch) is { } existing) existing.RequiredApprovals = a.Approvals;
                else if (work.Protections.Count >= PullRequests.MaxList) return new ForgeOutcome("too-many");
                else work.Protections.Add(new ForgeProtection { Branch = branch, RequiredApprovals = a.Approvals });
                return new ForgeOutcome(null);
            }

            case ForgeActionKind.Unprotect:
                return work.Protections.RemoveAll(p => p.Branch == a.Value) > 0 ? new ForgeOutcome(null) : new ForgeOutcome("missing-branch");

            default:
                return new ForgeOutcome("action");
        }
    }

    // GitHub numérote ensemble les issues et les pull requests ; GitLab a une suite pour chacune (#1 et !1)
    private int NextNumber(ForgeCollaboration work, bool pullRequest)
    {
        var issues = work.Issues.Select(i => i.Number).DefaultIfEmpty(0).Max();
        var requests = work.PullRequests.Select(p => p.Number).DefaultIfEmpty(0).Max();
        return 1 + (Kind == ForgeKind.GitHub ? Math.Max(issues, requests) : pullRequest ? requests : issues);
    }

    private ForgeOutcome OpenPullRequest(Repository repo, ForgeCollaboration work, ForgeAction a, string title, string body, DateTimeOffset now)
    {
        if (title.Length == 0) return new ForgeOutcome("title");
        if (a.Source == a.Target) return new ForgeOutcome("same-branch");
        if (PullRequests.Tip(repo, a.Source ?? "") is not { } head || PullRequests.Tip(repo, a.Target ?? "") is not { } into) return new ForgeOutcome("missing-branch");
        if (repo.IsAncestor(head, into)) return new ForgeOutcome("no-commits");
        if (work.PullRequests.Any(p => p.State == PullRequestState.Open && p.Source == a.Source && p.Target == a.Target)) return new ForgeOutcome("exists");
        if (work.PullRequests.Count >= PullRequests.MaxItems) return new ForgeOutcome("too-many");
        var number = NextNumber(work, true);
        work.PullRequests.Add(new ForgePullRequest
        {
            Number = number, Title = title, Body = body, Author = a.Account, CreatedAt = now, Source = a.Source!, Target = a.Target!
        });
        return new ForgeOutcome(null, number);
    }

    private ForgeOutcome MergePullRequest(string project, Repository repo, ForgeCollaboration work, ForgePullRequest pr, ForgeAction a, DateTimeOffset now)
    {
        if (!Enum.IsDefined(a.Method)) return new ForgeOutcome("method");
        switch (PullRequests.Readiness(repo, work, pr))
        {
            case MergeReadiness.Ready: break;
            case MergeReadiness.Conflict: return new ForgeOutcome("conflict");
            case MergeReadiness.NeedsApproval: return new ForgeOutcome("needs-approval");
            case MergeReadiness.ChangesRequested: return new ForgeOutcome("changes-requested");
            case MergeReadiness.NothingToMerge: return new ForgeOutcome("no-commits");
            case MergeReadiness.BranchMissing: return new ForgeOutcome("missing-branch");
            default: return new ForgeOutcome("not-open");
        }
        static string Clean(string? value, string fallback) =>
            string.IsNullOrWhiteSpace(value) || value.Length > PullRequests.MaxTitle || value.Any(c => char.IsControl(c) || c is '<' or '>') ? fallback : value.Trim();
        var author = new Signature(Clean(a.Name, a.Account), Clean(a.Email, $"{a.Account}@users.noreply.{Host}"), now);
        // Le bouton de GitHub signe lui-même le commit (committer « GitHub ») ; GitLab y met la personne qui fusionne
        var committer = Kind == ForgeKind.GitHub ? new Signature("GitHub", $"noreply@{Host}", now) : author;
        var (into, head) = PullRequests.Ends(repo, pr);
        if (PullRequests.Merge(repo, pr, project, Kind, a.Method, author, committer) is not { } merged) return new ForgeOutcome("conflict");

        repo.Refs["refs/heads/" + pr.Target] = merged;
        (pr.Base, pr.Head, pr.MergeCommit, pr.MergedBy, pr.Method, pr.State) = (into!.Value.Hex, head!.Value.Hex, merged.Hex, a.Account, a.Method, PullRequestState.Merged);
        // Les mots-clés de fermeture ne comptent que vers la branche par défaut du projet
        if ("refs/heads/" + pr.Target == repo.HeadRef)
        {
            Close(work, pr.Body, pr.Number);
            foreach (var id in PullRequests.Commits(repo, into.Value, head.Value)) Close(work, repo.GetCommit(id).Message, pr.Number);
        }
        return new ForgeOutcome(null, pr.Number);
    }

    // Fusionnée au terminal puis poussée : la forge voit que la branche cible contient la pull request, et la marque fusionnée
    private static void Settle(Repository repo, ForgeCollaboration work, string target)
    {
        foreach (var pr in work.PullRequests.Where(p => p.State == PullRequestState.Open && p.Target == target))
            if (PullRequests.Ends(repo, pr) is ({ } into, { } head) && repo.IsAncestor(head, into))
                (pr.Base, pr.Head, pr.MergeCommit, pr.State) = (into.Hex, head.Hex, into.Hex, PullRequestState.Merged);
    }

    // Une branche supprimée ferme les pull requests qui la proposaient ou la visaient
    private static void CloseFor(Repository repo, ForgeCollaboration work, string refName)
    {
        var branch = refName.StartsWith("refs/heads/") ? refName["refs/heads/".Length..] : "";
        foreach (var pr in work.PullRequests.Where(p => p.State == PullRequestState.Open && (p.Source == branch || p.Target == branch)))
        {
            var (into, head) = PullRequests.Ends(repo, pr);
            (pr.Base, pr.Head, pr.State) = (into?.Hex, head?.Hex, PullRequestState.Closed);
        }
    }

    private static void Close(ForgeCollaboration work, string text, int? by)
    {
        foreach (var number in PullRequests.Closes(text))
            if (work.Issue(number) is { Closed: false } issue) (issue.Closed, issue.ClosedBy) = (true, by);
    }
}
