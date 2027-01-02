using SMAGX.Explain;
using SMAGX.Fidelity;
using SMAGX.Forge;
using SMAGX.Git;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Ce que SMAG-X ne reproduit pas, il le dit : une option ou un opérateur passé sous silence ferait autre chose que ce que
/// l'élève a demandé. Et les lignes à plusieurs commandes.
/// </summary>
public class UnsupportedTests
{
    private static (Workstation Ws, Shell Shell, Forge.Forge Forge) Station()
    {
        var forge = new Forge.Forge("gitlab.example") { ServerMessages = false, Ssh = false };
        forge.Create("classe/projet");
        var ws = new Workstation("alice", "poste") { Interactive = false };
        ws.Network.Add(forge);
        ws.EnsureDirectory(EngineReplay.Project);
        ws.Cwd = EngineReplay.Project;
        var shell = new Shell(ws);
        foreach (var line in new[]
                 {
                     "git config --global user.name Alice", "git config --global user.email alice@lycee.example", "git init -b main",
                     "git remote add origin git@gitlab.example:classe/projet.git", "echo un > a.txt", "git add a.txt", "git commit -m Un",
                     "git branch essai", "git push -u origin main", "git push origin essai", "echo deux >> a.txt"
                 })
            Assert.Equal(0, shell.Run(line).ExitCode);
        return (ws, shell, forge);
    }

    [Theory]
    [InlineData("git push --mirror origin")]
    [InlineData("git push --force-with-lease=main origin main")]
    [InlineData("git push -q")]
    [InlineData("git commit -p")]
    [InlineData("git commit --author=Bob -am Deux")]
    [InlineData("git commit -m Deux a.txt")]
    [InlineData("git commit -am Deux --signoff")]
    [InlineData("git rebase -i essai")]
    [InlineData("git rebase --interactive essai")]
    [InlineData("git rebase --onto essai main")]
    [InlineData("git rebase essai main")]
    [InlineData("git fetch --depth=1")]
    [InlineData("git pull --rebase")]
    [InlineData("git pull --squash")]
    [InlineData("git init --bare")]
    [InlineData("git clone -b main git@gitlab.example:classe/projet.git y")]
    [InlineData("git clone --depth 1 git@gitlab.example:classe/projet.git y")]
    [InlineData("git config --system a.b c")]
    [InlineData("git config edit")]
    [InlineData("git status -sb")]
    [InlineData("git status --porcelain")]
    [InlineData("git add -u")]
    [InlineData("git add -p")]
    [InlineData("git log --graph --author=Alice")]
    [InlineData("git log --since=yesterday")]
    [InlineData("git log -S un")]
    [InlineData("git log --graph --merges")]
    [InlineData("git log --first-parent")]
    [InlineData("git log --follow a.txt")]
    [InlineData("git log --pretty=reference")]
    [InlineData("git log --format=%G?")]
    [InlineData("git log --graph --oneline -- a.txt")]
    [InlineData("git diff -w")]
    [InlineData("git show --name-only")]
    [InlineData("git show HEAD -- a.txt")]
    [InlineData("git branch --contains HEAD")]
    [InlineData("git branch --list")]
    [InlineData("git branch --merged")]
    [InlineData("git switch -f essai")]
    [InlineData("git checkout -f")]
    [InlineData("git checkout --ours a.txt")]
    [InlineData("git merge --squash essai")]
    [InlineData("git restore -p")]
    [InlineData("git reset --keep HEAD")]
    [InlineData("git reset -p")]
    [InlineData("git rm -n a.txt")]
    [InlineData("git tag -s v1")]
    [InlineData("git stash -p")]
    [InlineData("git stash -k")]
    [InlineData("git stash push a.txt")]
    [InlineData("git stash branch x")]
    [InlineData("git revert -n HEAD")]
    [InlineData("git cherry-pick -x essai")]
    [InlineData("git reflog expire --all")]
    [InlineData("git remote rename origin amont")]
    [InlineData("git push -n")]
    [InlineData("git push --all")]
    [InlineData("git -c user.name=Bob commit -am x")]
    [InlineData("git --git-dir=x status")]
    [InlineData("git status | cat")]
    [InlineData("git status &")]
    public void WhatIsNotReproduced_IsSaid_AndChangesNothing(string line)
    {
        var (ws, shell, forge) = Station();
        var repo = ws.FindRepository(ws.Cwd)!;
        var refs = repo.Refs.ToDictionary();
        var remote = forge.Open("classe/projet")!.Refs.ToDictionary();

        var french = shell.Run(line);
        ws.French = () => false;
        var english = shell.Run(line);

        Assert.Equal(1, french.ExitCode);
        Assert.StartsWith("SMAG-X : « ", french.Err);
        Assert.StartsWith("SMAG-X: \"", english.Err);
        Assert.Equal("", french.Out);
        Assert.Equal(refs, repo.Refs.ToDictionary());
        Assert.Equal(remote, forge.Open("classe/projet")!.Refs.ToDictionary());
        Assert.Contains("SMAG-X ne sait pas", Explainer.Explain(ws, line, french, "fr-FR"));
    }

