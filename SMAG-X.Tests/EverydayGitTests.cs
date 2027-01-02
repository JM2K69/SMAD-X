using SMAGX.Explain;
using SMAGX.Git;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Suivi d'une branche, filtres de « git log », .gitignore, renommages et changements de branche pendant une opération : ce que
/// les scénarios rejoués sur le vrai Git (19 à 23) ne montrent pas — explications, complétion, motifs, et ce qui n'est pas simulé.
/// </summary>
public class EverydayGitTests
{
    private static (Workstation Ws, Shell Shell) Station()
    {
        var forge = new SMAGX.Forge.Forge("gitlab.example") { ServerMessages = false, Ssh = false };
        forge.Create("classe/projet");
        var ws = new Workstation("alice") { Interactive = false, Ask = (_, _) => "yes", FullName = "Alice Martin", Email = "alice@lycee.example" };
        ws.Network.Add(forge);
        ws.EnsureDirectory("/home/alice/projet");
        ws.Cwd = "/home/alice/projet";
        var shell = new Shell(ws);
        Do(shell, "git config --global user.name Alice", "git config --global user.email alice@lycee.example", "git init -b main",
            "git remote add origin git@gitlab.example:classe/projet.git", "echo un > a.txt", "git add a.txt", "git commit -m Un", "git push -u origin main");
        return (ws, shell);
    }

    private static void Do(Shell shell, params string[] lines)
    {
        foreach (var line in lines)
        {
            var result = shell.Run(line);
            Assert.True(result.ExitCode == 0, line + "\n" + result.Out + result.Err);
        }
    }

    /// <summary>La même explication dans les deux langues : le texte français attendu, et un texte anglais différent.</summary>
    private static void Explained(Workstation ws, Shell shell, string line, string expected)
    {
        var result = shell.Run(line);
        var french = Explainer.Explain(ws, line, result, "fr-FR") ?? "";
        var english = Explainer.Explain(ws, line, result, "en-US") ?? "";
        Assert.True(french.Contains(expected), $"{line}\n{result.Out}{result.Err}\n→ {french}");
        Assert.NotEqual("", english);
        Assert.NotEqual(french, english);
    }

    [Fact]
    public void Tracking_IsExplained()
    {
        var (ws, shell) = Station();
        Explained(ws, shell, "git branch essai", "posée sur le commit actuel");
        Explained(ws, shell, "git branch menu origin/main", "« menu » suit maintenant origin/main");
        Explained(ws, shell, "git branch --unset-upstream menu", "ne suit plus aucune branche");
        Explained(ws, shell, "git branch --unset-upstream menu", "ne suivait déjà aucune branche");
        Explained(ws, shell, "git branch -u main essai", "main, une branche de ce poste");
        Explained(ws, shell, "git branch -u origin/absente", "n'existe pas sur la forge");
        Explained(ws, shell, "git branch -u main", "se suivre elle-même");
        Explained(ws, shell, "git branch -t x HEAD~0", "On ne suit qu'une branche");
        Explained(ws, shell, "git branch -m essai brouillon", "change de nom, sur ce poste seulement");
        Explained(ws, shell, "git switch -c local origin/main", "« local » suit maintenant origin/main");
        Explained(ws, shell, "git push", "une branche d'un autre nom");
    }

    [Fact]
    public void RenamedBranch_KeepsItsUpstream_AndADeletedOneForgetsIt()
    {
        var (ws, shell) = Station();
        Do(shell, "git branch menu origin/main", "git branch -m menu carte");
        var config = ws.FindRepository(ws.Cwd)!.Config;
        Assert.False(config.ContainsKey("branch.menu.merge"));
        Assert.Equal("refs/heads/main", config["branch.carte.merge"]);
        Do(shell, "git branch -D carte");
        Assert.DoesNotContain(config.Keys, k => k.StartsWith("branch.carte."));
    }

