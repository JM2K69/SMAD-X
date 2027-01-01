using System.Text;
using SMAGX.Git;

namespace SMAGX.Machine;

/// <summary>Ce qu'une commande a écrit, dans l'ordre, sur la sortie standard (1) et la sortie d'erreur (2), et son code de retour.</summary>
public sealed class CommandResult
{
    private readonly List<(bool Error, string Text)> _chunks = [];

    public int ExitCode { get; set; }

    /// <summary>Pour une ligne à plusieurs commandes (« a && b », « a ; b ») : la dernière lancée et son résultat.</summary>
    public (string Line, CommandResult Result)? Last { get; private set; }

    /// <summary>La suite d'une ligne à plusieurs commandes : sa sortie s'ajoute, son code devient celui de la ligne.</summary>
    public void Append(string line, CommandResult next)
    {
        _chunks.AddRange(next._chunks);
        ExitCode = next.ExitCode;
        Last = (line, next);
    }

    public IReadOnlyList<(bool Error, string Text)> Chunks => _chunks;

    public string Out => string.Concat(_chunks.Where(c => !c.Error).Select(c => c.Text));

    public string Err => string.Concat(_chunks.Where(c => c.Error).Select(c => c.Text));

    /// <summary>Tout ce que voit l'élève dans son terminal, dans l'ordre d'écriture.</summary>
    public string Display => string.Concat(_chunks.Select(c => c.Text));

    public void Write(string text) { if (text.Length > 0) _chunks.Add((false, text)); }

    public void Error(string text) { if (text.Length > 0) _chunks.Add((true, text)); }

    /// <summary>Ne garde que les avertissements (« warning: … ») : l'option --quiet de Git.</summary>
    internal void KeepWarnings() => _chunks.RemoveAll(c => !c.Error || !c.Text.StartsWith("warning:", StringComparison.OrdinalIgnoreCase));

    /// <summary>« fatal: … » sur la sortie d'erreur, code 128, comme Git.</summary>
    public int Fatal(string message)
    {
        Error("fatal: " + message + "\n");
        return ExitCode = 128;
    }
}

/// <summary>Le terminal du poste : découpe la ligne tapée comme un shell (guillemets, échappements, jokers) et lance la commande.</summary>
public sealed class Shell(Workstation ws)
{
    public Workstation Workstation { get; } = ws;

    /// <summary>L'invite affichée avant chaque commande : « alice@poste:~/projet (main)$ ».</summary>
    public string Prompt()
    {
        var dir = Workstation.Cwd == Workstation.Home ? "~"
            : Workstation.Cwd.StartsWith(Workstation.Home + "/") ? "~" + Workstation.Cwd[Workstation.Home.Length..] : Workstation.Cwd;
        var repo = Workstation.FindRepository(Workstation.Cwd);
        var branch = repo is null ? "" : $" ({(repo.CurrentBranch ?? repo.DetachedHead?.Short + "...")}{(repo.MergeHead is null ? "" : "|MERGING")})";
        return $"{Workstation.User}@{Workstation.Host}:{dir}{branch}$ ";
    }

