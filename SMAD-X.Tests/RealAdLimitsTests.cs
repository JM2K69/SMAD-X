using SMADX.Models;
using SMADX.Services;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Ce qu'un vrai AD impose et que SMAD-X suit : groupe principal, droits limités à une classe d'objets, PSO réservées aux
/// groupes globaux de sécurité, noms d'ouverture de session uniques et courts, GPO et liens désactivés.
/// </summary>
public class RealAdLimitsTests
{
    private static readonly DateTime Now = new(2027, 1, 1);

    public RealAdLimitsTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    /// <summary>Domaine neuf, avec une OU Corp : alice, un groupe Support et un serveur SRV01.</summary>
    private static ADObject Domain()
    {
        var domain = new ADDataService().CreateFreshDomainStructure("corp.local");
        var corp = Add(domain, new ADObject("Corp", ADObjectType.OrganizationalUnit));
        Add(corp, new ADObject("alice", ADObjectType.User));
        Add(corp, new ADObject("Support", ADObjectType.Group) { GroupScope = ADGroupScope.Global, GroupCategory = ADGroupCategory.Security });
        Add(corp, new ADObject("SRV01", ADObjectType.Computer));
        UpdateDns(domain);
        return domain;
    }

    private static List<AuditFinding> Audit(ADObject domain, string rule) =>
        new ADSecurityAuditService().Run(domain, Now).Findings.Where(f => f.Rule.Id == rule).ToList();

    // ─── Groupe principal ───────────────────────────────────────────────────

    [Theory]
    [InlineData("Domain Users")]
    [InlineData("Domain Computers")]
    [InlineData("Domain Guests")]
    public void EveryonesGroup_InAPrivilegedGroup_IsReportedOnce(string group)
    {
        var domain = Domain();
        Assert.Empty(Audit(domain, "PRIV-06"));

        var nested = Add(Find(domain, "Corp"), new ADObject("Imbrique", ADObjectType.Group) { GroupScope = ADGroupScope.Global, GroupCategory = ADGroupCategory.Security });
        nested.MemberOf.Add("Domain Admins");
        Find(domain, group).MemberOf.Add("Imbrique");

        Assert.Equal(group, Assert.Single(Audit(domain, "PRIV-06")).Object.Name);
        // adminCount ne suit pas le groupe principal : chaque compte n'est pas signalé à son tour
        Assert.DoesNotContain(Audit(domain, "PRIV-01"), f => f.Object.Name == "alice");
    }

    [Fact]
    public void DomainUsers_InDomainAdmins_OpensAPathToAnyUser_AndMakesAccountsPrivileged()
    {
        var domain = Domain();
        var alice = Find(domain, "alice");
        Assert.False(new AuditContext(domain, Now).IsPrivileged(alice));
        Assert.DoesNotContain(new AttackPathService(domain, Now).PathsToDomainControl(), p => p.Start.IsAnyUser);

        Find(domain, "Domain Users").MemberOf.Add("Domain Admins");

        Assert.True(new AuditContext(domain, Now).IsPrivileged(alice));
        Assert.Contains(new AttackPathService(domain, Now).PathsToDomainControl(), p => p.Start.IsAnyUser);
        alice.ServicePrincipalNames.Add("HTTP/intranet");
        Assert.Contains(Audit(domain, "KRB-01"), f => f.Object.Name == "alice");
    }

    [Fact]
    public void ProposedFix_TakesEveryonesGroupOut()
    {
        var domain = Domain();
        Find(domain, "Domain Users").MemberOf.Add("Domain Admins");
        var lab = new LabDefinition
        {
            Id = "tous", Language = "fr-FR", ReferenceDate = Now, Title = LocalizedText.Of("T", "T"), Statement = LocalizedText.Of("S", "S"),
            Start = new ADRootDocument { Domain = domain },
            Objectives = [new LabObjective { Id = "o", Points = 1, Title = LocalizedText.Of("o", "o"), Hint = LocalizedText.Of("p", "l"), Check = new LabCheck { Type = LabCheckType.RuleClear, RuleId = "PRIV-06" } }]
        };

        var solution = new LabService().PrepareSolution(lab, LabSolver.Propose(lab).Solution, Now).Domain;

        Assert.Empty(Audit(solution, "PRIV-06"));
        Assert.DoesNotContain("Domain Admins", Find(solution, "Domain Users").MemberOf);
    }

