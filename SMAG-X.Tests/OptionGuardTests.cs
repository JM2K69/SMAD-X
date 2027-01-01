using SMAGX.Explain;
using SMAGX.Fidelity;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Le garde-fou des options : aucune n'est ignorée en silence ni prise pour un nom. Messages et codes relevés sur Git
/// 2.56.1, qui affiche ensuite son mode d'emploi pour le code 129 ; SMAG-X n'en donne que la première ligne.
/// </summary>
public class OptionGuardTests
{
    private static (Workstation Ws, Shell Shell) Station()
    {
        var ws = new Workstation("alice", "poste") { Interactive = false };
        ws.EnsureDirectory(EngineReplay.Project);
        ws.Cwd = EngineReplay.Project;
        var shell = new Shell(ws);
        foreach (var line in new[]
                 {
                     "git config --global user.name Alice", "git config --global user.email alice@lycee.example", "git init -b main",
                     "echo un > a.txt", "git add a.txt", "git commit -m Un", "git branch essai", "echo deux >> a.txt", "git commit -am Deux", "mkdir d", "echo trois >> a.txt"
                 })
            Assert.Equal(0, shell.Run(line).ExitCode);
        return (ws, shell);
    }

    private static string State(Workstation ws)
    {
        var repo = ws.FindRepository(EngineReplay.Project)!;
        return string.Join("\n", repo.Refs.Select(r => r.Key + " " + r.Value)) + "\n" + ws.ReadText(EngineReplay.Project + "/a.txt");
    }

    [Theory]
    [InlineData("git status --zut", 129, "error: unknown option `zut'")]
    [InlineData("git add -Z a.txt", 129, "error: unknown switch `Z'")]
    [InlineData("git add --zut", 129, "error: unknown option `zut'")]
    [InlineData("git commit -am x --zut", 129, "error: unknown option `zut'")]
    [InlineData("git commit -am", 129, "error: switch `m' requires a value")]
    [InlineData("git commit --message", 129, "error: option `message' requires a value")]
    [InlineData("git commit --all=oui -m x", 129, "error: option `all' takes no value")]
    [InlineData("git branch --zut", 129, "error: unknown option `zut'")]
    [InlineData("git switch --zut essai", 129, "error: unknown option `zut'")]
    [InlineData("git checkout --zut essai", 129, "error: unknown option `zut'")]
    [InlineData("git merge --zut essai", 129, "error: unknown option `zut'")]
    [InlineData("git restore -Z a.txt", 129, "error: unknown switch `Z'")]
    [InlineData("git reset --zut", 129, "error: unknown option `zut'")]
    [InlineData("git reset --hrad HEAD~1", 129, "error: unknown option `hrad'")]
    [InlineData("git rm --zut a.txt", 129, "error: unknown option `zut'")]
    [InlineData("git tag --zut", 129, "error: unknown option `zut'")]
    [InlineData("git stash push --zut", 129, "error: unknown option `zut'")]
    [InlineData("git rebase --zut essai", 129, "error: unknown option `zut'")]
    [InlineData("git fetch --zut", 129, "error: unknown option `zut'")]
    [InlineData("git push --zut", 129, "error: unknown option `zut'")]
    [InlineData("git clone --zut x", 129, "error: unknown option `zut'")]
    [InlineData("git init --zut", 129, "error: unknown option `zut'")]
    [InlineData("git diff --zut", 129, "error: invalid option: --zut")]
    [InlineData("git --zut status", 129, "unknown option: --zut")]
    [InlineData("git log --zut", 128, "fatal: unrecognized argument: --zut")]
    [InlineData("git show --zut", 128, "fatal: unrecognized argument: --zut")]
    [InlineData("git -C absent status", 128, "fatal: cannot change to 'absent': No such file or directory")]
    public void AnUnknownOption_GetsGitsAnswer_AndChangesNothing(string line, int code, string error)
    {
        var (ws, shell) = Station();
        var before = State(ws);

        var result = shell.Run(line);

        Assert.Equal((code, error, ""), (result.ExitCode, result.Err.Split('\n')[0], result.Out));
        Assert.Equal(before, State(ws));
    }

