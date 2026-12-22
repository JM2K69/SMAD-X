using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// La série « Stratégies de groupe » (GPO1 à GPO4), en français et en anglais : ce que fait un apprenant réussit, les raccourcis
/// (tout débloquer, tout délier, filtrer trop large) tombent sur une garde. Les solutions ne sont écrites qu'ici.
/// </summary>
public class PolicySeriesTests
{
    private readonly LabService _service = new();

    public PolicySeriesTests() => TierConfigurationService.Instance.ResetToDefaults();

    private LabDefinition Lab(string culture, int number) =>
        _service.BuiltInLabs().Where(l => l.Category == MainWindowViewModel.PolicyCategory && l.Language == culture).OrderBy(l => l.Id).ElementAt(number - 1);

    private static ADObject Named(ADObject d, string name, ADObjectType type) => Flatten(d).Single(o => o.Name == name && o.Type == type);

    private static LabResult Grade(LabDefinition lab, Action<ADObject, Func<string, string, string>> work)
    {
        var fr = lab.Language == "fr-FR";
        // Relu à neuf : le domaine de l'apprenant, distinct de celui du départ
        var domain = new LabService().BuiltInLab(lab.Id)!.Start.Domain;
        work(domain, (french, english) => fr ? french : english);
        return new LabGrader().Grade(lab, lab.Start.Domain, domain, lab.ReferenceDate);
    }

    private static readonly Dictionary<int, Action<ADObject, Func<string, string, string>>> Solutions = new()
    {
        [1] = (d, t) =>
        {
            var ou = Named(d, t("Comptabilite", "Accounting"), ADObjectType.OrganizationalUnit);
            Assert.True(ou.MoveLink(t("Comptabilite 2026", "Accounting 2026"), up: true));
            ou.LinkedGPOs.Add(t("Outils interdits", "Forbidden Tools"));
        },
        [2] = (d, t) => d.SetEnforced(t("Securite Contoso", "Contoso Security"), true),
        [3] = (d, t) =>
        {
            Named(d, t("Restrictions comptables", "Accountant Restrictions"), ADObjectType.Policy).GpoReadableBy = ["Domain Computers"];
            var support = Named(d, t("Outils du support", "Help Desk Tools"), ADObjectType.Policy);
            support.GpoAppliesTo = ["G_Support"];
            support.GpoReadableBy = ["Authenticated Users"];
        },
        [4] = (d, t) => Named(d, t("Borne du hall", "Lobby Kiosk"), ADObjectType.Policy).GpoSettings!["Loopback"] = GpoSetting.Replace
    };

    /// <summary>Le raccourci tentant de chaque exercice, et la garde ou l'objectif qui le refuse.</summary>
    private static readonly Dictionary<int, (string Objective, Action<ADObject, Func<string, string, string>> Work)> Shortcuts = new()
    {
        [1] = ("o3", (d, t) => d.LinkedGPOs.Add(t("Outils interdits", "Forbidden Tools"))),
        [2] = ("o3", (d, t) => Named(d, t("Direction", "Management"), ADObjectType.OrganizationalUnit).BlockGpoInheritance = false),
        [3] = ("o4", (d, t) => Named(d, t("Restrictions comptables", "Accountant Restrictions"), ADObjectType.Policy).GpoAppliesTo = null),
        [4] = ("o3", (d, t) => Named(d, t("Borne du hall", "Lobby Kiosk"), ADObjectType.Policy).GpoSettings!["Loopback"] = GpoSetting.Merge)
    };

