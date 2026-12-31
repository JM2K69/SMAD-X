using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SMAGX.Git;

namespace SMAGX.Forge;

/// <summary>Un commentaire d'une issue ou d'une pull request.</summary>
public sealed record ForgeComment(string Author, DateTimeOffset At, string Text);

public enum ReviewVerdict { Comment, Approve, RequestChanges }

/// <summary>La relecture d'une pull request : son auteur, son avis et le commit relu.</summary>
public sealed record ForgeReview(string Author, DateTimeOffset At, ReviewVerdict Verdict, string Text, string Commit);

/// <summary>Une issue : un problème, une idée ou une tâche, discutée puis fermée (à la main, ou par la fusion qui la cite).</summary>
public sealed class ForgeIssue
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public bool Closed { get; set; }

    /// <summary>Le numéro de la pull request dont la fusion a fermé l'issue (« Closes #3 »), ou null.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? ClosedBy { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Milestone { get; set; }
    public List<string> Labels { get; set; } = [];
    public List<string> Assignees { get; set; } = [];
    public List<ForgeComment> Comments { get; set; } = [];
}

public enum PullRequestState { Open, Merged, Closed }

/// <summary>Les trois boutons de fusion de GitHub : un commit de fusion, un seul commit, ou les commits rejoués.</summary>
public enum MergeMethod { Merge, Squash, Rebase }

/// <summary>Une pull request (merge request sur GitLab) : la demande de fusionner une branche dans une autre, relue avant d'être fusionnée.</summary>
public sealed class ForgePullRequest
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string Author { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>La branche à fusionner (« compare ») et celle qui reçoit (« base »).</summary>
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public PullRequestState State { get; set; }

    /// <summary>Fusionnée ou fermée : les commits des deux branches juste avant (la branche a pu être supprimée depuis).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Head { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Base { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? MergeCommit { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? MergedBy { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public MergeMethod? Method { get; set; }
    public List<ForgeReview> Reviews { get; set; } = [];
    public List<ForgeComment> Comments { get; set; } = [];

    /// <summary>L'avis de chaque relecteur : sa dernière approbation ou demande de changement (un simple commentaire ne la change pas).</summary>
    [JsonIgnore]
    public IReadOnlyDictionary<string, ReviewVerdict> Verdicts => Reviews.Where(r => r.Verdict != ReviewVerdict.Comment)
        .GroupBy(r => r.Author, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().Verdict, StringComparer.Ordinal);

    [JsonIgnore] public int Approvals => Verdicts.Values.Count(v => v == ReviewVerdict.Approve);
    [JsonIgnore] public bool ChangesRequested => Verdicts.Values.Any(v => v == ReviewVerdict.RequestChanges);
}

/// <summary>
/// Une branche protégée : rien n'y est poussé directement, ni forcé, ni supprimé ; on y entre par une pull request,
/// approuvée par le nombre de relecteurs demandé (0 : la pull request suffit).
/// </summary>
public sealed class ForgeProtection
{
    public string Branch { get; set; } = "";
    public int RequiredApprovals { get; set; }
}

/// <summary>Le travail en commun autour d'un projet de la forge : issues, pull requests, étiquettes, jalons et branches protégées.</summary>
public sealed class ForgeCollaboration
{
    public List<ForgeIssue> Issues { get; set; } = [];
    public List<ForgePullRequest> PullRequests { get; set; } = [];
    public List<string> Labels { get; set; } = [];
    public List<string> Milestones { get; set; } = [];
    public List<ForgeProtection> Protections { get; set; } = [];

    [JsonIgnore]
    public bool IsEmpty => Issues.Count + PullRequests.Count + Labels.Count + Milestones.Count + Protections.Count == 0;

    public ForgeIssue? Issue(int number) => Issues.FirstOrDefault(i => i.Number == number);
    public ForgePullRequest? PullRequest(int number) => PullRequests.FirstOrDefault(p => p.Number == number);
    public ForgeProtection? Protection(string branch) => Protections.FirstOrDefault(p => p.Branch == branch);

    /// <summary>Une copie : celui qui la lit (interface, correcteur, réseau) ne touche pas à la forge.</summary>
    public ForgeCollaboration Copy() => JsonSerializer.Deserialize<ForgeCollaboration>(JsonSerializer.Serialize(this))!;

