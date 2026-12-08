using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// La série « Découverte d'AD » (AD1 à AD6), en français et en anglais : six exercices par langue, dans l'ordre du cours,
/// que l'apprenant résout avec les gestes de SMAD-X (créer, déplacer, changer une étendue, appliquer une PSO). Les
/// raccourcis (déplacer le contrôleur de domaine, sortir quelqu'un de son groupe, affaiblir la PSO du support) sont refusés.
/// </summary>
public class DiscoverySeriesTests
{
    private static readonly DateTime Now = new(2027, 3, 15);
    private readonly LabService _service = new();

    public DiscoverySeriesTests() => TierConfigurationService.Instance.ResetToDefaults();

    /// <summary>Les noms de la série dans chaque langue, comme le générateur les écrit (tools/DiscoveryGenerator).</summary>
    private sealed record Names(string Alice, string Lucas, string Hugo, string Emma, string Nathan, string Admin, string Chloe, string Paul,
        string GAccounting, string GManagement, string GFileServers, string Announcements, string DlRead, string DlModify, string GLondon, string DlLondon, string Gpo,
        string OuUsers, string OuAccounting, string OuManagement, string OuIt, string OuGroups, string OuGlobal, string OuDomainLocal,
        string OuComputers, string OuWorkstations, string OuServers, string OuLondon, string OuLondonUsers, string OuLondonComputers);

    private static Names NamesOf(string culture) => culture == "fr-FR"
        ? new("Alice Martin", "Lucas Moreau", "Hugo Leroy", "Emma Roux", "Nathan Petit", "adm-npetit", "Chloe Durand", "Paul Girard",
              "G_Comptabilite", "G_Direction", "G_Serveurs_Fichiers", "Annonces", "DL_Compta_L", "DL_Compta_LM", "G_Londres", "DL_Londres_LM", "Verrouillage des postes",
              "Utilisateurs", "Comptabilite", "Direction", "Informatique", "Groupes", "Globaux", "Domaines locaux",
              "Ordinateurs", "Postes", "Serveurs", "Londres", "LON-Utilisateurs", "LON-Ordinateurs")
        : new("Olivia Smith", "Liam Walker", "Henry King", "Emma Hall", "Noah Brown", "adm-nbrown", "Grace Young", "Oscar Lewis",
              "G_Accounting", "G_Management", "G_File_Servers", "Announcements", "DL_Accounting_R", "DL_Accounting_RW", "G_London", "DL_London_RW", "Workstation Lock",
              "Staff", "Accounting", "Management", "IT", "Groups", "Global", "Domain Local",
              "Devices", "Workstations", "Servers", "London", "LON-Users", "LON-Computers");

    public static TheoryData<string, int> Labs()
    {
        var data = new TheoryData<string, int>();
        foreach (var culture in new[] { "fr-FR", "en-US" })
            for (var i = 1; i <= 6; i++)
                data.Add(culture, i);
        return data;
    }

    private IReadOnlyList<LabDefinition> Series(string culture) =>
        _service.BuiltInLabs().Where(l => l.Category == MainWindowViewModel.DiscoveryCategory && l.Language == culture).OrderBy(l => l.Id).ToList();

    private LabDefinition Lab(string culture, int number) => Series(culture)[number - 1];

    // ─── Gestes de l'apprenant, comme SMAD-X les fait ─────────────────────────────

    private static ADObject Get(ADObject d, string name, ADObjectType type) => Flatten(d).Single(o => o.Name == name && o.Type == type);

    /// <summary>
    /// Un objet créé prend le tier de son conteneur ; une GPO et une PSO n'en ont pas (MainWindowViewModel.Edit). Il est créé
    /// à l'instant de la correction, comme dans SMAD-X où sa date de création est l'heure du poste.
    /// </summary>
    private static ADObject Create(ADObject parent, string name, ADObjectType type)
    {
        var o = new ADObject(name, type)
        {
            Parent = parent,
            Tier = type is ADObjectType.Policy or ADObjectType.PasswordSettingsObject ? null : parent.Tier,
            CreatedDate = Now
        };
        parent.Children.Add(o);
        o.UpdateDistinguishedName();
        return o;
    }

