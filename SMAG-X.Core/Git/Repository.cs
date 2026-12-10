namespace SMAGX.Git;

/// <summary>Une entrée de l'index : chemin (avec « / »), mode, contenu, et étape d'un conflit (0 hors conflit, 1 base, 2 nous, 3 eux).</summary>
public sealed record IndexEntry(string Path, string Mode, ObjectId Id, int Stage = 0);

/// <summary>L'index (la zone de préparation) : ce qui partira dans le prochain commit.</summary>
public sealed class GitIndex
{
    private readonly SortedDictionary<string, IndexEntry> _entries = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, IndexEntry?[]> _conflicts = new(StringComparer.Ordinal);

    /// <summary>Les entrées hors conflit, dans l'ordre des chemins.</summary>
    public IEnumerable<IndexEntry> Entries => _entries.Values;

    /// <summary>Les chemins en conflit, avec leurs étapes 1, 2 et 3 (null si absente de ce côté).</summary>
    public IReadOnlyDictionary<string, IndexEntry?[]> Conflicts => _conflicts;

    public bool HasConflicts => _conflicts.Count > 0;

    public bool Contains(string path) => _entries.ContainsKey(path) || _conflicts.ContainsKey(path);

    public IndexEntry? Get(string path) => _entries.GetValueOrDefault(path);

    public void Set(IndexEntry entry)
    {
        _conflicts.Remove(entry.Path);
        _entries[entry.Path] = entry with { Stage = 0 };
    }

    public void Remove(string path)
    {
        _entries.Remove(path);
        _conflicts.Remove(path);
    }

    /// <summary>Un chemin en conflit : ses trois versions remplacent l'entrée normale.</summary>
    public void SetConflict(string path, IndexEntry? @base, IndexEntry? ours, IndexEntry? theirs)
    {
        _entries.Remove(path);
        _conflicts[path] = [@base, ours, theirs];
    }

    public void Clear()
    {
        _entries.Clear();
        _conflicts.Clear();
    }

    /// <summary>Le contenu de l'index comme dictionnaire chemin → entrée (hors conflits).</summary>
    public Dictionary<string, IndexEntry> Snapshot() => new(_entries, StringComparer.Ordinal);

    public void Load(IEnumerable<IndexEntry> entries)
    {
        Clear();
        foreach (var entry in entries)
            _entries[entry.Path] = entry;
    }
}

/// <summary>Une ligne du journal des références (reflog) : ancien et nouveau commit, auteur, message.</summary>
public sealed record ReflogEntry(ObjectId? Old, ObjectId New, Signature Who, string Message);

/// <summary>L'opération du séquenceur de Git interrompue par un conflit : revert, cherry-pick ou rebase.</summary>
public enum SequencerKind { Revert, CherryPick, Rebase }

/// <summary>
/// Un revert, un cherry-pick ou un rebase en cours (le dossier .git/sequencer ou .git/rebase-merge de Git) : le commit
/// arrêté sur un conflit, ceux qui restent, ceux déjà faits, et de quoi tout annuler.
/// </summary>
public sealed class SequencerState
{
    public required SequencerKind Kind { get; init; }

    /// <summary>Le commit en cours d'application (REVERT_HEAD, CHERRY_PICK_HEAD, ou le pick arrêté du rebase), null s'il n'y en a plus.</summary>
    public ObjectId? Current { get; set; }

    /// <summary>Les commits qui restent à appliquer, dans l'ordre.</summary>
    public List<ObjectId> Todo { get; } = [];

    /// <summary>Les commits déjà traités (rebase : « Last commands done »).</summary>
    public List<ObjectId> Done { get; } = [];

    /// <summary>HEAD avant l'opération (ORIG_HEAD) : là où --abort ramène.</summary>
    public required ObjectId OrigHead { get; init; }

    /// <summary>Rebase : la branche rebasée (refs/heads/…) et le commit sur lequel elle est rejouée.</summary>
    public string? HeadName { get; init; }
    public ObjectId? Onto { get; init; }

    /// <summary>Rebase : le nombre total de commits à rejouer (« Rebasing (2/3) »).</summary>
    public int Total { get; set; }
}

/// <summary>Un dépôt Git : objets, références, HEAD, index et configuration locale. Le répertoire de travail est sur le poste.</summary>
public sealed class Repository(string root, bool bare = false)
{
    /// <summary>Le dossier du dépôt sur le poste (« /home/alice/projet »), ou le dépôt nu sur la forge.</summary>
    public string Root { get; } = root;