    // ─── Droits limités à une classe ────────────────────────────────────────

    [Theory]
    [InlineData("GenericAll", true, true, true)]
    [InlineData("GenericAll:user", true, false, false)]
    [InlineData("GenericAll:group", false, true, false)]
    [InlineData("WriteDacl:user", true, false, false)]
    public void ARightLimitedToAClass_ReachesOnlyItsObjects(string right, bool user, bool group, bool computer)
    {
        var domain = Domain();
        var corp = Find(domain, "Corp");
        Add(corp, new ADObject("Cible", ADObjectType.Group) { GroupScope = ADGroupScope.Global, GroupCategory = ADGroupCategory.Security });
        corp.Delegations.Add(new ADDelegation
        {
            TrusteeName = "Support", TargetDN = corp.DistinguishedName, Right = right,
            RightCategory = right.StartsWith("WriteDacl") ? RightCategory.WriteDacl : RightCategory.FullControl
        });
        var delegation = corp.Delegations[^1];

        Assert.Equal((user, group, computer), (delegation.Reaches(Find(domain, "alice")), delegation.Reaches(Find(domain, "Cible")), delegation.Reaches(Find(domain, "SRV01"))));

        // Et le chemin d'attaque suit : SRV01 devient administrateur, le groupe Support n'y arrive que si son droit l'atteint
        Find(domain, "SRV01").MemberOf.Add("Domain Admins");
        Assert.Equal(computer, new AttackPathService(domain, Now).PathFrom(Find(domain, "Support")) != null);
    }

    // ─── PSO ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ADGroupScope.Global, ADGroupCategory.Security, true)]
    [InlineData(ADGroupScope.DomainLocal, ADGroupCategory.Security, false)]
    [InlineData(ADGroupScope.Universal, ADGroupCategory.Security, false)]
    [InlineData(ADGroupScope.Global, ADGroupCategory.Distribution, false)]
    public void APso_OnlyCountsOnAGlobalSecurityGroup(ADGroupScope scope, ADGroupCategory category, bool applies)
    {
        var domain = Domain();
        var group = Find(domain, "Support");
        (group.GroupScope, group.GroupCategory) = (scope, category);
        Find(domain, "alice").MemberOf.Add("Support");
        var pso = Add(Find(domain, "Password Settings Container"), new ADObject("PSO-Support", ADObjectType.PasswordSettingsObject) { PSOPrecedence = 1, PSOMinPasswordLength = 20 });
        pso.PSOAppliesTo.Add("Support");

        Assert.Equal(applies, new AuditContext(domain, Now).EffectivePasswordPolicy(Find(domain, "alice")) == pso);

        var check = new LabCheck { Type = LabCheckType.PsoAppliesTo, Object = "PSO-Support", Target = "Support" };
        var result = Grade(check, domain);
        Assert.Equal(applies, result.Passed);
        if (!applies) Assert.Contains("groupe global de sécurité", result.Feedback);
    }

    private static LabObjectiveResult Grade(LabCheck check, ADObject domain) =>
        new LabGrader().Grade(new LabDefinition { Objectives = [new LabObjective { Id = "o", Points = 1, Check = check }] }, domain, domain, Now).Objectives[0];

    // ─── Noms ───────────────────────────────────────────────────────────────

