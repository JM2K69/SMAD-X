using System.Net;
using SMAGX.Forge;
using SMAGX.Git;
using SMAGX.Labs;
using SMAGX.Machine;

namespace SMAGX.Tests;

/// <summary>
/// Le travail en commun sur la forge simulée : issues, pull requests avec relecture, branches protégées. Sur place, par
/// le réseau, et dans une copie rendue.
/// </summary>
public class CollaborationTests
{
    private const string Project = "classe/site";
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 8, 0, 0, TimeSpan.FromHours(1));

    private sealed class Bench
    {
        public SMAGX.Forge.Forge Forge { get; }
        public Workstation Ws { get; }
        private readonly Shell _shell;

        /// <summary>Un projet avec main (index.html) et la branche contact (contact.html), clonés par alice.</summary>
        public Bench(ForgeKind kind = ForgeKind.GitHub, IForge? through = null, SMAGX.Forge.Forge? forge = null)
        {
            Forge = forge ?? new SMAGX.Forge.Forge(kind == ForgeKind.GitHub ? "github.example" : "gitlab.example", kind);
            Forge.Create(Project);
            var minute = 0;
            Ws = new Workstation("alice") { Interactive = false, Ask = (_, _) => "yes", Clock = () => Start.AddMinutes(minute++) };
            Ws.Network.Add(through ?? Forge);
            _shell = new Shell(Ws);
            Run("git config --global user.name \"Alice Martin\"");
            Run("git config --global user.email alice@lycee.example");
            Run("ssh-keygen -q -N \"\" -f /home/alice/.ssh/id_ed25519");
            Assert.Null(Forge.AddKey("alice", "", Ws.ReadText("/home/alice/.ssh/id_ed25519.pub")));
            Run($"git clone git@{Forge.Host}:{Project}.git projet");
            Run("cd projet");
            Commit("main", "index.html", "<h1>Site</h1>\n", "Accueil");
            Run("git switch -c contact");
            Commit("contact", "contact.html", "<p>Contact</p>\n", "Page contact");
        }

        public string Run(string command, int code = 0)
        {
            var result = _shell.Run(command);
            Assert.True(result.ExitCode == code, $"$ {command}\n{result.Display}");
            return result.Out + result.Err;
        }

        public void Commit(string branch, string file, string text, string message)
        {
            Ws.WriteText(Ws.Resolve(file), text);
            Run("git add .");
            Run($"git commit -m \"{message}\"");
            Run($"git push -u origin {branch}");
        }

        public ForgeOutcome Act(ForgeActionKind kind, Action<ForgeAction>? set = null, string account = "alice")
        {
            var action = new ForgeAction { Kind = kind, Account = account, Name = "Alice Martin", Email = "alice@lycee.example" };
            set?.Invoke(action);
            return Forge.Act(Project, action);
        }

        public int Open(string title = "Ajouter la page contact", string body = "", string source = "contact") =>
            Act(ForgeActionKind.OpenPullRequest, a => (a.Title, a.Body, a.Source, a.Target) = (title, body, source, "main")) is { Ok: true } o ? o.Number : throw new Xunit.Sdk.XunitException("pull request refusée");

        public ForgeCollaboration Work => Forge.Collaboration(Project)!;
        public Repository Repo => Forge.Open(Project)!;
        public Commit Tip(string branch = "main") => Repo.GetCommit(PullRequests.Tip(Repo, branch)!.Value);
    }

    [Fact]
    public void MergingAPullRequest_WritesGitHubsMergeCommit_AndClosesTheLinkedIssue()
    {
        var b = new Bench();
        Assert.Equal(1, b.Act(ForgeActionKind.OpenIssue, a => a.Title = "Il manque une page contact").Number);
        Assert.Equal(1, b.Act(ForgeActionKind.OpenIssue, a => a.Title = "Autre").Number - 1);
        // GitHub numérote ensemble issues et pull requests
        var number = b.Open(body: "Closes #1");
        Assert.Equal(3, number);

        Assert.True(b.Act(ForgeActionKind.Merge, a => a.Number = number).Ok);
        var merge = b.Tip();
        Assert.Equal(2, merge.Parents.Count);
        Assert.Equal("Merge pull request #3 from classe/contact\n\nAjouter la page contact\n", merge.Message);
        Assert.Equal(("Alice Martin", "GitHub"), (merge.Author.Name, merge.Committer.Name));
        Assert.Contains("contact.html", b.Repo.Files(PullRequests.Tip(b.Repo, "main")).Keys);
        Assert.True(b.Work.Issue(1) is { Closed: true, ClosedBy: 3 });
        Assert.False(b.Work.Issue(2)!.Closed);

        // Le dépôt local récupère la fusion en avance rapide
        b.Run("git switch main");
        Assert.Contains("Fast-forward", b.Run("git pull"));
        Assert.Equal("not-open", b.Act(ForgeActionKind.Merge, a => a.Number = number).Error);
    }

    [Theory]
    [InlineData(MergeMethod.Squash, 1, "Ajouter la page contact (#1)")]
    [InlineData(MergeMethod.Rebase, 2, "Style du contact")]
    public void SquashAndRebase_KeepAStraightHistory(MergeMethod method, int added, string subject)
    {
        var b = new Bench();
        b.Commit("contact", "style.css", "p {}\n", "Style du contact");
        b.Run("git switch main");
        b.Commit("main", "readme.md", "# Site\n", "Lisez-moi");
        var before = b.Repo.Ancestors([PullRequests.Tip(b.Repo, "main")!.Value]).Count;

        var number = b.Open();
        Assert.True(b.Act(ForgeActionKind.Merge, a => (a.Number, a.Method) = (number, method)).Ok);
        Assert.Equal(subject, b.Tip().Subject);
        Assert.Single(b.Tip().Parents);
        Assert.Equal(before + added, b.Repo.Ancestors([PullRequests.Tip(b.Repo, "main")!.Value]).Count);
        Assert.Equal(4, b.Repo.Files(PullRequests.Tip(b.Repo, "main")).Count);
        Assert.Equal(PullRequestState.Merged, b.Work.PullRequest(number)!.State);
    }

    [Fact]
    public void AConflict_BlocksTheMerge_UntilTheBranchIsUpdated()
    {
        var b = new Bench();
        b.Commit("contact", "index.html", "<h1>Site et contact</h1>\n", "Titre");
        b.Run("git switch main");
        b.Commit("main", "index.html", "<h1>Le site</h1>\n", "Autre titre");
        var number = b.Open();
        Assert.Equal(MergeReadiness.Conflict, PullRequests.Readiness(b.Repo, b.Work, b.Work.PullRequest(number)!));
        Assert.Equal("conflict", b.Act(ForgeActionKind.Merge, a => a.Number = number).Error);

        b.Run("git switch contact");
        b.Run("git merge main", 1);
        b.Commit("contact", "index.html", "<h1>Le site et contact</h1>\n", "Conflit réglé");
        Assert.True(b.Act(ForgeActionKind.Merge, a => a.Number = number).Ok);
    }

    [Fact]
    public void AProtectedBranch_RefusesThePush_AndAsksForAnApproval()
    {
        var b = new Bench();
        Assert.True(b.Act(ForgeActionKind.Protect, a => (a.Value, a.Approvals) = ("main", 1)).Ok);
        b.Run("git switch main");
        b.Ws.WriteText(b.Ws.Resolve("index.html"), "<h1>Direct</h1>\n");
        b.Run("git commit -am \"En direct\"");
        var refused = b.Run("git push", 1);
        Assert.Contains("remote: error: GH006: Protected branch update failed for refs/heads/main.", refused);
        Assert.Contains("remote: - Changes must be made through a pull request.", refused);
        Assert.Contains(" ! [remote rejected] main -> main (protected branch hook declined)", refused);
        Assert.Contains("error: failed to push some refs to 'github.example:classe/site.git'", refused);
        Assert.DoesNotContain("hint:", refused);
        // La forge tient elle-même la règle, quel que soit le client
        Assert.Equal(["refs/heads/main"], b.Forge.Push(Project, b.Ws.Repositories["/home/alice/projet"].Objects,
            [new RefUpdate("refs/heads/main", PullRequests.Tip(b.Repo, "main"), b.Ws.Repositories["/home/alice/projet"].Head)]));
        b.Run("git reset --hard HEAD~1");
        Assert.Contains("Cannot delete this protected branch", b.Run("git switch contact") + ProtectAndDelete(b));

        var number = b.Open();
        Assert.Equal("needs-approval", b.Act(ForgeActionKind.Merge, a => a.Number = number).Error);
        Assert.Equal("own", b.Act(ForgeActionKind.Review, a => (a.Number, a.Verdict) = (number, ReviewVerdict.Approve)).Error);
        Assert.Equal("body", b.Act(ForgeActionKind.Review, a => (a.Number, a.Verdict) = (number, ReviewVerdict.RequestChanges), "camille").Error);
        Assert.True(b.Act(ForgeActionKind.Review, a => (a.Number, a.Verdict, a.Body) = (number, ReviewVerdict.RequestChanges, "Un titre ?"), "camille").Ok);
        Assert.Equal("changes-requested", b.Act(ForgeActionKind.Merge, a => a.Number = number).Error);
        // Le dernier avis du même relecteur remplace le précédent
        Assert.True(b.Act(ForgeActionKind.Review, a => (a.Number, a.Verdict) = (number, ReviewVerdict.Approve), "camille").Ok);
        Assert.True(b.Act(ForgeActionKind.Merge, a => a.Number = number).Ok);
    }

    private static string ProtectAndDelete(Bench b)
    {
        Assert.True(b.Act(ForgeActionKind.Protect, a => a.Value = "contact").Ok);
        var text = b.Run("git push origin --delete contact", 1);
        Assert.Contains(" ! [remote rejected] contact (protected branch hook declined)", text);
        Assert.True(b.Act(ForgeActionKind.Unprotect, a => a.Value = "contact").Ok);
        return text;
    }

    [Fact]
    public void GitLab_SpeaksOfMergeRequests_NumberedApart()
    {
        var b = new Bench(ForgeKind.GitLab);
        b.Act(ForgeActionKind.OpenIssue, a => a.Title = "Contact");
        var number = b.Open(body: "Fixes #1");
        Assert.Equal(1, number);
        Assert.True(b.Act(ForgeActionKind.Merge, a => a.Number = 1).Ok);
        Assert.Equal("Merge branch 'contact' into 'main'\n\nAjouter la page contact\n\nSee merge request classe/site!1\n", b.Tip().Message);
        Assert.Equal("Alice Martin", b.Tip().Committer.Name);
        Assert.True(b.Work.Issue(1)!.Closed);

        b.Act(ForgeActionKind.Protect, a => a.Value = "main");
        b.Run("git switch main");
        b.Run("git pull");
        b.Ws.WriteText(b.Ws.Resolve("index.html"), "x\n");
        b.Run("git commit -am \"Direct\"");
        var refused = b.Run("git push", 1);
        Assert.Contains("remote: GitLab: You are not allowed to push code to protected branches on this project.", refused);
        Assert.Contains("(pre-receive hook declined)", refused);
    }

    [Fact]
    public void WorkDoneInTheTerminal_SettlesThePullRequestAndTheIssue()
    {
        var b = new Bench();
        b.Act(ForgeActionKind.OpenIssue, a => a.Title = "Contact");
        var number = b.Open();
        b.Run("git switch main");
        b.Run("git merge --no-ff -m \"Contact, fixes #1\" contact");
        b.Run("git push");
        Assert.Equal(PullRequestState.Merged, b.Work.PullRequest(number)!.State);
        Assert.True(b.Work.Issue(1) is { Closed: true, ClosedBy: null });

        // Une branche supprimée ferme sa pull request
        b.Run("git switch -c essai");
        b.Commit("essai", "essai.txt", "x\n", "Essai");
        var other = b.Open("Essai", source: "essai");
        b.Run("git push origin --delete essai");
        Assert.Equal(PullRequestState.Closed, b.Work.PullRequest(other)!.State);
    }

    [Fact]
    public void RefusedActions_ChangeNothing()
    {
        var b = new Bench();
        Assert.Equal("title", b.Act(ForgeActionKind.OpenIssue, a => a.Title = "  ").Error);
        Assert.Equal("too-long", b.Act(ForgeActionKind.OpenIssue, a => a.Title = new string('a', 257)).Error);
        Assert.Equal("account", b.Act(ForgeActionKind.OpenIssue, a => a.Title = "x", account: "").Error);
        Assert.Equal("same-branch", b.Act(ForgeActionKind.OpenPullRequest, a => (a.Title, a.Source, a.Target) = ("x", "main", "main")).Error);
        Assert.Equal("missing-branch", b.Act(ForgeActionKind.OpenPullRequest, a => (a.Title, a.Source, a.Target) = ("x", "absente", "main")).Error);
        Assert.Equal("no-commits", b.Act(ForgeActionKind.OpenPullRequest, a => (a.Title, a.Source, a.Target) = ("x", "main", "contact")).Error);
        Assert.Equal("protected", b.Act(ForgeActionKind.DeleteBranch, a => a.Value = "main").Error);
        Assert.Equal("missing-branch", b.Act(ForgeActionKind.Protect, a => a.Value = "a..b").Error);
        Assert.Equal("missing", b.Forge.Act("classe/absent", new ForgeAction { Account = "alice", Title = "x" }).Error);
        Assert.True(b.Work.IsEmpty);

        b.Act(ForgeActionKind.CreateLabel, a => a.Value = "bug");
        Assert.Equal("exists", b.Act(ForgeActionKind.CreateLabel, a => a.Value = "Bug").Error);
        b.Act(ForgeActionKind.OpenIssue, a => a.Title = "x");
        Assert.Equal("name", b.Act(ForgeActionKind.SetLabels, a => (a.Number, a.Values) = (1, ["absente"])).Error);
        Assert.Equal("name", b.Act(ForgeActionKind.SetMilestone, a => (a.Number, a.Value) = (1, "absent")).Error);
        Assert.Equal("exists", (b.Open(), b.Act(ForgeActionKind.OpenPullRequest, a => (a.Title, a.Source, a.Target) = ("y", "contact", "main"))).Item2.Error);
        Assert.Equal("in-use", b.Act(ForgeActionKind.DeleteBranch, a => a.Value = "contact").Error);
    }

    [Theory]
    [InlineData("Closes #3", "3")]
    [InlineData("fixes #4, resolved: #5 et CLOSE #4", "4,5")]
    [InlineData("Voir #3, closes 4, prefixes #6", "")]
    public void ClosingWords(string text, string expected) => Assert.Equal(expected, string.Join(",", PullRequests.Closes(text)));

    [Fact]
    public void TheNetworkAndTheCopy_CarryTheWork()
    {
        var forge = new SMAGX.Forge.Forge("github.example", ForgeKind.GitHub);
        using var server = new ForgeServer([forge], "2468");
        server.Start(0, IPAddress.Loopback);
        var remote = RemoteForge.Connect("127.0.0.1", server.Port, "2468").Single();
        var b = new Bench(through: remote, forge: forge);

        ForgeOutcome Act(ForgeActionKind kind, Action<ForgeAction> set)
        {
            var action = new ForgeAction { Kind = kind, Account = "bob", Name = "Bob Durand", At = Start };
            set(action);
            return remote.Act(Project, action);
        }
        Assert.Equal(1, Act(ForgeActionKind.OpenIssue, a => (a.Title, a.Body) = ("Contact", "Il manque.")).Number);
        // La date vient de la forge, jamais du poste qui demande
        Assert.True(remote.Collaboration(Project)!.Issue(1)!.CreatedAt > Start.AddDays(1));
        var number = b.Open(body: "Closes #1");
        Assert.True(Act(ForgeActionKind.Review, a => (a.Number, a.Verdict) = (number, ReviewVerdict.Approve)).Ok);
        Assert.Equal("missing", Act(ForgeActionKind.Merge, a => a.Number = 99).Error);
        Assert.True(Act(ForgeActionKind.Merge, a => a.Number = number).Ok);
        Assert.True(Act(ForgeActionKind.Protect, a => a.Value = "main").Ok);
        b.Run("git switch main");
        b.Run("git pull");
        b.Ws.WriteText(b.Ws.Resolve("index.html"), "x\n");
        b.Run("git commit -am \"Direct\"");
        Assert.Contains("GH006", b.Run("git push", 1));

        // La copie : relue, elle rend le même travail au correcteur et à la forge reprise
        var stations = new Dictionary<string, Workstation> { ["moi"] = b.Ws };
        var json = SmagxLabService.SerializeSubmission(new SmagxSubmission { LabId = "x", Lab = new SmagxLab { Id = "x", Roles = [new SmagxRole { Id = "moi" }] }, Work = SmagxWork.Capture(stations, [remote]) });
        var work = SmagxLabService.ParseSubmission(json).Work;
        var seen = work.Restore().Forges.Single().Collaboration(Project)!;
        Assert.Equal("Bob Durand", b.Tip().Author.Name);
        Assert.True(seen.Issue(1) is { Closed: true } && seen.PullRequest(number) is { State: PullRequestState.Merged, Approvals: 1 } && seen.Protection("main") is not null);
        var resumed = new SMAGX.Forge.Forge("github.example", ForgeKind.GitHub);
        resumed.Load(work.Forges.Single(), []);
        Assert.Equal(PullRequestState.Merged, resumed.Collaboration(Project)!.PullRequest(number)!.State);

        // Une copie retouchée à la main est refusée, elle ne fait pas échouer l'affichage
        work.Forges.Single().Collaborations![Project].Issues[0].Title = null!;
        Assert.Throws<InvalidDataException>(() => work.Restore().Forges.Single().Collaboration(Project));
    }

    [Fact]
    public void SetupAndChecks_FollowTheForge()
    {
        var lab = new SmagxLab
        {
            Id = "essai", Roles = [new SmagxRole { Id = "moi" }],
            Setup = """
                forge github.example:classe/site
                @formateur
                $ git config --global user.name "Formateur"
                $ git config --global user.email f@lycee.example
                $ git clone git@github.example:classe/site.git projet
                $ cd projet
                write index.html <h1>Site</h1>\n
                $ git add .
                $ git commit -m "Accueil"
                $ git push -u origin main
                label github.example:classe/site bug
                milestone github.example:classe/site v1.0
                @camille
                $ git config --global user.name "Camille Roux"
                $ git config --global user.email c@lycee.example
                $ git clone git@github.example:classe/site.git projet
                $ cd projet
                $ git switch -c horaires
                write horaires.html <p>9 h</p>\n
                $ git add .
                $ git commit -m "Horaires"
                $ git push -u origin horaires
                issue github.example:classe/site Le titre manque\nSur l'accueil.
                pull github.example:classe/site horaires main Ajouter les horaires\nCloses #1
                protect github.example:classe/site main 1
                """
        };
        Assert.Equal(2, lab.RequiredFormatVersion);
        Assert.Equal(1, SmagxBuiltInLabs.All()[0].RequiredFormatVersion);
        var forges = new List<SMAGX.Forge.Forge> { new("gitlab.example"), new("github.example", ForgeKind.GitHub) };
        var stations = lab.Roles.ToDictionary(r => r.Id, r => SmagxLabSetup.NewStation(r, forges, "Alice Martin", "alice@lycee.example", "alice"));
        Assert.Empty(SmagxLabSetup.Apply(lab, stations, forges, Start));

        string Feedback(SmagxCheck check)
        {
            (check.Host, check.Project) = ("github.example", Project);
            lab.Objectives = [new SmagxObjective { Id = "o", Check = check }];
            var result = SmagxLabGrader.Grade(lab, stations, forges, null, "fr-FR").Objectives.Single();
            return result.Passed == true ? "ok" : result.Feedback;
        }
        void Act(ForgeAction action)
        {
            action.Account = "alice";
            Assert.True(forges[1].Act(Project, action).Ok);
        }

        SmagxCheck Issue() => new() { Type = SmagxCheckType.ForgeIssue, Role = "moi", Text = "titre", State = SmagxForgeState.Closed, Branch = "horaires", Label = "bug", Milestone = "v1.0", Assignee = "{login}" };
        SmagxCheck Review() => new() { Type = SmagxCheckType.ForgeReview, Role = "moi", Branch = "horaires", State = SmagxForgeState.Approved };
        Assert.Equal("L'issue est encore ouverte.", Feedback(Issue()));
        Assert.Contains("n'a pas été relue", Feedback(Review()));
        Assert.Equal("La pull request n'est pas encore fusionnée.", Feedback(new() { Type = SmagxCheckType.ForgePullRequest, Branch = "horaires", State = SmagxForgeState.Merged }));
        Assert.Contains("Pas de pull request", Feedback(new() { Type = SmagxCheckType.ForgePullRequest, Role = "moi", Branch = "horaires" }));
        Assert.Contains("demande 1 approbation", Feedback(new() { Type = SmagxCheckType.ForgeProtected, Branch = "main", Count = 2 }));
        Assert.Equal("ok", Feedback(new() { Type = SmagxCheckType.ForgeProtected, Branch = "main", Count = 1 }));

        Act(new() { Kind = ForgeActionKind.Review, Number = 2, Verdict = ReviewVerdict.Approve });
        Assert.Equal("ok", Feedback(Review()));
        Act(new() { Kind = ForgeActionKind.Merge, Number = 2 });
        Assert.Contains("étiquette « bug »", Feedback(Issue()));
        Act(new() { Kind = ForgeActionKind.SetLabels, Number = 1, Values = ["bug"] });
        Assert.Contains("jalon « v1.0 »", Feedback(Issue()));
        Act(new() { Kind = ForgeActionKind.SetMilestone, Number = 1, Value = "v1.0" });
        Assert.Contains("assignée à alice", Feedback(Issue()));
        Act(new() { Kind = ForgeActionKind.SetAssignees, Number = 1, Values = ["alice"] });
        Assert.Equal("ok", Feedback(Issue()));
    }
}