    /// <summary>
    /// Lance la ligne : une commande, ou plusieurs séparées par « && » (la suite si la commande a réussi), « || » (si elle a
    /// échoué) ou « ; » (dans tous les cas), comme bash. Le tube « | » et l'arrière-plan « & » ne sont pas simulés : la ligne
    /// n'est pas lancée, et le terminal le dit.
    /// </summary>
    public CommandResult Run(string line)
    {
        var result = new CommandResult();
        try
        {
            Tokenize(line);   // un guillemet non refermé : rien n'est lancé
        }
        catch (FormatException e)
        {
            result.Error($"bash: {e.Message}\n");
            result.ExitCode = 2;
            return result;
        }
        var commands = SplitCommands(line);
        if (commands.FirstOrDefault(c => c.Operator is "|" or "&").Operator is { } notSimulated)
        {
            result.Error(Workstation.T($"SMAG-X : « {notSimulated} » n'est pas reproduit par ce terminal. Rien n'a été lancé : tapez une commande à la fois, ou séparez-les par « && ».\n",
                                       $"SMAG-X: \"{notSimulated}\" is not reproduced by this terminal. Nothing ran: type one command at a time, or separate them with \"&&\".\n"));
            result.ExitCode = 1;
            return result;
        }
        // Une commande vide : seule la dernière peut l'être, et seulement après « ; »
        for (var i = 0; i < commands.Count && commands.Count > 1; i++)
        {
            if (commands[i].Operator != ";;" && !string.IsNullOrWhiteSpace(commands[i].Text) || i == commands.Count - 1 && commands[i - 1].Operator == ";") continue;
            result.Error(i == commands.Count - 1 ? "bash: syntax error: unexpected end of file\n" : $"bash: syntax error near unexpected token `{commands[i].Operator}'\n");
            result.ExitCode = 2;
            return result;
        }
        if (commands.Count == 1) return RunOne(line);

        var ask = Workstation.Ask;
        try
        {
            // Une question (known_hosts, phrase secrète, écraser…) s'affiche sous ce que la ligne a déjà écrit
            if (ask is not null) Workstation.Ask = (display, secret) => ask(result.Display + display, secret);
            string? before = null;
            foreach (var (text, op) in commands)
            {
                var skip = before == "&&" && result.ExitCode != 0 || before == "||" && result.ExitCode == 0;
                if (!skip && !string.IsNullOrWhiteSpace(text)) result.Append(text.Trim(), RunOne(text.Trim()));
                before = op;
            }
        }
        finally
        {
            Workstation.Ask = ask;
        }
        return result;
    }

