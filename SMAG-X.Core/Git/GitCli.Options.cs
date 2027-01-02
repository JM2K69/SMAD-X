namespace SMAGX.Git;

/// <summary>
/// Le garde-fou commun : avant chaque commande, toutes ses options sont comparées à celles de Git 2.56.1. Aucune n'est
/// ignorée en silence ni prise pour un nom : inconnue de Git, son message et son code ; connue de Git mais pas d'ici,
/// « n'est pas reproduite par le simulateur » ; sans effet visible ici, acceptée parce qu'elle est dans la liste.
/// </summary>
public static partial class GitCli
{
    /// <summary>Une option de Git : lettre, nom long, valeur (« = » obligatoire, « ? » facultative et collée), et si « --no-… » existe.</summary>
    private sealed record GitOption(string? Letter, string? Long, char Value, bool Negatable)
    {
        public string Name => Long ?? Letter!;

        /// <summary>« m|message!= » : -m ou --message, avec une valeur, et --no-message.</summary>
        public static GitOption Parse(string text)
        {
            var value = text[^1] is '=' or '?' ? text[^1] : '\0';
            var names = text.TrimEnd('=', '?').TrimEnd('!').Split('|');
            return new GitOption(names[0].Length == 1 ? names[0] : null, names[^1].Length > 1 ? names[^1] : null, value, text.Contains('!'));
        }
    }

    /// <summary>
    /// Les options lues : les arguments remis au propre (« -am x » devient « -a -m x », « --ame » devient « --amend »), sans
    /// celles qui n'ont pas d'effet ici ; ou l'erreur de Git et son code ; ou ce que le simulateur ne reproduit pas.
    /// </summary>
    private sealed class ReadOptions
    {
        public List<string> Args { get; } = [];
        public string? Error { get; set; }
        public int Code { get; set; }
        public string? NotReproduced { get; set; }
        public bool Quiet { get; set; }

        /// <summary>Les places de <see cref="Args"/> qui sont la valeur d'une option.</summary>
        private HashSet<int> _values = [];

        /// <summary>
        /// Une option déjà donnée compte une seule fois, à sa dernière place (de --hard et --soft, la dernière l'emporte) ;
        /// seul « branch -v -v » en dit plus que -v.
        /// </summary>
        public void AddOption(string option, string? value, bool counts)
        {
            if (value is null && !counts)
                for (var i = Args.Count - 1; i >= 0; i--)
                {
                    if (Args[i] != option || _values.Contains(i)) continue;
                    Args.RemoveAt(i);
                    _values = _values.Select(v => v > i ? v - 1 : v).ToHashSet();
                }
            Args.Add(option);
            if (value is null) return;
            _values.Add(Args.Count);
            Args.Add(value);
        }
    }

    /// <summary>Les options reproduites ici ; « n=* » : avec n'importe quelle valeur.</summary>
    private static readonly Dictionary<string, HashSet<string>> Reproduced = Names(new()
    {
        ["init"] = "initial-branch",
        ["config"] = "global local list get unset",
        ["config get"] = "global local",
        ["config set"] = "global local",
        ["config unset"] = "global local",
        ["config list"] = "global local",
        ["status"] = "short",
        ["add"] = "all force",
        ["commit"] = "all message amend allow-empty quiet",
        ["log"] = "oneline graph all p u patch stat max-count quiet author grep i regexp-ignore-case E extended-regexp F fixed-strings " +
            "merges no-merges reverse name-only name-status pretty pretty=* format abbrev-commit no-abbrev-commit",
        ["diff"] = "cached staged stat name-only name-status p u patch",
        ["show"] = "oneline stat s no-patch p u patch quiet",
        ["tag"] = "list n n=* delete annotate message force",
        ["reflog"] = "max-count",
        ["revert"] = "continue abort skip quit",
        ["cherry-pick"] = "continue abort skip quit",
        ["rebase"] = "continue abort skip quit",
        ["branch"] = "verbose all remotes delete D move M show-current force set-upstream-to unset-upstream track no-track",
        ["check-ignore"] = "verbose quiet no-index",
        ["switch"] = "create force-create detach track no-track",
        ["checkout"] = "b B detach track no-track",
        ["merge"] = "n no-stat abort continue no-ff ff-only message no-edit",
        ["restore"] = "source staged worktree",
        ["reset"] = "hard soft mixed quiet",
        ["rm"] = "cached force r",
        ["remote"] = "verbose",
        ["fetch"] = "all prune tags",
        ["push"] = "set-upstream force force-with-lease tags delete",
        ["pull"] = "no-rebase ff ff-only prune no-edit",
        ["stash"] = "message include-untracked",
        ["stash push"] = "message include-untracked",
        ["stash save"] = "message include-untracked",
        ["stash show"] = "p patch stat",
        ["stash pop"] = "index",
        ["stash apply"] = "index"
    });

