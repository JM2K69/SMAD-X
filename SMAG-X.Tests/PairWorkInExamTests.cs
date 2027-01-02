using System.Net;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// Un examen joué seul n'ouvre pas le travail à deux : la forge d'un camarade donnerait son travail. Un examen joué sur deux
/// SMAG-X le garde, et sa copie note chaque serveur démarré ou rejoint. Les serveurs écoutent sur la boucle locale seule.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public sealed class PairWorkInExamTests
{
    private const string Fr = "fr-FR";

    public PairWorkInExamTests() => SmagxText.Instance.SetLanguage(Fr);

    private sealed class Dialogs : IDialogs
    {
        public int Opened { get; private set; }
        public Task CollaborateAsync(MainWindowViewModel vm) { Opened++; return Task.CompletedTask; }
        public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) => Task.FromResult<SmagxSettings?>(null);
        public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
        public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
        public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
        public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(null);
        public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(null);
        public Task ShowProjectAsync(ForgeProjectViewModel project) => Task.CompletedTask;
    }

    private static (MainWindowViewModel Vm, Dialogs Dialogs) Open()
    {
        var dialogs = new Dialogs();
        return (new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, dialogs) { ServerBind = IPAddress.Loopback }, dialogs);
    }

    private static SmagxLab Exam(bool pair)
    {
        var lab = SmagxBuiltInLabs.All().First(l => l.IsPair == pair);
        lab.Exam = true;
        return SmagxLabService.Parse(SmagxLabService.Serialize(lab));
    }

    /// <summary>La forge d'un camarade, servie sur la boucle locale.</summary>
    private static ForgeServer Classmate()
    {
        var server = new ForgeServer([new SMAGX.Forge.Forge("gitlab.example"), new SMAGX.Forge.Forge("github.example", ForgeKind.GitHub)], "123456");
        server.Start(0, IPAddress.Loopback);
        return server;
    }

    private static Task Join(MainWindowViewModel vm, ForgeServer server)
    {
        vm.JoinAddress = $"127.0.0.1:{server.Port}";
        vm.JoinCode = server.Code;
        return vm.JoinCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task AnExamPlayedHere_ClosesPairWork()
    {
        var (vm, dialogs) = Open();
        using var _ = vm;
        using var classmate = Classmate();
        // Connecté avant l'examen : la connexion est coupée au départ
        await Join(vm, classmate);
        Assert.True(vm.Joined);

        await vm.StartScenarioAsync(Exam(pair: false), ScenarioMode.Here);
        Assert.True(vm.PairWorkClosed);
        Assert.False(vm.Joined);
        Assert.False(vm.CanServe);
        Assert.False(vm.CanJoin);

        await vm.CollaborateCommand.ExecuteAsync(null);
        vm.StartServerCommand.Execute(null);
        await Join(vm, classmate);

        Assert.Equal(0, dialogs.Opened);
        Assert.False(vm.Serving);
        Assert.False(vm.Joined);
        Assert.False(vm.HasNetworkStatus);
        Assert.Same(vm.Forges, vm.ActiveForges);
        Assert.Null(vm.Scenario!.Trail!.Snapshot("Alice Martin", DateTime.Now).Connections);
    }

    /// <summary>La connexion demandée juste avant l'examen aboutit pendant qu'il s'ouvre : elle est refusée.</summary>
    [Fact]
    public void AConnectionUnderWay_IsDroppedWhenTheExamOpens() => UiThread.Run(async () =>
    {
        var (vm, _) = Open();
        using var __ = vm;
        using var classmate = Classmate();
        var joining = Join(vm, classmate);
        await vm.StartScenarioAsync(Exam(pair: false), ScenarioMode.Here);
        await joining;
        Assert.False(vm.Joined);
        Assert.Same(vm.Forges, vm.ActiveForges);
    });

    [Fact]
    public async Task OutsideAnExam_PairWorkStaysOpen()
    {
        var (vm, dialogs) = Open();
        using var _ = vm;
        await vm.StartScenarioAsync(SmagxBuiltInLabs.All().First(l => !l.IsPair), ScenarioMode.Here);
        Assert.False(vm.PairWorkClosed);
        await vm.CollaborateCommand.ExecuteAsync(null);
        vm.StartServerCommand.Execute(null);
        Assert.Equal(1, dialogs.Opened);
        Assert.True(vm.Serving);
    }

    [Fact]
    public async Task AnExamPlayedOnTwoComputers_KeepsPairWork_AndItsCopySaysSo()
    {
        var lab = Exam(pair: true);
        var (alice, _) = Open();
        using var a = alice;
        await alice.StartScenarioAsync(lab, ScenarioMode.Serve);
        Assert.True(alice.Serving);
        Assert.False(alice.PairWorkClosed);
        var served = Assert.Single(alice.Scenario!.Trail!.Snapshot("Alice Martin", DateTime.Now).Connections!);
        Assert.Equal((false, alice.ServerAddress), (served.Joined, served.Address));

        var (bob, _) = Open();
        using var b = bob;
        using var classmate = Classmate();
        await Join(bob, classmate);
        await bob.StartScenarioAsync(lab, ScenarioMode.Join);
        // Il quitte la forge, puis y revient : une seule connexion, à sa première heure
        await bob.LeaveCommand.ExecuteAsync(null);
        Assert.True(bob.CanJoin);
        await Join(bob, classmate);
        var joined = Assert.Single(bob.Scenario!.Trail!.Snapshot("Bob Durand", DateTime.Now).Connections!);
        Assert.Equal((true, $"127.0.0.1:{classmate.Port}"), (joined.Joined, joined.Address));
    }

    private static IReadOnlyList<LabIssue> Graded(SmagxLab lab, ScenarioMode mode, string culture, params TrailConnection[] connections)
    {
        var folder = Directory.CreateTempSubdirectory("smagx-pair-").FullName;
        try
        {
            var first = new ScenarioViewModel(lab, mode);
            first.Stop();
            foreach (var c in connections) first.Trail!.RecordConnection(c.Joined, c.Address, first.StartedOn.Date.AddHours(9).AddMinutes(5));
            var saved = SmagxLabService.ParseSubmission(SmagxLabService.SerializeSubmission(first.Copy("Alice Martin", null, new SmagxWork(), first.StartedOn.AddMinutes(1))));
            // Reprise, puis enregistrée de nouveau : la trace de la première séance reste
            var resumed = new ScenarioViewModel(lab, mode, saved.SessionId, saved);
            resumed.Stop();
            var json = SmagxLabService.SerializeSubmission(resumed.Copy("Alice Martin", null, new SmagxWork(), resumed.StartedOn.AddMinutes(2)));
            Assert.Equal(connections.Length > 0, json.Contains("\"Connections\""));
            var path = Path.Combine(folder, SmagxLabService.SubmissionFileName(lab.Id, "Alice Martin"));
            File.WriteAllText(path, json);
            var row = SmagxClassGrader.GradeAll(lab, [path], culture).Single();
            Assert.Equal(SubmissionSeal.Valid, row.Submission!.SealCheck);
            return row.Issues.Where(i => i.Message.Contains("erveur") || i.Message.Contains("erver")).ToList();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void TheGrader_ReportsEachConnection()
    {
        var joined = new TrailConnection { Joined = true, Address = "192.168.1.20" };
        var served = new TrailConnection { Address = "192.168.1.10" };

        // Une copie sans connexion, comme celles d'avant : aucune remarque, et rien de plus dans le fichier
        Assert.Empty(Graded(Exam(pair: false), ScenarioMode.Here, Fr));

        var alone = Graded(Exam(pair: false), ScenarioMode.Here, Fr, joined, served);
        Assert.All(alone, i => Assert.Equal(LabIssueLevel.Warning, i.Level));
        Assert.Equal(["Serveur d'un autre SMAG-X rejoint pendant l'examen : 192.168.1.20, à 9 h 05.",
            "Serveur de la forge démarré pendant l'examen : 192.168.1.10, à 9 h 05."], alone.Select(i => i.Message));
        Assert.Equal("Another SMAG-X's server joined during the exam: 192.168.1.20, at 09:05.",
            Graded(Exam(pair: false), ScenarioMode.Here, "en-US", joined).Single().Message);

        // À deux, la connexion prévue est citée sans alerte ; une autre est un avertissement
        Assert.Equal(LabIssueLevel.Ok, Graded(Exam(pair: true), ScenarioMode.Join, Fr, joined).Single().Level);
        Assert.Equal(LabIssueLevel.Ok, Graded(Exam(pair: true), ScenarioMode.Serve, Fr, served).Single().Level);
        Assert.Equal([LabIssueLevel.Warning, LabIssueLevel.Ok], Graded(Exam(pair: true), ScenarioMode.Serve, Fr, joined, served).Select(i => i.Level));
        Assert.All(Graded(Exam(pair: true), ScenarioMode.Join, Fr, joined, new TrailConnection { Joined = true, Address = "192.168.1.30" }),
            i => Assert.Equal(LabIssueLevel.Warning, i.Level));
    }

    /// <summary>Le bouton de l'en-tête et la pastille du serveur ouvrent la même fenêtre : les deux se ferment.</summary>
    [Fact]
    public void EveryButtonOfTheWindow_IsClosedWithIt()
    {
        var buttons = XDocument.Load(MainWindowFile()).Descendants()
            .Where(e => (string?)e.Attribute("Command") == "{Binding CollaborateCommand}").ToList();
        Assert.Equal(2, buttons.Count);
        Assert.All(buttons, b => Assert.Equal("{Binding !PairWorkClosed}", (string?)b.Attribute("IsEnabled")));
    }

    private static string MainWindowFile([CallerFilePath] string test = "") =>
        Path.Combine(Path.GetDirectoryName(test)!, "..", "SMAG-X", "Views", "MainWindow.axaml");
}
