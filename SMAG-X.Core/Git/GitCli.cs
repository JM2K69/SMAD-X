using System.Text;
using SMAGX.Machine;

namespace SMAGX.Git;

/// <summary>Le contexte d'une commande git : le poste, la sortie, les arguments et le dépôt du dossier courant.</summary>
public sealed class GitContext(Workstation ws, CommandResult output, List<string> args)
{
    public Workstation Ws { get; } = ws;
    public CommandResult Out { get; } = output;
    public List<string> Args { get; } = args;

    private Repository? _repo;
    public Repository Repo => _repo ??= Ws.FindRepository(Ws.Cwd)!;
    public bool InRepository => Ws.FindRepository(Ws.Cwd) is not null;

    public string? Config(string key) => Ws.Config(Ws.FindRepository(Ws.Cwd), key);

    /// <summary>Le chemin, relatif à la racine du dépôt, d'un chemin tapé par l'élève.</summary>
    public string RepoPath(string typed)
    {
        var absolute = Ws.Resolve(typed);
        return absolute == Repo.Root ? "" : absolute[(Repo.Root.Length + 1)..];
    }

    public bool InsideRepository(string typed)
    {
        var absolute = Ws.Resolve(typed);
        return absolute == Repo.Root || absolute.StartsWith(Repo.Root + "/", StringComparison.Ordinal);
    }

    /// <summary>L'auteur des commits : user.name et user.email de la configuration, à l'heure du poste.</summary>
    public Signature? Identity()
    {
        var name = Config("user.name");
        var email = Config("user.email");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email)) return null;
        return new Signature(name, email, Ws.Clock());
    }

    /// <summary>Le message de Git quand l'identité manque (user.name ou user.email).</summary>
    public int IdentityMissing()
    {
        var email = Config("user.email");
        Out.Error("Author identity unknown\n\n*** Please tell me who you are.\n\nRun\n\n" +
                  "  git config --global user.email \"you@example.com\"\n  git config --global user.name \"Your Name\"\n\n" +
                  "to set your account's default identity.\nOmit --global to set the identity only in this repository.\n\n");
        return Out.Fatal(string.IsNullOrWhiteSpace(Config("user.name")) && email is null
            ? $"unable to auto-detect email address (got '{Ws.User}@{Ws.Host}.(none)')"
            : string.IsNullOrWhiteSpace(Config("user.name")) ? "empty ident name (for <" + email + ">) not allowed"
            : $"unable to auto-detect email address (got '{Ws.User}@{Ws.Host}.(none)')");
    }

    /// <summary>
    /// Les lignes d'aide de Git (« hint: … »), en jaune : Git ne les colore qu'une fois sa configuration lue, pas celles
    /// de « git init » ni d'un nom de branche refusé (color: false, mesuré).
    /// </summary>
    public void Hint(string text, bool color = true)
    {
        foreach (var line in text.Split('\n'))
        {
            var hint = line.Length == 0 ? "hint:" : "hint: " + line;
            Out.Error((color ? Ansi.Paint(Ansi.Yellow, hint) : hint) + "\n");
        }
    }
}

/// <summary>La commande « git » du poste : les options globales, puis la sous-commande.</summary>
public static partial class GitCli
{
    public static int Run(Workstation ws, List<string> args, CommandResult r)
    {
        var i = 0;
        while (i < args.Count && args[i].StartsWith('-'))
        {
            if (args[i] == "-c" && i + 1 < args.Count) i += 2;
            else if (args[i] == "-C" && i + 1 < args.Count) { ws.Cwd = ws.Resolve(args[i + 1]); i += 2; }
            else if (args[i] is "--version" or "-v") { r.Write("git version 2.56.1\n"); return 0; }
            else break;
        }
        if (i >= args.Count)
        {
            r.Write(Usage);
            return r.ExitCode = 1;
        }
        var command = args[i];
        var ctx = new GitContext(ws, r, args.Skip(i + 1).ToList());
        // Une commande inconnue se signale même hors d'un dépôt (mesuré)
        if (!MainCommands.Contains(command)) return r.ExitCode = NotACommand(command, r);
        if (command is not ("init" or "clone" or "config" or "version" or "help") && !ctx.InRepository)
            return r.Fatal("not a git repository (or any of the parent directories): .git");
        r.ExitCode = command switch
        {
            "init" => Init(ctx),
            "config" => ConfigCommand(ctx),
            "status" => StatusCommand(ctx),
            "add" => Add(ctx),
            "commit" => CommitCommand(ctx),
            "log" => Log(ctx),
            "diff" => DiffCommand(ctx),
            "show" => Show(ctx),
            "tag" => TagCommand(ctx),
            "reflog" => ReflogCommand(ctx),
            "revert" => Revert(ctx),
            "cherry-pick" => CherryPick(ctx),
            "rebase" => Rebase(ctx),
            "stash" => Stash(ctx),
            "branch" => Branch(ctx),
            "switch" => Switch(ctx),
            "checkout" => Checkout(ctx),
            "merge" => Merge(ctx),
            "restore" => Restore(ctx),
            "reset" => Reset(ctx),
            "rm" => Remove(ctx),
            "remote" => Remote(ctx),
            "clone" => Clone(ctx),
            "fetch" => Fetch(ctx),
            "push" => Push(ctx),
            "pull" => Pull(ctx),
            "version" => Version(r),
            _ => NotSimulated(ctx, "git " + command)
        };
        return r.ExitCode;
    }

