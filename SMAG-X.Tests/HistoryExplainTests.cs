using SMAGX.Explain;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>Les explications des commandes qui montrent, marquent, mettent de côté et annulent l'historique.</summary>
public class HistoryExplainTests
{
    [Fact]
    public void HistoryCommands_AreExplained()
    {
        var ws = new Workstation("alice") { Interactive = false, Ask = (_, _) => "yes", FullName = "Alice Martin", Email = "alice@lycee.example" };
        ws.EnsureDirectory("/home/alice/projet");
        ws.Cwd = "/home/alice/projet";
        var shell = new Shell(ws);
        string Run(string line) => Explainer.Explain(ws, line, shell.Run(line), "fr-FR") ?? "";
        foreach (var line in new[]
                 {
                     "git config --global user.name \"Alice Martin\"", "git config --global user.email alice@lycee.example",
                     "git config --global init.defaultBranch main", "git init", "echo un > index.html", "git add index.html", "git commit -m Accueil"
                 })
            shell.Run(line);

        Assert.Contains("Aucune différence", Run("git diff"));
        shell.Run("echo deux >> index.html");
        Assert.Contains("sans l'avoir encore ajouté", Run("git diff"));
        Assert.Contains("Rien n'est indexé", Run("git diff --staged"));
        Assert.Contains("mises de côté", Run("git stash"));
        Assert.Contains("Rien à mettre de côté", Run("git stash"));
        Assert.Contains("la plus récente en stash@{0}", Run("git stash list"));
        Assert.Contains("revenues dans vos fichiers, et le stash est supprimé", Run("git stash pop"));
        Assert.Contains("n'existe pas", Run("git stash drop"));
        shell.Run("git commit -am Suite");

        Assert.Contains("étiquette légère", Run("git tag v1.0"));
        Assert.Contains("existe déjà", Run("git tag v1.0"));
        Assert.Contains("étiquette annotée est créée", Run("git tag -a v1.1 -m Version"));
        Assert.Contains("Une étiquette annotée", Run("git show v1.1"));
        Assert.Contains("ce poste seulement", Run("git tag -d v1.0"));

        Assert.Contains("HEAD@{1}", Run("git reflog"));
        Assert.Contains("déjà publié", Run("git revert --no-edit HEAD"));
        Assert.Contains("défait un revert", Run("git revert --no-edit HEAD"));
        Assert.Contains("ne trouve pas", Run("git show nimporte"));
        Assert.Contains("Aucun rebase", Run("git rebase --continue"));
    }

    [Fact]
    public void GraphAndTrackedBranchDeletion_AreExplained()
    {
        var forge = new SMAGX.Forge.Forge("gitlab.example") { ServerMessages = false, Ssh = false };
        forge.Create("classe/agence");
        var ws = new Workstation("alice") { Interactive = false, Ask = (_, _) => "yes", FullName = "Alice Martin", Email = "alice@lycee.example" };
        ws.Network.Add(forge);
        ws.EnsureDirectory("/home/alice/agence");
        ws.Cwd = "/home/alice/agence";
        var shell = new Shell(ws);
        string Run(string line) => Explainer.Explain(ws, line, shell.Run(line), "fr-FR") ?? "";
        foreach (var line in new[]
                 {
                     "git config --global user.name \"Alice Martin\"", "git config --global user.email alice@lycee.example",
                     "git config --global init.defaultBranch main", "git init", "echo \"<h1>Agence</h1>\" > index.html",
                     "git add index.html", "git commit -m Accueil", "git remote add origin git@gitlab.example:classe/agence.git",
                     "git push -u origin main", "git switch -c revue", "echo revue > revue.html", "git add revue.html",
                     "git commit -m Revue", "git push -u origin revue", "git switch main"
                 })
            shell.Run(line);
        Assert.Equal("<h1>Agence</h1>\n", ws.ReadText("/home/alice/agence/index.html"));

        Assert.Contains("une colonne par branche", Run("git log --oneline --graph --all"));
        Assert.Contains("restent sur la forge", Run("git branch -d revue"));

        foreach (var line in new[] { "git switch -c essai", "echo un > essai.html", "git add essai.html", "git commit -m Essai",
                     "git push -u origin essai", "echo deux >> essai.html", "git commit -am Suite", "git switch main", "git merge essai" })
            shell.Run(line);
        Assert.Contains("pas à HEAD", Run("git branch -d essai"));
    }

    [Fact]
    public void EchoRedirection_ReportsBashErrors()
    {
        var ws = new Workstation("alice") { Interactive = false };
        var shell = new Shell(ws);
        var missing = shell.Run("echo a >");
        Assert.Equal(2, missing.ExitCode);
        Assert.Equal("bash: syntax error near unexpected token `newline'\n", missing.Err);
        var noFolder = shell.Run("echo a > dossier/a.txt");
        Assert.Equal(1, noFolder.ExitCode);
        Assert.Equal("bash: dossier/a.txt: No such file or directory\n", noFolder.Err);
        ws.EnsureDirectory(ws.Resolve("css"));
        var folder = shell.Run("echo a > css");
        Assert.Equal("bash: css: Is a directory\n", folder.Err);
    }
}
