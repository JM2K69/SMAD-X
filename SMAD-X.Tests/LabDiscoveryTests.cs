using System.Text.Json.Nodes;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Services.Tiering;
using SMADX.Studio.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Vérifications de découverte d'Active Directory : un objet rangé dans une OU, l'étendue et le type d'un groupe, une
/// GPO liée, une PSO appliquée. Corrigées, validées, atteintes par la solution proposée, écrites au format v4 et éditées
/// dans Studio.
/// </summary>
public class LabDiscoveryTests
{
    private static readonly DateTime Now = new(2026, 12, 8);

    public LabDiscoveryTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        LocalizationService.Instance.SetLanguage("fr-FR");
    }

    /// <summary>corp.local : Paris (et sa sous-OU Comptabilité), Lyon, deux groupes, une GPO et une PSO.</summary>
    private static ADObject Domain()
    {
        var domain = new ADObject("corp.local", ADObjectType.Domain);
        var paris = Add(domain, new ADObject("Paris", ADObjectType.OrganizationalUnit));
        var compta = Add(paris, new ADObject("Comptabilité", ADObjectType.OrganizationalUnit));
        var lyon = Add(domain, new ADObject("Lyon", ADObjectType.OrganizationalUnit));
        Add(compta, new ADObject("alice", ADObjectType.User));
        Add(lyon, new ADObject("bob", ADObjectType.User));
        // Étendue et type non renseignés : globale et sécurité, comme les affiche SMAD-X
        Add(paris, new ADObject("GG-Compta", ADObjectType.Group));
        Add(paris, new ADObject("DL-Imprimantes", ADObjectType.Group) { GroupScope = ADGroupScope.DomainLocal, GroupCategory = ADGroupCategory.Security });
        var policies = Add(domain, new ADObject("Policies", ADObjectType.Container));
        Add(policies, new ADObject("GPO-Ecran", ADObjectType.Policy));
        var settings = Add(domain, new ADObject("Password Settings Container", ADObjectType.Container));
        Add(settings, new ADObject("PSO-Compta", ADObjectType.PasswordSettingsObject));
        UpdateDns(domain);
        return domain;
    }

    private static LabObjectiveResult Grade(LabCheck check, ADObject current)
    {
        var lab = new LabDefinition { Objectives = [new LabObjective { Id = "o", Points = 1, Check = check }] };
        return new LabGrader().Grade(lab, Domain(), current, Now).Objectives[0];
    }

    private static LabObjective Objective(string id, LabCheck check, bool guard = false) => new()
    {
        Id = id, Points = guard ? 0 : 1, Guard = guard, Check = check,
        Title = LocalizedText.Of(id, id), Hint = LocalizedText.Of("piste", "lead")
    };

    private static LabDefinition Lab(ADObject? start, params LabObjective[] objectives) => new()
    {
        Id = "decouverte", Language = "fr-FR", ReferenceDate = Now,
        Title = LocalizedText.Of("Découverte", "Discovery"), Statement = LocalizedText.Of("Rangez le domaine.", "Tidy up the domain."),
        Start = new ADRootDocument { Domain = start ?? Domain() }, Objectives = [.. objectives]
    };

    // ─── Correction ─────────────────────────────────────────────────────────

    [Fact]
    public void InContainer_AcceptsAnOuBelow_UnlessDirectIsRequired()
    {
        var domain = Domain();
        LabCheck In(string container, bool effective = true) => new() { Type = LabCheckType.InContainer, Object = "alice", Container = container, Effective = effective };

        Assert.True(Grade(In("Comptabilité", effective: false), domain).Passed);
        Assert.True(Grade(In("Paris"), domain).Passed);
        Assert.True(Grade(In("corp.local"), domain).Passed);
        Assert.True(Grade(In("OU=Comptabilité,OU=Paris,DC=corp,DC=local", effective: false), domain).Passed);

        var direct = Grade(In("Paris", effective: false), domain);
        Assert.False(direct.Passed);
        Assert.Contains("pas directement", direct.Feedback);
        Assert.Contains("Comptabilité", direct.Feedback);

        var elsewhere = Grade(In("Lyon"), domain);
        Assert.False(elsewhere.Passed);
        Assert.Contains("« alice » n'est pas dans « Lyon »", elsewhere.Feedback);
        Assert.Contains("introuvable", Grade(In("Marseille"), domain).Feedback);

        // Déplacée dans SMAD-X (couper, coller) : l'objectif est atteint
        TierMigrationService.Move(Find(domain, "alice"), Find(domain, "Lyon"));
        Assert.True(Grade(In("Lyon", effective: false), domain).Passed);
    }

    [Fact]
    public void GroupScopeAndCategory_ReadAMissingValueAsGlobalSecurity()
    {
        var domain = Domain();
        LabCheck Scope(string group, ADGroupScope scope) => new() { Type = LabCheckType.GroupScopeIs, Object = group, Scope = scope };
        LabCheck Category(string group, ADGroupCategory category) => new() { Type = LabCheckType.GroupCategoryIs, Object = group, Category = category };

        Assert.True(Grade(Scope("GG-Compta", ADGroupScope.Global), domain).Passed);
        Assert.True(Grade(Scope("DL-Imprimantes", ADGroupScope.DomainLocal), domain).Passed);
        var universal = Grade(Scope("GG-Compta", ADGroupScope.Universal), domain);
        Assert.False(universal.Passed);
        Assert.Equal("L'étendue de « GG-Compta » est « Globale », attendu : « Universelle ».", universal.Feedback);

        Assert.True(Grade(Category("GG-Compta", ADGroupCategory.Security), domain).Passed);
        Assert.Contains("« Sécurité », attendu : « Distribution »", Grade(Category("GG-Compta", ADGroupCategory.Distribution), domain).Feedback);
        Find(domain, "GG-Compta").GroupCategory = ADGroupCategory.Distribution;
        Assert.True(Grade(Category("GG-Compta", ADGroupCategory.Distribution), domain).Passed);

        // Un utilisateur du même nom ne compte pas : seul un groupe a une étendue
        Assert.Contains("introuvable", Grade(Scope("alice", ADGroupScope.Global), domain).Feedback);
    }

    [Fact]
    public void GpoLinked_LooksAtTheLinksOfTheOuOrTheDomain()
    {
        var domain = Domain();
        LabCheck Linked(string container) => new() { Type = LabCheckType.GpoLinked, Object = "GPO-Ecran", Container = container };

        Assert.Equal("La GPO « GPO-Ecran » n'est pas liée à « Paris ».", Grade(Linked("Paris"), domain).Feedback);
        Find(domain, "Paris").LinkedGPOs.Add("gpo-ecran");
        Assert.True(Grade(Linked("Paris"), domain).Passed);
        // Liée à Paris, elle s'applique à Comptabilité par héritage, mais elle n'y est pas liée
        Assert.False(Grade(Linked("Comptabilité"), domain).Passed);

        domain.LinkedGPOs.Add("GPO-Ecran");
        Assert.True(Grade(Linked("corp.local"), domain).Passed);
        Assert.Contains("introuvable", Grade(new LabCheck { Type = LabCheckType.GpoLinked, Object = "GPO-Absente", Container = "Paris" }, domain).Feedback);
    }

    [Fact]
    public void PsoAppliesTo_IsDirect()
    {
        var domain = Domain();
        LabCheck Applies(string target) => new() { Type = LabCheckType.PsoAppliesTo, Object = "PSO-Compta", Target = target };
        Find(domain, "alice").MemberOf.Add("GG-Compta");
        Find(domain, "PSO-Compta").PSOAppliesTo.Add("GG-Compta");

        Assert.True(Grade(Applies("GG-Compta"), domain).Passed);
        // Elle atteint alice par son groupe, mais ne lui est pas appliquée directement
        Assert.Equal("La PSO « PSO-Compta » ne s'applique pas directement à « alice ».", Grade(Applies("alice"), domain).Feedback);
        Assert.Contains("introuvable", Grade(Applies("carol"), domain).Feedback);
    }

    [Fact]
    public void Guard_KeepsTheUserInItsOu()
    {
        // L'apprenant doit mettre alice dans GG-Compta ; la garde l'empêche de la sortir de Paris pour autant
        var lab = Lab(null,
            Objective("g1", new LabCheck { Type = LabCheckType.InContainer, Object = "alice", Container = "Paris" }, guard: true),
            Objective("o1", new LabCheck { Type = LabCheckType.MemberOf, Object = "alice", Group = "GG-Compta" }));
        var start = new LabService().PrepareStart(lab, Now).Domain;
        var work = new LabService().PrepareStart(lab, Now).Domain;
        Find(work, "alice").MemberOf.Add("GG-Compta");
        Assert.True(new LabGrader().Grade(lab, start, work, Now).ObjectivesCompleted);

        TierMigrationService.Move(Find(work, "alice"), Find(work, "Lyon"));
        var moved = new LabGrader().Grade(lab, start, work, Now);
        Assert.False(moved.Objectives.Single(r => r.Objective.Id == "o1").Passed);
        Assert.Equal(0, moved.Points);
    }

    // ─── Studio : description, garde, validation, solution proposée ─────────

    [Theory]
    [InlineData(LabCheckType.InContainer, "« alice » sous « Paris »", "\"alice\" under \"Paris\"")]
    [InlineData(LabCheckType.GroupScopeIs, "étendue de « alice » : Universelle", "scope of \"alice\": Universal")]
    [InlineData(LabCheckType.GroupCategoryIs, "type de « alice » : Distribution", "type of \"alice\": Distribution")]
    [InlineData(LabCheckType.GpoLinked, "GPO « alice » liée à « Paris »", "GPO \"alice\" linked to \"Paris\"")]
    [InlineData(LabCheckType.PsoAppliesTo, "PSO « alice » appliquée à « GG-Compta »", "PSO \"alice\" applied to \"GG-Compta\"")]
    public void Describe_AndGuard(LabCheckType type, string fr, string en)
    {
        var check = new LabCheck { Type = type, Object = "alice", Container = "Paris", Scope = ADGroupScope.Universal, Category = ADGroupCategory.Distribution, Target = "GG-Compta" };
        Assert.Equal(fr, LabAuthoring.Describe(check, "fr-FR"));
        Assert.Equal(en, LabAuthoring.Describe(check, "en-US"));
        Assert.True(LabAuthoring.CanBeGuard(check));
        Assert.False(LabAuthoring.CanBePartial(check));
        check.Effective = false;
        if (type == LabCheckType.InContainer)
            Assert.Equal("« alice » directement dans « Paris »", LabAuthoring.Describe(check, "fr-FR"));
    }

    [Fact]
    public void Validator_WarnsAboutObjectsToCreate_AndChecksTheFields()
    {
        var start = Domain();
        // Une deuxième OU Comptabilité, à Lyon
        Add(Find(start, "Lyon"), new ADObject("Comptabilité", ADObjectType.OrganizationalUnit)).UpdateDistinguishedName();
        var lab = Lab(start,
            Objective("create", new LabCheck { Type = LabCheckType.InContainer, Object = "carol", Container = "RH" }),
            Objective("guard", new LabCheck { Type = LabCheckType.InContainer, Object = "ghost", Container = "Paris" }, guard: true),
            Objective("twice", new LabCheck { Type = LabCheckType.GpoLinked, Object = "GPO-Ecran", Container = "Comptabilité" }),
            Objective("user", new LabCheck { Type = LabCheckType.InContainer, Object = "bob", Container = "alice" }),
            Objective("scope", new LabCheck { Type = LabCheckType.GroupScopeIs, Object = "GG-Compta" }),
            Objective("pso", new LabCheck { Type = LabCheckType.PsoAppliesTo, Object = "PSO-Compta" }));

        var issues = LabValidator.Validate(lab, "fr-FR", Now).Issues;
        IEnumerable<LabIssue> Of(string id) => issues.Where(i => i.ObjectiveId == id);

        // carol et l'OU RH n'existent pas encore : l'apprenant les crée, ce n'est qu'un avertissement
        Assert.Contains(Of("create"), i => i.Level == LabIssueLevel.Warning && i.Message.Contains("« carol »") && i.Message.Contains("doit le créer"));
        Assert.Contains(Of("create"), i => i.Level == LabIssueLevel.Warning && i.Message.Contains("« RH »"));
        Assert.DoesNotContain(Of("create"), i => i.Level == LabIssueLevel.Error);
        // Une garde protège un objet qui existe déjà
        Assert.Contains(Of("guard"), i => i.Level == LabIssueLevel.Error && i.Message == "« ghost » n'existe pas dans le domaine de départ.");
        Assert.Contains(Of("twice"), i => i.Level == LabIssueLevel.Warning && i.Message.Contains("2 conteneurs") && i.Message.Contains("OU=Comptabilité,OU=Paris,DC=corp,DC=local"));
        Assert.Contains(Of("user"), i => i.Level == LabIssueLevel.Error && i.Message.Contains("n'est ni une OU"));
        Assert.Contains(Of("scope"), i => i.Level == LabIssueLevel.Error && i.Message == "Précisez l'étendue attendue.");
        Assert.Contains(Of("pso"), i => i.Level == LabIssueLevel.Error && i.Message == "Précisez l'utilisateur ou le groupe.");
    }

    [Fact]
    public void ProposedSolution_MeetsEveryDiscoveryCheck_WithoutDeleting()
    {
        var lab = Lab(null,
            Objective("g1", new LabCheck { Type = LabCheckType.InContainer, Object = "alice", Container = "Paris" }, guard: true),
            Objective("o1", new LabCheck { Type = LabCheckType.InContainer, Object = "bob", Container = "Comptabilité", Effective = false }),
            Objective("o2", new LabCheck { Type = LabCheckType.GroupScopeIs, Object = "DL-Imprimantes", Scope = ADGroupScope.Universal }),
            Objective("o3", new LabCheck { Type = LabCheckType.GroupCategoryIs, Object = "DL-Imprimantes", Category = ADGroupCategory.Distribution }),
            Objective("o4", new LabCheck { Type = LabCheckType.GpoLinked, Object = "GPO-Ecran", Container = "Comptabilité" }),
            Objective("o5", new LabCheck { Type = LabCheckType.PsoAppliesTo, Object = "PSO-Compta", Target = "GG-Compta" }));

        var proposed = LabSolver.Propose(lab);
        var solution = new LabService().PrepareSolution(lab, proposed.Solution, Now).Domain;
        var report = LabValidator.Validate(lab, "fr-FR", Now, solution);

        Assert.False(report.HasErrors, string.Join("\n", report.Issues.Select(i => $"{i.Level} {i.ObjectiveId} {i.Message}")));
        Assert.True(report.Solution!.ObjectivesCompleted);
        Assert.Equal("OU=Comptabilité,OU=Paris,DC=corp,DC=local", Find(solution, "bob").Parent!.DistinguishedName);
        var ids = Flatten(proposed.Solution.Domain).Select(o => o.Id).ToHashSet();
        Assert.All(Flatten(lab.Start.Domain), o => Assert.Contains(o.Id, ids));
    }

    // ─── Format ─────────────────────────────────────────────────────────────

    [Fact]
    public void Format_IsV4_OnlyWhenADiscoveryCheckIsUsed()
    {
        var service = new LabService();
        var older = Lab(null, Objective("o", new LabCheck { Type = LabCheckType.MemberOf, Object = "bob", Group = "GG-Compta" }));
        var json = JsonNode.Parse(service.Serialize(older))!;
        // Lisible par SMAD-X 0.18 : format v3, et aucun des champs ajoutés
        Assert.Equal(3, (int)json["FormatVersion"]!);
        var check = json["Objectives"]![0]!["Check"]!.AsObject();
        Assert.False(check.ContainsKey("Container") || check.ContainsKey("Scope") || check.ContainsKey("Category"));

        var discovery = Lab(null, Objective("o", new LabCheck { Type = LabCheckType.GroupScopeIs, Object = "GG-Compta", Scope = ADGroupScope.Universal }));
        var written = service.Serialize(discovery);
        Assert.Equal(4, (int)JsonNode.Parse(written)!["FormatVersion"]!);
        Assert.Contains("\"Scope\": \"Universal\"", written);
        var read = service.Parse(written);
        Assert.Equal(ADGroupScope.Universal, read.Objectives[0].Check.Scope);

        // Un sujet d'examen sans « Vérifier » ne contient pas les vérifications : v3 suffit
        discovery.Exam = true;
        Assert.Equal(3, (int)JsonNode.Parse(service.SerializeSubject(discovery))!["FormatVersion"]!);

        // Un format plus récent est refusé avec un message clair
        var newer = JsonNode.Parse(written)!;
        newer["FormatVersion"] = LabDefinition.CurrentFormatVersion + 1;
        Assert.Contains($"v{LabDefinition.CurrentFormatVersion + 1}", Assert.Throws<LabFormatException>(() => service.Parse(newer.ToJsonString())).Message);
    }

    [Fact]
    public void Studio_ShowsTheFieldsOfEachDiscoveryCheck()
    {
        var item = new ObjectiveItem(new LabObjective { Check = new LabCheck { Type = LabCheckType.InContainer } }, () => "fr-FR");
        Assert.True(item.ShowObject && item.ShowObjectType && item.ShowContainer && item.ShowContainerEffective && item.ShowCreateHint);
        Assert.False(item.ShowGroup || item.ShowScope || item.ShowAppliesTo);

        item.CheckType = LabCheckType.GpoLinked;
        Assert.True(item.ShowContainer);
        Assert.False(item.ShowContainerEffective || item.ShowObjectType);
        item.CheckType = LabCheckType.GroupScopeIs;
        Assert.True(item.ShowScope && !item.ShowContainer);
        item.CheckType = LabCheckType.GroupCategoryIs;
        Assert.True(item.ShowCategory && !item.ShowScope);
        item.CheckType = LabCheckType.PsoAppliesTo;
        Assert.True(item.ShowAppliesTo && !item.ShowTarget);
        item.CheckType = LabCheckType.RuleClear;
        Assert.False(item.ShowCreateHint);

        item.Container = "  ";
        Assert.Null(item.Model.Check.Container);
        item.Scope = ADGroupScope.Universal;
        Assert.Equal(ADGroupScope.Universal, item.Model.Check.Scope);
    }
}