    /// <summary>Couper, coller : l'objet garde son tier, ou prend celui de son nouveau conteneur s'il n'en a pas.</summary>
    private static void Move(ADObject o, ADObject target)
    {
        o.Parent!.Children.Remove(o);
        o.Parent = target;
        target.Children.Add(o);
        o.Tier ??= target.Tier;
        o.UpdateDistinguishedNameTree();
    }

    private static ADObject Users(ADObject d) => Get(d, "Users", ADObjectType.Container);
    private static ADObject Ou(ADObject d, string name) => Get(d, name, ADObjectType.OrganizationalUnit);
    private static ADObject User(ADObject d, string name) => Get(d, name, ADObjectType.User);
    private static ADObject Group(ADObject d, string name) => Get(d, name, ADObjectType.Group);

    /// <summary>Ce que fait l'apprenant dans chaque exercice.</summary>
    private static void Solve(int number, Names n, ADObject d)
    {
        switch (number)
        {
            case 1:
                Create(Users(d), n.Alice, ADObjectType.User);
                break;
            case 2:
                Create(Users(d), n.Lucas, ADObjectType.User);
                Create(Users(d), n.GAccounting, ADObjectType.Group);
                User(d, n.Alice).MemberOf.Add(n.GAccounting);
                User(d, n.Lucas).MemberOf.Add(n.GAccounting);
                Create(Users(d), n.Announcements, ADObjectType.Group).GroupCategory = ADGroupCategory.Distribution;
                Create(Users(d), n.GFileServers, ADObjectType.Group);
                Get(d, "SEA-SVR1", ADObjectType.Computer).MemberOf.Add(n.GFileServers);
                Create(Get(d, "Managed Service Accounts", ADObjectType.Container), "gmsa-sql", ADObjectType.GMSA);
                break;
            case 3:
                Group(d, n.GAccounting).GroupScope = ADGroupScope.Global;
                Group(d, n.GManagement).GroupCategory = ADGroupCategory.Security;
                Create(Users(d), n.DlModify, ADObjectType.Group).GroupScope = ADGroupScope.DomainLocal;
                Group(d, n.GAccounting).MemberOf.Add(n.DlModify);
                Group(d, n.GManagement).MemberOf.Add(n.DlRead);
                User(d, n.Lucas).MemberOf.Remove(n.DlRead);
                break;
            case 4:
                var people = Create(d, n.OuUsers, ADObjectType.OrganizationalUnit);
                var groups = Create(d, n.OuGroups, ADObjectType.OrganizationalUnit);
                var computers = Create(d, n.OuComputers, ADObjectType.OrganizationalUnit);
                var accounting = Create(people, n.OuAccounting, ADObjectType.OrganizationalUnit);
                var management = Create(people, n.OuManagement, ADObjectType.OrganizationalUnit);
                var it = Create(people, n.OuIt, ADObjectType.OrganizationalUnit);
                var global = Create(groups, n.OuGlobal, ADObjectType.OrganizationalUnit);
                var domainLocal = Create(groups, n.OuDomainLocal, ADObjectType.OrganizationalUnit);
                var workstations = Create(computers, n.OuWorkstations, ADObjectType.OrganizationalUnit);
                var servers = Create(computers, n.OuServers, ADObjectType.OrganizationalUnit);
                Move(User(d, n.Alice), accounting);
                Move(User(d, n.Lucas), accounting);
                Move(User(d, n.Hugo), management);
                Move(User(d, n.Emma), management);
                Move(User(d, n.Nathan), it);
                foreach (var name in new[] { n.GAccounting, n.GManagement, n.GFileServers, n.Announcements }) Move(Group(d, name), global);
                foreach (var name in new[] { n.DlRead, n.DlModify }) Move(Group(d, name), domainLocal);
                Move(Get(d, "SEA-CL1", ADObjectType.Computer), workstations);
                Move(Get(d, "SEA-CL2", ADObjectType.Computer), workstations);
                Move(Get(d, "SEA-SVR1", ADObjectType.Computer), servers);
                workstations.LinkedGPOs.Add(n.Gpo);
                break;
            case 5:
                var pso = Create(Get(d, "Password Settings Container", ADObjectType.Container), "PSO_Admins", ADObjectType.PasswordSettingsObject);
                pso.PSOPrecedence = 10;
                pso.PSOMinPasswordLength = 15;
                pso.PSOMaxPasswordAgeDays = 180;
                pso.PSOAppliesTo.Add("Domain Admins");
                break;
            case 6:
                var london = Create(d, n.OuLondon, ADObjectType.OrganizationalUnit);
                var londonUsers = Create(london, n.OuLondonUsers, ADObjectType.OrganizationalUnit);
                var londonComputers = Create(london, n.OuLondonComputers, ADObjectType.OrganizationalUnit);
                Move(User(d, n.Chloe), londonUsers);
                Move(User(d, n.Paul), londonUsers);
                Move(Get(d, "LON-CL1", ADObjectType.Computer), londonComputers);
                Create(Ou(d, n.OuGlobal), n.GLondon, ADObjectType.Group);
                User(d, n.Chloe).MemberOf.Add(n.GLondon);
                User(d, n.Paul).MemberOf.Add(n.GLondon);
                Create(Ou(d, n.OuDomainLocal), n.DlLondon, ADObjectType.Group).GroupScope = ADGroupScope.DomainLocal;
                Group(d, n.GLondon).MemberOf.Add(n.DlLondon);
                londonComputers.LinkedGPOs.Add(n.Gpo);
                break;
        }
    }