    [Fact]
    public void ALogonName_IsUniqueInTheWholeDomain()
    {
        var domain = Domain();
        var other = Add(domain, new ADObject("Ailleurs", ADObjectType.OrganizationalUnit));
        var bob = Add(other, new ADObject("bob", ADObjectType.User));

        var error = ADDomainEditor.Rename(domain, bob, "ALICE", null, out _);
        Assert.Contains("unique dans tout le domaine", error);
        Assert.Contains("« Corp »", error);
        Assert.Equal("bob", bob.Name);
        // Un groupe et un utilisateur partagent les mêmes noms ; un ordinateur a les siens (SRV01$), et une OU n'en a pas
        Assert.NotNull(ADDomainEditor.CheckName(domain, other, ADObjectType.Group, "alice"));
        Assert.NotNull(ADDomainEditor.CheckName(domain, other, ADObjectType.GMSA, "srv01"));
        Assert.Null(ADDomainEditor.CheckName(domain, other, ADObjectType.Computer, "alice"));
        Assert.Null(ADDomainEditor.CheckName(domain, other, ADObjectType.OrganizationalUnit, "Corp"));
    }

    [Theory]
    [InlineData(ADObjectType.User, 20, "20 au plus")]
    [InlineData(ADObjectType.Computer, 15, "15 au plus")]
    [InlineData(ADObjectType.GMSA, 15, "15 au plus")]
    [InlineData(ADObjectType.Group, 64, "64")]
    public void ALogonName_HasTheLengthAdAccepts(ADObjectType type, int max, string message)
    {
        var domain = Domain();
        Assert.Null(ADDomainEditor.CheckName(domain, null, type, new string('a', max)));
        Assert.Contains(message, ADDomainEditor.CheckName(domain, null, type, new string('a', max + 1)));
    }

    [Fact]
    public void FreeNames_StayShort_AndUniqueInTheDomain()
    {
        var domain = Domain();
        var (corp, other) = (Find(domain, "Corp"), Add(domain, new ADObject("Ailleurs", ADObjectType.OrganizationalUnit)));
        string Create(ADObject parent, ADObjectType type, string name) => Add(parent, new ADObject(ADDomainEditor.FreeName(domain, parent, type, name), type)).Name;

        Assert.Equal(["PC-001", "PC-002"], new[] { Create(corp, ADObjectType.Computer, "PC-001"), Create(other, ADObjectType.Computer, "PC-001") });
        Assert.Equal("alice-2", Create(other, ADObjectType.User, "alice"));
        var copies = Enumerable.Range(0, 3).Select(_ => Create(other, ADObjectType.User, "jean-baptiste.durand (Copy)")).ToList();
        Assert.Equal(3, copies.Distinct().Count());
        Assert.All(copies, n => Assert.Null(new ADValidationService().ValidateName(ADObjectType.User, n, out var error) ? null : error));
        foreach (var type in Enum.GetValues<ADObjectType>())
            Assert.True(new ADValidationService().SuggestName(type).Length <= ADValidationService.MaxNameLength(type), $"{type}");
    }

    [Fact]
    public void AnOldFile_IsOpenedAsIs_AndItsRefusedNamesAreListed()
    {
        var domain = Domain();
        Assert.Empty(ADDomainEditor.RefusedNames(domain));

        var corp = Find(domain, "Corp");
        var twin = Add(Add(domain, new ADObject("Ailleurs", ADObjectType.OrganizationalUnit)), new ADObject("Alice", ADObjectType.Group));
        var lengthy = Add(corp, new ADObject("SERVEUR-DE-FICHIERS", ADObjectType.Computer));

        Assert.Equal(new[] { "Alice", "SERVEUR-DE-FICHIERS" }.Order(), ADDomainEditor.RefusedNames(domain).Select(o => o.Name).Order(), StringComparer.OrdinalIgnoreCase);
        // L'objet garde son nom tant qu'on ne le change pas
        Assert.Null(ADDomainEditor.Rename(domain, lengthy, "SERVEUR-DE-FICHIERS", null, out _));
        Assert.Equal("Alice", twin.Name);
    }

