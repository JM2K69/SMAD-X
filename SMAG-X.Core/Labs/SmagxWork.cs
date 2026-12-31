using System.Text;
using System.Text.Json.Serialization;
using SMAGX.Forge;
using SMAGX.Git;
using SMAGX.Machine;

namespace SMAGX.Labs;

/// <summary>
/// Le travail de l'élève, tel qu'il part dans sa copie : ses postes (fichiers, configuration, dépôts avec tous leurs
/// objets) et l'état de la forge (projets, clés des comptes). À la correction, Studio les recrée à l'identique et y
/// passe les vérifications de l'exercice du formateur.
/// </summary>
public sealed class SmagxWork
{
    public List<StationSnapshot> Stations { get; set; } = [];
    public List<ForgeSnapshot> Forges { get; set; } = [];

    /// <summary>Le travail de ces postes, et les forges qu'ils joignent (projets et clés de leurs comptes).</summary>
    public static SmagxWork Capture(IReadOnlyDictionary<string, Workstation> stations, IReadOnlyList<IForge> forges)
    {
        var work = new SmagxWork();
        foreach (var (role, ws) in stations) work.Stations.Add(StationSnapshot.Of(role, ws));
        var accounts = stations.Values.Select(s => s.User).Distinct().ToList();
        foreach (var forge in forges) work.Forges.Add(ForgeSnapshot.Of(forge, accounts));
        return work;
    }

    /// <summary>Les postes recréés, par rôle, reliés aux forges recréées.</summary>
    public (Dictionary<string, Workstation> Stations, List<IForge> Forges) Restore()
    {
        var forges = Forges.Select(f => (IForge)new SnapshotForge(f)).ToList();
        var stations = Stations.ToDictionary(s => s.Role, s => s.Restore(forges));
        return (stations, forges);
    }
}

/// <summary>Un poste : son compte, ses fichiers (en base64), ses dossiers, sa configuration globale et ses dépôts.</summary>
public sealed class StationSnapshot
{
    public string Role { get; set; } = "";
    public string User { get; set; } = "";
    public string Host { get; set; } = "poste";

    /// <summary>L'identifiant de la machine, dérivé de la session de travail (<see cref="SmagxWorkSession"/>) ; absent dans les copies plus anciennes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? MachineId { get; set; }

