using SMAGX.Git;
using SMAGX.Ssh;

namespace SMAGX.Forge;

public enum ForgeKind { GitLab, GitHub }

/// <summary>Une adresse de dépôt distant : « git@gitlab.example:classe/projet.git », « ssh://git@hôte/chemin », « https://hôte/chemin ».</summary>
public sealed record RemoteUrl(string Original, string Host, string Path, bool Ssh)
{
    /// <summary>Le chemin du dépôt sur la forge, sans « .git » : « classe/projet ».</summary>
    public string Project => Path.EndsWith(".git") ? Path[..^4] : Path;

    /// <summary>L'utilisateur SSH de l'adresse (« git » dans « git@gitlab.example:… »), ou null s'il n'y en a pas.</summary>
    public string? User
    {
        get
        {
            var rest = Original.StartsWith("ssh://") ? Original["ssh://".Length..] : Original;
            var end = Original.StartsWith("ssh://") ? rest.IndexOf('/') : rest.IndexOf(':');
            var at = rest.IndexOf('@');
            return Ssh && at > 0 && (end < 0 || at < end) ? rest[..at] : null;
        }
    }

    /// <summary>L'adresse sans l'utilisateur, comme Git l'écrit après « To » (« gitlab.example:classe/projet.git »).</summary>
    public string Anonymized => Ssh ? $"{Host}:{Path}" : $"https://{Host}/{Path}";

    /// <summary>L'adresse après « From » dans « git fetch » : anonymisée et sans « .git ».</summary>
    public string FromDisplay => Anonymized.EndsWith(".git") ? Anonymized[..^4] : Anonymized;

    public static RemoteUrl? Parse(string url)
    {
        url = url.Trim();
        if (url.StartsWith("ssh://"))
        {
            var rest = url["ssh://".Length..];
            var at = rest.IndexOf('@');
            if (at >= 0) rest = rest[(at + 1)..];
            var slash = rest.IndexOf('/');
            return slash <= 0 ? null : new RemoteUrl(url, rest[..slash].Split(':')[0], rest[(slash + 1)..], true);
        }
        if (url.StartsWith("https://") || url.StartsWith("http://"))
        {
            var rest = url[(url.IndexOf("://") + 3)..];
            var slash = rest.IndexOf('/');
            return slash <= 0 ? null : new RemoteUrl(url, rest[..slash], rest[(slash + 1)..], false);
        }
        // Forme scp : utilisateur@hôte:chemin
        var colon = url.IndexOf(':');
        if (colon <= 0 || url.Contains('/') && url.IndexOf('/') < colon) return null;
        var hostPart = url[..colon];
        var host = hostPart.Contains('@') ? hostPart[(hostPart.IndexOf('@') + 1)..] : hostPart;
        return new RemoteUrl(url, host, url[(colon + 1)..].TrimStart('/'), true);
    }
}

/// <summary>
/// La forge simulée (façon GitLab ou GitHub) : ses dépôts nus par chemin « groupe/projet ». Elle vit dans un SMAG-X :
/// celui de l'élève, ou celui qui sert de serveur à deux élèves ; ses opérations sont protégées par un verrou, car les
/// postes et le serveur réseau l'utilisent depuis plusieurs fils.
/// </summary>
public sealed partial class Forge(string host = "gitlab.example", ForgeKind kind = ForgeKind.GitLab) : IForge
{
    private readonly object _sync = new();
    private readonly SortedDictionary<string, Repository> _repositories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ForgeCollaboration> _work = new(StringComparer.Ordinal);

    public string Host { get; } = host;
    public ForgeKind Kind { get; } = kind;

    /// <summary>Faux pour la comparaison avec le vrai Git (dépôt file://, sans message du serveur) ; vrai dans l'application.</summary>
    public bool ServerMessages { get; init; } = true;

    /// <summary>Faux pour la comparaison avec le vrai Git (file://, sans SSH) ; vrai dans l'application.</summary>
    public bool Ssh { get; init; } = true;

    private readonly Dictionary<string, List<(string Title, SshPublicKey Key, DateTimeOffset Added)>> _keys = new(StringComparer.Ordinal);

    public void Ping() { }

    public string? Authenticate(string publicKey)
    {
        if (SshPublicKey.Parse(publicKey) is not { } key) return null;
        lock (_sync)
            return _keys.FirstOrDefault(a => a.Value.Any(k => k.Key.SameKey(key))).Key;
    }

    public IReadOnlyList<ForgeKey> Keys(string account)
    {
        lock (_sync)
            return _keys.TryGetValue(account, out var keys)
                ? keys.Select(k => new ForgeKey(k.Title, k.Key.Label, k.Key.Fingerprint, k.Added) { PublicKey = k.Key.Line }).ToList()
                : [];
    }

