using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.Labs;
using SMARX.Labs;
using SMARX.Models;
using SMARX.Services.Labs;
using SMARX.Services.Windows;
using SMARX.ViewModels;

namespace SMARX.Tests;

/// <summary>
/// La marque de la session de travail sur les serveurs (SEC-SESSION-1) : un SID de machine et de domaine pour Windows, un
/// identifiant de machine pour Linux, dérivés de la session, que le correcteur de Studio recalcule.
/// </summary>
public class SmarxSessionMarkTests
{
    private const string Fr = "fr-FR";

    private static string TempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "smarx-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Un exercice sur deux serveurs : Linux et Windows membre du domaine CORP.</summary>
    private static SmarxLab TwoServers()
    {
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        lab.Start.Linux.Add(SMARX.Samples.LinuxSamples.FileServer());
        return SmarxLabService.Parse(SmarxLabService.Serialize(lab));
    }

    /// <summary>Les serveurs de travail d'une session, comme SMAR-X les prépare à l'ouverture de l'exercice.</summary>
    private static SmarxDocument Work(SmarxLab lab, Guid session)
    {
        var work = SmarxLabGrader.Clone(lab.Start);
        SmarxWorkSession.Mark(work, session);
        return work;
    }

    /// <summary>Une copie scellée par SMAR-X.</summary>
    private static string Copy(SmarxLab lab, string student, Guid session, SmarxDocument work, string folder)
    {
        var path = Path.Combine(folder, SmarxLabService.SubmissionFileName(lab.Id, student));
        File.WriteAllText(path, SmarxLabService.SerializeSubmission(new SmarxSubmission
        {
            Student = student, LabId = lab.Id, SessionId = session, StartedOn = new DateTime(2026, 12, 9, 9, 0, 0),
            SavedAt = new DateTime(2026, 12, 9, 9, 20, 0), ElapsedMinutes = 20, Lab = lab, Work = work
        }));
        return path;
    }

    private static IReadOnlyList<LabIssue> Issues(SmarxLab lab, string path) => SmarxClassGrader.GradeAll(lab, [path], Fr).Single().Issues;

    // ─── La dérivation ───────────────────────────────────────────────────────

    [Fact]
    public void Sids_LookLikeWindowsOnes_AndDependOnTheSession()
    {
        var session = Guid.NewGuid();
        var machine = SmarxWorkSession.MachineSid(session, "SRV-FIC");
        // S-1-5-21 et trois nombres de 32 bits, comme le SID qu'un Windows tire à l'installation
        Assert.Matches(@"^S-1-5-21-\d{1,10}-\d{1,10}-\d{1,10}$", machine);
        Assert.All(machine.Split('-')[4..], n => Assert.True(ulong.Parse(n) <= uint.MaxValue));
        Assert.Equal(machine, SmarxWorkSession.MachineSid(session, "srv-fic"));
        Assert.NotEqual(machine, SmarxWorkSession.MachineSid(Guid.NewGuid(), "SRV-FIC"));
        Assert.NotEqual(machine, SmarxWorkSession.DomainSid(session, "SRV-FIC"));
        Assert.Equal(SmarxWorkSession.DomainSid(session, "CORP"), SmarxWorkSession.DomainSid(session, "corp"));
    }

    [Fact]
    public void MachineId_IsThatOfSystemd()
    {
        var session = Guid.NewGuid();
        var id = SmarxWorkSession.MachineId(session, "srv-fic");
        // 32 chiffres hexadécimaux en minuscules, version 4 et variante RFC 4122, comme systemd le tire
        Assert.Matches("^[0-9a-f]{12}4[0-9a-f]{3}[89ab][0-9a-f]{15}$", id);
        Assert.Equal(id, SmarxWorkSession.MachineId(session, "srv-fic"));
        Assert.NotEqual(id, SmarxWorkSession.MachineId(Guid.NewGuid(), "srv-fic"));
    }

