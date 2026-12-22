using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Pseudonymisation de l'export d'un vrai AD : plus aucune donnée personnelle, mais le même domaine pour l'audit et les
/// chemins d'attaque.
/// </summary>
public class DomainPseudonymizerTests
{
    private static readonly DateTime Now = new(2026, 12, 9);

    private static string Fidelity(string name) => Path.Combine(AppContext.BaseDirectory, "Fidelity", $"{name}.smad-x.json");

    private static ADRootDocument Load(string path)
    {
        var result = new ADDataService().LoadDocumentAsync(path).GetAwaiter().GetResult();
        Assert.True(result.Document != null, $"{path} : {result.Status} {result.Error}");
        return result.Document!;
    }

    private static string Json(ADRootDocument document) => JsonSerializer.Serialize(document, ADDataService.SerializerOptions);

    /// <summary>Données personnelles qu'un vrai annuaire contient, ajoutées à l'export 2025 (un domaine de labo, sans personne).</summary>
    private static readonly string[] PersonalData =
    [
        "Comptabilit", "jean.dupont", "Jean Dupont", "04 78 12 34 56", "Printemps2026!", "jean.dupont@acme-industries.fr",
        "GRP-Compta-Lyon", "PC-JDUPONT", "SRV-PAIE", "svc_paie", "GPO-Postes-Compta", "Lyon-Part-Dieu", "193.48.12.", "ACME-IND",
        "acme-industries", "Batiment B", "2k25"
    ];

    private static ADRootDocument RealExportWithPersonalData()
    {
        var document = Load(Fidelity("windows-server-2025"));
        var domain = document.Domain;
        var ou = Add(domain, new ADObject("Comptabilité Lyon", ADObjectType.OrganizationalUnit) { Description = "Service comptable, Batiment B" });
        var user = Add(ou, new ADObject("jean.dupont", ADObjectType.User)
        {
            Description = "Jean Dupont, tél. 04 78 12 34 56, mdp provisoire Printemps2026!, jean.dupont@acme-industries.fr",
            MemberOf = ["GRP-Compta-Lyon", "Domain Admins"]
        });
        Add(ou, new ADObject("GRP-Compta-Lyon", ADObjectType.Group) { Description = "Comptables de Lyon (Jean Dupont)" });
        var service = Add(ou, new ADObject("svc_paie", ADObjectType.User)
        {
            Description = "Compte de service de la paie, SRV-PAIE",
            ServicePrincipalNames = ["MSSQLSvc/srv-paie.2k25.lab:1433", "MSSQLSvc/SRV-PAIE"],
            AllowedToDelegateTo = ["cifs/DC2K25.2k25.lab", "cifs/DC2K25"]
        });
        var pc = Add(ou, new ADObject("PC-JDUPONT", ADObjectType.Computer)
        {
            Description = "Poste de Jean Dupont",
            Sessions = ["jean.dupont", "2K25\\jean.dupont", "ACME-IND\\jean.dupont"],
            LocalAdmins = ["jean.dupont", "GRP-Compta-Lyon"],
            ServicePrincipalNames = ["HOST/pc-jdupont.2k25.lab", "HOST/PC-JDUPONT"]
        });
        Add(ou, new ADObject("SRV-PAIE", ADObjectType.Computer) { Sessions = ["svc_paie"] });
        var gpo = domain.Children.Single(c => c.Name == "System").Children.Single(c => c.Name == "Policies").Children
            .First(p => p.Type == ADObjectType.Policy);
        Add(gpo.Parent!, new ADObject("GPO-Postes-Compta", ADObjectType.Policy)
        {
            Description = "Postes de la comptabilité de Lyon",
            GpoLocalAdmins = ["GRP-Compta-Lyon"],
            GpoWmiQuery = "SELECT * FROM Win32_ComputerSystem WHERE Name LIKE 'PC-JDUPONT%'"
        });
        ou.LinkedGPOs.Add("GPO-Postes-Compta");
        ou.SetEnforced("GPO-Postes-Compta", true);
        // Les GPO d'un vrai AD se nomment par leur GUID dans leur DN
        var added = Find(domain, "GPO-Postes-Compta");
        added.DistinguishedName = "CN={0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}," + added.Parent!.DistinguishedName;

        ou.Delegations.Add(new ADDelegation { TrusteeName = "GRP-Compta-Lyon", TrusteeType = TrusteeType.Group, TargetDN = ou.DistinguishedName, Right = "GenericAll", RightCategory = RightCategory.FullControl });
        user.Delegations.Add(new ADDelegation { TrusteeName = "PC-JDUPONT$", TrusteeType = TrusteeType.Computer, TargetDN = user.DistinguishedName, Right = "WriteProperty", RightCategory = RightCategory.WriteKeyCredentialLink });
        service.Delegations.Add(new ADDelegation { TrusteeName = "S-1-5-21-1111111111-2222222222-3333333333-1105", TrusteeType = TrusteeType.User, TargetDN = service.DistinguishedName, Right = "ResetPassword", RightCategory = RightCategory.PasswordReset });
        pc.Delegations.Add(new ADDelegation { TrusteeName = "Everyone", TrusteeType = TrusteeType.Group, TargetDN = pc.DistinguishedName, Right = "GenericWrite", RightCategory = RightCategory.GenericWrite });
        pc.Owner = "jean.dupont";

        document.SitesTopology ??= new ADSitesTopology();
        var site = new ADSite { Name = "Lyon-Part-Dieu", Description = "Siège de Lyon", Location = "Lyon, Batiment B", DomainControllers = ["DC2K25.2k25.lab"] };
        site.Subnets.Add(new ADSubnet { Cidr = "193.48.12.0/24", SiteName = "Lyon-Part-Dieu", Description = "Réseau de Jean Dupont", Location = "Lyon" });
        document.SitesTopology.Sites.Add(site);
        pc.SiteName = "Lyon-Part-Dieu";
        return document;
    }