    private (LabDefinition Lab, ADObject Start, ADObject Working) Prepare(string culture, int number)
    {
        var lab = Lab(culture, number);
        return (lab, _service.PrepareStart(lab, Now).Domain, _service.PrepareStart(lab, Now).Domain);
    }

    private static LabResult Grade(LabDefinition lab, ADObject start, ADObject working, IReadOnlyDictionary<string, LabAnswer>? answers = null) =>
        new LabGrader().Grade(lab, start, working, Now, answers);

    private static string Failures(LabResult result) =>
        string.Join("\n", result.Objectives.Where(o => !o.Passed).Select(o => $"{o.Objective.Id} : {o.Feedback}"));

    /// <summary>Les bonnes réponses, telles que le corrigé de l'exercice les donne.</summary>
    private static Dictionary<string, LabAnswer> KeyAnswers(LabDefinition lab) => lab.Questions.ToDictionary(q => q.Id, q => q.Kind switch
    {
        LabQuestionKind.Matching => new LabAnswer { Matches = q.Prompts!.ToDictionary(p => p.Id, p => p.Match!) },
        LabQuestionKind.Text => new LabAnswer { Text = q.AcceptedAnswers![0] },
        _ => new LabAnswer { Choices = q.Choices.Where(c => c.Correct).Select(c => c.Id).ToList() }
    });

    // ─── La série ───────────────────────────────────────────────────────────────

