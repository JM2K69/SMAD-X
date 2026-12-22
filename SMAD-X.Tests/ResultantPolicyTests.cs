using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>Stratégie résultante : ordre site, domaine, OU, liens appliqués, héritage bloqué, filtrages, traitement en boucle.</summary>
public class ResultantPolicyTests
{
    private readonly ADObject _domain = new ADDataService().CreateFreshDomainStructure("corp.local");
    private readonly ADObject _staff, _sales, _alice, _pc, _workstations;
    private readonly ADSite _site = new() { Name = "Paris" };

    public ResultantPolicyTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        _staff = Add(_domain, new ADObject("Staff", ADObjectType.OrganizationalUnit));
        _sales = Add(_staff, new ADObject("Sales", ADObjectType.OrganizationalUnit));
        _workstations = Add(_domain, new ADObject("Workstations", ADObjectType.OrganizationalUnit));
        Add(_staff, new ADObject("GG-Sales", ADObjectType.Group) { GroupScope = ADGroupScope.Global, GroupCategory = ADGroupCategory.Security });
        _alice = Add(_sales, new ADObject("alice", ADObjectType.User));
        _alice.MemberOf.Add("GG-Sales");
        _pc = Add(_workstations, new ADObject("PC-01", ADObjectType.Computer) { Tier = "Tier 2" });
    }

    private ADObject Gpo(string name, IGpoLinkHolder holder, string? setting = null, string value = GpoSetting.Enabled)
    {
        var gpo = Add(Find(_domain, "Policies"), new ADObject(name, ADObjectType.Policy));
        if (setting != null) gpo.GpoSettings = new() { [setting] = value };
        holder.LinkedGPOs.Add(name);
        return gpo;
    }

    private ResultantPolicyReport Report(ADSite? site = null) =>
        new AuditContext(_domain, new DateTime(2026, 12, 22)).Policies.Resultant(_pc, _alice, site);

    private static IEnumerable<string> Applied(IEnumerable<GpoLinkResult> links) =>
        links.Where(l => l.Applies).Select(l => l.Gpo.Name).Where(n => n.StartsWith("G-"));

    private static GpoRefusal Refusal(IEnumerable<GpoLinkResult> links, string gpo) => links.Single(l => l.Gpo.Name == gpo).Refusal;

    [Fact]
    public void ClosestOuWins_ThenDomain_ThenSite()
    {
        Gpo("G-Site", _site, "NoRun", GpoSetting.Disabled);
        Gpo("G-Domain", _domain, "NoRun", GpoSetting.Disabled);
        Gpo("G-Staff", _staff, "NoTaskManager");
        Gpo("G-Sales1", _sales, "NoRun");
        Gpo("G-Sales2", _sales, "NoRun", GpoSetting.Disabled);

        var report = Report(_site);

        Assert.Equal(["G-Sales1", "G-Sales2", "G-Staff", "G-Domain", "G-Site"], Applied(report.UserLinks));
        var run = report.Setting("NoRun")!;
        Assert.Equal((GpoSetting.Enabled, "G-Sales1"), (run.Value, run.Winner.Name));
        Assert.Equal(["G-Sales2", "G-Domain", "G-Site"], run.Overridden.Select(o => o.Gpo.Name));
        // Un paramètre que personne ne contredit s'ajoute aux autres
        Assert.Equal("G-Staff", report.Setting("NoTaskManager")!.Winner.Name);
        Assert.DoesNotContain(Report().UserLinks, l => l.Level == GpoLinkLevel.Site);
    }

    [Fact]
    public void EnforcedLinks_ComeFirst_HighestContainerFirst()
    {
        Gpo("G-Site", _site);
        Gpo("G-Domain", _domain);
        Gpo("G-Staff", _staff);
        Gpo("G-Sales", _sales);
        _site.SetEnforced("G-Site", true);
        _domain.SetEnforced("G-Domain", true);
        _staff.SetEnforced("G-Staff", true);

        Assert.Equal(["G-Site", "G-Domain", "G-Staff", "G-Sales"], Applied(Report(_site).UserLinks));
    }

    [Fact]
    public void BlockedInheritance_StopsOrdinaryLinksFromAbove_NotEnforcedOnes_NorItsOwn()
    {
        Gpo("G-Site", _site);
        Gpo("G-Domain", _domain);
        Gpo("G-Forced", _domain);
        _domain.SetEnforced("G-Forced", true);
        Gpo("G-Staff", _staff);
        Gpo("G-Sales", _sales);
        _staff.BlockGpoInheritance = true;

        var report = Report(_site);

        Assert.Equal(["G-Forced", "G-Sales", "G-Staff"], Applied(report.UserLinks));
        var blocked = report.UserLinks.Single(l => l.Gpo.Name == "G-Domain");
        Assert.Equal((GpoRefusal.InheritanceBlocked, _staff), (blocked.Refusal, blocked.BlockedBy));
        Assert.Equal(GpoRefusal.InheritanceBlocked, Refusal(report.UserLinks, "G-Site"));
        // L'ordinateur est dans une autre OU : il n'est pas concerné
        Assert.Equal(["G-Forced", "G-Domain", "G-Site"], Applied(report.ComputerLinks));
    }

    [Fact]
    public void DomainBlock_StopsSiteLinks()
    {
        Gpo("G-Site", _site);
        Gpo("G-Domain", _domain);
        _domain.BlockGpoInheritance = true;

        Assert.Equal(["G-Domain"], Applied(Report(_site).UserLinks));
    }

    [Fact]
    public void SecurityFiltering_OnUsers_NeedsTheComputerToReadTheGpo()
    {
        var gpo = Gpo("G-Sales", _sales, "NoRun");
        gpo.GpoAppliesTo = ["GG-Sales"];
        Assert.Equal(GpoRefusal.ComputerCannotRead, Refusal(Report().UserLinks, "G-Sales"));

        gpo.GpoReadableBy = ["Domain Computers"];
        Assert.Equal(GpoRefusal.None, Refusal(Report().UserLinks, "G-Sales"));

        gpo.GpoAppliesTo = ["Helpdesk"];
        Assert.Equal(GpoRefusal.SecurityFiltering, Refusal(Report().UserLinks, "G-Sales"));
        gpo.GpoAppliesTo = [];
        Assert.Equal(GpoRefusal.SecurityFiltering, Refusal(Report().UserLinks, "G-Sales"));
    }

    [Theory]
    [InlineData("alice", true)]
    [InlineData("CORP\\GG-Sales", true)]
    [InlineData("Domain Users", true)]
    [InlineData("Authenticated Users", true)]
    [InlineData("Users", true)] // Domain Users en est membre
    [InlineData("Domain Admins", false)]
    public void SecurityFiltering_FollowsNestedAndPrimaryGroups(string principal, bool applies)
    {
        var gpo = Gpo("G-Sales", _sales);
        gpo.GpoAppliesTo = [principal];
        gpo.GpoReadableBy = ["Authenticated Users"];

        Assert.Equal(applies, Refusal(Report().UserLinks, "G-Sales") == GpoRefusal.None);
    }

    [Fact]
    public void DistributionGroup_DoesNotFilter()
    {
        var gpo = Gpo("G-Sales", _sales);
        gpo.GpoAppliesTo = ["GG-Sales"];
        gpo.GpoReadableBy = ["Domain Computers"];
        Find(_domain, "GG-Sales").GroupCategory = ADGroupCategory.Distribution;

        Assert.Equal(GpoRefusal.SecurityFiltering, Refusal(Report().UserLinks, "G-Sales"));
    }

    [Fact]
    public void WmiFilter_LooksAtTheComputer_EvenForTheUserHalf()
    {
        Gpo("G-Servers", _sales).GpoComputerFilter = GpoComputerFilter.Servers;
        Gpo("G-Pc", _sales).GpoComputerFilter = GpoComputerFilter.Workstations;

        var report = Report();

        Assert.Equal(["G-Pc"], Applied(report.UserLinks));
        Assert.Equal(GpoRefusal.WmiFilter, Refusal(report.UserLinks, "G-Servers"));
    }

    [Fact]
    public void Loopback_Replace_KeepsOnlyTheComputerList_Merge_PutsItFirst()
    {
        Gpo("G-Sales", _sales, "NoControlPanel", GpoSetting.Disabled);
        Gpo("G-Room", _workstations, "NoControlPanel");
        Assert.Equal(GpoSetting.Disabled, Report().Setting("NoControlPanel")!.Value);

        var loopback = Gpo("G-Loopback", _workstations, GpoSettings.LoopbackId, GpoSetting.Replace);
        var report = Report();
        Assert.Equal(GpoSetting.Replace, report.Loopback);
        Assert.Equal(["G-Room", "G-Loopback"], Applied(report.UserLinks));
        Assert.All(report.UserLinks, l => Assert.True(l.FromComputer));

        loopback.GpoSettings![GpoSettings.LoopbackId] = GpoSetting.Merge;
        report = Report();
        Assert.Equal(["G-Room", "G-Loopback", "G-Sales"], Applied(report.UserLinks));
        Assert.Equal("G-Room", report.Setting("NoControlPanel")!.Winner.Name);
    }

    [Fact]
    public void SameGpoLinkedTwice_AppliesOnce_FromTheStrongestLink()
    {
        Gpo("G-Both", _sales);
        _domain.LinkedGPOs.Add("G-Both");

        Assert.Equal([GpoRefusal.None, GpoRefusal.AlreadyApplied], Report().UserLinks.Where(l => l.Gpo.Name == "G-Both").Select(l => l.Refusal));
    }

    [Fact]
    public void ComputerSettings_ComeFromTheComputerHalfOnly()
    {
        Gpo("G-Sales", _sales, "RemoteDesktop");
        Assert.Null(Report().Setting("RemoteDesktop"));
        Gpo("G-Pc", _workstations, "RemoteDesktop");
        Assert.Equal("G-Pc", Report().Setting("RemoteDesktop")!.Winner.Name);
    }

    [Fact]
    public void AttackPaths_HonourBlockedInheritanceAndSecurityFiltering()
    {
        var gpo = Gpo("G-Admins", _domain);
        gpo.GpoLocalAdmins = ["GG-Sales"];
        bool IsAdmin() => new AuditContext(_domain, DateTime.Today).Policies.LocalAdministrators(_pc).Any(a => a.Name == "GG-Sales");
        Assert.True(IsAdmin());

        _workstations.BlockGpoInheritance = true;
        Assert.False(IsAdmin());
        _workstations.BlockGpoInheritance = false;
        gpo.GpoAppliesTo = ["GG-Sales"];
        Assert.False(IsAdmin());
        gpo.GpoAppliesTo = ["Domain Computers"];
        Assert.True(IsAdmin());
    }

    [Fact]
    public void Links_MoveUpAndDown()
    {
        Gpo("G-1", _sales);
        Gpo("G-2", _sales);
        Assert.True(_sales.MoveLink("g-2", up: true));
        Assert.Equal(["G-2", "G-1"], _sales.LinkedGPOs);
        Assert.False(_sales.MoveLink("G-2", up: true));
        Assert.True(_sales.MoveLink("G-2", up: false));
        Assert.Equal(["G-1", "G-2"], _sales.LinkedGPOs);
    }

    [Fact]
    public void RegistryValues_BecomeSettings_AndRoundTrip()
    {
        var gpo = new ADObject("G", ADObjectType.Policy)
        {
            GpoRegistry =
            [
                @"HKCU\software\microsoft\windows\currentversion\policies\explorer|NoRun|1",
                @"HKLM\Software\Policies\Microsoft\Windows NT\Terminal Services|fDenyTSConnections|1",
                @"HKLM\Software\Policies\Microsoft\Windows\System|UserPolicyMode|2",
                @"HKCU\Software\Policies\Microsoft\Windows\System|DisableCMD|1",
                @"HKCU\Software\Policies\Microsoft\Windows\Control Panel\Desktop|ScreenSaveTimeOut|600",
                @"HKLM\Software\Inconnu|X|1"
            ]
        };
        ADDataService.ApplyImportedWmiFilters(gpo);

        Assert.Null(gpo.GpoRegistry);
        Assert.Equal(new Dictionary<string, string>
        {
            ["Loopback"] = GpoSetting.Replace, ["NoCommandPrompt"] = GpoSetting.Enabled, ["NoRun"] = GpoSetting.Enabled,
            ["RemoteDesktop"] = GpoSetting.Disabled, ["ScreenSaverTimeout"] = "600"
        }, gpo.GpoSettings!);

        foreach (var setting in GpoSettings.All)
            foreach (var value in setting.Choices.DefaultIfEmpty("900"))
                Assert.Equal(value, setting.FromRegistry(setting.ToRegistry(value)));
        var copy = JsonSerializer.Deserialize<ADObject>(JsonSerializer.Serialize(gpo))!;
        Assert.Equal(gpo.GpoSettings, copy.GpoSettings);
        Assert.Equal(gpo.GpoSettings, gpo.Clone().GpoSettings);
    }

    [Fact]
    public void Defaults_AreNotWritten()
    {
        var json = JsonSerializer.Serialize(new ADObject("G", ADObjectType.Policy));
        Assert.DoesNotContain("GpoAppliesTo", json);
        Assert.DoesNotContain("BlockGpoInheritance", json);
        Assert.DoesNotContain("GpoSettings", json);
    }
}