    [Fact]
    public void RemoteCommands_FromABranchTrackingALocalOne_AreSaidNotSimulated()
    {
        var (_, shell) = Station();
        Do(shell, "git switch -c essai --track main");
        foreach (var line in new[] { "git push", "git pull", "git fetch" })
        {
            var result = shell.Run(line);
            Assert.Equal(1, result.ExitCode);
            Assert.StartsWith("SMAG-X : ", result.Err);
        }
    }

    [Fact]
    public void LogFilters_AreExplained()
    {
        var (ws, shell) = Station();
        Explained(ws, shell, "git log --author=alice -i", "ne montre que les commits choisis");
        Explained(ws, shell, "git log --grep absent", "Aucun commit ne correspond");
        Explained(ws, shell, "git log --grep [", "Avec -F");
        Explained(ws, shell, "git log --format=%h", "%h est l'identifiant court");
        Explained(ws, shell, "git log --pretty=nimporte", "Ce format n'existe pas");
        Explained(ws, shell, "git log --reverse", "du plus ancien au plus récent");
        Explained(ws, shell, "git log --oneline", "du plus récent au plus ancien");
    }

    [Theory]
    [InlineData("a+b", false, "a+b", true)]
    [InlineData("a+b", false, "aab", false)]
    [InlineData("a\\+b", false, "aab", true)]
    [InlineData("a+b", true, "aab", true)]
    [InlineData("menu\\|prix", false, "les prix", true)]
    [InlineData("menu|prix", true, "les prix", true)]
    [InlineData("menu|prix", false, "les prix", false)]
    [InlineData("^Ajoute", false, "Ajoute le menu", true)]
    [InlineData("menu$", false, "Ajoute le menu", true)]
    [InlineData("[[:digit:]]", false, "version 2", true)]
    [InlineData("[]x]", false, "a]b", true)]
    [InlineData("[^a-z]", false, "abc", false)]
    [InlineData("*", false, "a*b", true)]
    [InlineData("\\.", false, "abc", false)]
    [InlineData("\\<men", false, "le menu", true)]
    public void Grep_ReadsPosixPatterns(string pattern, bool extended, string text, bool found) =>
        Assert.Equal(found, LogFilter.Pattern(pattern, extended, literal: false, ignoreCase: false, out _)!.IsMatch(text));

    [Fact]
    public void APatternThatWouldBacktrackForever_Answers()
    {
        var pattern = LogFilter.Pattern("(a+)+$", extended: true, literal: false, ignoreCase: false, out _)!;
        Assert.DoesNotMatch(pattern, new string('a', 5000) + "b");
    }

    // Les cas de t3070-wildmatch.sh de Git (colonne « pathmatch »)
    [Theory]
    [InlineData("foo", "foo", true)]
    [InlineData("foo", "bar", false)]
    [InlineData("foo", "???", true)]
    [InlineData("foo", "??", false)]
    [InlineData("foo", "*f", false)]
    [InlineData("foobar", "*ob*a*r*", true)]
    [InlineData("aaaaaaabababab", "*ab", true)]
    [InlineData("foo*", "foo\\*", true)]
    [InlineData("foobar", "foo\\*bar", false)]
    [InlineData("ball", "*[al]?", true)]
    [InlineData("ten", "[ten]", false)]
    [InlineData("ten", "t[a-g]n", true)]
    [InlineData("ten", "t[!a-g]n", false)]
    [InlineData("ton", "t[^a-g]n", true)]
    [InlineData("a]b", "a[]]b", true)]
    [InlineData("a-b", "a[]-]b", true)]
    [InlineData("foo/baz/bar", "foo*bar", false)]
    [InlineData("foo/baz/bar", "foo**bar", false)]
    [InlineData("foo/baz/bar", "foo/**/bar", true)]
    [InlineData("foo/b/a/z/bar", "foo/**/**/bar", true)]
    [InlineData("foo/bar", "foo/**/bar", true)]
    [InlineData("foo/bar", "foo?bar", false)]
    [InlineData("foo/bar", "foo[/]bar", false)]
    [InlineData("foo", "**/foo", true)]
    [InlineData("bar/baz/foo", "**/foo", true)]
    [InlineData("bar/baz/foo", "*/foo", false)]
    [InlineData("foo/bar/baz", "**/bar*", false)]
    [InlineData("deep/foo/bar/baz", "**/bar/*", true)]
    [InlineData("deep/foo/bar", "**/bar/**", false)]
    [InlineData("t", "[[:upper:]]", false)]
    [InlineData("5", "[[:xdigit:]]", true)]
    [InlineData("é", "?", false)]
    [InlineData("foo", "[", false)]
    public void IgnorePatterns_MatchLikeWildmatch(string text, string pattern, bool matches) => Assert.Equal(matches, Wildcard.Matches(text, pattern));