    [Fact]
    public void Series_IsSixLabsPerLanguage_InTheOrderOfTheCourse()
    {
        foreach (var culture in new[] { "fr-FR", "en-US" })
        {
            var series = Series(culture);
            var prefix = culture == "fr-FR" ? "decouverte" : "discovery";
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"{prefix}-{i:00}-"), series.Select(l => l.Id[..(prefix.Length + 4)]));
            // Le menu trie par niveau puis par titre : « AD1 » à « AD6 » gardent l'ordre du cours
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"AD{i}"), series.Select(l => l.Title.Resolve(culture)[..3]));
            Assert.Equal(series.Select(l => l.Id), series.OrderBy(l => l.Level).ThenBy(l => l.Title.Resolve("fr-FR"), StringComparer.CurrentCulture).Select(l => l.Id));
            Assert.All(series, l =>
            {
                Assert.Equal("contoso.local", l.Start.Domain.Name);
                Assert.Equal(WindowsServerVersion.Server2022, l.Start.Domain.ServerVersion);
                Assert.Equal(LabDefinition.CurrentFormatVersion, l.FormatVersion); // vérifications de découverte : format v4
                Assert.NotEmpty(l.Questions);
            });
        }
    }

    [Fact]
    public void Series_StartsFromAHealthyDomain_ExceptThePsoLab()
    {
        foreach (var culture in new[] { "fr-FR", "en-US" })
            for (var i = 1; i <= 6; i++)
            {
                var lab = Lab(culture, i);
                var rules = new ADSecurityAuditService().Run(_service.PrepareStart(lab, Now).Domain, Now).Findings.Select(f => f.Rule.Id).Distinct();
                // AD5 : l'administrateur hérite de la PSO faible du support, c'est ce que l'exercice corrige
                Assert.Equal(i == 5 ? ["PWD-09"] : [], rules);
            }
    }

    [Fact]
    public void Menu_ShowsTheSeriesInTheInterfaceLanguage()
    {
        var loc = LocalizationService.Instance;
        var previous = loc.CurrentCulture.Name;
        try
        {
            var vm = new MainWindowViewModel(new FakeDialogService());
            loc.SetLanguage("fr-FR");
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"decouverte-{i:00}-"), vm.DiscoveryLabs.Select(l => l.Lab.Id[..14]));
            Assert.DoesNotContain(vm.BuiltInLabs, l => l.Lab.Category != null);

            loc.SetLanguage("en-US");
            Assert.Equal(Enumerable.Range(1, 6).Select(i => $"discovery-{i:00}-"), vm.DiscoveryLabs.Select(l => l.Lab.Id[..13]));
        }
        finally
        {
            loc.SetLanguage(previous);
        }
    }

    [Theory]
    [MemberData(nameof(Labs))]
    public void Lab_IsNotSolvedAtStart(string culture, int number)
    {
        var (lab, start, working) = Prepare(culture, number);
        var result = Grade(lab, start, working);
        Assert.False(result.ObjectivesCompleted);
        Assert.Equal(0, result.Points);
    }

    [Theory]
    [MemberData(nameof(Labs))]
    public void Lab_IsSolvedWithTheGesturesOfSmadx_AndItsAnswerKey(string culture, int number)
    {
        var (lab, start, working) = Prepare(culture, number);
        Solve(number, NamesOf(culture), working);

        var result = Grade(lab, start, working, KeyAnswers(lab));

        Assert.True(result.ObjectivesCompleted, Failures(result));
        Assert.True(result.Completed);
        Assert.Equal(lab.MaxPoints, result.Points);
        // Rien de ce que fait l'apprenant ne fait remonter un constat (le cloisonnement, hors sujet ici, compris)
        Assert.Empty(new ADSecurityAuditService().Run(working, Now).Findings.Select(f => $"{f.Rule.Id} {f.Object.Name} {f.Detail}"));
    }

    [Theory]
    [MemberData(nameof(Labs))]
    public void Lab_EachStartIsThePreviousLabSolved(string culture, int number)
    {
        if (number == 1) return;
        var (_, _, previous) = Prepare(culture, number - 1);
        Solve(number - 1, NamesOf(culture), previous);
        var start = Prepare(culture, number).Start;

        // Ce que l'exercice précédent devait faire est là, au même endroit. La suite ajoute ses propres objets et ses appartenances :
        // les erreurs du stagiaire au départ d'AD3, le groupe du support au départ d'AD5.
        foreach (var o in Flatten(previous).Where(o => o.Parent != null))
        {
            var same = Flatten(start).SingleOrDefault(x => x.Name == o.Name && x.Type == o.Type);
            Assert.True(same != null, $"{o.Name} manque au départ de l'exercice {number}");
            Assert.Equal(o.Parent!.Name, same.Parent!.Name);
            Assert.Subset(same.MemberOf.ToHashSet(), o.MemberOf.ToHashSet());
            Assert.Equal(o.LinkedGPOs.Order(), same.LinkedGPOs.Order());
        }
    }

    // ─── Les raccourcis refusés ───────────────────────────────────────────────────

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void MovingTheDomainController_BreaksTheGuard(string culture)
    {
        var (lab, start, working) = Prepare(culture, 4);
        Solve(4, NamesOf(culture), working);
        Move(Get(working, "DC01", ADObjectType.Computer), Ou(working, NamesOf(culture).OuServers));

        var result = Grade(lab, start, working);

        Assert.False(result.ObjectivesCompleted);
        Assert.Contains(result.Objectives, o => o.Objective.Guard && !o.Passed && o.Objective.Check.Object == "DC01");
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void ScopesLab_TakingSomeoneOutOfTheirGlobalGroup_BreaksTheGuard(string culture)
    {
        var n = NamesOf(culture);
        var (lab, start, working) = Prepare(culture, 3);
        Solve(3, n, working);
        User(working, n.Lucas).MemberOf.Remove(n.GAccounting);

        var result = Grade(lab, start, working);

        Assert.False(result.ObjectivesCompleted);
        Assert.Contains(result.Objectives, o => o.Objective.Guard && !o.Passed && o.Objective.Check.Object == n.Lucas);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void PsoLab_ANewPsoWithoutPrecedence_LosesToTheHelpDeskPso(string culture)
    {
        var (lab, start, working) = Prepare(culture, 5);
        // Créée comme dans SMAD-X et appliquée, mais sans régler sa priorité : PSO_Support (priorité 20) l'emporte encore
        var pso = Create(Get(working, "Password Settings Container", ADObjectType.Container), "PSO_Admins", ADObjectType.PasswordSettingsObject);
        pso.PSOMinPasswordLength = 15;
        pso.PSOAppliesTo.Add("Domain Admins");

        var result = Grade(lab, start, working);
        Assert.True(result.Objectives.Single(o => o.Objective.Id == "o1").Passed);
        Assert.False(result.Objectives.Single(o => o.Objective.Id == "o2").Passed);

        pso.PSOPrecedence = 10;
        Assert.True(Grade(lab, start, working).ObjectivesCompleted, Failures(Grade(lab, start, working)));
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void PsoLab_StrengtheningTheHelpDeskPso_OrLeavingDomainAdmins_IsRefused(string culture)
    {
        var n = NamesOf(culture);
        var (lab, start, working) = Prepare(culture, 5);
        var support = Get(working, "PSO_Support", ADObjectType.PasswordSettingsObject);
        support.PSOMinPasswordLength = 15;
        support.PSOMaxPasswordAgeDays = 180;
        Create(Get(working, "Password Settings Container", ADObjectType.Container), "PSO_Admins", ADObjectType.PasswordSettingsObject).PSOAppliesTo.Add("Domain Admins");
        Assert.False(Grade(lab, start, working).ObjectivesCompleted);

        (lab, start, working) = Prepare(culture, 5);
        User(working, n.Admin).MemberOf.Remove("Domain Admins");
        Create(Get(working, "Password Settings Container", ADObjectType.Container), "PSO_Admins", ADObjectType.PasswordSettingsObject).PSOAppliesTo.Add("Domain Admins");
        var result = Grade(lab, start, working);
        Assert.False(result.ObjectivesCompleted);
        Assert.Contains(result.Objectives, o => o.Objective.Guard && !o.Passed && o.Objective.Check.Object == n.Admin);
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("en-US")]
    public void ReviewLab_UnlinkingTheGpoFromTheHeadOffice_BreaksTheGuard(string culture)
    {
        var n = NamesOf(culture);
        var (lab, start, working) = Prepare(culture, 6);
        Solve(6, n, working);
        Ou(working, n.OuWorkstations).LinkedGPOs.Remove(n.Gpo);

        var result = Grade(lab, start, working);

        Assert.False(result.ObjectivesCompleted);
        Assert.Contains(result.Objectives, o => o.Objective.Guard && !o.Passed && o.Objective.Check.Type == LabCheckType.GpoLinked);
    }
}
