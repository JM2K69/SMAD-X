using System.Reflection;
using System.Text.Json.Serialization;
using SMADX.Models;
using SMADX.Services;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

public class ADDiffServiceTests
{
    private static List<ADChangeItem> Compare(ADObject before, ADObject after) =>
        ADDiffService.Compare(new DomainSnapshot { Root = before }, new DomainSnapshot { Root = after });

    [Fact]
    public void IdenticalTrees_HaveNoChanges()
    {
        Assert.Empty(Compare(BuildSmallDomain(), BuildSmallDomain()));
    }

    [Fact]
    public void DetectsAddedAndRemovedObjects()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Add(Find(after, "Corp"), new ADObject("asmith", ADObjectType.User));
        var helpdesk = Find(after, "Helpdesk");
        helpdesk.Parent!.Children.Remove(helpdesk);

        var changes = Compare(before, after);

        Assert.Contains(changes, c => c.ChangeType == ChangeType.Added && c.ObjectName == "asmith");
        Assert.Contains(changes, c => c.ChangeType == ChangeType.Removed && c.ObjectName == "Helpdesk");
    }

    [Fact]
    public void DetectsTierAndMembershipChanges()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Find(after, "Corp").Tier = "Tier 1";
        Find(after, "jdoe").MemberOf.Add("Domain Admins");

        var changes = Compare(before, after);

        var tier = Assert.Single(changes, c => c.ChangeCategory == ChangeCategory.Structure);
        Assert.Contains(tier.ChangedFields, f => f is { Field: "Tier", OldValue: "Tier 2", NewValue: "Tier 1" });
        var member = Assert.Single(changes, c => c.ChangeCategory == ChangeCategory.MemberOf);
        Assert.Equal("jdoe", member.ObjectName);
    }

    [Fact]
    public void DuplicateDelegations_DoNotThrow()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        foreach (var root in new[] { before, after })
        {
            var ou = Find(root, "Corp");
            ou.Delegations.Add(new ADDelegation { TrusteeName = "Helpdesk", Right = "ResetPassword", TargetDN = ou.DistinguishedName });
            ou.Delegations.Add(new ADDelegation { TrusteeName = "Helpdesk", Right = "ResetPassword", TargetDN = ou.DistinguishedName });
        }

        Assert.Empty(Compare(before, after));
    }

    [Fact]
    public void SiblingsWithTheSameDn_DoNotThrow()
    {
        // Un fichier retouché à la main peut contenir deux frères de même nom
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Add(Find(before, "Corp"), new ADObject("jdoe", ADObjectType.User));
        Add(Find(after, "Corp"), new ADObject("jdoe", ADObjectType.User));
        Add(Find(after, "Corp"), new ADObject("jdoe", ADObjectType.User));

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(ChangeType.Added, change.ChangeType);
        Assert.Equal("CN=jdoe,OU=Corp,DC=contoso,DC=com", change.DistinguishedName);
    }

    [Fact]
    public void RenamedObject_IsOneChangeThatKeepsItsFormerDn()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Find(after, "Helpdesk").Id = Find(before, "Helpdesk").Id;
        Find(after, "Helpdesk").Name = "GG-HelpDesk";
        UpdateDns(after);

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(ChangeType.Modified, change.ChangeType);
        Assert.Equal("CN=Helpdesk,OU=Corp,DC=contoso,DC=com", change.PreviousDistinguishedName);
        Assert.Contains(change.ChangedFields, f => f is { Field: "Name", OldValue: "Helpdesk", NewValue: "GG-HelpDesk" });
    }

    [Fact]
    public void DelegationBecomingDirect_IsReported()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        var dn = Find(before, "Corp").DistinguishedName;
        Find(before, "Corp").Delegations.Add(new ADDelegation { TrusteeName = "Helpdesk", Right = "GenericAll", TargetDN = dn, IsInherited = true });
        Find(after, "Corp").Delegations.Add(new ADDelegation { TrusteeName = "Helpdesk", Right = "GenericAll", TargetDN = dn, IsInherited = false });

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(ChangeCategory.Delegation, change.ChangeCategory);
        Assert.Contains(change.ChangedFields, f => f.Field == "Delegation +");
        Assert.Contains(change.ChangedFields, f => f.Field == "Delegation -");
    }

    /// <summary>Un changement de chaque propriété comparée ; la comparaison doit le voir, dans la catégorie donnée.</summary>
    private static readonly Dictionary<string, (ChangeCategory Category, Action<ADObject> Change)> Compared = new()
    {
        [nameof(ADObject.Name)] = (ChangeCategory.Structure, o => o.Name = "autre"),
        [nameof(ADObject.DistinguishedName)] = (ChangeCategory.Structure, o => o.DistinguishedName = "CN=autre,DC=contoso,DC=com"),
        [nameof(ADObject.Type)] = (ChangeCategory.Structure, o => o.Type = ADObjectType.Computer),
        [nameof(ADObject.Description)] = (ChangeCategory.Structure, o => o.Description = "autre"),
        [nameof(ADObject.Tier)] = (ChangeCategory.Structure, o => o.Tier = "Tier 0"),
        [nameof(ADObject.MemberOf)] = (ChangeCategory.MemberOf, o => o.MemberOf.Add("Domain Admins")),
        [nameof(ADObject.LinkedGPOs)] = (ChangeCategory.GPO, o => o.LinkedGPOs.Add("GPO")),
        [nameof(ADObject.EnforcedGPOs)] = (ChangeCategory.GPO, o => o.SetEnforced("Déjà liée", true)),
        [nameof(ADObject.DisabledGPOs)] = (ChangeCategory.GPO, o => o.SetLinkDisabled("Déjà liée", true)),
        [nameof(ADObject.GpoStatus)] = (ChangeCategory.GPO, o => o.GpoStatus = GpoStatus.AllSettingsDisabled),
        [nameof(ADObject.GpoDenyInteractiveLogon)] = (ChangeCategory.GPO, o => o.GpoDenyInteractiveLogon = ["Domain Admins"]),
        [nameof(ADObject.GpoDenyRemoteInteractiveLogon)] = (ChangeCategory.GPO, o => o.GpoDenyRemoteInteractiveLogon = ["Domain Admins"]),
        [nameof(ADObject.GpoLocalAdmins)] = (ChangeCategory.GPO, o => o.GpoLocalAdmins = ["Helpdesk"]),
        [nameof(ADObject.GpoReplaceLocalAdmins)] = (ChangeCategory.GPO, o => o.GpoReplaceLocalAdmins = true),
        [nameof(ADObject.GpoComputerFilter)] = (ChangeCategory.GPO, o => o.GpoComputerFilter = GpoComputerFilter.Servers),
        [nameof(ADObject.BlockGpoInheritance)] = (ChangeCategory.GPO, o => o.BlockGpoInheritance = true),
        [nameof(ADObject.GpoAppliesTo)] = (ChangeCategory.GPO, o => o.GpoAppliesTo = ["Helpdesk"]),
        [nameof(ADObject.GpoReadableBy)] = (ChangeCategory.GPO, o => o.GpoReadableBy = ["Domain Computers"]),
        [nameof(ADObject.GpoSettings)] = (ChangeCategory.GPO, o => o.GpoSettings = new() { ["NoRun"] = GpoSetting.Enabled }),
        [nameof(ADObject.GpoWmiQuery)] = (ChangeCategory.GPO, o => o.GpoWmiQuery = "SELECT * FROM Win32_OperatingSystem"),
        [nameof(ADObject.PSOAppliesTo)] = (ChangeCategory.PSO, o => o.PSOAppliesTo.Add("Helpdesk")),
        [nameof(ADObject.PSOPrecedence)] = (ChangeCategory.PSO, o => o.PSOPrecedence = 7),
        [nameof(ADObject.PSOMinPasswordLength)] = (ChangeCategory.PSO, o => o.PSOMinPasswordLength = 7),
        [nameof(ADObject.PSOPasswordHistoryCount)] = (ChangeCategory.PSO, o => o.PSOPasswordHistoryCount = 7),
        [nameof(ADObject.PSOComplexityEnabled)] = (ChangeCategory.PSO, o => o.PSOComplexityEnabled = true),
        [nameof(ADObject.PSOMaxPasswordAgeDays)] = (ChangeCategory.PSO, o => o.PSOMaxPasswordAgeDays = 7),
        [nameof(ADObject.PSOMinPasswordAgeDays)] = (ChangeCategory.PSO, o => o.PSOMinPasswordAgeDays = 7),
        [nameof(ADObject.PSOLockoutThreshold)] = (ChangeCategory.PSO, o => o.PSOLockoutThreshold = 7),
        [nameof(ADObject.PSOLockoutDurationMinutes)] = (ChangeCategory.PSO, o => o.PSOLockoutDurationMinutes = 7),
        [nameof(ADObject.PSOLockoutObservationWindowMinutes)] = (ChangeCategory.PSO, o => o.PSOLockoutObservationWindowMinutes = 7),
        [nameof(ADObject.Delegations)] = (ChangeCategory.Delegation, o => o.Delegations.Add(new ADDelegation { TrusteeName = "Helpdesk", Right = "GenericAll" })),
        [nameof(ADObject.AccountFlags)] = (ChangeCategory.Security, o => o.AccountFlags = ADAccountFlags.DontRequirePreauth),
        [nameof(ADObject.ServicePrincipalNames)] = (ChangeCategory.Security, o => o.ServicePrincipalNames.Add("HTTP/intranet")),
        [nameof(ADObject.AllowedToDelegateTo)] = (ChangeCategory.Security, o => o.AllowedToDelegateTo.Add("cifs/fs01")),
        [nameof(ADObject.AdminCount)] = (ChangeCategory.Security, o => o.AdminCount = true),
        [nameof(ADObject.GroupScope)] = (ChangeCategory.Security, o => o.GroupScope = ADGroupScope.Universal),
        [nameof(ADObject.GroupCategory)] = (ChangeCategory.Security, o => o.GroupCategory = ADGroupCategory.Distribution),
        [nameof(ADObject.Owner)] = (ChangeCategory.Security, o => o.Owner = "Helpdesk"),
        [nameof(ADObject.PwdLastSet)] = (ChangeCategory.Security, o => o.PwdLastSet = new DateTime(2026, 1, 1)),
        [nameof(ADObject.MachineAccountQuota)] = (ChangeCategory.Security, o => o.MachineAccountQuota = 0),
        [nameof(ADObject.LapsPasswordExpiration)] = (ChangeCategory.Security, o => o.LapsPasswordExpiration = new DateTime(2026, 1, 1)),
        [nameof(ADObject.LocalAdmins)] = (ChangeCategory.Security, o => o.LocalAdmins = ["Helpdesk"]),
        [nameof(ADObject.Sessions)] = (ChangeCategory.Security, o => o.Sessions = ["jdoe"]),
        [nameof(ADObject.AuthenticationSilos)] = (ChangeCategory.Security, o => o.AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0" }])
    };

    /// <summary>Propriétés que la comparaison laisse de côté, et pourquoi.</summary>
    private static readonly Dictionary<string, string> NotCompared = new()
    {
        [nameof(ADObject.Id)] = "identifiant interne, sert à apparier les objets",
        [nameof(ADObject.Children)] = "chaque enfant est comparé pour lui-même",
        [nameof(ADObject.CreatedDate)] = "date tenue par SMAD-X, pas une configuration",
        [nameof(ADObject.ModifiedDate)] = "date tenue par SMAD-X, pas une configuration",
        [nameof(ADObject.LastLogonTimestamp)] = "change à chaque connexion",
        [nameof(ADObject.SiteName)] = "la topologie des sites n'est pas dans l'instantané",
        [nameof(ADObject.ServerVersion)] = "origine du document",
        [nameof(ADObject.ExportedAt)] = "origine du document",
        [nameof(ADObject.GpoLinksByPrecedence)] = "origine du document",
        [nameof(ADObject.GpoRegistry)] = "relevé de l'import, devenu GpoSettings à l'ouverture",
        [nameof(ADObject.BuiltInSid)] = "identité de l'objet, fixée par AD : elle ne se modifie pas",
        [nameof(ADObject.Pseudonymized)] = "origine du document",
        [nameof(ADObject.TierModel)] = "le modèle appliqué se voit à ce qu'il a changé",
        [nameof(ADObject.TierModelVersion)] = "le modèle appliqué se voit à ce qu'il a changé"
    };

    /// <summary>Une propriété ajoutée au modèle doit être comparée, ou laissée de côté avec une raison.</summary>
    [Fact]
    public void EveryStoredProperty_IsComparedOrLeftOutOnPurpose()
    {
        var stored = typeof(ADObject).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always })
            .Select(p => p.Name).Order();

        Assert.Equal(stored, Compared.Keys.Concat(NotCompared.Keys).Order());
    }

    public static TheoryData<string> ComparedProperties() => new(Compared.Keys);

    [Theory]
    [MemberData(nameof(ComparedProperties))]
    public void ChangedProperty_IsReportedInItsCategory(string property)
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Find(after, "Helpdesk").Id = Find(before, "Helpdesk").Id;
        foreach (var domain in new[] { before, after }) Find(domain, "Helpdesk").LinkedGPOs.Add("Déjà liée");
        Compared[property].Change(Find(after, "Helpdesk"));

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(ChangeType.Modified, change.ChangeType);
        Assert.Equal(Compared[property].Category, change.ChangeCategory);
    }

    [Fact]
    public void GpoSettingDefinedButEmpty_DiffersFromNotDefined()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        Find(after, "Corp").GpoLocalAdmins = [];

        var change = Assert.Single(Compare(before, after));

        Assert.Equal(("GPO.LocalAdmins", "", "{}"), Assert.Single(change.ChangedFields));
    }

    /// <summary>Une GPO importée dont le filtre est lu dans sa requête à l'ouverture n'est pas une GPO modifiée.</summary>
    [Fact]
    public void WmiFilterReadFromItsQuery_IsNotAChange()
    {
        static ADObject Domain()
        {
            var domain = BuildSmallDomain();
            Add(domain, new ADObject("GPO", ADObjectType.Policy) { GpoWmiQuery = "SELECT * FROM Win32_OperatingSystem WHERE ProductType = 3" });
            return domain;
        }
        var after = Domain();
        ADDataService.ApplyImportedWmiFilters(after);

        Assert.NotNull(Find(after, "GPO").GpoComputerFilter);
        Assert.Empty(Compare(Domain(), after));
    }

    [Fact]
    public void SiloChanges_AreReportedFieldByField()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        before.AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0", Enforced = true, Members = ["jdoe"], Computers = ["PAW01"] }];
        after.AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0", Enforced = false, Members = ["jdoe", "asmith"], Computers = [] }];

        var fields = Assert.Single(Compare(before, after)).ChangedFields;

        Assert.Equal([("Silo.T0.Enforced", "True", "False"), ("Silo.T0.Members +", "", "asmith"), ("Silo.T0.Computers -", "PAW01", "")], fields);
    }
}