    public string? FullName { get; set; }
    public string? Email { get; set; }
    public string Cwd { get; set; } = "";
    public SortedDictionary<string, string> Files { get; set; } = new(StringComparer.Ordinal);
    public List<string> Directories { get; set; } = [];
    public SortedDictionary<string, string> GlobalConfig { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<RepositorySnapshot> Repositories { get; set; } = [];

    public static StationSnapshot Of(string role, Workstation ws) => new()
    {
        Role = role, User = ws.User, Host = ws.Host, MachineId = ws.MachineId, FullName = ws.FullName, Email = ws.Email, Cwd = ws.Cwd,
        Files = new(ws.Files.ToDictionary(f => f.Key, f => Convert.ToBase64String(f.Value)), StringComparer.Ordinal),
        Directories = ws.Directories.Order(StringComparer.Ordinal).ToList(),
        GlobalConfig = new(ws.GlobalConfig, StringComparer.OrdinalIgnoreCase),
        Repositories = ws.Repositories.Values.OrderBy(r => r.Root, StringComparer.Ordinal).Select(RepositorySnapshot.Of).ToList()
    };

    public Workstation Restore(IEnumerable<IForge> forges)
    {
        var ws = new Workstation(User, Host) { FullName = FullName, Email = Email, Interactive = false };
        Fill(ws);
        ws.Network.AddRange(forges);
        return ws;
    }

    /// <summary>
    /// Remet ce travail sur un poste neuf du même compte. Les phrases de passe des clés SSH ne sont pas dans la copie (un
    /// élève peut y avoir mis un vrai mot de passe) : ses clés reviennent sans phrase.
    /// </summary>
    public void Fill(Workstation ws)
    {
        ws.MachineId = MachineId;
        foreach (var dir in Directories) ws.Directories.Add(dir);
        foreach (var (path, data) in Files) ws.Files[path] = Convert.FromBase64String(data);
        foreach (var (key, value) in GlobalConfig) ws.GlobalConfig[key] = value;
        foreach (var repo in Repositories) ws.Repositories[repo.Root] = repo.Restore();
        ws.Cwd = Cwd.Length > 0 && ws.DirectoryExists(Cwd) ? Cwd : ws.Home;
    }
}

public sealed record ObjectSnapshot(string Id, string Type, string Data);

/// <summary>Une ligne de reflog : ancien et nouveau commit, auteur (« Nom &lt;mail&gt; horodatage fuseau »), message.</summary>
public sealed record ReflogSnapshot(string? Old, string New, string Who, string Message);

/// <summary>Un revert, un cherry-pick ou un rebase en cours, avec ses listes de commits.</summary>
public sealed record SequencerSnapshot(SequencerKind Kind, string? Current, List<string> Todo, List<string> Done, string OrigHead,
    string? HeadName, string? Onto, int Total);

public sealed record IndexEntrySnapshot(string Path, string Mode, string Id, int Stage);

/// <summary>Un dépôt : ses objets (type et contenu brut, relus et vérifiés par leur identifiant), ses références, son index.</summary>
public sealed class RepositorySnapshot
{
    public string Root { get; set; } = "";
    public bool Bare { get; set; }
    public string? HeadRef { get; set; }
    public string? DetachedHead { get; set; }
    public string? DetachedAt { get; set; }
    public string? MergeHead { get; set; }
    public string? MergeMessage { get; set; }
    public string? PreviousBranch { get; set; }
    public SortedDictionary<string, string> Refs { get; set; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, string> Config { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public SortedDictionary<string, string> RemoteHeads { get; set; } = new(StringComparer.Ordinal);
    public List<IndexEntrySnapshot> Index { get; set; } = [];
    public List<ObjectSnapshot> Objects { get; set; } = [];

    /// <summary>Ce qui a été tapé pour détacher HEAD (« v1.0 »), que « git status » affiche ; absent des copies plus anciennes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DetachedName { get; set; }

    /// <summary>Les reflogs (HEAD, branches, et refs/stash qui porte la liste des stash) ; absents des copies plus anciennes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<string, List<ReflogSnapshot>>? Reflogs { get; set; }

    /// <summary>Un revert, un cherry-pick ou un rebase arrêté sur un conflit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SequencerSnapshot? Sequencer { get; set; }

    public static RepositorySnapshot Of(Repository repo)
    {
        var snapshot = new RepositorySnapshot
        {
            Root = repo.Root, Bare = repo.Bare, HeadRef = repo.HeadRef, DetachedHead = repo.DetachedHead?.Hex, DetachedAt = repo.DetachedAt?.Hex,
            MergeHead = repo.MergeHead?.Hex, MergeMessage = repo.MergeMessage, PreviousBranch = repo.PreviousBranch,
            Refs = new(repo.Refs.ToDictionary(r => r.Key, r => r.Value.Hex), StringComparer.Ordinal),
            Config = new(repo.Config, StringComparer.OrdinalIgnoreCase),
            RemoteHeads = new(repo.RemoteHeads, StringComparer.Ordinal),
            Index = repo.Index.Entries.Select(e => new IndexEntrySnapshot(e.Path, e.Mode, e.Id.Hex, 0)).ToList(),
            DetachedName = repo.DetachedName,
            Reflogs = repo.Reflogs.Count == 0 ? null : new(repo.Reflogs.ToDictionary(r => r.Key,
                r => r.Value.Select(e => new ReflogSnapshot(e.Old?.Hex, e.New.Hex, e.Who.Raw, e.Message)).ToList()), StringComparer.Ordinal),
            Sequencer = repo.Sequencer is { } q ? new SequencerSnapshot(q.Kind, q.Current?.Hex, q.Todo.Select(i => i.Hex).ToList(),
                q.Done.Select(i => i.Hex).ToList(), q.OrigHead.Hex, q.HeadName, q.Onto?.Hex, q.Total) : null
        };
        foreach (var (path, stages) in repo.Index.Conflicts)
            for (var stage = 0; stage < stages.Length; stage++)
                if (stages[stage] is { } entry) snapshot.Index.Add(new IndexEntrySnapshot(path, entry.Mode, entry.Id.Hex, stage + 1));
        snapshot.Objects = repo.Objects.Ids.OrderBy(id => id.Hex, StringComparer.Ordinal)
            .Select(id => repo.Objects.Get(id) is var o ? new ObjectSnapshot(id.Hex, o.TypeName, Convert.ToBase64String(o.Body())) : null!).ToList();
        return snapshot;
    }

    public Repository Restore()
    {
        var repo = new Repository(Root, Bare)
        {
            HeadRef = HeadRef, DetachedHead = Id(DetachedHead), DetachedAt = Id(DetachedAt), MergeHead = Id(MergeHead),
            MergeMessage = MergeMessage, PreviousBranch = PreviousBranch, DetachedName = DetachedName
        };
        foreach (var (name, entries) in Reflogs ?? [])
            repo.Reflogs[name] = entries.Select(e => new ReflogEntry(Id(e.Old), ObjectId.Parse(e.New), ObjectCodec.DecodeSignature(e.Who), e.Message)).ToList();
        if (Sequencer is { } q)
        {
            if (!Enum.IsDefined(q.Kind) || q.Total < 0) throw new InvalidDataException("opération en cours illisible");
            var state = new SequencerState
            {
                Kind = q.Kind, Current = Id(q.Current), OrigHead = ObjectId.Parse(q.OrigHead), HeadName = q.HeadName, Onto = Id(q.Onto), Total = q.Total
            };
            state.Todo.AddRange(q.Todo.Select(ObjectId.Parse));
            state.Done.AddRange(q.Done.Select(ObjectId.Parse));
            repo.Sequencer = state;
        }
        foreach (var o in Objects)
        {
            var id = repo.Objects.Put(ObjectCodec.Decode(o.Type, Convert.FromBase64String(o.Data)));
            if (id.Hex != o.Id) throw new InvalidDataException($"objet altéré : {o.Id}");
        }
        foreach (var (name, id) in Refs) repo.Refs[name] = ObjectId.Parse(id);
        foreach (var (key, value) in Config) repo.Config[key] = value;
        foreach (var (key, value) in RemoteHeads) repo.RemoteHeads[key] = value;
        repo.Index.Load(Index.Where(e => e.Stage == 0).Select(e => new IndexEntry(e.Path, e.Mode, ObjectId.Parse(e.Id))));
        foreach (var conflict in Index.Where(e => e.Stage > 0).GroupBy(e => e.Path))
        {
            IndexEntry? Stage(int n) => conflict.FirstOrDefault(e => e.Stage == n) is { } e ? new IndexEntry(e.Path, e.Mode, ObjectId.Parse(e.Id), n) : null;
            repo.Index.SetConflict(conflict.Key, Stage(1), Stage(2), Stage(3));
        }
        return repo;
    }

    private static ObjectId? Id(string? hex) => hex is null ? null : ObjectId.Parse(hex);
}

/// <summary>Une forge : ses projets (copies des dépôts nus) et les clés SSH des comptes des postes.</summary>
public sealed class ForgeSnapshot
{
    public string Host { get; set; } = "";
    public ForgeKind Kind { get; set; }
    public List<RepositorySnapshot> Projects { get; set; } = [];
    public SortedDictionary<string, List<ForgeKey>> Keys { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Les issues, pull requests et branches protégées de chaque projet ; absentes sans travail de ce genre et des copies plus anciennes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<string, ForgeCollaboration>? Collaborations { get; set; }

    public static ForgeSnapshot Of(IForge forge, IEnumerable<string> accounts)
    {
        var snapshot = new ForgeSnapshot { Host = forge.Host, Kind = forge.Kind };
        foreach (var project in forge.Projects())
            if (forge.Open(project.Path) is { } repo)
            {
                var copy = RepositorySnapshot.Of(repo);
                copy.Root = project.Path;
                snapshot.Projects.Add(copy);
                if (forge.Collaboration(project.Path) is { IsEmpty: false } work)
                    (snapshot.Collaborations ??= new(StringComparer.Ordinal))[project.Path] = work;
            }
        foreach (var account in accounts)
            if (forge.Keys(account) is { Count: > 0 } keys) snapshot.Keys[account] = keys.ToList();
        return snapshot;
    }
}

/// <summary>La forge recréée depuis une copie, en lecture seule : ce que le correcteur regarde (projets, clés).</summary>
public sealed class SnapshotForge(ForgeSnapshot snapshot) : IForge
{
    private readonly Dictionary<string, Repository> _projects = snapshot.Projects.ToDictionary(p => p.Root, p => p.Restore(), StringComparer.Ordinal);

    public string Host => snapshot.Host;
    public ForgeKind Kind => snapshot.Kind;
    public bool Ssh => true;
    public void Ping() { }
    public string? Authenticate(string publicKey) => null;
    public IReadOnlyList<ForgeKey> Keys(string account) => snapshot.Keys.TryGetValue(account, out var keys) ? keys : [];
    public string? AddKey(string account, string title, string publicKey) => "invalid";
    public void RemoveKey(string account, string fingerprint) { }
    public Repository? Open(string project) => _projects.GetValueOrDefault(project);
    public IReadOnlyList<string> Push(string project, ObjectStore objects, IReadOnlyList<RefUpdate> updates) => updates.Select(u => u.Ref).ToList();
    public string NewBranchMessage(RemoteUrl url, string branch) => "";
    public IReadOnlyList<ProjectInfo> Projects() =>
        _projects.Select(p => new ProjectInfo(p.Key, p.Value.Refs.Where(r => r.Key.StartsWith("refs/heads/")).Select(r => (r.Key["refs/heads/".Length..], r.Value.Short)).ToList())).ToList();
    public bool Create(string project) => false;

    public ForgeCollaboration? Collaboration(string project) => !_projects.ContainsKey(project) ? null
        : snapshot.Collaborations?.GetValueOrDefault(project)?.Checked() ?? new ForgeCollaboration();

    public ForgeOutcome Act(string project, ForgeAction action) => new("read-only");
}