    private const string TerminalColor = " color color=always color=auto";

    /// <summary>
    /// Les options acceptées exprès bien qu'elles ne changent rien ici : ce que l'élève verrait déjà dans son terminal
    /// (couleurs, décorations), ce qui n'existe pas dans le simulateur (hooks, barres de progression, éditeur), ou ce que
    /// la commande fait par défaut. « quiet » n'écrit que les erreurs (voir <see cref="Run"/>).
    /// </summary>
    private static readonly Dictionary<string, HashSet<string>> WithoutEffect = Names(new()
    {
        ["init"] = "quiet",
        ["status"] = "renames ahead-behind",
        ["commit"] = "no-edit no-verify verify",
        ["log"] = "no-graph no-show-signature decorate decorate=short decorate=auto" + TerminalColor,
        ["diff"] = TerminalColor,
        ["show"] = "no-graph no-show-signature decorate decorate=short decorate=auto" + TerminalColor,
        ["reflog"] = "oneline abbrev-commit decorate decorate=short decorate=auto" + TerminalColor,
        ["tag"] = "no-column" + TerminalColor,
        ["branch"] = "quiet no-column" + TerminalColor,
        ["revert"] = "edit no-edit",
        ["cherry-pick"] = "edit no-edit",
        ["switch"] = "quiet guess progress no-progress",
        ["checkout"] = "quiet guess progress no-progress",
        ["merge"] = "quiet edit ff commit stat summary verify no-verify progress no-progress",
        ["restore"] = "quiet progress no-progress",
        ["reset"] = "refresh no-refresh",
        ["rm"] = "quiet",
        ["clone"] = "quiet progress no-progress",
        ["fetch"] = "progress no-progress",
        ["push"] = "verify no-verify progress no-progress",
        ["pull"] = "progress no-progress",
        ["stash"] = "quiet",
        ["stash push"] = "quiet",
        ["stash save"] = "quiet",
        ["stash show"] = TerminalColor,
        ["stash pop"] = "quiet",
        ["stash apply"] = "quiet",
        ["stash drop"] = "quiet"
    });

    /// <summary>De vraies sous-commandes qui ne sont pas reproduites ici.</summary>
    private static readonly HashSet<string> OtherSubcommands =
    [
        "config edit", "config rename-section", "config remove-section",
        "reflog delete", "reflog drop", "reflog exists", "reflog expire", "reflog list", "reflog write",
        "remote prune", "remote rename", "remote set-branches", "remote set-head", "remote show", "remote update",
        "stash branch", "stash create", "stash export", "stash import", "stash store"
    ];

    /// <summary>Les commandes où « -- » sépare les options (ou les révisions) des chemins ; ailleurs, il ne fait que finir les options.</summary>
    private static readonly HashSet<string> TakesPaths = ["add", "check-ignore", "checkout", "commit", "diff", "log", "reset", "restore", "rm", "show", "stash", "status"];

    /// <summary>Les commandes qui s'arrêtent de lire les options au premier mot : la suite (« git config alias.st -s ») est une valeur.</summary>
    private static bool StopsAtFirstWord(string command) => command is "remote" || command.StartsWith("config", StringComparison.Ordinal);

    /// <summary>Les commandes qui lisent leurs options comme « git log » : pas d'abrégés, « -3 » est un nombre de commits.</summary>
    private static bool ReadsRevisions(string command) => command is "log" or "show" or "reflog" or "stash list";

    /// <summary>« --ame » pour « --amend » : permis partout, sauf ici.</summary>
    private static bool RefusesShortened(string command) => ReadsRevisions(command) || command is "diff" or "stash show" or "revert" or "cherry-pick";