    [Fact]
    public void ServerAccounts_TakeTheSidsOfTheSession()
    {
        var session = Guid.NewGuid();
        var host = Work(TwoServers(), session).Windows[0];
        var machine = SmarxWorkSession.MachineSid(session, host.Name);
        var domain = SmarxWorkSession.DomainSid(session, "CORP");
        Assert.Equal(machine + "-500", NtfsSecurityTab.Sid(host, "Administrator"));
        Assert.StartsWith(domain + "-", NtfsSecurityTab.Sid(host, "DL_RH_LM"));
        // Les identités prédéfinies gardent leur SID, le même sur tous les Windows
        Assert.Equal("S-1-5-32-544", NtfsSecurityTab.Sid(host, WellKnown.Administrators));
        Assert.Equal("S-1-5-11", NtfsSecurityTab.Sid(host, WellKnown.AuthenticatedUsers));
        // whoami montre les SID du serveur et du domaine
        var token = WindowsWhoami.Of(host, host.User("bob")!, network: false, elevated: false);
        Assert.StartsWith(domain + "-", token.UserSid);
        Assert.Contains(token.Groups, g => g.Key == "DL_Compta_LM" && g.Sid.StartsWith(domain + "-"));
        Assert.Equal(machine + "-500", WindowsWhoami.Of(host, host.User("Administrator")!, network: false, elevated: true).UserSid);
    }

    [Fact]
    public void WithoutSessionSids_TheFixedOnesRemain()
    {
        // Hors exercice (l'exemple, un fichier ouvert), les SID restent ceux d'avant : S-1-5-21-0-0-0 et S-1-5-21-1-1-1
        var host = SMARX.Samples.WindowsSamples.FileServer();
        Assert.Equal("S-1-5-21-0-0-0-500", NtfsSecurityTab.Sid(host, "Administrator"));
        Assert.StartsWith("S-1-5-21-1-1-1-", NtfsSecurityTab.Sid(host, "DL_RH_LM"));
    }

    /// <summary>
    /// L'onglet Sécurité range les comptes par SID écrit en texte : ceux du serveur et ceux du domaine passent l'un avant
    /// l'autre selon leurs SID, comme sur deux vrais serveurs.
    /// </summary>
    [Fact]
    public void SecurityTab_OrdersServerAndDomainAccounts_ByTheirSids()
    {
        var host = SMARX.Samples.WindowsSamples.FileServer();
        host.Groups.Add(new WindowsGroup { Name = "Lecteurs" });
        host.Root.Aces.Add(NtfsAce.Allow("Lecteurs", "R"));
        host.Root.Aces.Add(NtfsAce.Allow("DL_RH_LM", "R"));

        host.MachineSid = "S-1-5-21-111-1-1";
        host.DomainSid = "S-1-5-21-222-1-1";
        var principals = NtfsSecurityTab.Principals(host, "D:").ToList();
        Assert.True(principals.IndexOf("Lecteurs") < principals.IndexOf("DL_RH_LM"));

        host.MachineSid = "S-1-5-21-333-1-1";
        principals = NtfsSecurityTab.Principals(host, "D:").ToList();
        Assert.True(principals.IndexOf("DL_RH_LM") < principals.IndexOf("Lecteurs"));
        // Les identités prédéfinies (S-1-1, S-1-3, S-1-5-11, S-1-5-18) passent avant, les groupes intégrés (S-1-5-32) après
        Assert.True(principals.IndexOf(WellKnown.System) < principals.IndexOf("DL_RH_LM"));
        Assert.True(principals.IndexOf("Lecteurs") < principals.IndexOf(WellKnown.Administrators));
    }

    // ─── Le correcteur de Studio ─────────────────────────────────────────────

    [Fact]
    public void OwnServers_PassTheSessionCheck()
    {
        var lab = TwoServers();
        var session = Guid.NewGuid();
        var issues = Issues(lab, Copy(lab, "Lou Martin", session, Work(lab, session), TempDir()));
        Assert.DoesNotContain(issues, i => i.Message.Contains("session") || i.Message.Contains("Marque"));
    }