    /// <summary>
    /// Relit un travail venu d'ailleurs (copie rendue, forge d'un camarade) : listes présentes, numéros uniques, valeurs
    /// connues. Un fichier retouché est refusé ici, au lieu de faire échouer l'affichage plus loin.
    /// </summary>
    /// <exception cref="InvalidDataException">Travail incohérent.</exception>
    public ForgeCollaboration Checked()
    {
        var sound = Issues is not null && PullRequests is not null && Labels is not null && Milestones is not null && Protections is not null
            && Labels.Concat(Milestones).All(x => x is not null) && Protections.All(p => p is { Branch: not null, RequiredApprovals: >= 0 })
            && Issues.All(i => i is { Title: not null, Body: not null, Author: not null, Labels: not null, Assignees: not null, Comments: not null } && i.Comments.All(Sound))
            && PullRequests.All(p => p is { Title: not null, Body: not null, Author: not null, Source: not null, Target: not null, Reviews: not null, Comments: not null }
                && Enum.IsDefined(p.State) && p.Comments.All(Sound) && p.Reviews.All(r => r is { Author: not null, Text: not null } && Enum.IsDefined(r.Verdict))
                && new[] { p.Head, p.Base, p.MergeCommit }.All(id => id is null || ObjectId.IsValid(id)))
            && Issues.Select(i => i.Number).Distinct().Count() == Issues.Count
            && PullRequests.Select(p => p.Number).Distinct().Count() == PullRequests.Count;
        return sound ? this : throw new InvalidDataException("issues ou pull requests illisibles");
    }

    private static bool Sound(ForgeComment? c) => c is { Author: not null, Text: not null };
}

public enum ForgeActionKind
{
    OpenIssue, Comment, CloseIssue, ReopenIssue, SetLabels, SetMilestone, SetAssignees, CreateLabel, CreateMilestone,
    OpenPullRequest, Review, Merge, ClosePullRequest, DeleteBranch, Protect, Unprotect
}

/// <summary>Une action faite dans la page d'un projet de la forge ; seuls les champs utiles à son type sont renseignés.</summary>
public sealed class ForgeAction
{
    public ForgeActionKind Kind { get; set; }

    /// <summary>Le compte qui agit, et l'identité que la forge écrit dans le commit d'une fusion.</summary>
    public string Account { get; set; } = "";
    public string? Name { get; set; }
    public string? Email { get; set; }

    /// <summary>L'issue ou la pull request visée ; <see cref="OnPullRequest"/> les distingue (GitLab les numérote à part).</summary>
    public int Number { get; set; }
    public bool OnPullRequest { get; set; }
    public string? Title { get; set; }
    public string? Body { get; set; }
    public string? Source { get; set; }
    public string? Target { get; set; }

    /// <summary>Les étiquettes ou les personnes assignées (toute la liste), ou l'étiquette, le jalon ou la branche visés.</summary>
    public List<string>? Values { get; set; }
    public string? Value { get; set; }
    public ReviewVerdict Verdict { get; set; }
    public MergeMethod Method { get; set; }
    public int Approvals { get; set; }

    /// <summary>La date de l'action, pour le départ d'un scénario ; jamais reçue du réseau (la forge met la sienne).</summary>
    [JsonIgnore] public DateTimeOffset? At { get; set; }
}

/// <summary>Ce que rend une action : son erreur (« conflict », « needs-approval »…), ou null, et le numéro créé.</summary>
public sealed record ForgeOutcome(string? Error, int Number = 0)
{
    public bool Ok => Error is null;
}

/// <summary>Où en est une pull request ouverte : prête, ou ce qui bloque son bouton de fusion.</summary>
public enum MergeReadiness { Ready, Conflict, NeedsApproval, ChangesRequested, NothingToMerge, BranchMissing, NotOpen }

/// <summary>
/// Les règles des pull requests, communes à la forge (qui les applique) et à sa fenêtre (qui les montre) : ce qui bloque
/// une fusion, la fusion elle-même, les issues qu'elle ferme et les pushs qu'une protection refuse.
/// </summary>
public static partial class PullRequests
{
    public const int MaxTitle = 256, MaxBody = 65536, MaxItems = 1000, MaxList = 50, MaxName = 100, MaxApprovals = 6;

    [GeneratedRegex(@"\b(?:close[sd]?|fix(?:e[sd])?|resolve[sd]?):?\s+#(\d{1,6})\b", RegexOptions.IgnoreCase)]
    private static partial Regex ClosingWords();

    /// <summary>Les issues que ferme ce texte : « Closes #3 », « fixes #4 », « Resolved: #5 ».</summary>
    public static IReadOnlyList<int> Closes(string text) =>
        ClosingWords().Matches(text).Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToList();

    public static ObjectId? Tip(Repository repo, string branch) => repo.Refs.TryGetValue("refs/heads/" + branch, out var id) ? id : null;

    /// <summary>Les commits de la pull request, du plus ancien au plus récent : ceux de sa branche absents de la branche cible.</summary>
    public static IReadOnlyList<ObjectId> Commits(Repository repo, ObjectId @base, ObjectId head)
    {
        var known = repo.Ancestors([@base]);
        var mine = repo.Ancestors([head]).Where(id => !known.Contains(id)).ToHashSet();
        // Parents d'abord, sans récursion
        var ordered = new List<ObjectId>();
        var done = new HashSet<ObjectId>();
        var stack = new Stack<(ObjectId Id, bool Expanded)>([(head, false)]);
        while (stack.TryPop(out var item))
        {
            if (!mine.Contains(item.Id) || done.Contains(item.Id)) continue;
            if (item.Expanded) { done.Add(item.Id); ordered.Add(item.Id); continue; }
            stack.Push((item.Id, true));
            foreach (var parent in repo.GetCommit(item.Id).Parents.Reverse()) stack.Push((parent, false));
        }
        return ordered;
    }

