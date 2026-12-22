using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>Vérifications d'exercice sur la stratégie résultante : GPO appliquée ou non, valeur d'un paramètre.</summary>
public class LabPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 22);
    private readonly ADRootDocument _document = new() { Domain = new ADDataService().CreateFreshDomainStructure("corp.local") };
    private readonly ADObject _sales, _gpo;

    public LabPolicyTests()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        TierConfigurationService.Instance.ResetToDefaults();
        _sales = Add(_document.Domain, new ADObject("Ventes", ADObjectType.OrganizationalUnit));
        Add(_sales, new ADObject("alice", ADObjectType.User));
        Add(_sales, new ADObject("PC-01", ADObjectType.Computer) { Tier = "Tier 2" });
        Add(_sales, new ADObject("GG-Ventes", ADObjectType.Group) { GroupScope = ADGroupScope.Global });
        _gpo = Add(Find(_document.Domain, "Policies"), new ADObject("G-Bureau", ADObjectType.Policy) { GpoSettings = new() { ["NoRun"] = GpoSetting.Enabled } });
        _document.Domain.LinkedGPOs.Add("G-Bureau");
    }

    private (bool, string) Evaluate(LabCheck check)
    {
        var lab = Lab(check);
        var result = new LabGrader().Grade(lab, _document.Domain, _document.Domain, Now).Objectives.Single();
        return (result.Passed, result.Feedback);
    }

    private LabDefinition Lab(params LabCheck[] checks) => new()
    {
        Id = "gpo", ReferenceDate = Now, Start = _document, Title = LocalizedText.Of("t", "t"), Statement = LocalizedText.Of("e", "e"),
        Objectives = checks.Select((c, i) => new LabObjective { Id = $"o{i + 1}", Title = LocalizedText.Of("t", "t"), Check = c }).ToList()
    };

    private static LabCheck Applies(string gpo = "G-Bureau") => new() { Type = LabCheckType.GpoApplies, Object = gpo, Target = "alice", Computer = "PC-01" };
    private static LabCheck NoRun(string? value) => new() { Type = LabCheckType.ResultantSetting, Setting = "NoRun", Value = value, Target = "alice", Computer = "PC-01" };

    [Fact]
    public void GpoApplies_SaysWhyNot()
    {
        Assert.True(Evaluate(Applies()).Item1);
        _sales.BlockGpoInheritance = true;
        Assert.Equal((false, "La GPO « G-Bureau » ne s'applique pas à alice (PC-01) : l'héritage est bloqué."), Evaluate(Applies()));
        Assert.True(Evaluate(new LabCheck { Type = LabCheckType.GpoNotApplies, Object = "G-Bureau", Target = "PC-01" }).Item1);
        _document.Domain.LinkedGPOs.Clear();
        Assert.Contains("n'est liée", Evaluate(Applies()).Item2);
        Assert.False(Evaluate(Applies("Inconnue")).Item1);
    }

    [Fact]
    public void ResultantSetting_ComparesTheEffectiveValue()
    {
        Assert.True(Evaluate(NoRun(GpoSetting.Enabled)).Item1);
        var (passed, feedback) = Evaluate(NoRun(null));
        Assert.False(passed);
        Assert.Contains("Activé (GPO « G-Bureau »), attendu : Non configuré", feedback);
        _document.Domain.LinkedGPOs.Clear();
        Assert.True(Evaluate(NoRun(null)).Item1);
        Assert.Contains("n'est pas configuré pour alice (PC-01)", Evaluate(NoRun(GpoSetting.Enabled)).Item2);
    }

    [Fact]
    public void Validator_AsksForTheMissingFields()
    {
        var report = LabValidator.Validate(Lab(
            new LabCheck { Type = LabCheckType.GpoApplies, Object = "G-Bureau", Target = "alice" },
            new LabCheck { Type = LabCheckType.ResultantSetting, Target = "PC-01", Setting = "NoRun", Value = GpoSetting.Enabled },
            new LabCheck { Type = LabCheckType.ResultantSetting, Target = "GG-Ventes", Setting = "Rien" }), "fr-FR", Now);
        string[] Errors(string id) => report.Issues.Where(i => i.ObjectiveId == id && i.Level == LabIssueLevel.Error).Select(i => i.Message).ToArray();

        Assert.Contains("Précisez l'ordinateur où l'utilisateur ouvre sa session.", Errors("o1"));
        Assert.Contains("Un paramètre utilisateur se vérifie pour un utilisateur.", Errors("o2"));
        Assert.Contains("« GG-Ventes » n'est ni un utilisateur, ni un ordinateur.", Errors("o3"));
        Assert.Contains("Précisez le paramètre de GPO.", Errors("o3"));
    }

    [Fact]
    public void FormatVersion_Is5_ForTheNewChecksToolsAndDomainDetails()
    {
        _gpo.GpoSettings = null;
        var member = new LabCheck { Type = LabCheckType.MemberOf, Object = "alice", Group = "GG-Ventes" };
        Assert.Equal(3, LabDefinition.RequiredFormatVersion(Lab(member)));
        Assert.Equal(4, LabDefinition.RequiredFormatVersion(Lab(new LabCheck { Type = LabCheckType.GpoLinked })));
        Assert.Equal(5, LabDefinition.RequiredFormatVersion(Lab(Applies())));
        var closed = Lab(member);
        closed.ExamClosedTools = LabTools.ResultantPolicy;
        Assert.Equal(5, LabDefinition.RequiredFormatVersion(closed));
        // Le sujet d'un examen garde v5 quand son domaine perdrait des réglages dans une version plus ancienne
        _sales.BlockGpoInheritance = true;
        var exam = Lab(member);
        exam.Exam = true;
        Assert.Equal(5, JsonDocument.Parse(new LabService().SerializeSubject(exam)).RootElement.GetProperty("FormatVersion").GetInt32());
    }

    [Fact]
    public void Description_IsReadable()
    {
        Assert.Equal("GPO « G-Bureau » appliquée à « alice » sur « PC-01 »", LabAuthoring.Describe(Applies(), "fr-FR"));
        Assert.Equal("\"alice\" on \"PC-01\" : Remove Run menu from Start Menu = Not configured", LabAuthoring.Describe(NoRun(null), "en-US"));
    }

    public static TheoryData<string> Breakages => new() { "block", "filter", "read", "wmi", "unlink", "override" };

    [Theory]
    [MemberData(nameof(Breakages))]
    public void Solver_LiftsEachRefusal(string breakage)
    {
        switch (breakage)
        {
            case "block": _sales.BlockGpoInheritance = true; break;
            case "filter": _gpo.GpoAppliesTo = []; break;
            case "read": _gpo.GpoAppliesTo = ["alice"]; break;
            case "wmi": _gpo.GpoComputerFilter = GpoComputerFilter.Servers; break;
            case "unlink": _document.Domain.LinkedGPOs.Clear(); break;
            case "override":
                Add(Find(_document.Domain, "Policies"), new ADObject("G-Autre", ADObjectType.Policy) { GpoSettings = new() { ["NoRun"] = GpoSetting.Disabled } });
                _sales.LinkedGPOs.Add("G-Autre");
                break;
        }
        var lab = Lab(NoRun(GpoSetting.Enabled));
        Assert.False(Evaluate(lab.Objectives[0].Check).Item1);

        var solution = LabSolver.Propose(lab).Solution;

        Assert.True(LabGrader.IsMet(lab.Objectives[0].Check, solution.Domain, Now));
    }
}