    [Fact]
    public void NoShippedLab_HasANameAdWouldRefuse()
    {
        foreach (var lab in new LabService().BuiltInLabs())
            Assert.True(ADDomainEditor.RefusedNames(lab.Start.Domain) is { Count: 0 }, $"{lab.Id} : {string.Join(", ", ADDomainEditor.RefusedNames(lab.Start.Domain).Select(o => o.Name))}");
    }

    // ─── GPO et liens désactivés ────────────────────────────────────────────

    private static ADObject Gpo(ADObject domain, string name = "G-Ecran")
    {
        var gpo = Add(Find(domain, "Policies"), new ADObject(name, ADObjectType.Policy));
        gpo.GpoSettings = new() { ["NoRun"] = GpoSetting.Enabled, ["NoMulticastNames"] = GpoSetting.Enabled };
        Find(domain, "Corp").LinkedGPOs.Add(name);
        return gpo;
    }

    private static (GpoRefusal Computer, GpoRefusal User) Refusals(ADObject domain)
    {
        var report = new AuditContext(domain, Now).Policies.Resultant(Find(domain, "SRV01"), Find(domain, "alice"));
        return (report.ComputerLinks.Single(l => l.Gpo.Name == "G-Ecran").Refusal, report.UserLinks.Single(l => l.Gpo.Name == "G-Ecran").Refusal);
    }

    [Theory]
    [InlineData(null, GpoRefusal.None, GpoRefusal.None)]
    [InlineData(GpoStatus.UserSettingsDisabled, GpoRefusal.None, GpoRefusal.GpoDisabled)]
    [InlineData(GpoStatus.ComputerSettingsDisabled, GpoRefusal.GpoDisabled, GpoRefusal.None)]
    [InlineData(GpoStatus.AllSettingsDisabled, GpoRefusal.GpoDisabled, GpoRefusal.GpoDisabled)]
    public void AGpoStatus_TurnsOffItsHalf(GpoStatus? status, GpoRefusal computer, GpoRefusal user)
    {
        var domain = Domain();
        Gpo(domain).GpoStatus = status;

        Assert.Equal((computer, user), Refusals(domain));
    }

    [Fact]
    public void ADisabledLink_AppliesNothing_EvenEnforced_AndIsGradedAsSuch()
    {
        var domain = Domain();
        var corp = Find(domain, "Corp");
        var gpo = Gpo(domain);
        gpo.Delegations.Add(new ADDelegation { TrusteeName = "Domain Users", TargetDN = gpo.DistinguishedName, Right = "WriteDacl", RightCategory = RightCategory.WriteDacl });
        Find(domain, "alice").MemberOf.Add("Domain Admins");
        var linked = new LabCheck { Type = LabCheckType.GpoLinked, Object = "G-Ecran", Container = "Corp" };
        Assert.True(Grade(linked, domain).Passed);
        Assert.Contains(new AttackPathService(domain, Now).PathsToDomainControl(), p => p.Start.IsAnyUser);

        corp.SetEnforced("G-Ecran", true);
        corp.SetLinkDisabled("G-Ecran", true);

        Assert.Equal((GpoRefusal.LinkDisabled, GpoRefusal.LinkDisabled), Refusals(domain));
        Assert.Contains("le lien est désactivé", Grade(linked, domain).Feedback);
        Assert.Equal("G-Ecran (Enforced) (lien désactivé)", corp.LinkLabel("G-Ecran"));
        // Qui contrôle la GPO ne peut pas réactiver son lien : il est sur l'OU
        Assert.DoesNotContain(new AttackPathService(domain, Now).PathsToDomainControl(), p => p.Start.IsAnyUser);

        // Copie et enregistrement gardent les deux états ; un fichier sans lien désactivé ne change pas de contenu
        Assert.Equal(["G-Ecran"], corp.Clone().DisabledGPOs);
        corp.Unlink("G-Ecran");
        Assert.Null(corp.DisabledGPOs);
        Assert.DoesNotContain("DisabledGPOs", System.Text.Json.JsonSerializer.Serialize(new ADRootDocument { Domain = domain }, ADDataService.SerializerOptions));
    }
}
