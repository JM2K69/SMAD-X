using SMADX.Models;
using SMADX.Services.Labs;
using SMAGX.Forge;
using SMAGX.Labs;
using SMAGX.Machine;
using SMAGX.ViewModels;

namespace SMAGX.Tests;

/// <summary>
/// La marque de la session de travail sur les postes (SEC-SESSION-1) : chaque poste d'un scénario reçoit un identifiant
/// de machine dérivé de la session et de son rôle ; le correcteur de Studio refait la dérivation.
/// </summary>
[Collection("Langue")]   // SmagxText est partagé : ces classes ne changent pas la langue en même temps
public class SessionMarkTests
{
    private const string Fr = "fr-FR";

    public SessionMarkTests() => SmagxText.Instance.SetLanguage(Fr);

    private static SmagxLab Practice() => SmagxLabService.Parse(SmagxLabService.Serialize(SmagxBuiltInLabs.All().Single(l => l.Id == "publier")));

    /// <summary>Le travail de deux postes (« moi » et « bob »), marqués de la session donnée (ou pas, pour une copie plus ancienne).</summary>
    private static SmagxWork Work(Guid? session)
    {
        var stations = new Dictionary<string, Workstation>
        {
            ["moi"] = new("alice", "poste") { Interactive = false },
            ["bob"] = new("bob", "poste") { Interactive = false }
        };
        if (session is { } id) SmagxWorkSession.Mark(stations, id);
        return SmagxWork.Capture(stations, Array.Empty<IForge>());
    }

    private static string Save(string folder, SmagxLab lab, string student, Guid session, SmagxWork work)
    {
        var path = Path.Combine(folder, SmagxLabService.SubmissionFileName(lab.Id, student));
        File.WriteAllText(path, SmagxLabService.SerializeSubmission(new SmagxSubmission
        {
            Student = student, LabId = lab.Id, SessionId = session, StartedOn = new DateTime(2026, 12, 9, 9, 0, 0),
            SavedAt = new DateTime(2026, 12, 9, 9, 20, 0), ElapsedMinutes = 20, Lab = lab, Work = work
        }));
        return path;
    }