    private static Dictionary<string, HashSet<string>> Names(Dictionary<string, string> texts) =>
        texts.ToDictionary(t => t.Key, t => t.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet());

    /// <summary>Lit les options de la commande : un code de retour si elle ne doit pas être lancée, sinon null et ses arguments remis au propre.</summary>
    private static int? CheckOptions(GitContext c, string command, out bool quiet)
    {
        var read = Read(command, c.Args);
        quiet = read.Quiet;
        if (read.Error is not null)
        {
            c.Out.Error(read.Error);
            return read.Code;
        }
        if (read.NotReproduced is { } option) return NotSimulated(c, $"git {option}");
        c.Args.Clear();
        var end = read.Args.IndexOf("--");
        if (end < 0) end = read.Args.Count;
        c.Args.AddRange(read.Args.Take(end));
        if (end == read.Args.Count) return null;
        // Après « -- », que des chemins : un fichier nommé « -p » devient « ./-p », et la commande ne le prend pas pour une option
        if (TakesPaths.Contains(command)) c.Args.Add("--");
        c.Args.AddRange(read.Args.Skip(end + 1).Select(a => a.StartsWith('-') && TakesPaths.Contains(command) ? "./" + a : a));
        return null;
    }

    /// <summary>Les arguments remis au propre, pour l'explication : les formes courtes (-d, -m…) quand elles existent, sans les abrégés.</summary>
    internal static List<string> CleanArguments(string command, List<string> args) =>
        Read(command, args) is { Error: null, NotReproduced: null } read ? read.Args : args;

    private static ReadOptions Read(string command, List<string> args)
    {
        var read = new ReadOptions();
        if (!Options.TryGetValue(command, out var options))
        {
            read.Args.AddRange(args);
            return read;
        }
        for (var i = 0; i < args.Count && read.Error is null; i++)
        {
            var a = args[i];
            if (a == "--")
            {
                read.Args.AddRange(args.Skip(i));
                break;
            }
            if (a.Length < 2 || a[0] != '-')
            {
                // « git reflog show » est « git reflog » ; les autres sous-commandes ont leurs propres options
                var sub = command == "reflog" && a == "show" ? command : $"{command} {a}";
                if (read.Args.All(r => r.StartsWith('-')) && (Options.ContainsKey(sub) || OtherSubcommands.Contains(sub)))
                {
                    if (OtherSubcommands.Contains(sub)) read.NotReproduced ??= sub;
                    var rest = Read(sub, args.Skip(i + 1).ToList());
                    read.Args.Add(a);
                    read.Args.AddRange(rest.Args);
                    (read.Error, read.Code) = (rest.Error, rest.Code);
                    read.NotReproduced ??= rest.NotReproduced;
                    read.Quiet |= rest.Quiet;
                    break;
                }
                if (StopsAtFirstWord(command))
                {
                    read.Args.AddRange(args.Skip(i));
                    break;
                }
                read.Args.Add(a);
            }
            else if (ReadsRevisions(command) && char.IsDigit(a[1])) ReadNumber(read, command, a[1..]);
            else if (a.StartsWith("--", StringComparison.Ordinal)) ReadLong(read, command, options, args, ref i);
            else ReadLetters(read, command, options, args, ref i);
        }
        return read;
    }

    private static void ReadLong(ReadOptions read, string command, List<GitOption> options, List<string> args, ref int i)
    {
        var typed = args[i][2..];
        var at = typed.IndexOf('=');
        var name = at < 0 ? typed : typed[..at];
        var value = at < 0 ? null : typed[(at + 1)..];
        if (name is "help" or "end-of-options")
        {
            read.NotReproduced ??= $"{command} --{name}";
            return;
        }
        // Chaque nom possible, et « --no-… » de ceux qui l'acceptent ; un début suffit s'il n'y en a qu'un
        var names = options.Where(o => o.Long is not null)
            .SelectMany(o => o.Negatable ? new[] { (Full: o.Long!, Option: o, No: false), (Full: "no-" + o.Long, Option: o, No: true) }
                : new[] { (Full: o.Long!, Option: o, No: false) }).ToList();
        var found = names.Where(n => n.Full == name).ToList();
        if (found.Count == 0 && !RefusesShortened(command))
        {
            found = names.Where(n => n.Full.StartsWith(name, StringComparison.Ordinal)).ToList();
            if (found.Count > 1)
            {
                Fail(read, $"error: ambiguous option: {typed} (could be --{found[^2].Full} or --{found[^1].Full})\n", 129);
                return;
            }
        }
        if (found.Count == 0)
        {
            Unknown(read, command, args[i], $"option `{typed}'");
            return;
        }
        var (full, option, no) = found[0];
        if (value is not null && (no || option.Value == '\0'))
        {
            if (ReadsRevisions(command) || command == "diff" && full is "cached" or "staged") Unknown(read, command, args[i], "");
            else Fail(read, $"error: option `{full}' takes no value\n", 129);
            return;
        }
        if (!no && option.Value == '=' && value is null)
        {
            if (i + 1 >= args.Count)
            {
                if (ReadsRevisions(command)) Fail(read, $"fatal: Option '--{full}' requires a value\n", 128);
                else Fail(read, $"error: option `{full}' requires a value\n", 129);
                return;
            }
            value = args[++i];
        }
        Accept(read, command, option, full, value, "--" + typed);
    }

