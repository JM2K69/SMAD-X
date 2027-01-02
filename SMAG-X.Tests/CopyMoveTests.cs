using SMAGX.Explain;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.Machine;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// cp et mv sur un poste qui a des dépôts (les messages eux-mêmes sont comparés à GNU coreutils dans
/// ShellFidelityTests), la complétion et l'explication qui les accompagnent, et « Nouveau fichier » dans le dossier
/// choisi du panneau Fichiers.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public class CopyMoveTests
{
    private static (Workstation Ws, Shell Shell) Station()
    {
        var ws = new Workstation("alice", "poste") { Interactive = false, Clock = () => new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.FromHours(1)) };
        ws.EnsureDirectory(ws.Home + "/projet");
        ws.Cwd = ws.Home + "/projet";
        return (ws, new Shell(ws));
    }

    private static void Run(Shell shell, string line) => Assert.Equal(0, shell.Run(line).ExitCode);

    [Fact]
    public void MovingAFolder_MovesItsRepository_AndTheCurrentFolderFollows()
    {
        var (ws, shell) = Station();
        Run(shell, "git config --global user.name \"Alice Martin\"");
        Run(shell, "git config --global user.email alice@lycee.example");
        Run(shell, "mkdir site");
        Run(shell, "cd site");
        Run(shell, "git init -b main");
        ws.WriteText(ws.Cwd + "/index.html", "<h1>Site</h1>\n");
        Run(shell, "git add index.html");
        Run(shell, "git commit -m \"Accueil\"");
        Run(shell, "cd ..");

        // Une copie de dossier emporte son dépôt, indépendant de l'original
        Run(shell, "cp -r site copie");
        Assert.True(ws.Repositories.ContainsKey(ws.Home + "/projet/copie"));
        Run(shell, "cd copie");
        Assert.Contains("Accueil", shell.Run("git log --oneline").Out);
        Run(shell, "cd ..");

        // Déplacé alors qu'on est dedans : le dépôt et le dossier courant suivent
        Run(shell, "cd site");
        Run(shell, "mv ../site ../portfolio");
        Assert.Equal(ws.Home + "/projet/portfolio", ws.Cwd);
        Assert.False(ws.Repositories.ContainsKey(ws.Home + "/projet/site"));
        Assert.Contains("nothing to commit, working tree clean", shell.Run("git status").Out);

        // Un fichier suivi renommé : supprimé + non suivi, puis « renamed » une fois ajouté
        Run(shell, "mv index.html accueil.html");
        var status = shell.Run("git status -s").Out;
        Assert.Contains("D\u001b[m index.html", status);
        Assert.Contains("?? accueil.html".Replace("??", "\u001b[31m??\u001b[m"), status);
        Run(shell, "git add -A");
        Assert.Contains("renamed:    index.html -> accueil.html", shell.Run("git status").Out);
        Assert.Contains(" rename index.html => accueil.html (100%)", shell.Run("git commit -m \"Renommage\"").Out);
    }

    [Fact]
    public void Renames_ArePrintedLikeGit()
    {
        Assert.Equal("{a => b}/f.txt", SMAGX.Git.Renames.Pretty("a/f.txt", "b/f.txt"));
        Assert.Equal("src/{app.js => main.js}", SMAGX.Git.Renames.Pretty("src/app.js", "src/main.js"));
        Assert.Equal("style.css => css/style.css", SMAGX.Git.Renames.Pretty("style.css", "css/style.css"));
        Assert.Equal("notes.txt => idees.txt", SMAGX.Git.Renames.Pretty("notes.txt", "idees.txt"));
    }

    [Fact]
    public void Completion_AndExplanation_KnowCpAndMv()
    {
        var (ws, shell) = Station();
        ws.WriteText(ws.Cwd + "/notes.txt", "x\n");
        Assert.Contains("cp", Completer.Complete(ws, "c", 1).Candidates);
        Assert.Equal("mv notes.txt ", Completer.Complete(ws, "mv no", 5).Line);

        Run(shell, "git init -b main");
        var moved = shell.Run("mv notes.txt idees.txt");
        Assert.Contains("renommage", Explainer.Explain(ws, "mv notes.txt idees.txt", moved, "fr-FR"));
        var refused = shell.Run("cp . ailleurs");
        Assert.Contains("-r", Explainer.Explain(ws, "cp . ailleurs", refused, "fr-FR"));
    }

    private sealed class NoDialogs : IDialogs
    {
        public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) => Task.FromResult<SmagxSettings?>(null);
        public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
        public Task CollaborateAsync(MainWindowViewModel vm) => Task.CompletedTask;
        public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
        public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
        public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(null);
        public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(null);
        public Task ShowProjectAsync(ForgeProjectViewModel project) => Task.CompletedTask;
    }

    [Fact]
    public void NewFile_GoesIntoTheChosenFolder()
    {
        SmagxText.Instance.SetLanguage("fr-FR");
        var station = new StationViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" },
            [new SMAGX.Forge.Forge("gitlab.example")], new NoDialogs());
        var ws = station.Workstation;
        ws.EnsureDirectory(ws.Cwd + "/css");
        station.Refresh();
        Assert.Equal("nom-du-fichier.txt", station.NewFilePlaceholder);

        station.SelectedEntry = station.Entries.Single(e => e.Path == "css");
        Assert.Equal("css/nom-du-fichier.txt", station.NewFilePlaceholder);
        station.NewFileName = "style.css";
        station.NewFileCommand.Execute(null);
        Assert.True(ws.FileExists(ws.Cwd + "/css/style.css"));
        Assert.Equal("css/style.css", station.SelectedFile);

        // Le fichier choisi donne son dossier ; sans choix, la racine ; un chemin crée les dossiers qui manquent
        Assert.Equal("css", station.NewFileFolder);
        station.NewFileName = "img/logo.svg";
        station.NewFileCommand.Execute(null);
        Assert.True(ws.FileExists(ws.Cwd + "/css/img/logo.svg"));
        station.SelectedEntry = null;
        station.NewFileName = "index.html";
        station.NewFileCommand.Execute(null);
        Assert.True(ws.FileExists(ws.Cwd + "/index.html"));
    }
}