    /// <summary>L'explication ne dit jamais qu'une commande a réussi quand elle a échoué.</summary>
    [Theory]
    [InlineData("git reset --hard HEAD~9")]
    [InlineData("git reset HEAD~9")]
    [InlineData("git reset --soft zut")]
    [InlineData("git reset absent.txt")]
    [InlineData("git reset --hard HEAD a.txt")]
    [InlineData("git reset --zut")]
    [InlineData("git log --zut")]
    [InlineData("git log absent.txt")]
    [InlineData("git log -n")]
    [InlineData("git add --zut")]
    [InlineData("git add")]
    [InlineData("git status --zut")]
    [InlineData("git commit --zut")]
    [InlineData("git branch --zut")]
    [InlineData("git switch --zut")]
    [InlineData("git diff --zut")]
    [InlineData("git stash --zut")]
    [InlineData("git tag --zut")]
    [InlineData("git show --zut")]
    [InlineData("git merge --zut")]
    [InlineData("git --zut status")]
    public void AFailure_IsNeverExplainedAsASuccess(string line)
    {
        var (ws, shell) = Station();
        foreach (var culture in new[] { "fr-FR", "en-US" })
        {
            var result = shell.Run(line);
            if (line != "git add") Assert.NotEqual(0, result.ExitCode);
            var text = Explainer.Explain(ws, line, result, culture) ?? "";
            // Ce que la même ligne aurait donné si elle avait réussi
            Assert.NotEqual(Explainer.Explain(ws, line, new CommandResult(), culture), text);
            if (line.Contains("--zut"))
                Assert.Contains(culture == "fr-FR" ? "ne connaît pas cette option" : "does not know this option", text);
        }
    }

    /// <summary>Les options sans effet visible ici ne changent pas la réponse ; -q la tait, sans cacher une erreur.</summary>
    [Fact]
    public void OptionsWithoutEffect_AreAccepted()
    {
        var (_, shell) = Station();
        var log = shell.Run("git log --oneline").Out;
        foreach (var same in new[] { "git --no-pager log --oneline", "git log --oneline --decorate --color", "git -c color.ui=always log --oneline", "git -C d log --oneline" })
            Assert.Equal((0, log), (shell.Run(same).ExitCode, shell.Run(same).Out));

        var quiet = shell.Run("git switch -q -c calme");
        Assert.Equal((0, "", ""), (quiet.ExitCode, quiet.Out, quiet.Err));
        Assert.Contains("invalid reference", shell.Run("git switch -q absente").Err);
    }

    /// <summary>« git -C dossier » ne vaut que pour cette commande : le terminal reste où il était.</summary>
    [Fact]
    public void AnotherFolder_IsForThatCommandOnly()
    {
        var (ws, shell) = Station();
        Assert.Equal(0, shell.Run("git -C d status").ExitCode);
        Assert.Equal(EngineReplay.Project, ws.Cwd);
    }

    [Fact]
    public void AFilesHistory_IsExplained()
    {
        var (ws, shell) = Station();
        shell.Run("echo b > b.txt");
        shell.Run("git add b.txt");
        shell.Run("git commit -m Trois");
        var result = shell.Run("git log --oneline -- b.txt");
        Assert.Single(result.Out.TrimEnd().Split('\n'));
        Assert.Contains("ne garde que les commits", Explainer.Explain(ws, "git log --oneline -- b.txt", result, "fr-FR"));
    }

    /// <summary>« git commit -amend » ne crée pas un commit « end » : Git voit l'oubli d'un tiret, et l'explication le dit.</summary>
    [Theory]
    [InlineData("git commit -amend", "amend")]
    [InlineData("git reset -hard HEAD", "hard")]
    [InlineData("git push -force", "force")]
    [InlineData("git status -short", "short")]
    public void ASingleDash_BeforeAFullName_IsRefused(string line, string name)
    {
        var (ws, shell) = Station();
        shell.Run("git add a.txt");
        var before = State(ws);
        var result = shell.Run(line);
        Assert.Equal((129, $"error: did you mean `--{name}` (with two dashes)?\n"), (result.ExitCode, result.Err));
        Assert.Equal(before, State(ws));
        Assert.Contains("deux tirets", Explainer.Explain(ws, line, result, "fr-FR"));
    }

    /// <summary>Un motif sans fichier présent peut viser des fichiers supprimés : SMAG-X dit qu'il ne le fait pas, au lieu de « aucun commit ».</summary>
    [Theory]
    [InlineData("git log --oneline -- '*.md'")]
    [InlineData("git log --oneline -- ':/a.txt'")]
    [InlineData("git log '*.md'")]
    public void APattern_InGitLog_IsNotSimulated(string line)
    {
        var (_, shell) = Station();
        var result = shell.Run(line);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("simula", result.Err);
    }

    [Theory]
    [InlineData("git config get user.name", false)]
    [InlineData("git config unset user.name", false)]
    [InlineData("git config set user.name Bob", true)]
    [InlineData("git config user.name Bob", true)]
    public void GitConfig_OnlySaysSaved_WhenItSaves(string line, bool saved)
    {
        var (ws, shell) = Station();
        var text = Explainer.Explain(ws, line, shell.Run(line), "fr-FR") ?? "";
        Assert.Equal(saved, text.Contains("user.name vaut « Bob »"));
        Assert.Equal(saved, text.Contains("enregistré"));
    }
}