    // ─── Plus aucune donnée personnelle ──────────────────────────────────────

    [Fact]
    public void RealExport_NoNameDescriptionOrMailSurvives()
    {
        var original = RealExportWithPersonalData();
        var before = Json(original);
        Assert.All(PersonalData, value => Assert.Contains(value, before, StringComparison.OrdinalIgnoreCase));

        var result = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 7);
        var json = Json(result.Document);

        Assert.All(PersonalData, value => Assert.DoesNotContain(value, json, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("@", json); // aucune adresse
        Assert.Equal(before, Json(original)); // l'original ne change pas
        // Aucun nom remplacé ne reste, ni seul ni dans un DN
        var renamed = Pairs(original, result.Document).Where(p => p.Before.Name != p.After.Name).ToList();
        Assert.NotEmpty(renamed);
        Assert.All(renamed, p =>
        {
            Assert.DoesNotContain($"\"{p.Before.Name}\"", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain($"={p.Before.Name},", json, StringComparison.OrdinalIgnoreCase);
        });
        Assert.True(result.Renamed >= renamed.Count);
        Assert.True(result.Kept > 50);
    }

    [Fact]
    public void RealExport_KeepsTheWellKnownObjects_AndTheBuiltInDescriptions()
    {
        var original = RealExportWithPersonalData();
        Find(original.Domain, "Administrator").Description = "Compte de Jean Dupont, poste 1234";

        var after = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 7).Document;

        foreach (var name in new[] { "Administrator", "krbtgt", "Guest", "Domain Admins", "Enterprise Admins", "Schema Admins", "Protected Users",
                                     "Builtin", "Users", "Computers", "Domain Controllers", "System", "AdminSDHolder", "Policies",
                                     "Default Domain Policy", "Default Domain Controllers Policy", "Administrators", "Account Operators" })
        {
            var kept = Flatten(after.Domain).Where(o => o.Name == name).ToList();
            Assert.True(kept.Count > 0, name);
            Assert.All(kept, o => Assert.Contains(Flatten(original.Domain), b => b.Id == o.Id && b.Name == name));
        }
        // Une description réécrite par l'administrateur redevient celle de SMAD-X
        Assert.DoesNotContain("Dupont", Find(after.Domain, "Administrator").Description);
        Assert.NotEmpty(Find(after.Domain, "Administrator").Description);
        // Les GPO par défaut gardent leur GUID, connu de tous
        Assert.StartsWith("CN={31B2F340-016D-11D2-945F-00C04FB984F9},", Find(after.Domain, "Default Domain Policy").DistinguishedName, StringComparison.OrdinalIgnoreCase);
        // Les mandataires bien connus restent, un SID du domaine garde son RID mais plus l'identifiant du domaine
        var everyone = Flatten(after.Domain).SelectMany(o => o.Delegations).Where(d => d.TrusteeName == "Everyone").ToList();
        Assert.Equal(Flatten(original.Domain).SelectMany(o => o.Delegations).Count(d => d.TrusteeName == "Everyone"), everyone.Count);
        var sid = Flatten(after.Domain).SelectMany(o => o.Delegations).Single(d => d.Right == "ResetPassword" && d.TrusteeName.StartsWith("S-1-5-21-")).TrusteeName;
        Assert.EndsWith("-1105", sid);
        Assert.DoesNotContain("1111111111", sid);
    }

    [Fact]
    public void RealExport_KeepsFlagsTiersAndDates()
    {
        var original = RealExportWithPersonalData();
        var after = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 7).Document;

        Assert.All(Pairs(original, after), p =>
        {
            Assert.Equal(p.Before.Type, p.After.Type);
            Assert.Equal(p.Before.Tier, p.After.Tier);
            Assert.Equal(p.Before.AccountFlags, p.After.AccountFlags);
            Assert.Equal(p.Before.AdminCount, p.After.AdminCount);
            Assert.Equal(p.Before.CreatedDate, p.After.CreatedDate);
            Assert.Equal(p.Before.ModifiedDate, p.After.ModifiedDate);
            Assert.Equal(p.Before.LastLogonTimestamp, p.After.LastLogonTimestamp);
            Assert.Equal(p.Before.PwdLastSet, p.After.PwdLastSet);
            Assert.Equal(p.Before.Delegations.Select(d => (d.Right, d.RightCategory, d.IsInherited, d.TrusteeType)),
                         p.After.Delegations.Select(d => (d.Right, d.RightCategory, d.IsInherited, d.TrusteeType)));
        });
        Assert.Equal(original.Domain.ServerVersion, after.Domain.ServerVersion);
    }