    /// <summary>Une vraie commande de Git que le simulateur ne reproduit pas (encore) : il le dit, dans la langue de l'élève.</summary>
    private static int NotSimulated(GitContext c, string command)
    {
        c.Out.Error(c.Ws.T($"SMAG-X : « {command} » n'est pas reproduite par le simulateur. Rien n'a changé.\n",
                           $"SMAG-X: \"{command}\" is not reproduced by the simulator. Nothing changed.\n"));
        return 1;
    }

    /// <summary>
    /// Une option que la commande simulée ne connaît pas : la passer sous silence ferait autre chose que ce que l'élève a
    /// demandé, sans le dire. Rend le code de retour, ou null si toutes sont connues (<paramref name="accepted"/>).
    /// </summary>
    private static int? UnknownOption(GitContext c, string command, List<string> args, params string[] accepted) =>
        args.TakeWhile(a => a != "--").FirstOrDefault(a => a.Length > 1 && a.StartsWith('-') && !accepted.Contains(a)) is { } option
            ? NotSimulated(c, $"git {command} {option}") : null;

    private const string Usage = "usage: git [-v | --version] [-h | --help] [-C <path>] [-c <name>=<value>]\n           <command> [<args>]\n";

    private static int Version(CommandResult r)
    {
        r.Write("git version 2.56.1\n");
        return 0;
    }


    // ── Révisions ───────────────────────────────────────────────────────────

    /// <summary>
    /// Le commit désigné par une révision : HEAD, branche, étiquette (annotée : son commit), branche distante, SHA abrégé,
    /// entrée du reflog (« HEAD@{1} », « stash@{0} », « @{-1} »), suivis de ~n ou ^n.
    /// </summary>
    public static ObjectId? Resolve(Repository repo, string spec)
    {
        var suffix = SuffixStart(spec);
        var name = suffix < 0 ? spec : spec[..suffix];
        var id = ResolveName(repo, name) is { } found ? repo.CommitOf(found) : null;
        if (id is null || suffix < 0) return id;
        var rest = spec[suffix..];
        var pos = 0;
        while (pos < rest.Length && id is not null)
        {
            var op = rest[pos++];
            if (op is not ('~' or '^')) return null;
            var start = pos;
            while (pos < rest.Length && char.IsDigit(rest[pos])) pos++;
            if (pos - start > 6) return null;
            var n = pos > start ? int.Parse(rest[start..pos]) : 1;
            if (op == '~')
                for (var k = 0; k < n && id is not null; k++)
                    id = repo.GetCommit(id.Value).Parents is [var first, ..] ? first : null;
            else
                id = n == 0 ? id : repo.GetCommit(id.Value).Parents.Count >= n ? repo.GetCommit(id.Value).Parents[n - 1] : null;
        }
        return id;
    }

    /// <summary>L'objet désigné tel quel (une étiquette annotée reste l'étiquette), pour « git show » ; null si inconnu.</summary>
    public static ObjectId? ResolveObject(Repository repo, string spec) =>
        SuffixStart(spec) < 0 ? ResolveName(repo, spec) : Resolve(repo, spec);

    /// <summary>Où commencent les ~n et ^n d'une révision (après un éventuel « @{…} »), ou -1.</summary>
    private static int SuffixStart(string spec)
    {
        var from = spec.IndexOf("@{", StringComparison.Ordinal) is var at and >= 0 && spec.IndexOf('}', at) is var close and > 0 ? close : 0;
        return spec.IndexOfAny(['~', '^'], from);
    }

    private static ObjectId? ResolveName(Repository repo, string name)
    {
        if (name is "HEAD" or "@") return repo.Head;
        if (name.EndsWith('}') && name.IndexOf("@{", StringComparison.Ordinal) is var at and >= 0) return ReflogSelector(repo, name[..at], name[(at + 2)..^1]);
        foreach (var full in new[] { name, "refs/" + name, "refs/tags/" + name, "refs/heads/" + name, "refs/remotes/" + name, "refs/remotes/" + name + "/HEAD" })
            if (repo.Refs.TryGetValue(full, out var id)) return id;
        if (name.Length >= 4 && name.All(Uri.IsHexDigit))
        {
            var matches = repo.Objects.WithPrefix(name).Where(id => repo.Objects.Get(id) is Commit or Tag).ToList();
            if (matches.Count == 1) return matches[0];
        }
        return null;
    }