    public string? AddKey(string account, string title, string publicKey)
    {
        if (SshPublicKey.Parse(publicKey) is not { } key) return "invalid";
        lock (_sync)
        {
            // Une clé désigne un seul compte : la forge refuse de l'enregistrer deux fois
            if (_keys.Values.Any(list => list.Any(k => k.Key.SameKey(key)))) return "taken";
            if (!_keys.TryGetValue(account, out var keys)) _keys[account] = keys = [];
            keys.Add((title.Trim().Length > 0 ? title.Trim() : key.Comment, key, DateTimeOffset.Now));
        }
        Changed?.Invoke();
        return null;
    }

    public void RemoveKey(string account, string fingerprint)
    {
        lock (_sync)
            if (_keys.TryGetValue(account, out var keys)) keys.RemoveAll(k => k.Key.Fingerprint == fingerprint);
        Changed?.Invoke();
    }

    /// <summary>
    /// Reprend l'état d'une forge enregistré dans une copie : ses projets et les clés de ses comptes. Une clé dont la copie
    /// n'a que l'empreinte (copie plus ancienne) est retrouvée parmi <paramref name="publicKeys"/>, les fichiers .pub des postes.
    /// </summary>
    public void Load(SMAGX.Labs.ForgeSnapshot snapshot, IEnumerable<string> publicKeys)
    {
        var known = publicKeys.Select(SshPublicKey.Parse).OfType<SshPublicKey>().ToList();
        lock (_sync)
        {
            _repositories.Clear();
            _work.Clear();
            _keys.Clear();
            foreach (var (project, work) in snapshot.Collaborations ?? []) _work[project] = work.Checked().Copy();
            foreach (var project in snapshot.Projects)
            {
                var saved = project.Restore();
                var repo = new Repository("/" + project.Root + ".git", bare: true) { HeadRef = saved.HeadRef };
                repo.Objects.CopyFrom(saved.Objects);
                foreach (var (name, id) in saved.Refs) repo.Refs[name] = id;
                _repositories[project.Root] = repo;
            }
            foreach (var (account, keys) in snapshot.Keys)
                _keys[account] = keys
                    .Select(k => (k.Title, Key: k.PublicKey is { } line ? SshPublicKey.Parse(line) : known.FirstOrDefault(p => p.Fingerprint == k.Fingerprint), k.Added))
                    .Where(k => k.Key is not null).Select(k => (k.Title, k.Key!, k.Added)).ToList();
        }
        Changed?.Invoke();
    }

    /// <summary>Changé à chaque projet créé ou branche poussée (pour rafraîchir la carte Forge).</summary>
    public event Action? Changed;

    /// <summary>Un dépôt vide, comme « Nouveau projet » sur la forge : sa branche par défaut est main.</summary>
    public Repository Create(string project, string defaultBranch = "main")
    {
        Repository repo;
        lock (_sync)
        {
            if (_repositories.TryGetValue(project, out var existing)) return existing;
            repo = new Repository("/" + project + ".git", bare: true) { HeadRef = "refs/heads/" + defaultBranch };
            _repositories[project] = repo;
        }
        Changed?.Invoke();
        return repo;
    }

    bool IForge.Create(string project)
    {
        lock (_sync)
            if (_repositories.ContainsKey(project)) return false;
        Create(project);
        return true;
    }

    public Repository? Open(string project)
    {
        lock (_sync)
        {
            if (!_repositories.TryGetValue(project, out var repo)) return null;
            var copy = new Repository(repo.Root, bare: true) { HeadRef = repo.HeadRef };
            copy.Objects.CopyFrom(repo.Objects);
            foreach (var (name, id) in repo.Refs) copy.Refs[name] = id;
            return copy;
        }
    }

    public IReadOnlyList<string> Push(string project, ObjectStore objects, IReadOnlyList<RefUpdate> updates)
    {
        var rejected = new List<string>();
        lock (_sync)
        {
            if (!_repositories.TryGetValue(project, out var repo)) return updates.Select(u => u.Ref).ToList();
            repo.Objects.CopyFrom(objects);
            var work = _work.GetValueOrDefault(project);
            foreach (var update in updates)
            {
                var current = repo.Refs.TryGetValue(update.Ref, out var id) ? id : (ObjectId?)null;
                // Comme receive-pack : une branche bien nommée, et un commit dont tout l'historique est arrivé
                if (!IsPushableRef(update.Ref) || !Equals(current, update.Old)) { rejected.Add(update.Ref); continue; }
                // Une branche protégée ne reçoit rien en direct : on y entre par une pull request
                if (PullRequests.Declines(work, repo, update) is not null) { rejected.Add(update.Ref); continue; }
                if (update.New is not { } target)
                {
                    // La branche par défaut du projet ne se supprime pas
                    if (current is null || update.Ref == repo.HeadRef) rejected.Add(update.Ref);
                    else
                    {
                        if (work is not null) CloseFor(repo, work, update.Ref);
                        repo.Refs.Remove(update.Ref);
                        repo.Reflogs.Remove(update.Ref);
                    }
                    continue;
                }
                if (!IsComplete(repo.Objects, target)) { rejected.Add(update.Ref); continue; }
                repo.Refs[update.Ref] = target;
                // « Closes #3 » dans le message d'un commit arrivé sur la branche par défaut ferme l'issue
                if (work is not null && update.Ref == repo.HeadRef && update.Old is { } before && repo.CommitOf(target) is { } tip)
                    foreach (var arrived in PullRequests.Commits(repo, before, tip)) Close(work, repo.GetCommit(arrived).Message, null);
                if (work is not null && update.Ref.StartsWith("refs/heads/")) Settle(repo, work, update.Ref["refs/heads/".Length..]);
            }
        }
        Changed?.Invoke();
        return rejected;
    }