    // ─── Le même domaine pour l'audit et les chemins d'attaque ───────────────

    public static TheoryData<string> Domains()
    {
        var data = new TheoryData<string> { "real-export", Fidelity("windows-server-2019"), Fidelity("hardenad-2025") };
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples", "AttackPaths"), "*.smad-x.json", SearchOption.AllDirectories).Order())
            data.Add(file);
        return data;
    }

    [Theory]
    [MemberData(nameof(Domains))]
    public void MembershipsPermissionsAuditAndAttackPaths_AreUnchanged(string file)
    {
        var original = file == "real-export" ? RealExportWithPersonalData() : Load(file);
        var after = DomainPseudonymizer.Pseudonymize(original, "en-US", seed: 3).Document;

        Assert.Equal(MembershipIds(original.Domain), MembershipIds(after.Domain));
        Assert.Equal(DelegationIds(original.Domain), DelegationIds(after.Domain));
        Assert.Equal(Findings(original.Domain), Findings(after.Domain));
        Assert.Equal(Edges(original.Domain), Edges(after.Domain));
        Assert.Equal(Paths(original.Domain), Paths(after.Domain));
        // Chaque DN suit l'arbre
        Assert.All(Flatten(after.Domain).Where(o => o.Parent != null), o => Assert.EndsWith("," + o.Parent!.DistinguishedName, o.DistinguishedName));
        Assert.Equal(original.SitesTopology?.Sites.Count, after.SitesTopology?.Sites.Count);
        Assert.True(after.Domain.Pseudonymized);
    }

    [Fact]
    public void AttackPathSample_KeepsItsPathsToDomainControl()
    {
        var file = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples", "AttackPaths"), "10-attack-chain.smad-x.json", SearchOption.AllDirectories).First();
        var after = DomainPseudonymizer.Pseudonymize(Load(file), "fr-FR", seed: 3).Document;
        Assert.NotEmpty(new AttackPathService(after.Domain, Now).PathsToDomainControl());
    }

    // ─── Pseudonymes cohérents ───────────────────────────────────────────────

