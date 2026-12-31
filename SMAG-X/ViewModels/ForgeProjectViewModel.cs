using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SMAGX.Forge;
using SMAGX.Git;

namespace SMAGX.ViewModels;

/// <summary>
/// « Voir le dépôt… » : le dépôt distant tel qu'il est sur la forge, comme la page d'un projet GitLab ou GitHub. Son
/// graphe, ses branches et les fichiers du dernier commit d'une branche. Il se relit après chaque commande : on y voit
/// ce qu'un « git push » a envoyé, et ce que le poste n'a pas encore récupéré (« git fetch » met à jour origin/…).
/// </summary>
public sealed partial class ForgeProjectViewModel : ObservableObject
{
    private static SmagxText Text => SmagxText.Instance;
    private readonly Func<IForge?> _forge;
    private Repository? _repo;

    /// <param name="forge">La forge du projet telle qu'elle est maintenant : une nouvelle session, ou le travail à deux, la remplacent.</param>
    /// <param name="actor">Le compte du poste affiché, qui ouvre issues et pull requests ; absent, le projet se lit seulement.</param>
    public ForgeProjectViewModel(Func<IForge?> forge, string host, ForgeKind kind, string project, Func<ForgeActor>? actor = null)
    {
        _actor = actor;
        _forge = forge;
        Host = host;
        Kind = kind;
        Project = project;
    }

    public string Host { get; }
    public ForgeKind Kind { get; }
    public string Project { get; }
    public bool IsGitHub => Kind == ForgeKind.GitHub;
    public bool IsGitLab => Kind != ForgeKind.GitHub;
    public string Url => $"git@{Host}:{Project}.git";
    public string Heading => $"{Project} · {Host}";

    /// <summary>« 2 branches · 3 commits » ; vide si le dépôt n'a rien.</summary>
    [ObservableProperty] private string _summary = "";

    /// <summary>Le graphe de tous les commits du projet (ses branches et HEAD, la branche par défaut), ou null.</summary>
    [ObservableProperty] private CommitGraph? _graph;

    /// <summary>Pourquoi il n'y a pas de graphe : dépôt vide, projet supprimé, forge injoignable.</summary>
    [ObservableProperty] private string _message = "";

    public bool HasMessage => Message.Length > 0;
    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    public ObservableCollection<string> Branches { get; } = [];

    /// <summary>L'onglet affiché : Code, Issues, Pull requests ou Réglages.</summary>
    [ObservableProperty] private int _selectedTab;

    [ObservableProperty] private string? _selectedBranch;

    /// <summary>Le dernier commit de la branche choisie : « 6a2228e Page des projets · Alice Martin ».</summary>
    [ObservableProperty] private string _lastCommit = "";