    /// <summary>Messages relevés sur bash 5 ; rien n'est lancé.</summary>
    [Theory]
    [InlineData("&& git branch autre", "bash: syntax error near unexpected token `&&'\n")]
    [InlineData("; git branch autre", "bash: syntax error near unexpected token `;'\n")]
    [InlineData("git branch autre ;; pwd", "bash: syntax error near unexpected token `;;'\n")]
    [InlineData("git branch autre && ; pwd", "bash: syntax error near unexpected token `;'\n")]
    [InlineData("git branch autre && && pwd", "bash: syntax error near unexpected token `&&'\n")]
    [InlineData("git branch autre &&", "bash: syntax error: unexpected end of file\n")]
    [InlineData("git branch autre && echo \"a", "bash: unexpected EOF while looking for matching `\"'\n")]
    public void SyntaxError_RunsNothing(string line, string error)
    {
        var (ws, shell, _) = Station();

        var result = shell.Run(line);

        Assert.Equal((2, error, ""), (result.ExitCode, result.Err, result.Out));
        Assert.False(ws.FindRepository(ws.Cwd)!.Refs.ContainsKey("refs/heads/autre"));
    }

    [Fact]
    public void ChainedCommands_StopAtTheFirstFailure_AndTheLastOneIsExplained()
    {
        var (ws, shell, _) = Station();

        var ok = shell.Run("git add a.txt && git commit -m \"Deux && trois ; fin\" && git push");
        Assert.Equal(0, ok.ExitCode);
        Assert.Contains("Deux && trois ; fin", ok.Out);
        Assert.Contains("sont sur la forge", Explainer.Explain(ws, "git add a.txt && git commit -m x && git push", ok, "fr-FR"));

        var stopped = shell.Run("git switch absente && git branch jamais");
        Assert.NotEqual(0, stopped.ExitCode);
        Assert.False(ws.FindRepository(ws.Cwd)!.Refs.ContainsKey("refs/heads/jamais"));
    }

    /// <summary>Une question posée par la seconde commande s'affiche sous ce que la première a écrit.</summary>
    [Fact]
    public void QuestionInAChain_KeepsWhatWasAlreadyWritten()
    {
        var (ws, shell, _) = Station();
        var shown = "";
        ws.Ask = (display, _) => { shown = display; return "n"; };
        shell.Run("echo un > b.txt");

        shell.Run("echo avant ; cp -i a.txt b.txt");

        Assert.StartsWith("avant\n", shown);
        Assert.Contains("overwrite", shown);
        Assert.Equal("n", ws.Ask("", false));
    }

    /// <summary>La suppression passe aussi par le réseau, et la forge garde sa branche par défaut quoi qu'on lui envoie.</summary>
    [Fact]
    public void Forge_DeletesABranch_ButNotItsDefaultOne()
    {
        var (_, _, forge) = Station();
        var refs = forge.Open("classe/projet")!.Refs;
        var (main, essai) = (refs["refs/heads/main"], refs["refs/heads/essai"]);

        Assert.Equal(["refs/heads/main"], forge.Push("classe/projet", new ObjectStore(), [new RefUpdate("refs/heads/main", main, null), new RefUpdate("refs/heads/essai", essai, null)]));
        Assert.Equal(["refs/heads/essai"], forge.Push("classe/projet", new ObjectStore(), [new RefUpdate("refs/heads/essai", null, null)]));

        Assert.Equal(["refs/heads/main"], forge.Open("classe/projet")!.Refs.Keys);
    }
}