    [Fact]
    public void ReferencesFollowTheirObject()
    {
        var after = DomainPseudonymizer.Pseudonymize(RealExportWithPersonalData(), "fr-FR", seed: 11).Document;
        var domain = after.Domain;
        Assert.Equal("entreprise.local", domain.Name);
        Assert.Equal("DC=entreprise,DC=local", domain.DistinguishedName);

        var ou = Flatten(domain).Single(o => o.Type == ADObjectType.OrganizationalUnit && o.Delegations.Any(d => d.Right == "GenericAll" && !d.IsInherited));
        var group = Flatten(domain).Single(o => o.Name == ou.Delegations.Single(d => d.Right == "GenericAll").TrusteeName);
        var user = Flatten(domain).Single(o => o.Type == ADObjectType.User && o.MemberOf.Contains(group.Name));
        var pc = Flatten(domain).Single(o => o.Type == ADObjectType.Computer && o.Owner == user.Name);
        var dc = Flatten(domain).Single(o => o.Type == ADObjectType.Computer && o.Parent!.Name == "Domain Controllers");

        Assert.Matches("^[a-z]+\\.[a-z]+$", user.Name); // prenom.nom
        Assert.Equal($"OU={ou.Name},DC=entreprise,DC=local", ou.DistinguishedName);
        Assert.Equal($"CN={user.Name},{ou.DistinguishedName}", user.DistinguishedName);
        Assert.Equal(ou.DistinguishedName, ou.Delegations.Single(d => d.Right == "GenericAll").TargetDN);
        Assert.Equal(user.DistinguishedName, user.Delegations.Single(d => !d.IsInherited && d.Right == "WriteProperty").TargetDN);
        Assert.Equal(pc.Name + "$", user.Delegations.Single(d => !d.IsInherited && d.Right == "WriteProperty").TrusteeName);
        Assert.Equal([user.Name, "ENTREPRISE\\" + user.Name], pc.Sessions!.Take(2));
        Assert.EndsWith("\\" + user.Name, pc.Sessions![2]); // un mandataire d'un autre domaine
        Assert.DoesNotContain("ACME", pc.Sessions![2], StringComparison.OrdinalIgnoreCase);
        Assert.Equal([user.Name, group.Name], pc.LocalAdmins);
        Assert.Equal([$"HOST/{pc.Name}.entreprise.local", $"HOST/{pc.Name}"], pc.ServicePrincipalNames, StringComparer.OrdinalIgnoreCase);
        var service = Flatten(domain).Single(o => o.AllowedToDelegateTo.Count > 0 && o.Type == ADObjectType.User);
        Assert.Equal([$"cifs/{dc.Name}.entreprise.local", $"cifs/{dc.Name}"], service.AllowedToDelegateTo, StringComparer.OrdinalIgnoreCase);
        Assert.EndsWith(".entreprise.local:1433", service.ServicePrincipalNames[0]);

        var gpo = Flatten(domain).Single(o => o.Type == ADObjectType.Policy && o.GpoLocalAdmins is { Count: > 0 });
        Assert.Equal([group.Name], gpo.GpoLocalAdmins);
        Assert.Equal([gpo.Name], ou.LinkedGPOs);
        Assert.Equal([gpo.Name], ou.EnforcedGPOs);
        Assert.Matches("^CN=\\{[0-9A-F-]{36}\\},CN=Policies,CN=System,DC=entreprise,DC=local$", gpo.DistinguishedName);
        Assert.DoesNotContain("0A1B2C3D", gpo.DistinguishedName);

        var site = after.SitesTopology!.Sites.Single(s => s.Name == pc.SiteName);
        Assert.Equal([$"{dc.Name}.entreprise.local"], site.DomainControllers, StringComparer.OrdinalIgnoreCase);
        var subnet = Assert.Single(site.Subnets);
        Assert.Equal(site.Name, subnet.SiteName);
        Assert.StartsWith("10.", subnet.Cidr);
        Assert.EndsWith("/24", subnet.Cidr);
    }

