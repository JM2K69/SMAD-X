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
}