    [Fact]
    public void AnOlderCopy_WithoutMarks_OnlyGetsAWarning()
    {
        var lab = TwoServers();
        var issues = Issues(lab, Copy(lab, "Lou Martin", Guid.NewGuid(), SmarxLabGrader.Clone(lab.Start), TempDir()));
        var issue = Assert.Single(issues, i => i.Message.StartsWith("Serveurs sans marque de session"));
        Assert.Equal(LabIssueLevel.Warning, issue.Level);
        Assert.DoesNotContain(issues, i => i.Level == LabIssueLevel.Error);
    }

    /// <summary>
    /// La menace de SEC-SESSION-1 : Sam reprend la copie de Lou, y met son nom et une nouvelle session, puis la rescelle.
    /// Les serveurs gardent les SID de la session de Lou : Studio le voit, et nomme Lou.
    /// </summary>
    [Fact]
    public void AClassmatesServers_UnderANewSession_AreReported_WithTheirOwner()
    {
        var lab = TwoServers();
        var folder = TempDir();
        var lou = Guid.NewGuid();
        var work = Work(lab, lou);
        var louPath = Copy(lab, "Lou Martin", lou, work, folder);
        var samPath = Copy(lab, "Sam Petit", Guid.NewGuid(), SmarxLabGrader.Clone(work), folder);

        var rows = SmarxClassGrader.GradeAll(lab, [louPath, samPath], Fr);
        var sam = rows.Single(r => r.Student == "Sam Petit");
        Assert.Contains(sam.Issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Serveur(s) SRV-FIC, srv-fic venu(s) d'une autre session"));
        Assert.Contains(sam.Issues, i => i.Level == LabIssueLevel.Error && i.Message == "Ses serveurs viennent de la session de Lou Martin.");
        Assert.DoesNotContain(rows.Single(r => r.Student == "Lou Martin").Issues, i => i.Level == LabIssueLevel.Error);
        // Sans la copie de Lou, la copie de Sam reste signalée, sans nom
        Assert.DoesNotContain(Issues(lab, samPath), i => i.Message.StartsWith("Ses serveurs viennent"));
        Assert.Contains(Issues(lab, samPath), i => i.Level == LabIssueLevel.Error && i.Message.Contains("venu(s) d'une autre session"));
    }

    [Fact]
    public void OneServerFromAnother_IsNamed()
    {
        // Le serveur Linux de Lou, le serveur Windows de Sam
        var lab = TwoServers();
        var folder = TempDir();
        var lou = Guid.NewGuid();
        var sam = Guid.NewGuid();
        var mixed = Work(lab, sam);
        mixed.Linux[0] = Work(lab, lou).Linux[0];
        var louPath = Copy(lab, "Lou Martin", lou, Work(lab, lou), folder);
        var samPath = Copy(lab, "Sam Petit", sam, mixed, folder);

        var row = SmarxClassGrader.GradeAll(lab, [louPath, samPath], Fr).Single(r => r.Student == "Sam Petit");
        Assert.Contains(row.Issues, i => i.Message.StartsWith("Serveur(s) srv-fic venu(s) d'une autre session"));
        Assert.Contains(row.Issues, i => i.Message == "Ses serveurs viennent de la session de Lou Martin.");
    }

    [Fact]
    public void ARemovedSid_IsAnError()
    {
        // Un SID de domaine retiré pour faire passer la copie pour ancienne : le SID de machine est là, la copie a été retouchée
        var lab = TwoServers();
        var session = Guid.NewGuid();
        var work = Work(lab, session);
        work.Windows[0].DomainSid = null;
        var issues = Issues(lab, Copy(lab, "Lou Martin", session, work, TempDir()));
        Assert.Contains(issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Marque de session retirée sur SRV-FIC"));

        // Le serveur Linux sans identifiant, le serveur Windows marqué : de même
        work = Work(lab, session);
        work.Linux[0].MachineId = null;
        issues = Issues(lab, Copy(lab, "Lou Martin", session, work, TempDir()));
        Assert.Contains(issues, i => i.Level == LabIssueLevel.Error && i.Message.StartsWith("Marque de session retirée sur srv-fic"));
    }

    [Fact]
    public void ACopyWithoutSession_IsAWarning_InEnglishToo()
    {
        var lab = TwoServers();
        var path = Copy(lab, "Lou Martin", Guid.Empty, SmarxLabGrader.Clone(lab.Start), TempDir());
        Assert.Contains(SmarxClassGrader.GradeAll(lab, [path], "en-US").Single().Issues,
            i => i.Level == LabIssueLevel.Warning && i.Message.StartsWith("Copy without a work session"));
    }

    [Fact]
    public void AForgedCopy_WithNullServerLists_DoesNotStopTheClass()
    {
        var lab = TwoServers();
        var folder = TempDir();
        var good = Copy(lab, "Lou Martin", Guid.NewGuid(), SmarxLabGrader.Clone(lab.Start), folder);
        var forged = Copy(lab, "Sam Petit", Guid.NewGuid(), SmarxLabGrader.Clone(lab.Start), folder);
        // Le faussaire met « Windows »: null, puis rescelle sa copie
        var submission = SmarxLabService.ParseSubmission(File.ReadAllText(forged));
        submission.Work.Windows = null!;
        File.WriteAllText(forged, SmarxLabService.SerializeSubmission(submission));
        var rows = SmarxClassGrader.GradeAll(lab, [good, forged], Fr);
        Assert.Equal(2, rows.Count);
        Assert.NotNull(rows.Single(r => r.Student == "Lou Martin").Result);
    }
}

/// <summary>SMAR-X marque les serveurs de la session à l'ouverture d'un exercice.</summary>
[Collection(InterfaceTests.Name)]
public class SmarxSessionMarkInterfaceTests
{
    [Fact]
    public void OpeningALab_MarksItsServers_AndRestartKeepsTheMarks()
    {
        SmarxText.Instance.SetLanguage("fr-FR");
        var vm = new MainWindowViewModel();
        var lab = SmarxBuiltInLabs.WindowsDepartmentShare();
        Assert.True(vm.OpenLab(lab));
        var session = vm.Lab!.SessionId;
        var host = vm.Windows.Host;
        Assert.Equal(SmarxWorkSession.MachineSid(session, host.Name), host.MachineSid);
        Assert.Equal(SmarxWorkSession.DomainSid(session, "CORP"), host.DomainSid);
        // L'exercice reçu n'est pas marqué : seule la copie de travail l'est
        Assert.Null(lab.Start.Windows[0].MachineSid);

        vm.Lab.RestartCommand.Execute(null);
        Assert.Equal(SmarxWorkSession.MachineSid(session, vm.Windows.Host.Name), vm.Windows.Host.MachineSid);

        // La copie emporte les serveurs marqués
        vm.Lab.StudentName = "Lou Martin";
        var copy = vm.Lab.Submission();
        Assert.Equal(host.MachineSid, copy.Work.Windows[0].MachineSid);
        Assert.All(SmarxWorkSession.Marks(copy.Work, copy.SessionId), m => Assert.Equal(SessionMark.Own, m.Mark));

        // Une autre ouverture, une autre session : d'autres SID
        vm.LeaveLabCommand.Execute(null);
        Assert.True(vm.OpenLab(SmarxBuiltInLabs.WindowsDepartmentShare()));
        Assert.NotEqual(host.MachineSid, vm.Windows.Host.MachineSid);
        // Revenu à l'exemple, hors exercice : sans marque
        vm.LeaveLabCommand.Execute(null);
        Assert.Null(vm.Windows.Host.MachineSid);
        Assert.Null(vm.Linux.Host.MachineId);
    }

    [Fact]
    public void ALinuxLab_GetsAMachineId()
    {
        SmarxText.Instance.SetLanguage("fr-FR");
        var vm = new MainWindowViewModel();
        Assert.True(vm.OpenLab(SmarxBuiltInLabs.LinuxTeamFolder()));
        Assert.Matches("^[0-9a-f]{32}$", vm.Linux.Host.MachineId!);
        Assert.Equal(SmarxWorkSession.MachineId(vm.Lab!.SessionId, vm.Linux.Host.Name), vm.Linux.Host.MachineId);
    }
}