    public bool Bare { get; } = bare;

    public ObjectStore Objects { get; } = new();

    /// <summary>Les références, par nom complet : refs/heads/main, refs/remotes/origin/main, refs/tags/v1.</summary>
    public SortedDictionary<string, ObjectId> Refs { get; } = new(StringComparer.Ordinal);

    /// <summary>HEAD attachée à une branche (son nom complet), ou null si HEAD est détachée.</summary>
    public string? HeadRef { get; set; } = "refs/heads/main";

    /// <summary>Le commit de HEAD détachée.</summary>
    public ObjectId? DetachedHead { get; set; }

    /// <summary>Le commit où HEAD a été détachée (« HEAD detached at », puis « detached from » après de nouveaux commits).</summary>
    public ObjectId? DetachedAt { get; set; }

    /// <summary>
    /// Ce qui a été tapé pour détacher HEAD (« v1.0 », « origin/main », « HEAD~1 ») : « git status » l'affiche s'il
    /// désigne une référence, comme Git le relit dans le reflog.
    /// </summary>
    public string? DetachedName { get; set; }

    /// <summary>Un revert, un cherry-pick ou un rebase interrompu par un conflit, ou null.</summary>
    public SequencerState? Sequencer { get; set; }

    public GitIndex Index { get; } = new();