    private static void InFolder(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("smagx-session-").FullName;
        try { test(folder); }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void TheMachineId_IsThatOfSystemd_AndDependsOnTheSessionAndTheRole()
    {
        var session = Guid.NewGuid();
        var id = SmagxWorkSession.MachineId(session, "moi");
        Assert.Matches("^[0-9a-f]{12}4[0-9a-f]{3}[89ab][0-9a-f]{15}$", id);
        Assert.Equal(id, SmagxWorkSession.MachineId(session, "moi"));
        Assert.NotEqual(id, SmagxWorkSession.MachineId(session, "bob"));
        Assert.NotEqual(id, SmagxWorkSession.MachineId(Guid.NewGuid(), "moi"));
    }

    [Fact]
    public void TheMachineId_GoesIntoTheCopy_AndComesBack()
    {
        var session = Guid.NewGuid();
        var json = SmagxLabService.SerializeSubmission(new SmagxSubmission { Student = "Lou", LabId = "publier", SessionId = session, Work = Work(session) });
        var work = SmagxLabService.ParseSubmission(json).Work;
        Assert.Equal(SmagxWorkSession.MachineId(session, "moi"), work.Stations.Single(s => s.Role == "moi").MachineId);
        var (stations, _) = work.Restore();
        Assert.Equal(SmagxWorkSession.MachineId(session, "bob"), stations["bob"].MachineId);
        // Hors scénario, un poste n'a pas d'identifiant, et la clé n'est pas écrite
        Assert.DoesNotContain("MachineId", SmagxLabService.SerializeSubmission(new SmagxSubmission { Work = Work(null) }));
    }

    [Fact]
    public void OwnStations_PassTheSessionCheck()
    {
        InFolder(folder =>
        {
            var lab = Practice();
            var session = Guid.NewGuid();
            var issues = SmagxClassGrader.GradeAll(lab, [Save(folder, lab, "Lou", session, Work(session))], Fr).Single().Issues;
            Assert.DoesNotContain(issues, i => i.Message.Contains("session") || i.Message.Contains("Marque"));
        });
    }

    [Fact]
    public void AnOlderCopy_WithoutMarks_OnlyGetsAWarning()
    {
        InFolder(folder =>
        {
            var lab = Practice();
            var issues = SmagxClassGrader.GradeAll(lab, [Save(folder, lab, "Lou", Guid.NewGuid(), Work(null))], Fr).Single().Issues;
            var issue = Assert.Single(issues, i => i.Message.StartsWith("Postes sans marque de session"));
            Assert.Equal(LabIssueLevel.Warning, issue.Level);
            Assert.DoesNotContain(issues, i => i.Message.Contains("autre session") || i.Message.Contains("retirée"));
        });
    }

    /// <summary>Sam reprend la copie de Lou, avec son nom et une nouvelle session, et la rescelle : Studio nomme Lou.</summary>
    [Fact]
    public void AClassmatesWorkstations_UnderANewSession_AreReported_WithTheirOwner()
    {
        InFolder(folder =>
        {
            var lab = Practice();
            var lou = Guid.NewGuid();
            var louPath = Save(folder, lab, "Lou", lou, Work(lou));
            var samPath = Save(folder, lab, "Sam", Guid.NewGuid(), Work(lou));
            var rows = SmagxClassGrader.GradeAll(lab, [louPath, samPath], Fr);
            var sam = rows.Single(r => r.Student == "Sam").Issues;
            Assert.Contains(sam, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Poste(s) moi, bob venu(s) d'une autre session"));
            Assert.Contains(sam, i => i.Level == LabIssueLevel.Error && i.Message == "Ses postes viennent de la session de Lou.");
            Assert.DoesNotContain(rows.Single(r => r.Student == "Lou").Issues, i => i.Message.Contains("autre session") || i.Message.Contains("viennent de"));

            // En anglais aussi
            var english = SmagxClassGrader.GradeAll(lab, [louPath, samPath], "en-US").Single(r => r.Student == "Sam").Issues;
            Assert.Contains(english, i => i.Message == "Its workstations come from Lou's session.");
        });
    }

    [Fact]
    public void ARemovedMachineId_IsAnError()
    {
        InFolder(folder =>
        {
            var lab = Practice();
            var session = Guid.NewGuid();
            var work = Work(session);
            work.Stations.Single(s => s.Role == "bob").MachineId = null;
            var issues = SmagxClassGrader.GradeAll(lab, [Save(folder, lab, "Lou", session, work)], Fr).Single().Issues;
            Assert.Contains(issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Marque de session retirée sur le poste bob"));
        });
    }

    private sealed class CopyDialogs(string path) : IDialogs
    {
        public Task<SmagxSettings?> AskIdentityAsync(SmagxSettings current, IReadOnlyCollection<string> takenLogins, bool another) => Task.FromResult<SmagxSettings?>(null);
        public Task<string?> EditAsync(string text) => Task.FromResult<string?>(text);
        public Task CollaborateAsync(MainWindowViewModel vm) => Task.CompletedTask;
        public Task ManageKeysAsync(KeysViewModel keys) => Task.CompletedTask;
        public Task<ScenarioChoice?> ChooseScenarioAsync(bool joined) => Task.FromResult<ScenarioChoice?>(null);
        public Task<(string Name, string? Id)?> AskStudentAsync(string name) => Task.FromResult<(string, string?)?>(("Alice Martin", null));
        public Task<string?> SaveCopyFileAsync(string suggestedName) => Task.FromResult<string?>(path);
        public Task ShowProjectAsync(ForgeProjectViewModel project) => Task.CompletedTask;
    }

    [Fact]
    public async Task AScenario_MarksItsStations_AndTheSavedCopyPassesTheCheck()
    {
        var folder = Directory.CreateTempSubdirectory("smagx-session-").FullName;
        try
        {
            var path = Path.Combine(folder, "copie" + SmagxSubmission.FileExtension);
            using var main = new MainWindowViewModel(new SmagxSettings { Name = "Alice Martin", Email = "alice@lycee.example", Login = "alice" }, new CopyDialogs(path));
            var lab = Practice();
            await main.StartScenarioAsync(lab, ScenarioMode.Here);
            var scenario = main.Scenario!;
            foreach (var station in main.Stations)
                Assert.Equal(SmagxWorkSession.MachineId(scenario.SessionId, station.RoleId!), station.Workstation.MachineId);

            await main.SaveCopyCommand.ExecuteAsync(null);
            var saved = SmagxLabService.ParseSubmission(File.ReadAllText(path));
            Assert.Equal(scenario.SessionId, saved.SessionId);
            Assert.All(SmagxWorkSession.Marks(saved.Work, saved.SessionId), m => Assert.Equal(SessionMark.Own, m.Mark));
            Assert.DoesNotContain(SmagxClassGrader.GradeAll(lab, [path], Fr).Single().Issues, i => i.Message.Contains("session") || i.Message.Contains("Marque"));

            // Recommencer tire une nouvelle session, et de nouveaux identifiants
            var first = main.Stations[0].Workstation.MachineId;
            await main.RestartScenarioCommand.ExecuteAsync(null);
            Assert.NotEqual(first, main.Stations[0].Workstation.MachineId);
            Assert.Equal(SmagxWorkSession.MachineId(main.Scenario!.SessionId, main.Stations[0].RoleId!), main.Stations[0].Workstation.MachineId);
            scenario.Stop();
            main.Scenario.Stop();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