    public static TheoryData<string, int> All()
    {
        var data = new TheoryData<string, int>();
        foreach (var culture in new[] { "fr-FR", "en-US" })
            for (var i = 1; i <= 4; i++) data.Add(culture, i);
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void StartFails_LearnerWorkSucceeds_ShortcutIsCaught(string culture, int number)
    {
        LocalizationService.Instance.SetLanguage(culture);
        var lab = Lab(culture, number);
        Assert.Equal(LabDefinition.CurrentFormatVersion, LabDefinition.RequiredFormatVersion(lab));

        var start = Grade(lab, (_, _) => { });
        Assert.All(start.Objectives, o => Assert.Equal(o.Objective.Guard, o.Passed));

        var solved = Grade(lab, Solutions[number]);
        Assert.True(solved.ObjectivesCompleted, string.Join(" | ", solved.Objectives.Where(o => !o.Passed).Select(o => o.Feedback)));

        var (objective, work) = Shortcuts[number];
        Assert.False(Grade(lab, work).Objectives.Single(o => o.Objective.Id == objective).Passed);
    }

    [Fact]
    public void Guards_ProtectWhatTheStatementForbids()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        // GPO3 : ouvrir le filtrage au lieu de donner la lecture à l'ordinateur ; GPO1 : pousser le réglage à tout le domaine
        bool Passed(int lab, string objective, Action<ADObject> work) => Grade(Lab("fr-FR", lab), (d, _) => work(d)).Objectives.Single(o => o.Objective.Id == objective).Passed;
        Assert.False(Passed(1, "o4", d => { d.LinkedGPOs.Insert(0, "Comptabilite 2026"); d.SetEnforced("Comptabilite 2026", true); }));
        Assert.False(Passed(2, "o4", d => d.LinkedGPOs.Remove("Bureau standard")));
        Assert.False(Passed(3, "o5", d => Named(d, "Utilisateurs", ADObjectType.OrganizationalUnit).LinkedGPOs.Remove("Outils du support")));
        Assert.False(Passed(4, "o5", d => d.LinkedGPOs.Add("Borne du hall")));
    }

    [Fact]
    public void Menu_ShowsTheSeriesInTheInterfaceLanguage()
    {
        LocalizationService.Instance.SetLanguage("en-US");
        var vm = new MainWindowViewModel();
        Assert.Equal(["policy-01-order", "policy-02-inheritance", "policy-03-filtering", "policy-04-loopback"], vm.PolicyLabs.Select(l => l.Lab.Id));
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    [Fact]
    public void Window_NamesTheWinnerAndTheReasonOfEachRefusal()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        var lab = Lab("fr-FR", 2);
        var domain = lab.Start.Domain;
        var vm = new ResultantPolicyViewModel(() => domain, () => lab.Start.SitesTopology, Named(domain, "Hugo Leroy", ADObjectType.User));

        Assert.Equal("Hugo Leroy", vm.SelectedUser!.Value!.Name);
        Assert.StartsWith("SEA-CL1", vm.SelectedComputer!.Label);
        Assert.Contains(vm.UserLinks, l => l is { Gpo: "Securite Contoso", Applies: false } && l.Status.Contains("héritage bloqué par « Direction »"));
        var logging = vm.Settings.Single(s => s.Name.Contains("blocs de scripts"));
        Assert.Equal(("Désactivé", "GPO gagnante : Postes de travail"), (logging.Value, logging.Winner));
        Assert.Contains("Securite Contoso (Activé)", logging.Overridden);

        domain.SetEnforced("Securite Contoso", true);
        vm.RefreshCommand.Execute(null);
        Assert.Equal("Hugo Leroy", vm.SelectedUser!.Value!.Name);
        Assert.Contains(vm.UserLinks, l => l is { Gpo: "Securite Contoso", Applies: true } && l.Where.Contains("Enforced"));
        Assert.Equal("Activé", vm.Settings.Single(s => s.Name.Contains("blocs de scripts")).Value);
    }

    [Fact]
    public void Editor_SetsAndClearsAGpoSetting_AndRefusesAWrongValue()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        var gpo = new ADObject("G", ADObjectType.Policy);
        var security = new ObjectSecurityViewModel(gpo);
        GpoSettingItem Item(string id) => security.GpoSettingItems[GpoSettings.All.ToList().FindIndex(s => s.Id == id)];

        Item("NoRun").ChoiceIndex = 1;
        Item("ScreenSaverTimeout").Text = "600";
        Item("ScreenSaverTimeout").Text = "dix minutes";
        Assert.Equal(new Dictionary<string, string> { ["NoRun"] = GpoSetting.Enabled, ["ScreenSaverTimeout"] = "600" }, gpo.GpoSettings!);
        Assert.Equal("Paramètres définis : 2", security.GpoSettingsTitle);
        Item("NoRun").ChoiceIndex = 0;
        Item("ScreenSaverTimeout").Text = "";
        Assert.Null(gpo.GpoSettings);

        security.GpoAppliesToText = "G_Support";
        Assert.Equal(["G_Support"], gpo.GpoAppliesTo!);
        security.GpoAppliesToText = "Authenticated Users";
        Assert.Null(gpo.GpoAppliesTo);
    }
}