    public ObservableCollection<FileEntry> Entries { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile))]
    private FileEntry? _selectedEntry;

    [ObservableProperty] private string _fileText = "";

    public bool HasFile => SelectedEntry is { IsFolder: false };

    partial void OnSelectedBranchChanged(string? value) => ShowFiles();

    partial void OnSelectedEntryChanged(FileEntry? value) => ShowFile();

    /// <summary>Relit le projet sur la forge (par le réseau si elle est chez un camarade), sans bloquer l'interface.</summary>
    public async Task RefreshAsync()
    {
        Repository? repo = null;
        ForgeCollaboration? work = null;
        var message = "";
        try
        {
            var forge = _forge();
            if (forge is not null) (repo, work) = await Task.Run(() => (forge.Open(Project), forge.Collaboration(Project)));
            if (forge is not null && repo is null)
                message = Text.T("Ce projet n'existe pas sur cette forge.", "This project does not exist on this forge.");
            if (forge is null) message = Text["Forge.Unreachable"];
        }
        catch (ForgeUnavailableException)
        {
            message = Text["Forge.Unreachable"];
        }
        catch (Exception e) when (e is InvalidDataException or FormatException or KeyNotFoundException or InvalidCastException)
        {
            (repo, work) = (null, null);
            message = Text.T("Forge illisible : ", "Unreadable forge: ") + e.Message;
        }
        _repo = repo;
        var branches = repo?.Refs.Keys.Where(k => k.StartsWith("refs/heads/")).Select(k => k["refs/heads/".Length..]).ToList() ?? [];
        if (repo is not null && branches.Count == 0)
            message = Text.T("Dépôt vide : aucune branche, aucun commit. Le premier « git push » y enverra une branche.",
                "Empty repository: no branch, no commit. The first \"git push\" will send a branch here.");
        Message = message;
        Graph = repo is null || branches.Count == 0 ? null : CommitGraph.Build(repo);
        var commits = Graph?.Rows.Count ?? 0;
        Summary = branches.Count == 0 ? ""
            : Text.T($"{branches.Count} branche{(branches.Count > 1 ? "s" : "")} · {commits} commit{(commits > 1 ? "s" : "")}",
                $"{branches.Count} branch{(branches.Count > 1 ? "es" : "")} · {commits} commit{(commits > 1 ? "s" : "")}");

        // Les branches : la sélection est gardée si elle existe encore, sinon la branche par défaut (HEAD de la forge)
        var keep = SelectedBranch;
        if (!branches.SequenceEqual(Branches))
        {
            Branches.Clear();
            foreach (var branch in branches) Branches.Add(branch);
        }
        var chosen = keep is not null && branches.Contains(keep) ? keep : repo?.CurrentBranch is { } d && branches.Contains(d) ? d : branches.FirstOrDefault();
        if (chosen != SelectedBranch) SelectedBranch = chosen;
        else ShowFiles();
        ShowWork(repo is null ? null : work);
    }

    // Les fichiers du dernier commit de la branche, en arborescence ; le fichier ouvert reste ouvert s'il existe encore
    private void ShowFiles()
    {
        var keep = SelectedEntry?.Path;
        var entries = new List<FileEntry>();
        LastCommit = "";
        if (_repo is { } repo && SelectedBranch is { } branch && repo.Refs.TryGetValue("refs/heads/" + branch, out var tip))
        {
            var commit = repo.GetCommit(tip);
            LastCommit = $"{tip.Hex[..7]} {commit.Subject} · {commit.Author.Name}";
            AddTree(repo, commit.Tree, "", 0, entries);
        }
        if (!entries.SequenceEqual(Entries))
        {
            Entries.Clear();
            foreach (var entry in entries) Entries.Add(entry);
        }
        SelectedEntry = Entries.FirstOrDefault(e => e.Path == keep);
        ShowFile();
    }

    /// <summary>Dossiers imbriqués et fichiers affichés au plus : un dépôt piégé ne fait plus déborder la pile de l'interface.</summary>
    private const int MaxShownDepth = 64, MaxShownEntries = 5000;

    private static void AddTree(Repository repo, ObjectId treeId, string prefix, int depth, List<FileEntry> entries)
    {
        if (depth >= MaxShownDepth || entries.Count >= MaxShownEntries || !repo.Objects.TryGet<Tree>(treeId, out var tree)) return;
        // Les dossiers d'abord, puis les fichiers, comme le panneau Fichiers du poste et les forges
        foreach (var entry in tree.Entries.Where(e => e.IsTree).OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            entries.Add(new FileEntry(prefix + entry.Name, entry.Name, depth, IsFolder: true, IsEmpty: false));
            AddTree(repo, entry.Id, prefix + entry.Name + "/", depth + 1, entries);
        }
        foreach (var entry in tree.Entries.Where(e => !e.IsTree).OrderBy(e => e.Name, StringComparer.Ordinal))
            entries.Add(new FileEntry(prefix + entry.Name, entry.Name, depth, IsFolder: false, IsEmpty: false));
    }

    private void ShowFile()
    {
        FileText = "";
        if (_repo is not { } repo || SelectedEntry is not { IsFolder: false } entry || SelectedBranch is not { } branch
            || !repo.Refs.TryGetValue("refs/heads/" + branch, out var tip)) return;
        var id = repo.GetCommit(tip).Tree;
        foreach (var part in entry.Path.Split('/'))
        {
            var found = repo.Objects.Get<Tree>(id).Entries.FirstOrDefault(e => e.Name == part);
            if (found is null) return;
            id = found.Id;
        }
        FileText = repo.Objects.Get<Blob>(id).Text;
    }
}