    /// <summary>« -am Message » : -a, puis -m et sa valeur, collée ou dans le mot suivant.</summary>
    private static void ReadLetters(ReadOptions read, string command, List<GitOption> options, List<string> args, ref int i)
    {
        var a = args[i];
        // « -amend » : si la première lettre ne prend pas la suite comme valeur, Git cherche d'abord un nom long oublié (check_typos)
        var word = a[1..];
        var takesRest = options.FirstOrDefault(o => o.Letter == word[..1]) is { Value: not '\0' };
        if (!takesRest && word.Length >= 3 && (word.StartsWith("no-", StringComparison.Ordinal)
            || LongNames(command, options).Any(n => n.StartsWith(word, StringComparison.Ordinal))))
        {
            Fail(read, $"error: did you mean `--{word}` (with two dashes)?\n", 129);
            return;
        }
        // Les lettres propres à « git log » ne se groupent pas : « -graph » est lu d'un bloc, pas comme -g -r -a…
        if (ReadsRevisions(command) && a.Length > 2 && "iEFPg".Contains(a[1]))
        {
            Unknown(read, command, a, "");
            return;
        }
        for (var k = 1; k < a.Length; k++)
        {
            var letter = a[k].ToString();
            if (options.FirstOrDefault(o => o.Letter == letter) is not { } option)
            {
                if (letter == "h") read.NotReproduced ??= $"{command} -h";
                else Unknown(read, command, "-" + a[k..], $"switch `{letter}'");
                return;
            }
            string? value = null;
            if (option.Value != '\0')
            {
                if (k + 1 < a.Length) value = a[(k + 1)..];
                else if (option.Value == '=' && i + 1 < args.Count) value = args[++i];
                else if (option.Value == '=')
                {
                    if (ReadsRevisions(command)) Fail(read, $"error: -{letter} requires an argument\n", 128);
                    else Fail(read, $"error: switch `{letter}' requires a value\n", 129);
                    return;
                }
                k = a.Length;
            }
            Accept(read, command, option, option.Name, value, "-" + letter);
            if (read.Error is not null) return;
        }
    }

    /// <summary>Les noms longs où Git cherche deux tirets oubliés : pour log, show et diff, seulement ceux de diff.</summary>
    private static IEnumerable<string> LongNames(string command, List<GitOption> options) =>
        ReadsRevisions(command) || command is "diff" or "stash show" ? DiffNames.Value : options.Select(o => o.Long).OfType<string>();

    private static readonly Lazy<List<string>> DiffNames =
        new(() => DiffOptions.Split(' ').Select(GitOption.Parse).Select(o => o.Long).OfType<string>().ToList());

    private static void ReadNumber(ReadOptions read, string command, string number)
    {
        if (!int.TryParse(number, out _)) Fail(read, $"fatal: '{number}': not an integer\n", 128);
        else Accept(read, command, Options[command].First(o => o.Long == "max-count"), "max-count", number, "-" + number);
    }