    /// <summary>« HEAD@{2} », « main@{1} », « stash@{0} » : la n-ième valeur passée de la référence ; « @{-1} » : la branche d'avant.</summary>
    private static ObjectId? ReflogSelector(Repository repo, string refName, string selector)
    {
        if (!int.TryParse(selector, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
        if (n < 0)
            return refName.Length == 0 && n == -1 && repo.PreviousBranch is { } previous && repo.Refs.TryGetValue("refs/heads/" + previous, out var p) ? p : null;
        if (ReflogName(repo, refName) is not { } full || !repo.Reflogs.TryGetValue(full, out var log) || n >= log.Count) return null;
        return log[log.Count - 1 - n].New;
    }

    /// <summary>Le reflog d'un nom tapé : HEAD, « stash » (refs/stash), une branche, ou la branche courante pour « @{n} ».</summary>
    internal static string? ReflogName(Repository repo, string typed)
    {
        if (typed.Length == 0) return repo.HeadRef;
        if (typed is "HEAD" or "@") return "HEAD";
        foreach (var full in new[] { typed, "refs/" + typed, "refs/tags/" + typed, "refs/heads/" + typed, "refs/remotes/" + typed })
            if (repo.Refs.ContainsKey(full) || repo.Reflogs.ContainsKey(full)) return full;
        return null;
    }

    /// <summary>Les décorations d'un commit (« (HEAD -> main, origin/main) »), colorées comme Git : références triées puis inversées, HEAD en tête.</summary>
    public static string Decorations(Repository repo, ObjectId id)
    {
        var names = repo.Refs.Where(r => repo.Peel(r.Value).Equals(id))
            .Select(r => r.Key).Reverse().ToList();
        var items = new List<string>();
        if (repo.HeadRef is { } head && names.Contains(head))
        {
            names.Remove(head);
            items.Add(Ansi.Paint(Ansi.BoldCyan, "HEAD") + Ansi.Paint(Ansi.Yellow, " -> ") + Ansi.Paint(Ansi.BoldGreen, Short(head)));
        }
        else if (repo.HeadRef is null && repo.DetachedHead is { } detached && detached.Equals(id))
            items.Add(Ansi.Paint(Ansi.BoldCyan, "HEAD"));
        foreach (var name in names)
            items.Add(name.StartsWith("refs/heads/") ? Ansi.Paint(Ansi.BoldGreen, Short(name))
                : name.StartsWith("refs/remotes/") ? Ansi.Paint(Ansi.BoldRed, Short(name))
                : name.StartsWith("refs/tags/") ? Ansi.Paint(Ansi.BoldYellow, "tag: ") + Ansi.Paint(Ansi.BoldYellow, Short(name))
                : name == "refs/stash" ? Ansi.Paint(Ansi.BoldMagenta, name)
                : Short(name));
        if (items.Count == 0) return "";
        return Ansi.Paint(Ansi.Yellow, " (") + string.Join(Ansi.Paint(Ansi.Yellow, ", "), items) + Ansi.Paint(Ansi.Yellow, ")");
    }

    public static string Short(string refName) =>
        refName.StartsWith("refs/heads/") ? refName["refs/heads/".Length..]
        : refName.StartsWith("refs/remotes/") ? refName["refs/remotes/".Length..]
        : refName.StartsWith("refs/tags/") ? refName["refs/tags/".Length..]
        : refName;

    /// <summary>Les options d'une commande : drapeaux courts regroupés (« -am » = « -a -m »), valeurs collées ou séparées.</summary>
    private static List<string> SplitFlags(List<string> args, string flagsWithValue)
    {
        var result = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            if (a == "--") { result.AddRange(args.Skip(i)); break; }
            if (a.Length > 2 && a[0] == '-' && a[1] != '-')
            {
                for (var k = 1; k < a.Length; k++)
                {
                    result.Add("-" + a[k]);
                    if (flagsWithValue.Contains(a[k]))
                    {
                        if (k + 1 < a.Length) result.Add(a[(k + 1)..]);
                        break;
                    }
                }
            }
            else result.Add(a);
        }
        return result;
    }

    /// <summary>Le message nettoyé comme « git commit -m » (mode whitespace) : espaces de fin, lignes vides en trop, fin de ligne.</summary>
    public static string CleanMessage(string message)
    {
        var lines = message.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).ToList();
        var result = new List<string>();
        foreach (var line in lines)
        {
            if (line.Length == 0 && (result.Count == 0 || result[^1].Length == 0)) continue;
            result.Add(line);
        }
        while (result.Count > 0 && result[^1].Length == 0) result.RemoveAt(result.Count - 1);
        return result.Count == 0 ? "" : string.Join('\n', result) + "\n";
    }
}
