using SMAGX.Forge;
using SMAGX.Machine;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// « Voir le dépôt… » : le dépôt distant tel qu'il est sur la forge. Vide avant le premier push ; ensuite son graphe,
/// ses branches et les fichiers de la branche choisie, relus après chaque envoi ; un projet absent est dit.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public class ForgeProjectViewTests
{
    public ForgeProjectViewTests() => SmagxText.Instance.SetLanguage("fr-FR");

    [Fact]
    public async Task RemoteRepository_ShowsWhatWasPushed_AndFollowsTheNextPushes()
    {
        var forge = new SMAGX.Forge.Forge("gitlab.example") { Ssh = false };
        forge.Create("classe/carnet");
        var minute = 0;
        var ws = new Workstation("alice", "poste") { Interactive = false, Ask = (_, _) => "yes", Clock = () => new DateTimeOffset(2026, 11, 30, 9, minute++, 0, TimeSpan.FromHours(1)) };
        ws.Network.Add(forge);
        ws.EnsureDirectory(ws.Home + "/projet");
        ws.Cwd = ws.Home + "/projet";
        var shell = new Shell(ws);
        void Run(string line) => Assert.Equal(0, shell.Run(line).ExitCode);

        var view = new ForgeProjectViewModel(() => forge, forge.Host, forge.Kind, "classe/carnet");
        await view.RefreshAsync();
        Assert.Null(view.Graph);
        Assert.Contains("Dépôt vide", view.Message);
        Assert.Empty(view.Branches);

        Run("git config --global user.name \"Alice Martin\"");
        Run("git config --global user.email alice@lycee.example");
        Run("git init -b main");
        ws.WriteText(ws.Cwd + "/index.html", "<h1>Carnet</h1>\n");
        ws.WriteText(ws.Cwd + "/recettes/tarte.txt", "pommes\n");
        Run("git add .");
        Run("git commit -m \"Sommaire\"");
        Run("git remote add origin git@gitlab.example:classe/carnet.git");
        Run("git push -u origin main");

        await view.RefreshAsync();
        Assert.False(view.HasMessage);
        Assert.Equal(["main"], view.Branches);
        Assert.Equal("main", view.SelectedBranch);
        Assert.Single(view.Graph!.Rows);
        Assert.Equal(["recettes", "recettes/tarte.txt", "index.html"], view.Entries.Select(e => e.Path));
        Assert.Contains("Sommaire · Alice Martin", view.LastCommit);
        view.SelectedEntry = view.Entries.Single(e => e.Path == "recettes/tarte.txt");
        Assert.Equal("pommes\n", view.FileText);

        // Un commit local ne change rien sur la forge ; son envoi, si, et le fichier ouvert reste ouvert
        ws.WriteText(ws.Cwd + "/recettes/tarte.txt", "pommes\ncannelle\n");
        Run("git commit -am \"Cannelle\"");
        await view.RefreshAsync();
        Assert.Single(view.Graph!.Rows);
        Run("git push");
        await view.RefreshAsync();
        Assert.Equal(2, view.Graph!.Rows.Count);
        Assert.Equal("recettes/tarte.txt", view.SelectedEntry?.Path);
        Assert.Equal("pommes\ncannelle\n", view.FileText);

        // Une autre branche envoyée : elle rejoint la liste, et ses fichiers se lisent
        Run("git switch -c desserts");
        ws.WriteText(ws.Cwd + "/desserts.html", "<h2>Desserts</h2>\n");
        Run("git add desserts.html");
        Run("git commit -m \"Desserts\"");
        Run("git push -u origin desserts");
        await view.RefreshAsync();
        Assert.Equal(["desserts", "main"], view.Branches);
        Assert.Equal("main", view.SelectedBranch);
        Assert.DoesNotContain(view.Entries, e => e.Path == "desserts.html");
        view.SelectedBranch = "desserts";
        Assert.Contains(view.Entries, e => e.Path == "desserts.html");
        Assert.Equal("2 branches · 3 commits", view.Summary);
    }

    [Fact]
    public async Task MissingProject_IsSaid()
    {
        var forge = new SMAGX.Forge.Forge("gitlab.example");
        var view = new ForgeProjectViewModel(() => forge, forge.Host, forge.Kind, "classe/absent");
        await view.RefreshAsync();
        Assert.Null(view.Graph);
        Assert.Contains("n'existe pas", view.Message);
    }
}
