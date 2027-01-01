using System.Collections;
using System.Reflection;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Tiering;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Dans un vrai AD, renommer un compte, un groupe ou un ordinateur ne change rien : tout repose sur le SID. Chaque champ
/// de SMAD-X qui cite un objet par son nom doit suivre.
/// </summary>
public class DomainReferencesTests
{
    private static readonly DateTime Now = new(2027, 1, 1);

    public DomainReferencesTests()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        TierConfigurationService.Instance.ResetToDefaults();
    }

    /// <summary>Un domaine et un site dont chaque champ de la liste cite « Cible », l'objet du type donné.</summary>
    internal static (ADObject Domain, ADSitesTopology Sites, ADObject Target, ADObject Holder) Cited(ADObjectType type)
    {
        var domain = BuildSmallDomain();
        var target = Add(Find(domain, "Corp"), new ADObject("Cible", type));
        var holder = Add(domain, new ADObject("Porteur", ADObjectType.OrganizationalUnit)
        {
            MemberOf = ["Cible"], PSOAppliesTo = ["Cible"], LocalAdmins = ["cible"], Sessions = ["Cible"],
            GpoAppliesTo = ["Cible"], GpoReadableBy = ["Cible"], GpoDenyInteractiveLogon = [@"CONTOSO\Cible"],
            GpoDenyRemoteInteractiveLogon = ["Cible"], GpoLocalAdmins = ["Cible"], Owner = "Cible",
            Delegations = [new ADDelegation { TrusteeName = "Cible" }],
            AllowedToDelegateTo = ["cifs/Cible.contoso.com:445", "cifs/Cible", "cifs/Cible.autre.com"],
            AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0", Members = ["Cible"], Computers = ["Cible"] }],
            LinkedGPOs = ["Cible"], EnforcedGPOs = ["Cible"], DisabledGPOs = ["Cible"]
        });
        var sites = new ADSitesTopology();
        sites.Sites.Add(new ADSite { Name = "Paris", DomainControllers = ["Cible.contoso.com"], LinkedGPOs = ["Cible"], EnforcedGPOs = ["Cible"], DisabledGPOs = ["Cible"] });
        return (domain, sites, target, holder);
    }

    private static readonly Dictionary<string, Func<ADObject, ADSite, object?>> Read = new()
    {
        ["ADObject.MemberOf"] = (o, _) => o.MemberOf,
        ["ADObject.PSOAppliesTo"] = (o, _) => o.PSOAppliesTo,
        ["ADObject.LocalAdmins"] = (o, _) => o.LocalAdmins,
        ["ADObject.Sessions"] = (o, _) => o.Sessions,
        ["ADObject.GpoAppliesTo"] = (o, _) => o.GpoAppliesTo,
        ["ADObject.GpoReadableBy"] = (o, _) => o.GpoReadableBy,
        ["ADObject.GpoDenyInteractiveLogon"] = (o, _) => o.GpoDenyInteractiveLogon,
        ["ADObject.GpoDenyRemoteInteractiveLogon"] = (o, _) => o.GpoDenyRemoteInteractiveLogon,
        ["ADObject.GpoLocalAdmins"] = (o, _) => o.GpoLocalAdmins,
        ["ADObject.Owner"] = (o, _) => o.Owner,
        ["ADDelegation.TrusteeName"] = (o, _) => o.Delegations.Select(d => d.TrusteeName).ToList(),
        ["ADObject.AllowedToDelegateTo"] = (o, _) => o.AllowedToDelegateTo,
        ["ADAuthenticationSilo.Members"] = (o, _) => o.AuthenticationSilos![0].Members,
        ["ADAuthenticationSilo.Computers"] = (o, _) => o.AuthenticationSilos![0].Computers,
        ["ADObject.LinkedGPOs"] = (o, _) => o.LinkedGPOs,
        ["ADObject.EnforcedGPOs"] = (o, _) => o.EnforcedGPOs,
        ["ADObject.DisabledGPOs"] = (o, _) => o.DisabledGPOs,
        ["ADSite.LinkedGPOs"] = (_, s) => s.LinkedGPOs,
        ["ADSite.EnforcedGPOs"] = (_, s) => s.EnforcedGPOs,
        ["ADSite.DisabledGPOs"] = (_, s) => s.DisabledGPOs,
        ["ADSite.DomainControllers"] = (_, s) => s.DomainControllers
    };

    private static string? Text(object? value) => value is IEnumerable<string> names ? string.Join("|", names) : (string?)value;

    [Theory]
    [InlineData("ADObject.MemberOf", ADObjectType.Group, "Neuf", "")]
    [InlineData("ADObject.PSOAppliesTo", ADObjectType.User, "Neuf", "")]
    [InlineData("ADObject.LocalAdmins", ADObjectType.User, "Neuf", "")]
    [InlineData("ADObject.Sessions", ADObjectType.User, "Neuf", "")]
    [InlineData("ADObject.GpoAppliesTo", ADObjectType.Group, "Neuf", "")] // supprimé : la liste reste, vide
    [InlineData("ADObject.GpoReadableBy", ADObjectType.Group, "Neuf", "")]
    [InlineData("ADObject.GpoDenyInteractiveLogon", ADObjectType.Group, @"CONTOSO\Neuf", "")]
    [InlineData("ADObject.GpoDenyRemoteInteractiveLogon", ADObjectType.Group, "Neuf", "")]
    [InlineData("ADObject.GpoLocalAdmins", ADObjectType.Group, "Neuf", "")]
    [InlineData("ADObject.Owner", ADObjectType.Group, "Neuf", null)]
    [InlineData("ADDelegation.TrusteeName", ADObjectType.GMSA, "Neuf", "")]
    // Un service d'un autre domaine n'est pas celui de la machine ; AD garde ce texte quand la machine disparaît
    [InlineData("ADObject.AllowedToDelegateTo", ADObjectType.Computer, "cifs/Neuf.contoso.com:445|cifs/Neuf|cifs/Cible.autre.com",
                "cifs/Cible.contoso.com:445|cifs/Cible|cifs/Cible.autre.com")]
    [InlineData("ADAuthenticationSilo.Members", ADObjectType.User, "Neuf", "")]
    [InlineData("ADAuthenticationSilo.Computers", ADObjectType.Computer, "Neuf", "")]
    [InlineData("ADObject.LinkedGPOs", ADObjectType.Policy, "Neuf", "")]
    [InlineData("ADObject.EnforcedGPOs", ADObjectType.Policy, "Neuf", null)]
    [InlineData("ADObject.DisabledGPOs", ADObjectType.Policy, "Neuf", null)]
    [InlineData("ADSite.LinkedGPOs", ADObjectType.Policy, "Neuf", "")]
    [InlineData("ADSite.EnforcedGPOs", ADObjectType.Policy, "Neuf", null)]
    [InlineData("ADSite.DisabledGPOs", ADObjectType.Policy, "Neuf", null)]
    [InlineData("ADSite.DomainControllers", ADObjectType.Computer, "Neuf.contoso.com", "")]
    public void EachField_FollowsARename_AndADeletion(string field, ADObjectType type, string renamed, string? deleted)
    {
        var (domain, sites, target, holder) = Cited(type);
        Assert.Null(ADDomainEditor.Rename(domain, target, "Neuf", sites, out _));
        Assert.Equal(renamed, Text(Read[field](holder, sites.Sites[0])));

        (domain, sites, target, holder) = Cited(type);
        target.Parent!.Children.Remove(target);
        ADDomainEditor.RemoveReferences(domain, target, sites);
        Assert.Equal(deleted, Text(Read[field](holder, sites.Sites[0])));
    }

    /// <summary>
    /// Un champ de texte ajouté au modèle se range ici : dans <see cref="DomainReferences.Fields"/> s'il cite un objet par
    /// son nom, sinon ci-dessous.
    /// </summary>
    [Fact]
    public void EveryTextFieldOfTheModel_IsAReference_OrKnownNotToBe()
    {
        string[] others =
        [
            "ADObject.Name", "ADObject.Description", "ADObject.DistinguishedName", "ADObject.Tier", "ADObject.BuiltInSid", "ADObject.TierModel",
            "ADObject.TierModelVersion", "ADObject.GpoSettings", "ADObject.GpoRegistry", "ADObject.GpoWmiQuery",
            "ADObject.SiteName",              // un site, pas un objet du domaine
            "ADObject.ServicePrincipalNames", // la machine renommée réécrit les siens ; l'audit n'y lit pas la machine
            "ADDelegation.TargetDN",          // un DN : UpdateDistinguishedNameTree le recalcule
            "ADDelegation.Right", "ADDelegation.Tier",
            "ADAuthenticationSilo.Name", "ADAuthenticationSilo.Description",
            "ADSite.Name", "ADSite.Description", "ADSite.Location", "ADSite.Tier"
        ];
        var model = new[] { typeof(ADObject), typeof(ADDelegation), typeof(ADAuthenticationSilo), typeof(ADSite) }
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && (p.PropertyType == typeof(string) || p.PropertyType.IsGenericType && p.PropertyType.IsAssignableTo(typeof(IEnumerable))
                                           && p.PropertyType.GetGenericArguments().Contains(typeof(string))))
                .Select(p => $"{t.Name}.{p.Name}"));
        var references = DomainReferences.Fields.Select(f => f.Name).ToList();

        Assert.Equal(model.Order(), references.Concat(others).Order());
        Assert.Equal(references.Order(), Read.Keys.Order()); // chacun a son essai ci-dessus
    }

    // ─── L'audit et les chemins ───────────────────────────────────────────────

    /// <summary>L'audit et les chemins, les objets désignés par leur identifiant : leurs noms n'y paraissent pas.</summary>
    private static List<string> Findings(ADObject domain)
    {
        var report = new ADSecurityAuditService().Run(domain, Now);
        var service = new AttackPathService(domain, Now);
        return report.Findings.Select(f => $"{f.Rule.Id} {f.Object.Id}")
            .Concat(service.Edges.Select(e => $"{e.From.Id} {e.Kind} {e.To.Id}"))
            .Concat(service.PathsToDomainControl().Select(p => $"chemin {p.Start.Id} {p.Length}"))
            .Append($"score {report.Score}").ToList();
    }

    private static void AssertSame(List<string> before, List<string> after)
    {
        Assert.Equal([], before.Except(after).Select(l => "- " + l).Concat(after.Except(before).Select(l => "+ " + l)));
    }

    /// <summary>L'essai du constat : adm-paul a une session sur PC01, dont alice est administratrice locale.</summary>
    [Fact]
    public void RenamingAnAdministrator_KeepsTheFindingAndThePath()
    {
        var domain = new ADDataService().CreateFreshDomainStructure("contoso.com", enableTiering: true);
        var corp = Add(domain, new ADObject("Corp", ADObjectType.OrganizationalUnit) { Tier = "Tier 2" });
        Add(corp, new ADObject("alice", ADObjectType.User) { Tier = "Tier 2" });
        var admin = Add(corp, new ADObject("adm-paul", ADObjectType.User) { Tier = "Tier 0", MemberOf = ["Domain Admins"] });
        Add(corp, new ADObject("PC01", ADObjectType.Computer) { Tier = "Tier 2", LocalAdmins = ["alice"], Sessions = ["adm-paul"] });
        var before = Findings(domain);
        Assert.Contains(before, l => l.StartsWith("TIER-04"));

        ADDomainEditor.Rename(domain, admin, "adm-paul2", null, out var references);

        Assert.Equal(1, references);
        AssertSame(before, Findings(domain));
    }

    /// <summary>L'essai en sens inverse : une GPO refuse l'ouverture de session au groupe renommé.</summary>
    [Fact]
    public void RenamingADeniedGroup_KeepsTheLogonDenied()
    {
        var domain = new ADDataService().CreateFreshDomainStructure("contoso.com", enableTiering: true);
        var corp = Add(domain, new ADObject("Corp", ADObjectType.OrganizationalUnit) { Tier = "Tier 2", LinkedGPOs = ["GPO-Refus"] });
        var group = Add(corp, new ADObject("GG_T0", ADObjectType.Group) { Tier = "Tier 0", MemberOf = ["Domain Admins"] });
        Add(corp, new ADObject("adm-paul", ADObjectType.User) { Tier = "Tier 0", MemberOf = ["GG_T0"] });
        Add(corp, new ADObject("PC01", ADObjectType.Computer) { Tier = "Tier 2", Sessions = ["adm-paul"] });
        Add(Find(domain, "Policies"), new ADObject("GPO-Refus", ADObjectType.Policy) { GpoDenyInteractiveLogon = ["GG_T0"], GpoDenyRemoteInteractiveLogon = ["GG_T0"] });
        var before = Findings(domain);
        Assert.DoesNotContain(before, l => l.StartsWith("TIER-04"));

        ADDomainEditor.Rename(domain, group, "GG_Tier0", null, out _);

        AssertSame(before, Findings(domain));
    }

    /// <summary>L'exemple cloisonné par chaque modèle, avec un silo et une délégation vers un DC : tous ses objets renommés, un par un.</summary>
    [Theory]
    [InlineData("microsoft")]
    [InlineData("hardenad")]
    public void RenamingEveryObject_ChangesNeitherTheAuditNorThePaths(string model)
    {
        var domain = new ADDataService().CreateSampleStructure();
        var sites = new ADDataService().CreateSampleTopology();
        var definition = TierModelCatalog.Find(model)!;
        TierModelService.Apply(domain, definition);
        domain.AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0", Enforced = true, Members = ["adm-lmartin"], Computers = ["Domain Controllers"] }];
        Find(domain, "adm-lmartin").MemberOf.Add("Protected Users");
        var krbtgt = Find(domain, "krbtgt");
        krbtgt.PwdLastSet = Now.AddYears(-3);
        krbtgt.ServicePrincipalNames.Add("kadmin/changepw"); // jamais une cible Kerberoasting, quel que soit son nom
        krbtgt.AccountFlags &= ~ADAccountFlags.AccountDisabled;
        var server = Find(domain, "SRV-FILE-01");
        server.AllowedToDelegateTo.Add("ldap/DC01.contoso.com");
        server.Sessions = ["adm-lmartin"];
        BuiltInPrincipals.Identify(domain);
        var before = Findings(domain);
        Assert.Contains(before, l => l.StartsWith("DLG-03"));
        Assert.Contains(before, l => l.StartsWith("KRB-05"));

        // Gardent leur nom : DnsAdmins et DnsUpdateProxy, qui n'ont pas de SID fixe, et les groupes et comptes du modèle,
        // que TIER-05 cherche sous le nom que le modèle publie
        var kept = definition.Groups.Select(g => g.Name).Concat(definition.Accounts.Select(a => a.Name)).Concat(["DnsAdmins", "DnsUpdateProxy"]).ToHashSet();
        var renamed = 0;
        foreach (var o in Flatten(domain).Where(o => (o.IsAccount || o.Type == ADObjectType.Group) && !kept.Contains(o.Name)).ToList())
            Assert.Null(ADDomainEditor.Rename(domain, o, $"objet-{++renamed}", sites, out _));

        Assert.InRange(renamed, 50, 500);
        AssertSame(before, Findings(domain));
    }

    /// <summary>Un groupe du modèle renommé manque sous son nom publié : une alerte, pas une de plus par GPO qui le cite.</summary>
    [Theory]
    [InlineData("microsoft", "Tier0Admins")]
    [InlineData("microsoft", "Tier0ServiceAccounts")]
    [InlineData("hardenad", "L-S-T0")]
    public void RenamingAGroupOfTheModel_IsReportedOnce(string model, string group)
    {
        var domain = new ADDataService().CreateSampleStructure();
        TierModelService.Apply(domain, TierModelCatalog.Find(model)!);
        int Missing() => new ADSecurityAuditService().Run(domain, Now).Findings.Count(f => f.Rule.Id == "TIER-05");
        Assert.Equal(0, Missing());
        Assert.Null(ADDomainEditor.Rename(domain, Find(domain, group), "objet-1", null, out _));
        Assert.Equal(1, Missing());
    }
}