    [Fact]
    public void TwoRuns_GiveOtherNames_WithTheSameStructure()
    {
        var original = RealExportWithPersonalData();
        var first = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 1).Document;
        var again = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 1).Document;
        var other = DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 2).Document;

        Assert.Equal(Json(first), Json(again));
        Assert.NotEqual(Names(first.Domain), Names(other.Domain)); // les pseudonymes ne se déduisent pas des vrais noms
        Assert.Equal(MembershipIds(first.Domain), MembershipIds(other.Domain));
        Assert.Equal(Edges(first.Domain), Edges(other.Domain));
        // Pas deux objets du même nom dans un espace
        Assert.All(Flatten(first.Domain).Where(IsPrincipal).GroupBy(o => o.Name, StringComparer.OrdinalIgnoreCase), g => Assert.Single(g));
    }

    [Fact]
    public void PseudonymsFollowTheLanguage()
    {
        var english = DomainPseudonymizer.Pseudonymize(RealExportWithPersonalData(), "en-US", seed: 5).Document;
        Assert.Equal("company.local", english.Domain.Name);
        Assert.Contains(Flatten(english.Domain), o => o.Type == ADObjectType.Group && o.Name.StartsWith("Group-"));
        Assert.Contains(Flatten(english.Domain), o => o.Type == ADObjectType.Computer && o.Name.StartsWith("COMP-"));
    }

    // ─── Marque de l'origine ─────────────────────────────────────────────────

    [Fact]
    public void RealExports_AreRecognized_AndThePseudonymizedOnesNoLongerNeedIt()
    {
        foreach (var name in new[] { "windows-server-2019", "windows-server-2022", "windows-server-2025", "hardenad-2025" })
            Assert.True(DomainPseudonymizer.NeedsPseudonymization(Load(Fidelity(name)).Domain), name);

        // Les domaines faits dans SMAD-X : jamais
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Samples", "AttackPaths"), "*.smad-x.json", SearchOption.AllDirectories))
            Assert.False(DomainPseudonymizer.IsRealExport(Load(file).Domain), file);
        var fresh = new ADDataService().CreateFreshDomainStructure("corp.local", true, WindowsServerVersion.Server2025);
        Assert.False(DomainPseudonymizer.IsRealExport(fresh));

        // La date d'export écrite par le script suffit, même sans GPO
        fresh.ExportedAt = Now;
        Assert.True(DomainPseudonymizer.NeedsPseudonymization(fresh));
        fresh.Pseudonymized = true;
        Assert.False(DomainPseudonymizer.NeedsPseudonymization(fresh));
        Assert.False(DomainPseudonymizer.NeedsPseudonymization(null));
    }

    [Fact]
    public void TheMarkers_AreSavedWithTheDomain()
    {
        var original = Load(Fidelity("windows-server-2025"));
        Assert.DoesNotContain("\"Pseudonymized\"", Json(original)); // un domaine ordinaire n'a pas les champs
        Assert.DoesNotContain("\"ExportedAt\"", Json(original));
        original.Domain.ExportedAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);

        var path = TempFile(".smad-x.json");
        File.WriteAllText(path, Json(DomainPseudonymizer.Pseudonymize(original, "fr-FR", seed: 1).Document));
        var reloaded = Load(path);

        Assert.True(reloaded.Domain.Pseudonymized);
        Assert.Equal(original.Domain.ExportedAt, reloaded.Domain.ExportedAt);
        Assert.True(DomainPseudonymizer.IsRealExport(reloaded.Domain));
        Assert.False(DomainPseudonymizer.NeedsPseudonymization(reloaded.Domain));
    }

    // ─── La commande de SMAD-X ───────────────────────────────────────────────

    [Fact]
    public async Task Command_AsksFirst_PseudonymizesInOneUndoableStep()
    {
        var dialogs = new FakeDialogService();
        var vm = new MainWindowViewModel(dialogs);
        dialogs.OpenPath = Fidelity("windows-server-2025");
        await vm.LoadFromFileCommand.ExecuteAsync(null);
        Assert.Equal("2k25.lab", vm.RootObject!.Name);
        Assert.True(vm.PseudonymizeDomainCommand.CanExecute(null));

        dialogs.ConfirmAnswer = false;
        await vm.PseudonymizeDomainCommand.ExecuteAsync(null);
        Assert.Single(dialogs.Confirmations);
        Assert.Equal("2k25.lab", vm.RootObject!.Name);

        dialogs.ConfirmAnswer = true;
        await vm.PseudonymizeDomainCommand.ExecuteAsync(null);
        Assert.NotEqual("2k25.lab", vm.RootObject!.Name);
        Assert.True(vm.RootObject.Pseudonymized);
        Assert.DoesNotContain(Flatten(vm.RootObject), o => o.Name == "DC2K25");
        Assert.Contains(Flatten(vm.RootObject), o => o.Name == "krbtgt");
        Assert.True(vm.HasUnsavedChanges);
        Assert.False(string.IsNullOrEmpty(vm.StatusMessage));

        vm.UndoCommand.Execute(null);
        Assert.Equal("2k25.lab", vm.RootObject!.Name);
        Assert.False(vm.RootObject.Pseudonymized);
    }

    [Fact]
    public async Task Command_IsNotAvailable_DuringAnExam()
    {
        var lab = new LabService().BuiltInLabs().First();
        lab.Exam = true;
        var path = TempFile(LabService.FileExtension);
        new LabService().SaveSubject(lab, path);
        var dialogs = new FakeDialogService { ConfirmAnswer = true };
        var vm = new MainWindowViewModel(dialogs);
        Assert.True(vm.PseudonymizeDomainCommand.CanExecute(null));

        await vm.OpenStartupFileAsync(path);

        Assert.True(vm.IsLabMode);
        Assert.False(vm.PseudonymizeDomainCommand.CanExecute(null));
        var name = vm.RootObject!.Name;
        await vm.PseudonymizeDomainCommand.ExecuteAsync(null);
        Assert.Equal(name, vm.RootObject!.Name);
        Assert.Empty(dialogs.Confirmations);
    }

    // ─── Outils ──────────────────────────────────────────────────────────────

    private static bool IsPrincipal(ADObject o) => o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA;

    private static List<(ADObject Before, ADObject After)> Pairs(ADRootDocument before, ADRootDocument after)
    {
        var byId = Flatten(after.Domain).ToDictionary(o => o.Id);
        return Flatten(before.Domain).Select(o => (o, byId[o.Id])).ToList();
    }

    private static List<string> Names(ADObject domain) => Flatten(domain).Select(o => o.Name).ToList();

    /// <summary>Nom d'un mandataire → son objet : comme l'audit, sans tenir compte de la casse ni du $ des ordinateurs.</summary>
    private static Dictionary<string, Guid> PrincipalIds(ADObject domain)
    {
        var ids = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in Flatten(domain).Where(IsPrincipal))
        {
            ids.TryAdd(o.Name, o.Id);
            ids.TryAdd(o.Name + "$", o.Id);
        }
        return ids;
    }

    private static string Resolve(Dictionary<string, Guid> ids, string name) => ids.TryGetValue(name, out var id) ? id.ToString() : "?";

    private static List<string> MembershipIds(ADObject domain)
    {
        var ids = PrincipalIds(domain);
        return Flatten(domain).SelectMany(o => o.MemberOf.Select(m => $"{o.Id}>{Resolve(ids, m)}")).Order().ToList();
    }

    private static List<string> DelegationIds(ADObject domain)
    {
        var ids = PrincipalIds(domain);
        var dns = Flatten(domain).Where(o => !string.IsNullOrEmpty(o.DistinguishedName))
            .GroupBy(o => o.DistinguishedName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);
        return Flatten(domain).SelectMany(o => o.Delegations.Select(d =>
                $"{o.Id}|{(ids.TryGetValue(d.TrusteeName, out var t) ? t.ToString() : d.TrusteeName.StartsWith("S-1-5-21-") ? "sid" : d.TrusteeName)}|"
                + $"{(dns.TryGetValue(d.TargetDN, out var target) ? target.ToString() : "?")}|{d.Right}|{d.RightCategory}|{d.IsInherited}"))
            .Concat(Flatten(domain).Where(o => o.Owner != null).Select(o => $"{o.Id} owner {Resolve(ids, o.Owner!)}"))
            .Order().ToList();
    }

    private static List<string> Findings(ADObject domain) =>
        new ADSecurityAuditService().Run(domain, Now).Findings.Select(f => $"{f.Rule.Id}|{f.Object.Id}").Order().ToList();

    private static List<string> Edges(ADObject domain) =>
        new AttackPathService(domain, Now).Edges.Select(e => $"{e.From.Id}>{e.To.Id}|{e.Kind}").Order().ToList();

    private static List<string> Paths(ADObject domain) =>
        new AttackPathService(domain, Now).PathsToDomainControl()
            .Select(p => p.Start.Id + ":" + string.Join(">", p.Steps.Select(s => $"{s.To.Id}|{s.Kind}"))).Order().ToList();
}