    private static void Accept(ReadOptions read, string command, GitOption option, string name, string? value, string typed)
    {
        if (name == "max-count" && !int.TryParse(value, out _))
        {
            Fail(read, $"fatal: '{value}': not an integer\n", 128);
            return;
        }
        // Une valeur facultative (« --color=always ») compte dans le choix ; une valeur obligatoire est transmise telle quelle
        var key = option.Value == '?' && value is not null ? $"{name}={value}" : name;
        if (WithoutEffect.TryGetValue(command, out var ignored) && ignored.Contains(key))
        {
            read.Quiet |= name == "quiet";
            if (name == "no-graph") read.Args.Remove("--graph");
            return;
        }
        if (!Reproduced.TryGetValue(command, out var known) || !known.Contains(key) && !(value is not null && known.Contains(name + "=*")))
        {
            read.NotReproduced ??= $"{command} {typed}";
            return;
        }
        var shown = option.Letter is { } letter && name == option.Name ? "-" + letter : "--" + name;
        if (option.Value == '?') read.AddOption(shown + (value is not null && shown.StartsWith("--") ? "=" : "") + value, null, counts: false);
        else
            read.AddOption(shown, value, counts: command == "branch" && shown == "-v");
    }

    /// <summary>L'option que Git ne connaît pas : sa première ligne d'erreur (il affiche ensuite la liste de toutes ses options).</summary>
    private static void Unknown(ReadOptions read, string command, string typed, string what)
    {
        if (ReadsRevisions(command)) Fail(read, $"fatal: unrecognized argument: {typed}\n", 128);
        else if (command == "diff") Fail(read, $"error: invalid option: {typed}\n", 129);
        else if (command == "stash show") Fail(read, StashShowUsage, 129);
        else if (command is "revert" or "cherry-pick") Fail(read, command == "revert" ? RevertUsage : CherryPickUsage, 129);
        else Fail(read, $"error: unknown {what}\n", 129);
    }

    private static void Fail(ReadOptions read, string error, int code)
    {
        read.Error = error;
        read.Code = code;
    }

    private const string StashShowUsage =
        "usage: git stash show [-u | --include-untracked | --only-untracked] [<diff-options>] [<stash>]\n\n" +
        "    -u, --[no-]include-untracked\n                          include untracked files in the stash\n" +
        "    --only-untracked      only show untracked files in the stash\n\n";

    /// <summary>Les options de « git diff », que log, show, reflog et stash acceptent aussi (git help diff).</summary>
    private const string DiffOptions =
        "p no-stat u patch s no-patch m c cc dd remerge-diff no-diff-merges diff-merges= combined-all-paths U= unified= output= " +
        "output-indicator-new= output-indicator-old= output-indicator-context= raw patch-with-raw t indent-heuristic no-indent-heuristic " +
        "minimal patience histogram anchored= stat? compact-summary numstat shortstat X? dirstat? cumulative dirstat-by-file? summary " +
        "patch-with-stat z name-only name-status submodule? color? no-color color-moved? no-color-moved color-moved-ws= no-color-moved-ws " +
        "word-diff? word-diff-regex= color-words? no-renames rename-empty no-rename-empty check ws-error-highlight= full-index binary " +
        "abbrev? B? break-rewrites? M? find-renames? C? find-copies? find-copies-harder D irreversible-delete l= diff-filter= S= G= " +
        "find-object= pickaxe-all pickaxe-regex O= skip-to= rotate-to= R relative? no-relative a text ignore-cr-at-eol " +
        "ignore-space-at-eol b ignore-space-change w ignore-all-space ignore-blank-lines I= ignore-matching-lines= inter-hunk-context= W " +
        "function-context exit-code quiet ext-diff no-ext-diff textconv no-textconv ignore-submodules? src-prefix= dst-prefix= no-prefix " +
        "default-prefix line-prefix= ita-invisible-in-index max-depth= stat-width= stat-name-width= stat-graph-width= stat-count= follow " +
        "diff-algorithm= ita-visible-in-index no-function-context no-compact-summary no-full-index no-abbrev no-find-copies-harder " +
        "no-follow no-ignore-matching-lines no-text no-exit-code no-quiet";