    /// <summary>La configuration du dépôt (.git/config), clés en minuscules (« remote.origin.url »).</summary>
    public Dictionary<string, string> Config { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Fusion en cours : le commit fusionné (MERGE_HEAD) et le message préparé (MERGE_MSG).</summary>
    public ObjectId? MergeHead { get; set; }
    public string? MergeMessage { get; set; }

    /// <summary>La branche par défaut de chaque dépôt distant (« origin » → « main »), que suit refs/remotes/origin/HEAD.</summary>
    public Dictionary<string, string> RemoteHeads { get; } = new(StringComparer.Ordinal);

    /// <summary>La branche quittée au dernier changement (pour « git switch - »).</summary>
    public string? PreviousBranch { get; set; }

    public Dictionary<string, List<ReflogEntry>> Reflogs { get; } = new(StringComparer.Ordinal);

    /// <summary>Le commit de HEAD, ou null sur une branche encore vide.</summary>
    public ObjectId? Head => HeadRef is null ? DetachedHead : Refs.TryGetValue(HeadRef, out var id) ? id : null;

    /// <summary>Le nom court de la branche courante, ou null si HEAD est détachée.</summary>
    public string? CurrentBranch => HeadRef is { } r && r.StartsWith("refs/heads/") ? r["refs/heads/".Length..] : null;

    public Commit GetCommit(ObjectId id) => Objects.Get<Commit>(id);

    /// <summary>L'objet désigné, débarrassé de ses étiquettes annotées (git rev-parse x^{}) : le commit d'une étiquette.</summary>
    public ObjectId Peel(ObjectId id)
    {
        for (var depth = 0; depth < 32 && Objects.TryGet<Tag>(id, out var tag); depth++) id = tag.Target;
        return id;
    }

    /// <summary>Le commit d'une référence (étiquette annotée déroulée), ou null si elle ne mène pas à un commit présent.</summary>
    public ObjectId? CommitOf(ObjectId id) => Objects.TryGet<Commit>(Peel(id), out _) ? Peel(id) : null;

    /// <summary>Le contenu d'un commit, à plat : chemin → entrée (mode et objet).</summary>
    public Dictionary<string, TreeEntry> Files(ObjectId? commit)
    {
        var files = new Dictionary<string, TreeEntry>(StringComparer.Ordinal);
        if (commit is { } id)
            Flatten(GetCommit(id).Tree, "", files);
        return files;
    }

    /// <summary>Profondeur maximale d'un arbre, celle de Git (core.maxTreeDepth, depuis Git 2.44).</summary>
    public const int MaxTreeDepth = 4096;

    /// <summary>Nombre maximal de fichiers dépliés d'un commit : un arbre piégé (le même dossier cité mille fois) s'arrête là.</summary>
    public const int MaxFiles = 100_000;

    /// <summary>
    /// Déplie un arbre dans l'ordre de Git, sans récursion : un arbre piégé de milliers de dossiers imbriqués, reçu d'une
    /// forge ou d'une copie, ne fait plus déborder la pile (ce qui fermait SMAG-X ou Studio sans rien enregistrer).
    /// </summary>
    /// <exception cref="InvalidDataException">Arbre trop profond, trop gros, ou objet manquant.</exception>
    private void Flatten(ObjectId treeId, string prefix, Dictionary<string, TreeEntry> files)
    {
        var stack = new Stack<(IEnumerator<TreeEntry> Entries, string Prefix)>();
        stack.Push((TreeAt(treeId).Entries.GetEnumerator(), prefix));
        while (stack.Count > 0)
        {
            var (entries, folder) = stack.Peek();
            if (!entries.MoveNext())
            {
                stack.Pop();
                continue;
            }
            var entry = entries.Current;
            var path = folder + entry.Name;
            if (entry.IsTree)
            {
                if (stack.Count >= MaxTreeDepth) throw new InvalidDataException($"arbre trop profond (plus de {MaxTreeDepth} dossiers imbriqués)");
                stack.Push((TreeAt(entry.Id).Entries.GetEnumerator(), path + "/"));
            }
            else
            {
                files[path] = entry with { Name = path };
                if (files.Count > MaxFiles) throw new InvalidDataException($"arbre trop gros (plus de {MaxFiles} fichiers)");
            }
        }
    }

    private Tree TreeAt(ObjectId id) =>
        Objects.TryGet<Tree>(id, out var tree) ? tree : throw new InvalidDataException($"arbre manquant : {id.Hex}");

    /// <summary>Écrit les arbres d'un ensemble de fichiers (chemin → mode et objet) et rend l'arbre racine.</summary>
    public ObjectId WriteTree(IEnumerable<(string Path, string Mode, ObjectId Id)> files)
    {
        var root = new Folder();
        foreach (var (path, mode, id) in files)
        {
            var parts = path.Split('/');
            var folder = root;
            foreach (var part in parts[..^1])
            {
                if (!folder.Folders.TryGetValue(part, out var child))
                    folder.Folders[part] = child = new Folder();
                folder = child;
            }
            folder.Files[parts[^1]] = (mode, id);
        }
        return Write(root);
    }

    private ObjectId Write(Folder folder)
    {
        var entries = folder.Files.Select(f => new TreeEntry(f.Value.Mode, f.Key, f.Value.Id))
            .Concat(folder.Folders.Select(f => new TreeEntry(TreeEntry.TreeMode, f.Key, Write(f.Value))));
        return Objects.Put(new Tree(entries));
    }

    private sealed class Folder
    {
        public Dictionary<string, Folder> Folders { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (string Mode, ObjectId Id)> Files { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>Déplace une référence et l'inscrit dans son reflog (et dans celui de HEAD si c'est la branche courante).</summary>
    public void UpdateRef(string name, ObjectId id, Signature who, string message)
    {
        var old = Refs.TryGetValue(name, out var o) ? o : (ObjectId?)null;
        Refs[name] = id;
        Log(name, old, id, who, message);
        if (name == HeadRef) Log("HEAD", old, id, who, message);
    }

    public void Log(string name, ObjectId? old, ObjectId id, Signature who, string message)
    {
        if (!Reflogs.TryGetValue(name, out var list))
            Reflogs[name] = list = [];
        list.Add(new ReflogEntry(old, id, who, message));
    }

    /// <summary>Les commits accessibles depuis ceux-là (eux compris).</summary>
    public HashSet<ObjectId> Ancestors(IEnumerable<ObjectId> starts)
    {
        var seen = new HashSet<ObjectId>();
        var stack = new Stack<ObjectId>(starts);
        while (stack.Count > 0)
        {
            // Une étiquette annotée compte pour son commit ; un objet qui n'est pas un commit ne mène à rien
            var id = Peel(stack.Pop());
            if (!Objects.TryGet<Commit>(id, out var commit) || !seen.Add(id)) continue;
            foreach (var parent in commit.Parents) stack.Push(parent);
        }
        return seen;
    }

    public bool IsAncestor(ObjectId ancestor, ObjectId of) => Ancestors([of]).Contains(ancestor);

    /// <summary>Les meilleurs ancêtres communs de deux commits (merge-base).</summary>
    public IReadOnlyList<ObjectId> MergeBases(ObjectId a, ObjectId b)
    {
        var common = Ancestors([a]);
        common.IntersectWith(Ancestors([b]));
        // Un ancêtre commun qui est l'ancêtre d'un autre ancêtre commun n'est pas le meilleur
        return common.Where(c => !common.Any(o => !o.Equals(c) && IsAncestor(c, o))).ToList();
    }
}
