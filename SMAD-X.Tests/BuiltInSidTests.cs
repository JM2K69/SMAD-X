using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;
using SMADX.Services.Tiering;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// Un AD installé en français (« Admins du domaine ») donne le même audit et les mêmes chemins d'attaque que le même AD en
/// anglais : ses objets intégrés se reconnaissent à leur SID. Le domaine de départ est l'export d'un vrai domaine.
/// </summary>
[Collection(StudioTextCollection.Name)]
public class BuiltInSidTests
{
    private static readonly DateTime Now = new(2026, 12, 31);

    /// <summary>Quelques noms d'un Windows Server en français, dont tous ceux des groupes protégés.</summary>
    private static readonly Dictionary<string, string> French = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Administrator"] = "Administrateur", ["Guest"] = "Invité", ["Domain Admins"] = "Admins du domaine",
        ["Domain Users"] = "Utilisateurs du domaine", ["Domain Guests"] = "Invités du domaine",
        ["Domain Computers"] = "Ordinateurs du domaine", ["Domain Controllers"] = "Contrôleurs de domaine",
        ["Cert Publishers"] = "Éditeurs de certificats", ["Schema Admins"] = "Administrateurs du schéma",
        ["Enterprise Admins"] = "Administrateurs de l’entreprise", ["Key Admins"] = "Administrateurs clés",
        ["Enterprise Key Admins"] = "Administrateurs clés Enterprise", ["Protected Users"] = "Utilisateurs protégés",
        ["Read-only Domain Controllers"] = "Contrôleurs de domaine en lecture seule",
        ["Group Policy Creator Owners"] = "Propriétaires créateurs de la stratégie de groupe",
        ["Administrators"] = "Administrateurs", ["Users"] = "Utilisateurs", ["Guests"] = "Invités",
        ["Account Operators"] = "Opérateurs de compte", ["Server Operators"] = "Opérateurs de serveur",
        ["Print Operators"] = "Opérateurs d'impression", ["Backup Operators"] = "Opérateurs de sauvegarde",
        ["Replicator"] = "Duplicateurs"
    };

    private static IEnumerable<ADObject> Flatten(ADObject o) => new[] { o }.Concat(o.Children.SelectMany(Flatten));

    private static async Task<ADObject> Export(string version)
    {
        var result = await new ADDataService().LoadDocumentAsync(Path.Combine(AppContext.BaseDirectory, "Fidelity", $"windows-server-{version}.smad-x.json"));
        Assert.Equal(DocumentLoadStatus.Loaded, result.Status);
        return result.Document!.Domain;
    }

    /// <summary>Ce que l'audit doit voir : un compte ordinaire dans Account Operators, un droit donné à tous, un autre au support.</summary>
    private static void Weaken(ADObject domain)
    {
        var users = domain.Children.First(c => c.Name == "Users");
        var alice = new ADObject("alice", ADObjectType.User) { Parent = users, Owner = "Domain Admins", PwdLastSet = Now, LastLogonTimestamp = Now };
        alice.MemberOf.Add("Account Operators");
        users.Children.Add(alice);
        alice.UpdateDistinguishedNameTree();
        Flatten(domain).First(o => o.Name == "Guest").AccountFlags = ADAccountFlags.None;
        Flatten(domain).First(o => o.Name == "Backup Operators").Delegations.Add(new ADDelegation
        {
            TrusteeName = "Domain Users", TrusteeType = TrusteeType.Group, Right = "WriteProperty:member", RightCategory = RightCategory.WriteMembers
        });
    }

    internal static void Translate(ADObject domain, bool sids)
    {
        string T(string name) => French.GetValueOrDefault(name, name);
        foreach (var o in Flatten(domain))
        {
            if (o.Type is ADObjectType.User or ADObjectType.Group)
            {
                if (sids) o.BuiltInSid = BuiltInPrincipals.SidOf(o.Name);
                o.Name = T(o.Name);
                o.UpdateDistinguishedNameTree();
            }
            for (var i = 0; i < o.MemberOf.Count; i++) o.MemberOf[i] = T(o.MemberOf[i]);
            foreach (var names in new[] { o.PSOAppliesTo, o.GpoAppliesTo, o.GpoReadableBy, o.GpoDenyInteractiveLogon, o.GpoDenyRemoteInteractiveLogon, o.GpoLocalAdmins, o.Sessions })
                for (var i = 0; i < names?.Count; i++) names[i] = T(names[i]);
            foreach (var d in o.Delegations) d.TrusteeName = T(d.TrusteeName);
            if (o.Owner != null) o.Owner = !sids && o.Owner == "SYSTEM" ? "Système" : T(o.Owner);
            // L'ancien script écrivait les administrateurs locaux par défaut en anglais
            if (sids && o.LocalAdmins is { } admins) for (var i = 0; i < admins.Count; i++) admins[i] = T(admins[i]);
        }
    }

    private static string English(string name) => French.FirstOrDefault(p => p.Value == name).Key ?? name;

    /// <summary>Constats de l'audit et étapes des chemins, sous les noms anglais.</summary>
    private static List<string> Results(ADObject domain)
    {
        var findings = new ADSecurityAuditService().Run(domain, Now).Findings.Select(f => $"{f.Rule.Id} {English(f.Object.Name)}");
        var paths = new AttackPathService(domain, Now).PathsToDomainControl()
            .Select(p => English(p.Start.Label) + " > " + string.Join(" > ", p.Steps.Select(s => $"{s.Kind} {English(s.To.Label)}")));
        return findings.Concat(paths).Order(StringComparer.Ordinal).ToList();
    }

    [Theory]
    [InlineData("2019", true)]
    [InlineData("2022", true)]
    [InlineData("2025", true)]
    [InlineData("2019", false)]
    [InlineData("2022", false)]
    [InlineData("2025", false)]
    public async Task FrenchDomain_HasTheResultsOfTheEnglishOne(string version, bool sids)
    {
        var english = await Export(version);
        var french = await Export(version);
        Weaken(english);
        Weaken(french);
        var expected = Results(english);
        Translate(french, sids);
        if (!sids)
        {
            // Sans SID ni reconnaissance, l'audit se trompe : c'est le défaut signalé
            Assert.NotEqual(expected, Results(french));
            BuiltInPrincipals.IdentifyFrenchExport(french);
        }

        Assert.NotEmpty(expected);
        Assert.Equal(expected, Results(french));
        // Les noms de l'annuaire restent
        Assert.Contains(Flatten(french), o => o.Name == "Admins du domaine" && o.BuiltInSid == "S-1-5-21-domain-512");
    }

    [Fact]
    public async Task FrenchDomain_FreshExport_HasNoFalsePositiveOnAdminSdHolder()
    {
        var english = await Export("2022");
        var french = await Export("2022");
        Translate(french, sids: true);

        Assert.Equal(Results(english), Results(french));
        Assert.DoesNotContain(new ADSecurityAuditService().Run(french, Now).Findings, f => f.Object.Name == "AdminSDHolder");
    }

    /// <summary>Un compte appelé « Administrators » ou « Domain Admins » n'est pas privilégié pour autant : c'est le SID qui compte.</summary>
    [Fact]
    public async Task HomonymOfABuiltInGroup_IsNotPrivileged_AndARenamedOneStaysSo()
    {
        var domain = await Export("2022");
        Translate(domain, sids: true);
        var users = domain.Children.First(c => c.Name == "Users");
        var decoy = new ADObject("Domain Admins", ADObjectType.Group) { Parent = users };
        users.Children.Add(decoy);
        var real = Flatten(domain).First(o => o.BuiltInSid == "S-1-5-21-domain-512");
        Assert.Null(ADDomainEditor.Rename(domain, real, "Equipe T0", null, out _));

        var context = new AuditContext(domain, Now);

        Assert.Same(real, context.Group("Domain Admins"));
        Assert.Contains(real, context.ProtectedGroups);
        Assert.DoesNotContain(decoy, context.ProtectedGroups);
        Assert.False(context.IsPrivilegedPrincipal(decoy));
        Assert.True(context.IsPrivilegedPrincipal(real));
    }

    /// <summary>Dans un domaine fait dans SMAD-X aussi : renommer « Domain Admins » ne le fait pas disparaître de l'audit.</summary>
    [Fact]
    public void RenamedBuiltInGroup_StaysProtected()
    {
        var domain = new ADDataService().CreateFreshDomainStructure("contoso.local");
        Assert.All(Flatten(domain), o => Assert.Null(o.BuiltInSid));
        var admins = Flatten(domain).First(o => o is { Type: ADObjectType.Group, Name: "Domain Admins" });
        var before = Results(domain).Count;

        Assert.Null(ADDomainEditor.Rename(domain, admins, "Equipe T0", null, out _));

        Assert.Equal("S-1-5-21-domain-512", admins.BuiltInSid);
        Assert.Contains(admins, new AuditContext(domain, Now).ProtectedGroups);
        Assert.Equal(before, Results(domain).Count);
    }

    [Fact]
    public async Task EnglishDomain_IsLeftAsItIs()
    {
        var domain = await Export("2025");

        BuiltInPrincipals.IdentifyFrenchExport(domain);

        Assert.All(Flatten(domain), o => Assert.Null(o.BuiltInSid));
    }

    /// <summary>Un modèle de cloisonnement s'applique à un domaine en français : il trouve ses groupes intégrés et n'y laisse aucun nom anglais.</summary>
    [Fact]
    public async Task TierModel_AppliesToAFrenchDomain()
    {
        foreach (var model in TierModelCatalog.All)
        {
            var english = await Export("2022");
            var french = await Export("2022");
            Translate(french, sids: true);
            var expected = TierModelService.Apply(english, model, Now, registerTiers: false);
            var actual = TierModelService.Apply(french, model, Now, registerTiers: false);

            Assert.Equal(expected, actual);
            Assert.Empty(TierModelCompliance.Missing(new AuditContext(french, Now)));
            Assert.Equal(Results(english), Results(french));
            Assert.DoesNotContain(Flatten(french), o => o.MemberOf.Append(o.Owner ?? "").Concat(o.Delegations.Select(d => d.TrusteeName))
                .Concat(o.GpoDenyInteractiveLogon ?? []).Concat(o.GpoLocalAdmins ?? []).Any(French.ContainsKey));
        }
    }

    /// <summary>L'exercice, comme tiré de l'export d'un AD en français : domaine et objectifs.</summary>
    private static LabDefinition FrenchLab(LabDefinition source, bool sids)
    {
        var lab = JsonSerializer.Deserialize<LabDefinition>(JsonSerializer.Serialize(source, ADDataService.SerializerOptions), ADDataService.SerializerOptions)!;
        ADDataService.RestoreParentReferences(lab.Start.Domain, null);
        var principals = Flatten(lab.Start.Domain).Where(o => o.Type is ADObjectType.User or ADObjectType.Group).Select(o => o.Name).ToHashSet();
        string? T(string? name) => name != null && principals.Contains(name) ? French.GetValueOrDefault(name, name) : name;
        foreach (var c in lab.Objectives.Select(o => o.Check))
            (c.Object, c.Target, c.Group, c.Trustee) = (T(c.Object), T(c.Target), T(c.Group), T(c.Trustee));
        Translate(lab.Start.Domain, sids);
        return lab;
    }

    /// <summary>
    /// Studio, « Préparer un vrai domaine AD » : tiré d'un export en français, chaque exercice fourni donne le même script, la
    /// même correction et le même domaine à distribuer qu'en anglais. Sans cela, « Admins du domaine » serait créé en double.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RealAd_FromAFrenchExport_GivesTheSameScripts(bool sids)
    {
        foreach (var lab in new LabService().BuiltInLabs())
        {
            var english = RealAdScenario.Build([lab], Now, french: true);
            var source = FrenchLab(lab, sids);
            var french = RealAdScenario.Build([source], Now, french: true);

            Assert.Equal(RealAdSetupScript.Generate(english), RealAdSetupScript.Generate(french));
            Assert.Equal(RealAdPester.Tests(english), RealAdPester.Tests(french));
            Assert.Equal(english.Warnings, french.Warnings);
            Assert.Equal(english.Labs[0].Gaps, french.Labs[0].Gaps);
            Assert.DoesNotContain(french.Objects, o => o.IsNew && French.ContainsValue(o.Name) && o.Type == ADObjectType.Group);
            // Le sujet reste celui de l'enseignant, et l'exercice ouvert dans Studio ne change pas
            Assert.Same(source, french.Labs[0].Original);
            Assert.Contains(Flatten(source.Start.Domain), o => o.Name == "Admins du domaine");
        }
    }

    /// <summary>Un compte intégré renommé et un leurre qui a pris son nom restent deux comptes, chacun avec ses droits.</summary>
    [Fact]
    public void RealAd_RenamedAdministratorAndDecoy_StayTwoAccounts()
    {
        var lab = FrenchLab(new LabService().BuiltInLabs().Single(l => l.Id == "chemin-13-dcsync"), sids: true);
        var domain = lab.Start.Domain;
        var real = Flatten(domain).First(o => o.BuiltInSid == "S-1-5-21-domain-500");
        Assert.Null(ADDomainEditor.Rename(domain, real, "adm-secours", null, out _));
        var decoy = new ADObject("Administrator", ADObjectType.User) { Parent = real.Parent, Owner = "Admins du domaine", PwdLastSet = Now };
        decoy.MemberOf.Add("Opérateurs de compte");
        real.Parent!.Children.Add(decoy);
        decoy.UpdateDistinguishedNameTree();

        var scenario = RealAdScenario.Build([lab], Now, french: true);

        var created = Assert.Single(scenario.Objects, o => o.Name == "Administrator-2");
        Assert.True(created.IsNew);
        Assert.Equal(["Account Operators"], created.AddMemberOf);
        Assert.DoesNotContain(scenario.Objects, o => o.Name == "adm-secours" || o.Name == "Administrator" && o.IsNew);
        Assert.Contains(scenario.Warnings, w => w.Contains("adm-secours"));
        Assert.Contains(scenario.Warnings, w => w.Contains("Administrator-2"));
    }

    /// <summary>Pseudonymisé, un compte intégré renommé perd le nom que l'organisation lui a donné et garde son SID ; l'audit ne change pas.</summary>
    [Fact]
    public async Task Pseudonymized_KeepsTheSids_AndHidesARenamedAccount()
    {
        var domain = await Export("2022");
        Translate(domain, sids: true);
        var admin = Flatten(domain).First(o => o.BuiltInSid == "S-1-5-21-domain-500");
        Assert.Null(ADDomainEditor.Rename(domain, admin, "adm-secours", null, out _));

        var copy = DomainPseudonymizer.Pseudonymize(new ADRootDocument { Domain = domain }, "fr-FR", 1).Document.Domain;

        Assert.DoesNotContain("adm-secours", JsonSerializer.Serialize(copy, ADDataService.SerializerOptions));
        Assert.Equal("Administrator", Flatten(copy).First(o => o.BuiltInSid == "S-1-5-21-domain-500").Name);
        Assert.Contains(Flatten(copy), o => o.Name == "Admins du domaine" && o.BuiltInSid == "S-1-5-21-domain-512");
        Assert.Equal(new ADSecurityAuditService().Run(domain, Now).Findings.Select(f => f.Rule.Id).Order(),
                     new ADSecurityAuditService().Run(copy, Now).Findings.Select(f => f.Rule.Id).Order());
    }

    [Fact]
    public async Task Sid_SurvivesTheFile()
    {
        var domain = await Export("2022");
        Translate(domain, sids: true);
        var path = TempFile(".smad-x.json");
        Assert.True(await new ADDataService().SaveToFileAsync(domain, path));

        var read = (await new ADDataService().LoadDocumentAsync(path)).Document!.Domain;

        Assert.Equal(Results(domain), Results(read));
    }

    /// <summary>
    /// Le script d'import sur un domaine en français : l'objet garde son nom, son SID est écrit sans l'identifiant du domaine,
    /// et les administrateurs locaux par défaut portent le nom de l'annuaire. Un compte ordinaire n'a pas de SID.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_WritesTheSidOfBuiltInObjects(string shell)
    {
        if (!OperatingSystem.IsWindows()) return;
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var builder = script[script.IndexOf("function Build-NodeJson", StringComparison.Ordinal)..script.IndexOf("# ── 9. Domain root", StringComparison.Ordinal)];
        const string sid = "S-1-5-21-11-22-33";
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine("Add-Type -AssemblyName System.DirectoryServices")
            .AppendLine("function Get-ADObject { param($Filter, $SearchBase, $SearchScope, $Properties, $LDAPFilter, $Identity, $ErrorAction)")
            .AppendLine($"    if (\"$Filter\" -match 'objectSid' -and $sid -eq '{sid}-512') {{ [pscustomobject]@{{ SAMAccountName = 'Admins du domaine' }} }}")
            .AppendLine("    elseif (\"$Filter\" -match 'objectSid' -and $sid -eq 'S-1-5-32-544') { [pscustomobject]@{ SAMAccountName = 'Administrateurs' } } else { @() } }")
            .AppendLine("$gpoMap = @{}; $psoObjects = @()")
            .AppendLine(helpers)
            .AppendLine(builder)
            .AppendLine($"$domainSid = '{sid}'")
            .AppendLine("$sd = New-Object System.DirectoryServices.ActiveDirectorySecurity")
            .AppendLine("$sd.SetSecurityDescriptorSddlForm('O:SYD:')")
            .AppendLine("function New-Principal($class, $objectSid, $uac) { [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; MemberOf = @(); ObjectClass = $class; objectSid = $objectSid; userAccountControl = $uac; nTSecurityDescriptor = $sd } }")
            .AppendLine($"$nodes = @((Build-NodeJson -dn 'CN=Admins du domaine,CN=Users,DC=a' -name 'Admins du domaine' -simType 'Group' -adObj (New-Principal 'group' '{sid}-512' $null)),")
            .AppendLine("    (Build-NodeJson -dn 'CN=Opérateurs de compte,CN=Builtin,DC=a' -name 'Opérateurs de compte' -simType 'Group' -adObj (New-Principal 'group' 'S-1-5-32-548' $null)),")
            .AppendLine($"    (Build-NodeJson -dn 'CN=Alice,CN=Users,DC=a' -name 'alice' -simType 'User' -adObj (New-Principal 'user' '{sid}-1104' 512)),")
            .AppendLine($"    (Build-NodeJson -dn 'CN=PC1,CN=Computers,DC=a' -name 'PC1' -simType 'Computer' -adObj (New-Principal 'computer' '{sid}-1105' 4096)),")
            .AppendLine($"    (Build-NodeJson -dn 'CN=DC1,CN=Computers,DC=a' -name 'DC1' -simType 'Computer' -adObj (New-Principal 'computer' '{sid}-1000' 8192)))")
            .AppendLine("'[' + ($nodes -join ',') + ']'")
            .AppendLine("Get-SddlPrincipals 'SID(DA) SID(WD) SID(BA)' | ForEach-Object { \"= $_\" }");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath)).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var nodes = JsonSerializer.Deserialize<ADObject[]>(lines[0], new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } })!;

        Assert.DoesNotContain(sid, lines[0]);
        Assert.Equal(["S-1-5-21-domain-512", "S-1-5-32-548", null, null, null], nodes.Select(n => n.BuiltInSid));
        Assert.Equal(["Admins du domaine", "Opérateurs de compte", "alice"], nodes.Take(3).Select(n => n.Name));
        Assert.All(nodes, n => Assert.Equal("SYSTEM", n.Owner));
        Assert.Equal(["Admins du domaine"], nodes[3].LocalAdmins);
        Assert.Equal(["Administrateurs"], nodes[4].LocalAdmins);
        Assert.Equal(["= Admins du domaine", "= Everyone", "= Administrateurs"], lines[1..]);
    }
}