    /// <summary>Les options de « git log » et de « git show » en plus de celles de diff (git help log).</summary>
    private const string LogOptions =
        "q|quiet n|max-count= max-count-oldest= skip= since= after= since-as-filter= until= before= max-age= min-age= author= committer= " +
        "grep-reflog= grep= all-match invert-grep i regexp-ignore-case basic-regexp E extended-regexp F fixed-strings P perl-regexp " +
        "remove-empty merges no-merges min-parents= max-parents= no-min-parents no-max-parents first-parent exclude-first-parent-only " +
        "maximal-only not all branches? tags? remotes? glob= exclude= exclude-hidden= reflog alternate-refs single-worktree " +
        "ignore-missing bisect stdin disk-usage cherry-mark cherry-pick left-only right-only cherry g walk-reflogs merge boundary " +
        "use-bitmap-index progress= simplify-by-decoration show-pulls full-history dense sparse simplify-merges ancestry-path? " +
        "bisect-vars bisect-all date-order author-date-order topo-order reverse objects in-commit-order objects-edge " +
        "objects-edge-aggressive indexed-objects unpacked object-names no-object-names filter= no-filter filter-provided-objects " +
        "filter-print-omitted missing= missing-only exclude-promisor-objects no-walk? do-walk relative-date date= header no-commit-header " +
        "commit-header parents children timestamp left-right graph show-linear-break? graph-lane-limit= no-graph-indent graph-indent " +
        "count pretty? format= abbrev-commit no-abbrev-commit oneline encoding= expand-tabs? no-expand-tabs notes? no-notes " +
        "show-notes-by-default show-notes? standard-notes no-standard-notes show-signature source use-mailmap i-still-use-this mailmap " +
        "clear-decorations decorate-refs= decorate-refs-exclude= decorate? no-source no-use-mailmap no-i-still-use-this no-mailmap " +
        "no-decorate-refs no-decorate-refs-exclude no-decorate no-graph no-show-signature L= " + DiffOptions;