    /// <summary>Les commits des deux côtés : ceux des branches si elle est ouverte, ceux gardés à sa fusion ou sa fermeture sinon.</summary>
    public static (ObjectId? Base, ObjectId? Head) Ends(Repository repo, ForgePullRequest pr)
    {
        if (pr.State == PullRequestState.Open) return (Tip(repo, pr.Target), Tip(repo, pr.Source));
        ObjectId? Known(string? hex) => hex is not null && new ObjectId(hex) is var id && repo.CommitOf(id) is not null ? id : null;
        return (Known(pr.Base), Known(pr.Head));
    }

    public static MergeReadiness Readiness(Repository repo, ForgeCollaboration work, ForgePullRequest pr)
    {
        if (pr.State != PullRequestState.Open) return MergeReadiness.NotOpen;
        if (Ends(repo, pr) is not ({ } into, { } from)) return MergeReadiness.BranchMissing;
        if (repo.IsAncestor(from, into)) return MergeReadiness.NothingToMerge;
        if (work.Protection(pr.Target) is { RequiredApprovals: > 0 and var required })
        {
            if (pr.ChangesRequested) return MergeReadiness.ChangesRequested;
            if (pr.Approvals < required) return MergeReadiness.NeedsApproval;
        }
        return Combine(repo, into, from) is null ? MergeReadiness.Conflict : MergeReadiness.Ready;
    }

    private static Dictionary<string, TreeEntry>? Combine(Repository repo, ObjectId into, ObjectId from)
    {
        var bases = repo.MergeBases(into, from);
        var (result, conflicts, _) = GitCli.MergeTrees(repo, bases.Count > 0 ? repo.Files(bases[0]) : [], repo.Files(into), repo.Files(from), "base", "head");
        return conflicts.Count > 0 ? null : result;
    }

    private static ObjectId Write(Repository repo, Dictionary<string, TreeEntry> files) =>
        repo.WriteTree(files.Select(f => (f.Key, f.Value.Mode, f.Value.Id)));

    /// <summary>
    /// Fusionne comme le bouton de la forge : un commit de fusion (jamais en avance rapide), un seul commit, ou les
    /// commits rejoués un à un. Rend le nouveau commit de la branche cible, ou null en cas de conflit.
    /// </summary>
    public static ObjectId? Merge(Repository repo, ForgePullRequest pr, string project, ForgeKind forge, MergeMethod method, Signature author, Signature committer)
    {
        if (Ends(repo, pr) is not ({ } into, { } from) || Combine(repo, into, from) is not { } merged) return null;
        var gitLab = forge == ForgeKind.GitLab;
        var body = pr.Body.ReplaceLineEndings("\n").Trim();
        switch (method)
        {
            case MergeMethod.Squash:
                return repo.Objects.Put(new Commit(Write(repo, merged), [into], author, committer,
                    (gitLab ? pr.Title : $"{pr.Title} (#{pr.Number})") + "\n" + (body.Length > 0 ? "\n" + body + "\n" : "")));
            case MergeMethod.Rebase:
            {
                var tip = into;
                foreach (var id in Commits(repo, into, from))
                {
                    var commit = repo.GetCommit(id);
                    if (commit.Parents.Count > 1) continue;
                    var before = commit.Parents.Count == 0 ? [] : repo.Files(commit.Parents[0]);
                    var (files, conflicts, _) = GitCli.MergeTrees(repo, before, repo.Files(tip), repo.Files(id), "base", "head");
                    if (conflicts.Count > 0) return null;
                    tip = repo.Objects.Put(new Commit(Write(repo, files), [tip], commit.Author, committer, commit.Message));
                }
                return tip;
            }
            default:
                var message = gitLab
                    ? $"Merge branch '{pr.Source}' into '{pr.Target}'\n\n{pr.Title}\n\nSee merge request {project}!{pr.Number}\n"
                    : $"Merge pull request #{pr.Number} from {project.Split('/')[0]}/{pr.Source}\n\n{pr.Title}\n";
                return repo.Objects.Put(new Commit(Write(repo, merged), [into, from], author, committer, message));
        }
    }

    /// <summary>
    /// Ce que refuse la protection à un push : « pr » (on y entre par une pull request), « force » (historique réécrit) ou
    /// « delete » ; null s'il est accepté. La création d'une branche encore absente est permise.
    /// </summary>
    public static string? Declines(ForgeCollaboration? work, Repository objects, RefUpdate update)
    {
        if (update.Old is not { } old || !update.Ref.StartsWith("refs/heads/") || work?.Protection(update.Ref["refs/heads/".Length..]) is null) return null;
        if (update.New is not { } target) return "delete";
        return objects.Objects.Contains(old) && objects.IsAncestor(old, target) ? "pr" : "force";
    }
}