    [Fact]
    public void AVeryStarredPattern_Answers() =>
        Assert.False(Wildcard.Matches(new string('a', 2000), string.Concat(Enumerable.Repeat("a*", 30)) + "b"));

    [Fact]
    public void CheckIgnore_IsExplained()
    {
        var (ws, shell) = Station();
        ws.WriteText("/home/alice/projet/.gitignore", "*.log\n!garde.log\na.txt\n");
        ws.WriteText("/home/alice/projet/b.log", "x");
        ws.WriteText("/home/alice/projet/garde.log", "x");
        Explained(ws, shell, "git check-ignore -v b.log", "la règle qui décide");
        Explained(ws, shell, "git check-ignore b.log", "ignorés par un .gitignore");
        Explained(ws, shell, "git check-ignore garde.log", "Aucune règle n'ignore");
        Explained(ws, shell, "git check-ignore a.txt", "déjà suivi");
    }

    [Fact]
    public void Restore_SaysWhatIsLost()
    {
        var (ws, shell) = Station();
        Do(shell, "echo deux >> a.txt", "git commit -am Deux", "echo trois >> a.txt", "git add a.txt");
        Explained(ws, shell, "git restore --staged --worktree a.txt", "même ajoutées, sont perdues");
        Explained(ws, shell, "git restore --source=HEAD~1 a.txt", "la version du commit indiqué");
        Explained(ws, shell, "git restore --source HEAD~1 --staged a.txt", "vos fichiers ne changent pas");
        Explained(ws, shell, "git restore a.txt", "la version de l'index");
    }

    [Fact]
    public void FirstCommit_IsNotSaidToBeSigned()
    {
        var ws = new Workstation("alice") { Interactive = false, FullName = "Alice Martin", Email = "alice@lycee.example" };
        ws.EnsureDirectory("/home/alice/x");
        ws.Cwd = "/home/alice/x";
        var shell = new Shell(ws);
        Do(shell, "git config --global user.name Alice", "git config --global user.email alice@lycee.example", "git init", "echo un > a.txt", "git add a.txt");
        var result = shell.Run("git commit -m Un");
        Assert.Contains("à votre nom", Explainer.Explain(ws, "git commit -m Un", result, "fr-FR"));
        Assert.DoesNotContain("signed", Explainer.Explain(ws, "git commit -m Un", result, "en-US"));
    }

    [Theory]
    [InlineData("git rm a.txt", "echo deux >> a.txt", "l'autre l'a supprimé. Il n'y a pas de marqueurs", "git diff")]
    [InlineData("git rm a.txt", "mv a.txt b.txt", "un côté a renommé le fichier", "git diff")]
    [InlineData("mv a.txt c.txt", "mv a.txt b.txt", "un nom différent au même fichier", null)]
    public void ConflictsWithoutMarkers_AreExplained(string theirs, string ours, string expected, string? unmerged)
    {
        var (ws, shell) = Station();
        Do(shell, "git switch -c autre", theirs, "git add -A", "git commit -m Autre", "git switch main", ours, "git add -A", "git commit -m Ici");
        Explained(ws, shell, "git merge autre", expected);
        if (unmerged is not null) Explained(ws, shell, unmerged, "n'a plus de version");
        Assert.StartsWith("SMAG-X : « git diff --stat", shell.Run("git diff --stat").Err);
        Explained(ws, shell, "git switch autre", "Une opération est en cours");
        Explained(ws, shell, "git merge autre", "encore en conflit");
        Do(shell, "git merge --abort", "git switch autre");
    }