    /// <summary>
    /// Les commandes de la ligne, chacune avec l'opérateur qui la suit (« && », « || », « ; », « | », « & », ou null à la
    /// fin) ; entre guillemets ou après « \ », ces caractères font partie du texte.
    /// </summary>
    internal static List<(string Text, string? Operator)> SplitCommands(string line)
    {
        var commands = new List<(string, string?)>();
        var start = 0;
        var quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote == '\'') { if (c == '\'') quote = '\0'; continue; }
            if (c == '\\') { i++; continue; }
            if (quote == '"') { if (c == '"') quote = '\0'; continue; }
            if (c is '"' or '\'') { quote = c; continue; }
            if (c is not ('&' or '|' or ';')) continue;
            // « 2>&1 », « &> » : une redirection, pas un opérateur
            if (c == '&' && (i > 0 && line[i - 1] == '>' || i + 1 < line.Length && line[i + 1] == '>')) continue;
            var op = i + 1 < line.Length && line[i + 1] == c ? new string(c, 2) : c.ToString();
            commands.Add((line[start..i], op));
            i += op.Length - 1;
            start = i + 1;
        }
        commands.Add((line[start..], null));
        return commands;
    }

    private CommandResult RunOne(string line)
    {
        var result = new CommandResult();
        List<string> args;
        try
        {
            args = Expand(Tokenize(line));
        }
        catch (FormatException e)
        {
            result.Error($"bash: {e.Message}\n");
            result.ExitCode = 2;
            return result;
        }
        if (args.Count == 0) return result;
        result.ExitCode = args[0] switch
        {
            "git" => GitCli.Run(Workstation, args.Skip(1).ToList(), result),
            "ssh-keygen" => SMAGX.Ssh.SshCommands.Keygen(Workstation, args, result),
            "ssh" => SMAGX.Ssh.SshCommands.Ssh(Workstation, args, result),
            "cd" => Cd(args, result),
            "pwd" => Echo(Workstation.Cwd, result),
            "ls" => Ls(args, result),
            "cat" => Cat(args, result),
            "mkdir" => Mkdir(args, result),
            "touch" => Touch(args, result),
            "rm" => Rm(args, result),
            "cp" => Copy(args, result),
            "mv" => Move(args, result),
            "echo" => EchoCommand(line, args, result),
            "clear" => 0,
            _ => Unknown(args[0], result)
        };
        return result;
    }

    // ── Découpage de la ligne ───────────────────────────────────────────────

    /// <summary>Les mots de la ligne, guillemets retirés, comme bash (« ' » littéral, « " » avec \" et \\, \ hors guillemets).</summary>
    public static List<string> Tokenize(string line)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var inWord = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (char.IsWhiteSpace(c))
            {
                if (inWord) { words.Add(word.ToString()); word.Clear(); inWord = false; }
                continue;
            }
            inWord = true;
            if (c == '\'')
            {
                var end = line.IndexOf('\'', i + 1);
                if (end < 0) throw new FormatException("unexpected EOF while looking for matching `''");
                word.Append(line, i + 1, end - i - 1);
                i = end;
            }
            else if (c == '"')
            {
                i++;
                for (; i < line.Length && line[i] != '"'; i++)
                {
                    if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] is '"' or '\\' or '$' or '`') i++;
                    word.Append(line[i]);
                }
                if (i >= line.Length) throw new FormatException("unexpected EOF while looking for matching `\"'");
            }
            else if (c == '\\' && i + 1 < line.Length) word.Append(line[++i]);
            else word.Append(c);
        }
        if (inWord) words.Add(word.ToString());
        return words;
    }

    /// <summary>Les jokers (* et ?) remplacés par les fichiers du dossier courant qui correspondent, comme bash.</summary>
    private List<string> Expand(List<string> words) =>
        words.SelectMany(w => w.IndexOfAny(['*', '?']) < 0 ? [w] : Glob(w)).ToList();

    private IEnumerable<string> Glob(string pattern)
    {
        var regex = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(pattern)
            .Replace("\\*", "[^/]*").Replace("\\?", "[^/]") + "$");
        var names = Workstation.Files.Keys.Concat(Workstation.Directories)
            .Where(p => Workstation.Parent(p) == Workstation.Cwd && p != Workstation.Cwd)
            .Select(p => p[(Workstation.Cwd == "/" ? 1 : Workstation.Cwd.Length + 1)..])
            .Where(n => !n.StartsWith('.') && regex.IsMatch(n)).Distinct().Order(StringComparer.Ordinal).ToList();
        return names.Count > 0 ? names : [pattern];
    }

    // ── Commandes du shell ──────────────────────────────────────────────────

    private int Cd(List<string> args, CommandResult r)
    {
        var target = args.Count > 1 ? Workstation.Resolve(args[1]) : Workstation.Home;
        if (!Workstation.DirectoryExists(target))
        {
            r.Error($"bash: cd: {args[1]}: No such file or directory\n");
            return 1;
        }
        Workstation.Cwd = target;
        return 0;
    }

    private static int Echo(string text, CommandResult r)
    {
        r.Write(text + "\n");
        return 0;
    }

    private int Ls(List<string> args, CommandResult r)
    {
        var showAll = args.Contains("-a") || args.Contains("-la") || args.Contains("-al");
        var dir = args.Skip(1).FirstOrDefault(a => !a.StartsWith('-')) is { } d ? Workstation.Resolve(d) : Workstation.Cwd;
        var names = Workstation.Files.Keys.Concat(Workstation.Directories)
            .Where(p => p != dir && Workstation.Parent(p) == dir)
            .Select(p => p[(dir == "/" ? 1 : dir.Length + 1)..])
            .Concat(Workstation.Repositories.ContainsKey(dir) ? [".git"] : [])
            .Where(n => showAll || !n.StartsWith('.')).Distinct().Order(StringComparer.Ordinal);
        var line = string.Join("  ", names);
        if (line.Length > 0) r.Write(line + "\n");
        return 0;
    }

    private int Cat(List<string> args, CommandResult r)
    {
        var code = 0;
        foreach (var name in args.Skip(1))
        {
            var path = Workstation.Resolve(name);
            if (Workstation.FileExists(path)) r.Write(Workstation.ReadText(path));
            else { r.Error($"cat: {name}: No such file or directory\n"); code = 1; }
        }
        return code;
    }

    private int Mkdir(List<string> args, CommandResult r)
    {
        foreach (var name in args.Skip(1).Where(a => !a.StartsWith('-')))
            Workstation.EnsureDirectory(Workstation.Resolve(name));
        return 0;
    }

    private int Touch(List<string> args, CommandResult r)
    {
        foreach (var name in args.Skip(1))
        {
            var path = Workstation.Resolve(name);
            if (!Workstation.FileExists(path)) Workstation.WriteFile(path, []);
        }
        return 0;
    }

    private int Rm(List<string> args, CommandResult r)
    {
        var code = 0;
        var recursive = args.Any(a => a is "-r" or "-rf" or "-fr" or "-R");
        foreach (var name in args.Skip(1).Where(a => !a.StartsWith('-')))
        {
            var path = Workstation.Resolve(name);
            if (Workstation.FileExists(path)) Workstation.DeleteFile(path);
            else if (recursive && Workstation.DirectoryExists(path))
            {
                foreach (var file in Workstation.Files.Keys.Where(f => f.StartsWith(path + "/")).ToList()) Workstation.DeleteFile(file);
                Workstation.Directories.RemoveWhere(d => d == path || d.StartsWith(path + "/"));
                Workstation.Repositories.Remove(path);
            }
            else { r.Error($"rm: cannot remove '{name}': No such file or directory\n"); code = 1; }
        }
        return code;
    }

    /// <summary>
    /// « echo texte », « echo texte > fichier » (remplace) et « echo texte >> fichier » (ajoute), comme bash : un chevron
    /// entre guillemets fait partie du texte (« echo "&lt;h1&gt;Titre&lt;/h1&gt;" > index.html »), la redirection peut être
    /// collée ou placée avant le texte, et chaque fichier redirigé est ouvert dans l'ordre, la sortie allant au dernier.
    /// </summary>
    private int EchoCommand(string line, List<string> args, CommandResult r)
    {
        var (command, redirects, unexpected) = SplitRedirections(line);
        if (unexpected is not null) { r.Error($"bash: syntax error near unexpected token `{unexpected}'\n"); return 2; }
        if (redirects.Count == 0) return Echo(string.Join(' ', args.Skip(1)), r);
        var text = string.Join(' ', Expand(Tokenize(command)).Skip(1)) + "\n";
        for (var i = 0; i < redirects.Count; i++)
        {
            var (target, append) = redirects[i];
            var path = Workstation.Resolve(target);
            if (Workstation.DirectoryExists(path)) { r.Error($"bash: {target}: Is a directory\n"); return 1; }
            if (!Workstation.DirectoryExists(Workstation.Parent(path))) { r.Error($"bash: {target}: No such file or directory\n"); return 1; }
            var before = append && Workstation.FileExists(path) ? Workstation.ReadText(path) : "";
            Workstation.WriteText(path, before + (i == redirects.Count - 1 ? text : ""));
        }
        return 0;
    }

    /// <summary>
    /// La ligne sans ses redirections de sortie (« > » et « >> » hors guillemets), et la cible de chacune, guillemets
    /// retirés ; un chevron sans cible donne le mot que bash signale (« newline » en fin de ligne, ou le chevron suivant).
    /// </summary>
    internal static (string Command, List<(string Target, bool Append)> Redirects, string? Unexpected) SplitRedirections(string line)
    {
        var command = new StringBuilder();
        var redirects = new List<(string, bool)>();
        char quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote == '\0' && c == '>')
            {
                var append = i + 1 < line.Length && line[i + 1] == '>';
                if (append) i++;
                var start = i + 1;
                while (start < line.Length && char.IsWhiteSpace(line[start])) start++;
                if (start >= line.Length) return (command.ToString(), redirects, "newline");
                if (line[start] == '>') return (command.ToString(), redirects, start + 1 < line.Length && line[start + 1] == '>' ? ">>" : ">");
                // La cible : un mot, jusqu'au premier blanc ou chevron hors guillemets
                var end = start;
                char inner = '\0';
                for (; end < line.Length; end++)
                {
                    var d = line[end];
                    if (inner == '\0' && (char.IsWhiteSpace(d) || d == '>')) break;
                    if (inner == '\0' && d == '\\' && end + 1 < line.Length) { end++; continue; }
                    if (inner == '\0' && d is '"' or '\'') inner = d;
                    else if (d == inner) inner = '\0';
                    else if (inner == '"' && d == '\\' && end + 1 < line.Length) end++;
                }
                var words = Tokenize(line[start..end]);
                redirects.Add((words.Count > 0 ? words[0] : "", append));
                command.Append(' ');
                i = end - 1;
                continue;
            }
            if (quote == '\0' && c == '\\' && i + 1 < line.Length) { command.Append(c).Append(line[++i]); continue; }
            if (quote == '\0' && c is '"' or '\'') quote = c;
            else if (c == quote) quote = '\0';
            else if (quote == '"' && c == '\\' && i + 1 < line.Length) { command.Append(c).Append(line[++i]); continue; }
            command.Append(c);
        }
        return (command.ToString(), redirects, null);
    }

    // ── cp et mv, comme GNU coreutils 9.7 (messages relevés : SMAG-X.Tests/Fidelity/shell) ──

    private int Copy(List<string> args, CommandResult r) => Transfer("cp", args, r);

    private int Move(List<string> args, CommandResult r) => Transfer("mv", args, r);

    /// <summary>
    /// cp (-r, -R, -a pour un dossier) et mv : un fichier ou un dossier vers un nouveau nom, ou plusieurs dans un dossier.
    /// -v dit ce qui est fait, -n n'écrase rien, -i demande avant d'écraser, -f écrase. Les dépôts suivent leur dossier.
    /// </summary>
    private int Transfer(string cmd, List<string> args, CommandResult r)
    {
        bool recursive = false, verbose = false, noClobber = false, interactive = false, options = true;
        var operands = new List<string>();
        foreach (var arg in args.Skip(1))
        {
            if (options && arg == "--") { options = false; continue; }
            if (options && arg.StartsWith("--"))
            {
                switch (arg)
                {
                    case "--recursive" or "--archive" when cmd == "cp": recursive = true; break;
                    case "--verbose": verbose = true; break;
                    case "--no-clobber": noClobber = true; interactive = false; break;
                    case "--interactive": interactive = true; noClobber = false; break;
                    case "--force": noClobber = interactive = false; break;
                    default: return Usage(cmd, $"unrecognized option '{arg}'", r);
                }
                continue;
            }
            if (options && arg.Length > 1 && arg[0] == '-')
            {
                foreach (var flag in arg[1..])
                {
                    if (cmd == "cp" && flag is 'r' or 'R' or 'a') recursive = true;
                    else if (flag == 'v') verbose = true;
                    else if (flag == 'n') { noClobber = true; interactive = false; }
                    else if (flag == 'i') { interactive = true; noClobber = false; }
                    else if (flag == 'f') noClobber = interactive = false;
                    else return Usage(cmd, $"invalid option -- '{flag}'", r);
                }
                continue;
            }
            operands.Add(arg);
        }
        if (operands.Count == 0) return Usage(cmd, "missing file operand", r);
        if (operands.Count == 1) return Usage(cmd, $"missing destination file operand after '{operands[0]}'", r);

        var target = operands[^1];
        var targetPath = Workstation.Resolve(target);
        var intoDirectory = Workstation.DirectoryExists(targetPath);
        if (operands.Count > 2 && !intoDirectory)
        {
            r.Error(Workstation.FileExists(targetPath) ? $"{cmd}: target '{target}': Not a directory\n" : $"{cmd}: target '{target}': No such file or directory\n");
            return 1;
        }
        var code = 0;
        foreach (var source in operands[..^1])
        {
            var from = Workstation.Resolve(source);
            var isFile = Workstation.FileExists(from);
            var isDirectory = Workstation.DirectoryExists(from);
            string Fail(string message) { r.Error($"{cmd}: {message}\n"); code = 1; return ""; }
            if (!isFile && !isDirectory) { Fail($"cannot stat '{source}': No such file or directory"); continue; }
            if (cmd == "cp" && isDirectory && !recursive) { Fail($"-r not specified; omitting directory '{source}'"); continue; }

            var name = source.TrimEnd('/') is { Length: > 0 } trimmed ? trimmed[(trimmed.LastIndexOf('/') + 1)..] : source;
            var to = intoDirectory ? Workstation.Combine(targetPath, Name(from)) : targetPath;
            var shown = intoDirectory ? (target.EndsWith('/') ? target : target + "/") + name : target;
            if (to == from) { Fail($"'{source}' and '{shown}' are the same file"); continue; }
            if (isDirectory && to.StartsWith(from + "/", StringComparison.Ordinal))
            {
                // Le vrai cp copie d'abord ce que contient le dossier, sans le nouveau dossier lui-même, puis s'arrête
                // sur lui (mesuré) ; mv ne bouge rien
                if (cmd == "cp" && Workstation.DirectoryExists(Workstation.Parent(to)) && !Workstation.FileExists(to))
                    CopyTree(from, to, source, shown, verbose, r, exclude: to);
                Fail(cmd == "cp" ? $"cannot copy a directory, '{source}', into itself, '{shown}'" : $"cannot move '{source}' to a subdirectory of itself, '{shown}'");
                continue;
            }
            if (isDirectory && Workstation.FileExists(to)) { Fail($"cannot overwrite non-directory '{shown}' with directory '{source}'"); continue; }
            if (isFile && Workstation.DirectoryExists(to)) { Fail($"cannot overwrite directory '{shown}' with non-directory '{source}'"); continue; }
            if (!Workstation.DirectoryExists(Workstation.Parent(to)))
            {
                Fail(cmd == "mv" ? $"cannot move '{source}' to '{shown}': No such file or directory"
                    : isFile ? $"cannot create regular file '{shown}': No such file or directory" : $"cannot create directory '{shown}': No such file or directory");
                continue;
            }
            if (cmd == "mv" && isDirectory && Workstation.DirectoryExists(to) && Below(to).Any())
            {
                Fail($"cannot overwrite '{shown}': Directory not empty");
                continue;
            }
            if (isFile && Workstation.FileExists(to))
            {
                if (noClobber) continue;
                if (interactive)
                {
                    // Sans « y », rien n'est écrasé, et la commande finit en échec (mesuré : code 1)
                    r.Error($"{cmd}: overwrite '{shown}'? ");
                    var answer = Workstation.Ask?.Invoke(r.Display, false);
                    if (answer is null || !answer.TrimStart().StartsWith('y')) { code = 1; continue; }
                }
            }

            if (cmd == "cp")
            {
                if (isFile)
                {
                    Workstation.WriteFile(to, Workstation.ReadFile(from).ToArray());
                    if (verbose) r.Write($"'{source}' -> '{shown}'\n");
                }
                else CopyTree(from, to, source, shown, verbose, r);
            }
            else
            {
                MoveTree(from, to, isFile);
                if (verbose) r.Write($"renamed '{source}' -> '{shown}'\n");
            }
        }
        return code;
    }

    private static string Name(string path) => path[(path.LastIndexOf('/') + 1)..];

    // Les fichiers et dossiers sous un dossier, et les dépôts qu'il contient (lui compris)
    private IEnumerable<string> Below(string dir) =>
        Workstation.Files.Keys.Concat(Workstation.Directories).Where(p => p.StartsWith(dir + "/", StringComparison.Ordinal))
            .Concat(Workstation.Repositories.ContainsKey(dir) ? [dir + "/.git"] : []);

    // Un dépôt recopié à un autre endroit : le même historique, le même index, la même configuration
    private static Repository Relocated(Repository repo, string root)
    {
        var snapshot = SMAGX.Labs.RepositorySnapshot.Of(repo);
        snapshot.Root = root;
        return snapshot.Restore();
    }

    // cp -r : le dossier, puis son contenu dans l'ordre des noms (le vrai cp suit l'ordre du disque) ; un dossier
    // existant reçoit le contenu
    private void CopyTree(string from, string to, string source, string shown, bool verbose, CommandResult r, string? exclude = null)
    {
        // Ce que contient le dossier avant la copie : un dossier copié dans lui-même ne se recopie pas
        var children = Workstation.Files.Keys.Concat(Workstation.Directories)
            .Where(p => Workstation.Parent(p) == from && p != from && p != exclude).Distinct().Order(StringComparer.Ordinal).ToList();
        var created = !Workstation.DirectoryExists(to);
        Workstation.EnsureDirectory(to);
        if (verbose && created) r.Write($"'{source}' -> '{shown}'\n");
        foreach (var child in children)
        {
            var relative = child[(from.Length + 1)..];
            var childShown = shown.TrimEnd('/') + "/" + relative;
            var childSource = source.TrimEnd('/') + "/" + relative;
            if (Workstation.DirectoryExists(child)) CopyTree(child, Workstation.Combine(to, relative), childSource, childShown, verbose, r, exclude);
            else
            {
                Workstation.WriteFile(Workstation.Combine(to, relative), Workstation.ReadFile(child).ToArray());
                if (verbose) r.Write($"'{childSource}' -> '{childShown}'\n");
            }
        }
        if (Workstation.Repositories.TryGetValue(from, out var repo)) Workstation.Repositories[to] = Relocated(repo, to);
    }

    // mv : les fichiers, les dossiers et les dépôts changent de chemin ; le dossier courant suit s'il était dedans
    private void MoveTree(string from, string to, bool isFile)
    {
        if (isFile)
        {
            var data = Workstation.ReadFile(from);
            Workstation.DeleteFile(from);
            Workstation.WriteFile(to, data);
            return;
        }
        string Map(string path) => to + path[from.Length..];
        bool Inside(string path) => path == from || path.StartsWith(from + "/", StringComparison.Ordinal);
        Workstation.Directories.Remove(to);
        foreach (var file in Workstation.Files.Keys.Where(Inside).ToList())
        {
            Workstation.Files[Map(file)] = Workstation.Files[file];
            Workstation.Files.Remove(file);
        }
        foreach (var dir in Workstation.Directories.Where(Inside).ToList())
        {
            Workstation.Directories.Remove(dir);
            Workstation.Directories.Add(Map(dir));
        }
        foreach (var root in Workstation.Repositories.Keys.Where(Inside).ToList())
        {
            Workstation.Repositories[Map(root)] = Relocated(Workstation.Repositories[root], Map(root));
            Workstation.Repositories.Remove(root);
        }
        if (Inside(Workstation.Cwd)) Workstation.Cwd = Map(Workstation.Cwd);
    }

    private static int Usage(string cmd, string message, CommandResult r)
    {
        r.Error($"{cmd}: {message}\nTry '{cmd} --help' for more information.\n");
        return 1;
    }

    private static int Unknown(string name, CommandResult r)
    {
        r.Error($"{name}: command not found\n");
        return 127;
    }
}