    /// <summary>
    /// Une branche poussée : « refs/heads/ » puis un nom que git check-ref-format accepte (pas de « .. », de « @{ », de
    /// caractère de contrôle, d'espace ni de « ~^:?*[\ », pas de composant vide ou commençant par un point, pas de « .lock »).
    /// </summary>
    public static bool IsBranchRef(string? name) => IsRefUnder(name, "refs/heads/");

    /// <summary>Une branche ou une étiquette (« refs/tags/v1.0 ») bien nommée : ce que la forge accepte de recevoir.</summary>
    public static bool IsPushableRef(string? name) => IsRefUnder(name, "refs/heads/") || IsRefUnder(name, "refs/tags/");

    private static bool IsRefUnder(string? name, string prefix)
    {
        if (name is null || !name.StartsWith(prefix, StringComparison.Ordinal) || name.Length > 255) return false;
        var branch = name[prefix.Length..];
        if (branch.Length == 0 || branch == "@" || branch.EndsWith('/') || branch.EndsWith('.') || branch.Contains("..") || branch.Contains("@{")
            || branch.Any(c => c < 0x20 || c == 0x7f || " ~^:?*[\\".Contains(c)))
            return false;
        return branch.Split('/').All(part => part.Length > 0 && !part.StartsWith('.') && !part.EndsWith(".lock", StringComparison.Ordinal));
    }

    /// <summary>
    /// Le commit et tout ce qu'il cite sont là, avec le bon type : ses parents, leurs arbres et leurs fichiers. Git refuse
    /// de même un push incomplet (« missing necessary objects »), et une branche ne pointe jamais vers un objet absent.
    /// </summary>
    public static bool IsComplete(ObjectStore objects, ObjectId commit)
    {
        // Une étiquette annotée : elle doit mener, par d'autres étiquettes au plus, à un commit complet
        for (var depth = 0; objects.TryGet<Tag>(commit, out var tag); depth++)
        {
            if (depth >= 32 || tag.TargetType != "commit" && tag.TargetType != "tag") return false;
            commit = tag.Target;
        }
        var seen = new HashSet<ObjectId>();
        var commits = new Stack<ObjectId>([commit]);
        var trees = new Stack<(ObjectId Id, int Depth)>();
        while (commits.TryPop(out var id))
        {
            if (!seen.Add(id)) continue;
            if (!objects.TryGet<Commit>(id, out var c)) return false;
            foreach (var parent in c.Parents) commits.Push(parent);
            trees.Push((c.Tree, 1));
            while (trees.TryPop(out var tree))
            {
                if (!seen.Add(tree.Id)) continue;
                if (tree.Depth > Repository.MaxTreeDepth || !objects.TryGet<Tree>(tree.Id, out var t)) return false;
                foreach (var entry in t.Entries)
                    if (entry.IsTree) trees.Push((entry.Id, tree.Depth + 1));
                    else if (!objects.TryGet<Blob>(entry.Id, out _)) return false;
            }
        }
        return true;
    }

    public IReadOnlyList<ProjectInfo> Projects()
    {
        lock (_sync)
            return _repositories.Select(r => new ProjectInfo(r.Key, r.Value.Refs.Where(x => x.Key.StartsWith("refs/heads/"))
                .Select(x => (x.Key["refs/heads/".Length..], x.Value.Short)).ToList())).ToList();
    }

    /// <summary>Le message que la forge écrit après l'envoi d'une nouvelle branche (« remote: To create a merge request… »).</summary>
    public string NewBranchMessage(RemoteUrl url, string branch) => ServerMessages ? BranchMessage(Kind, Host, url, branch) : "";

    public static string BranchMessage(ForgeKind kind, string host, RemoteUrl url, string branch) => kind == ForgeKind.GitLab
        ? $"remote: \nremote: To create a merge request for {branch}, visit:\nremote:   https://{host}/{url.Project}/-/merge_requests/new?merge_request%5Bsource_branch%5D={Uri.EscapeDataString(branch)}\nremote: \n"
        : $"remote: \nremote: Create a pull request for '{branch}' on GitHub by visiting:\nremote:      https://{host}/{url.Project}/pull/new/{branch}\nremote: \n";
}