    [Fact]
    public void Checkout_SaysItDroppedACherryPick()
    {
        var (ws, shell) = Station();
        Do(shell, "git switch -c autre", "echo deux > a.txt", "git commit -am Deux", "git switch main", "echo trois > a.txt", "git commit -am Trois");
        Assert.Equal(1, shell.Run("git cherry-pick autre").ExitCode);
        Do(shell, "git add a.txt");
        Explained(ws, shell, "git merge autre", "l'opération n'est pas terminée");
        Explained(ws, shell, "git checkout -b suite", "en abandonnant le cherry-pick");
        Assert.Null(ws.FindRepository(ws.Cwd)!.Sequencer);
    }

    [Fact]
    public void Rebase_SaysWhichCommitsWereDropped()
    {
        var (ws, shell) = Station();
        // Le même contenu final par deux chemins : les patchs diffèrent, mais rejouer le second ne change rien
        Do(shell, "git switch -c v1", "echo fin > a.txt", "git commit -am Fin", "git switch main", "echo milieu > a.txt", "git commit -am Milieu", "git rm a.txt",
            "git commit -m Retire", "echo fin > a.txt", "git add a.txt", "git commit -m Remet", "git switch v1");
        var line = "git rebase main";
        var result = shell.Run(line);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("patch contents already upstream", result.Err);
        Assert.Contains("« dropping »", Explainer.Explain(ws, line, result, "fr-FR"));
    }

    [Theory]
    [InlineData("git che", "git che")]
    [InlineData("git check-", "git check-ignore ")]
    [InlineData("git log --au", "git log --author ")]
    [InlineData("git branch --set", "git branch --set-upstream-to ")]
    [InlineData("git branch -u or", "git branch -u origin/main ")]
    [InlineData("git restore --w", "git restore --worktree ")]
    [InlineData("git switch --tr", "git switch --track ")]
    public void Completion_KnowsTheNewOptions(string typed, string completed)
    {
        var (ws, _) = Station();
        Assert.Equal(completed, Completer.Complete(ws, typed, typed.Length).Line);
    }

    [Fact]
    public void FileList_MarksAFolderAsIgnored_OnlyWhenARuleNamesIt()
    {
        var ws = new Workstation("alice");
        ws.EnsureDirectory("/home/alice/x");
        ws.Cwd = "/home/alice/x";
        Do(new Shell(ws), "git init");
        ws.WriteText("/home/alice/x/.gitignore", "build/\n*.log\nlogs/*\n!logs/garde.txt\n");
        foreach (var file in new[] { "build/a.txt", "sous/a.log", "logs/garde.txt" }) ws.WriteText("/home/alice/x/" + file, "x");
        var ignore = Ignore.Load(Status.WorkTree(ws, ws.FindRepository(ws.Cwd)!));
        Assert.True(ignore.IsIgnored("build", folder: true));
        Assert.True(ignore.IsIgnored("build/a.txt"));
        Assert.False(ignore.IsIgnored("sous", folder: true));
        Assert.True(ignore.IsIgnored("sous/a.log"));
        Assert.False(ignore.IsIgnored("logs", folder: true));
        Assert.False(ignore.IsIgnored("logs/garde.txt"));
        Assert.False(ignore.IsIgnored("build"));   // un fichier nommé « build » n'est pas visé par « build/ »
    }
}