    /// <summary>Toutes les options de Git 2.56.1, relevées avec « git commande -h » et --git-completion-helper-all.</summary>
    private static readonly Dictionary<string, List<GitOption>> Options = new Dictionary<string, string>
    {
        ["init"] = "template!= bare! shared? q|quiet! separate-git-dir!= b|initial-branch!= object-format!= ref-format!=",
        ["status"] = "v|verbose! s|short! b|branch! show-stash! ahead-behind! porcelain!? long! z|null! u|untracked-files!? ignored!? " +
            "ignore-submodules!? column!? no-renames renames M|find-renames?",
        ["add"] = "n|dry-run! v|verbose! i|interactive! p|patch! auto-advance! U|unified= inter-hunk-context= e|edit! f|force! u|update! " +
            "renormalize! resolved! N|intent-to-add! A|all! ignore-removal! refresh! ignore-errors! ignore-missing! sparse! chmod!= " +
            "pathspec-from-file!= pathspec-file-nul! warn-embedded-repo!",
        ["commit"] = "q|quiet! v|verbose! F|file!= author!= date!= m|message!= c|reedit-message!= C|reuse-message!= fixup!= squash!= reset-author! " +
            "trailer!= s|signoff! t|template!= e|edit! cleanup!= status! S|gpg-sign!? a|all! i|include! interactive! p|patch! U|unified= " +
            "inter-hunk-context= o|only! n|no-verify verify dry-run! short! branch! ahead-behind! porcelain! long! z|null! amend! " +
            "no-post-rewrite post-rewrite u|untracked-files!? pathspec-from-file!= pathspec-file-nul! allow-empty! allow-empty-message!",
        ["check-ignore"] = "q|quiet! v|verbose! stdin! z n|non-matching! no-index index",
        ["branch"] = "v|verbose! q|quiet! t|track!? u|set-upstream-to!= unset-upstream! color!? r|remotes contains? no-contains? abbrev!? a|all " +
            "d|delete! D m|move! M omit-empty! c|copy! C l|list! show-current! create-reflog! edit-description! delete-merged? dry-run! " +
            "f|force! merged? no-merged? forked= column!? sort!= points-at!= i|ignore-case! recurse-submodules! format!= set-upstream! with " +
            "without",
        ["switch"] = "c|create!= C|force-create!= guess! discard-changes! q|quiet! recurse-submodules!? progress! m|merge! conflict!= d|detach! " +
            "t|track!? f|force! orphan!= overwrite-ignore! ignore-other-worktrees!",
        ["checkout"] = "b= B= l guess! overlay! auto-advance! q|quiet! recurse-submodules!? progress! m|merge! conflict!= d|detach! t|track!? f|force! " +
            "orphan!= overwrite-ignore! ignore-other-worktrees! 2|ours 3|theirs p|patch! U|unified= inter-hunk-context= " +
            "ignore-skip-worktree-bits! pathspec-from-file!= pathspec-file-nul!",
        ["merge"] = "n stat! summary! compact-summary! log!? squash! commit! e|edit! cleanup!= ff! ff-only rerere-autoupdate! verify-signatures! " +
            "s|strategy!= X|strategy-option!= m|message!= F|file= into-name!= v|verbose! q|quiet! abort! quit! continue! " +
            "allow-unrelated-histories! progress! S|gpg-sign!? autostash! overwrite-ignore! signoff! no-verify verify",
        ["restore"] = "s|source!= S|staged! W|worktree! ignore-unmerged! overlay! q|quiet! recurse-submodules!? progress! m|merge! conflict!= 2|ours " +
            "3|theirs p|patch! U|unified= inter-hunk-context= ignore-skip-worktree-bits! pathspec-from-file!= pathspec-file-nul!",
        ["reset"] = "q|quiet! no-refresh refresh mixed soft hard merge keep recurse-submodules!? p|patch! auto-advance! U|unified= " +
            "inter-hunk-context= N|intent-to-add! pathspec-from-file!= pathspec-file-nul! z stdin!",
        ["rm"] = "n|dry-run! q|quiet! cached! f|force! r ignore-unmatch! sparse! pathspec-from-file!= pathspec-file-nul!",
        ["tag"] = "l|list n? d|delete v|verify a|annotate! m|message= F|file!= trailer!= e|edit! s|sign! cleanup!= u|local-user!= f|force! " +
            "create-reflog! column!? contains? no-contains? merged? no-merged? omit-empty! sort!= points-at!= format!= color!? i|ignore-case! " +
            "with? without?",
        ["clone"] = "v|verbose! q|quiet! progress! reject-shallow! n|no-checkout checkout bare! mirror! l|local! no-hardlinks hardlinks s|shared! " +
            "recurse-submodules!? recursive!? j|jobs!= template!= reference!= reference-if-able!= dissociate! o|origin!= b|branch!= " +
            "revision!= u|upload-pack!= depth!= shallow-since!= shallow-exclude!= single-branch! tags! shallow-submodules! separate-git-dir!= " +
            "ref-format!= c|config!= server-option!= 4|ipv4 6|ipv6 filter!= also-filter-submodules! remote-submodules! sparse! bundle-uri!= " +
            "naked!",
        ["fetch"] = "v|verbose! q|quiet! all! set-upstream! a|append! atomic! upload-pack!= f|force! m|multiple! t|tags! n j|jobs!= prefetch! " +
            "p|prune! P|prune-tags! recurse-submodules!? dry-run! porcelain! write-fetch-head! k|keep! u|update-head-ok! progress! depth!= " +
            "shallow-since!= shallow-exclude!= deepen!= unshallow refetch update-shallow! refmap= o|server-option!= 4|ipv4 6|ipv6 " +
            "negotiation-restrict!= negotiation-tip!= negotiation-include!= negotiate-only! filter!= auto-maintenance! auto-gc! " +
            "show-forced-updates! write-commit-graph! stdin! submodule-prefix!= recurse-submodules-default!=",
        ["push"] = "v|verbose! q|quiet! repo!= all! branches! mirror! d|delete! tags! n|dry-run! porcelain! f|force! force-with-lease!? " +
            "force-if-includes! recurse-submodules!= thin! receive-pack!= exec!= u|set-upstream! progress! prune! no-verify verify " +
            "follow-tags! signed!? atomic! o|push-option!= 4|ipv4 6|ipv6",
        ["pull"] = "v|verbose! q|quiet! progress! recurse-submodules!? r|rebase!? n stat! compact-summary! log!? signoff!? squash! commit! edit! " +
            "cleanup!= ff! ff-only verify! verify-signatures! autostash! s|strategy!= X|strategy-option!= S|gpg-sign!? " +
            "allow-unrelated-histories! all! a|append! upload-pack!= f|force! t|tags! p|prune! j|jobs!? dry-run! k|keep! depth!= " +
            "shallow-since!= shallow-exclude!= deepen!= unshallow update-shallow! refmap= o|server-option!= 4|ipv4! 6|ipv6! " +
            "negotiation-restrict!= negotiation-tip!= negotiation-include!= show-forced-updates! set-upstream! summary!",
        ["rebase"] = "onto!= keep-base! no-verify verify q|quiet! v|verbose! n|no-stat stat trailer!= signoff! committer-date-is-author-date! " +
            "reset-author-date! C= ignore-whitespace! whitespace!= f|force-rebase! no-ff ff continue skip abort quit edit-todo " +
            "show-current-patch apply m|merge i|interactive rerere-autoupdate! empty= autosquash! update-refs! S|gpg-sign!? autostash! " +
            "x|exec!= r|rebase-merges!? fork-point! s|strategy!= X|strategy-option!= root! reschedule-failed-exec! reapply-cherry-picks! " +
            "ignore-date! preserve-merges! keep-empty! allow-empty-message!",
        ["revert"] = "quit continue abort skip cleanup!= n|no-commit commit e|edit! s|signoff! m|mainline!= rerere-autoupdate! strategy!= " +
            "X|strategy-option!= S|gpg-sign!? reference!",
        ["cherry-pick"] = "quit continue abort skip cleanup!= n|no-commit commit e|edit! s|signoff! m|mainline!= rerere-autoupdate! strategy!= " +
            "X|strategy-option!= S|gpg-sign!? x ff! allow-empty! allow-empty-message! keep-redundant-commits! empty=",
        ["remote"] = "v|verbose!",
        ["remote add"] = "f|fetch! tags! t|track!= m|master!= mirror!?",
        ["remote remove"] = "",
        ["remote set-url"] = "push! add! delete!",
        ["remote get-url"] = "push! all!",
        ["config"] = "global! system! local! worktree! f|file!= blob!= get! get-all! get-regexp! get-urlmatch! replace-all! add! unset! unset-all! " +
            "rename-section! remove-section! l|list! fixed-value! e|edit! get-color! get-colorbool! z|null! name-only! show-origin! " +
            "show-scope! t|type!= bool int bool-or-int bool-or-str path expiry-date includes! default!= comment!=",
        ["config get"] = "global! system! local! worktree! f|file!= blob!= all! regexp! value!= fixed-value! url!= z|null! name-only! show-origin! " +
            "show-scope! show-names! t|type!= bool int bool-or-int bool-or-str path expiry-date includes! default!=",
        ["config set"] = "global! system! local! worktree! f|file!= blob!= t|type!= bool int bool-or-int bool-or-str path expiry-date all! value!= " +
            "fixed-value! comment!= append!",
        ["config unset"] = "global! system! local! worktree! f|file!= blob!= all! value!= fixed-value!",
        ["config list"] = "global! system! local! worktree! f|file!= blob!= z|null! name-only! show-origin! show-scope! show-names! t|type!= bool int " +
            "bool-or-int bool-or-str path expiry-date includes!",
        ["stash"] = "k|keep-index! S|staged! p|patch! auto-advance! U|unified= inter-hunk-context= q|quiet! u|include-untracked! a|all! m|message!= " +
            "pathspec-from-file!= pathspec-file-nul!",
        ["stash push"] = "k|keep-index! S|staged! p|patch! auto-advance! U|unified= inter-hunk-context= q|quiet! u|include-untracked! a|all! m|message!= " +
            "pathspec-from-file!= pathspec-file-nul!",
        ["stash save"] = "k|keep-index! S|staged! p|patch! auto-advance! U|unified= inter-hunk-context= q|quiet! u|include-untracked! a|all! m|message!=",
        ["stash pop"] = "q|quiet! index!",
        ["stash apply"] = "q|quiet! index! label-ours!= label-theirs!= label-base!=",
        ["stash drop"] = "q|quiet!",
        ["stash clear"] = "",
        ["version"] = "build-options!",
        ["diff"] = DiffOptions + " cached staged merge-base no-index 0 1|base 2|ours 3|theirs",
        ["log"] = LogOptions,
        ["show"] = LogOptions,
        ["reflog"] = LogOptions,
        ["stash list"] = LogOptions,
        ["stash show"] = "u|include-untracked! only-untracked " + DiffOptions
    }.ToDictionary(o => o.Key, o => o.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(GitOption.Parse).ToList());
}
