using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SMADX.Models;
using SMADX.Services;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

public class BuiltInSecurityDefaultsTests
{
    private readonly ADObject _domain;

    public BuiltInSecurityDefaultsTests()
    {
        TierConfigurationService.Instance.ResetToDefaults();
        _domain = new ADDataService().CreateFreshDomainStructure("corp.local");
    }

    private ADObject Get(string name, ADObjectType type) => Flatten(_domain).First(o => o.Name == name && o.Type == type);

    [Fact]
    public void AccountFlags_MatchActiveDirectoryUserAccountControlBits()
    {
        Assert.Equal(0x2, (int)ADAccountFlags.AccountDisabled);
        Assert.Equal(0x20, (int)ADAccountFlags.PasswordNotRequired);
        Assert.Equal(0x10000, (int)ADAccountFlags.PasswordNeverExpires);
        Assert.Equal(0x80000, (int)ADAccountFlags.TrustedForDelegation);
        Assert.Equal(0x100000, (int)ADAccountFlags.NotDelegated);
        Assert.Equal(0x400000, (int)ADAccountFlags.DontRequirePreauth);
        Assert.Equal(0x1000000, (int)ADAccountFlags.TrustedToAuthForDelegation);
    }

    [Fact]
    public void Krbtgt_IsDisabledProtectedWithKadminSpn()
    {
        var krbtgt = Get("krbtgt", ADObjectType.User);

        Assert.Equal(ADAccountFlags.AccountDisabled, krbtgt.AccountFlags);
        Assert.True(krbtgt.AdminCount);
        Assert.Equal(["kadmin/changepw"], krbtgt.ServicePrincipalNames);
    }

    [Fact]
    public void BuiltInUsers_HaveRealUserAccountControl()
    {
        Assert.Equal(ADAccountFlags.PasswordNeverExpires, Get("Administrator", ADObjectType.User).AccountFlags);
        Assert.Equal(ADAccountFlags.AccountDisabled | ADAccountFlags.PasswordNotRequired | ADAccountFlags.PasswordNeverExpires,
            Get("Guest", ADObjectType.User).AccountFlags);
        Assert.True(Get("Administrator", ADObjectType.User).AdminCount);
        Assert.False(Get("Guest", ADObjectType.User).AdminCount);
    }

    [Fact]
    public void DomainController_HasUnconstrainedDelegationAndDcSpns()
    {
        var dc = Get("DC01", ADObjectType.Computer);

        Assert.Equal(ADAccountFlags.TrustedForDelegation, dc.AccountFlags);
        Assert.Contains("ldap/DC01.corp.local", dc.ServicePrincipalNames);
        Assert.Contains("GC/DC01.corp.local/corp.local", dc.ServicePrincipalNames);
        Assert.False(dc.AdminCount); // SDProp ignore l'appartenance par le groupe principal
    }

    [Fact]
    public void Workstation_HasHostSpnsButNoDelegation()
    {
        // Un domaine neuf n'a pas de poste : celui de la base des exercices
        var workstation = Flatten(new ADDataService().CreateLabBaseStructure("corp.local")).First(o => o is { Name: "WORKSTATION-01", Type: ADObjectType.Computer });

        Assert.Equal(ADAccountFlags.None, workstation.AccountFlags);
        Assert.Contains("HOST/WORKSTATION-01.corp.local", workstation.ServicePrincipalNames);
        Assert.DoesNotContain(workstation.ServicePrincipalNames, s => s.StartsWith("ldap/"));
    }

    [Theory]
    [InlineData("Administrators", ADGroupScope.DomainLocal, true)]   // Builtin
    [InlineData("Domain Admins", ADGroupScope.Global, true)]
    [InlineData("Domain Users", ADGroupScope.Global, false)]
    [InlineData("Enterprise Admins", ADGroupScope.Universal, true)]
    [InlineData("Schema Admins", ADGroupScope.Universal, true)]
    [InlineData("DnsAdmins", ADGroupScope.DomainLocal, false)]
    [InlineData("Protected Users", ADGroupScope.Global, false)]
    public void Groups_HaveRealScopeAndAdminCount(string name, ADGroupScope scope, bool adminCount)
    {
        var group = Get(name, ADObjectType.Group);

        Assert.Equal(scope, group.GroupScope);
        Assert.Equal(ADGroupCategory.Security, group.GroupCategory);
        Assert.Equal(adminCount, group.AdminCount);
    }

    [Fact]
    public void Objects_HaveTheOwnersOfARealFreshDomain()
    {
        string Owner(string name) => Flatten(_domain).First(o => o.Name == name).Owner!;
        // Venus des comptes et groupes locaux du serveur promu : Administrators ; créés par le rôle DNS : SYSTEM
        Assert.Equal("Administrators", Owner("Guest"));
        Assert.Equal("Administrators", Owner("Remote Desktop Users"));
        Assert.Equal("Administrators", Owner("Builtin"));
        Assert.Equal("Domain Admins", Owner("Pre-Windows 2000 Compatible Access")); // propre aux contrôleurs de domaine
        Assert.Equal("SYSTEM", Owner("DnsAdmins"));
        // Protégés par AdminSDHolder : SDProp leur donne son propriétaire
        Assert.Equal("Domain Admins", Owner("Administrator"));
        Assert.Equal("Domain Admins", Owner("Backup Operators"));
        Assert.Equal("Domain Admins", Owner("krbtgt"));
        Assert.All(Flatten(_domain).Where(o => o != _domain), o => Assert.Contains(o.Owner, new[] { "Domain Admins", "Administrators", "SYSTEM", "Enterprise Admins" }));
    }

    [Fact]
    public void SampleGmsa_HasSpn()
    {
        var gmsa = Flatten(new ADDataService().CreateSampleStructure()).First(o => o.Type == ADObjectType.GMSA);

        Assert.Equal([$"HTTP/{gmsa.Name}.contoso.com"], gmsa.ServicePrincipalNames);
    }
}

public class SecurityAttributesModelTests
{
    private static ADObject ServiceAccount()
    {
        var svc = new ADObject("svc-sql", ADObjectType.User)
        {
            AccountFlags = ADAccountFlags.DontRequirePreauth | ADAccountFlags.TrustedToAuthForDelegation,
            AdminCount = true,
            Owner = "Helpdesk"
        };
        svc.ServicePrincipalNames.Add("MSSQLSvc/sql01.contoso.com:1433");
        svc.AllowedToDelegateTo.Add("cifs/fs01.contoso.com");
        return svc;
    }

    [Fact]
    public void Clone_LikeActiveDirectoryCopy_KeepsOptionsButNotSpnAdminCountOrOwner()
    {
        var clone = ServiceAccount().Clone();

        Assert.Equal(ADAccountFlags.DontRequirePreauth | ADAccountFlags.TrustedToAuthForDelegation, clone.AccountFlags);
        Assert.Equal(["cifs/fs01.contoso.com"], clone.AllowedToDelegateTo);
        Assert.Empty(clone.ServicePrincipalNames);
        Assert.False(clone.AdminCount);
        Assert.Null(clone.Owner);
    }

    [Fact]
    public async Task SecurityAttributes_RoundTripThroughJson()
    {
        var domain = BuildSmallDomain();
        Add(Find(domain, "Corp"), ServiceAccount());
        var group = Find(domain, "Helpdesk");
        group.GroupScope = ADGroupScope.DomainLocal;
        group.GroupCategory = ADGroupCategory.Distribution;
        var service = new ADDataService();
        var path = TempFile(".smad-x.json");

        await service.SaveDocumentAsync(new ADRootDocument { Domain = domain }, path);
        var loaded = (await service.LoadDocumentAsync(path)).Document!.Domain;

        var svc = Find(loaded, "svc-sql");
        Assert.Equal(ADAccountFlags.DontRequirePreauth | ADAccountFlags.TrustedToAuthForDelegation, svc.AccountFlags);
        Assert.Equal(["MSSQLSvc/sql01.contoso.com:1433"], svc.ServicePrincipalNames);
        Assert.Equal(["cifs/fs01.contoso.com"], svc.AllowedToDelegateTo);
        Assert.True(svc.AdminCount);
        Assert.Equal("Helpdesk", svc.Owner);
        Assert.Equal(ADGroupScope.DomainLocal, Find(loaded, "Helpdesk").GroupScope);
        Assert.Equal(ADGroupCategory.Distribution, Find(loaded, "Helpdesk").GroupCategory);
        // Les drapeaux s'écrivent par leur nom : le fichier reste lisible par un humain
        Assert.Contains("\"DontRequirePreauth, TrustedToAuthForDelegation\"", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task FileWithoutSecurityAttributes_LoadsWithDefaults()
    {
        var path = TempFile(".smad-x.json");
        await File.WriteAllTextAsync(path, """{ "Version": 2, "Domain": { "Name": "old.local", "Type": "Domain", "Children": [ { "Name": "jdoe", "Type": "User" } ] } }""");

        var user = (await new ADDataService().LoadDocumentAsync(path)).Document!.Domain.Children[0];

        Assert.Equal(ADAccountFlags.None, user.AccountFlags);
        Assert.Empty(user.ServicePrincipalNames);
        Assert.False(user.AdminCount);
        Assert.Null(user.GroupScope);
        Assert.Null(user.Owner);
    }

    [Fact]
    public void Diff_ReportsSecurityChangesFlagByFlag()
    {
        var before = BuildSmallDomain();
        var after = BuildSmallDomain();
        var jdoe = Find(after, "jdoe");
        jdoe.AccountFlags = ADAccountFlags.DontRequirePreauth;
        jdoe.ServicePrincipalNames.Add("HTTP/intranet");
        jdoe.Owner = "Helpdesk";

        var change = Assert.Single(ADDiffService.Compare(new DomainSnapshot { Root = before }, new DomainSnapshot { Root = after }));

        Assert.Equal(ChangeCategory.Security, change.ChangeCategory);
        Assert.Contains(change.ChangedFields, f => f.Field == "DontRequirePreauth +");
        Assert.Contains(change.ChangedFields, f => f is { Field: "SPN +", NewValue: "HTTP/intranet" });
        Assert.Contains(change.ChangedFields, f => f is { Field: "Owner", NewValue: "Helpdesk" });
    }
}

public class ObjectSecurityViewModelTests
{
    [Fact]
    public void Flags_ToggleOnlyTheirBit()
    {
        var user = new ADObject("jdoe", ADObjectType.User) { AccountFlags = ADAccountFlags.PasswordNeverExpires };
        var vm = new ObjectSecurityViewModel(user);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        vm.DontRequirePreauth = true;
        vm.PasswordNeverExpires = false;

        Assert.Equal(ADAccountFlags.DontRequirePreauth, user.AccountFlags);
        Assert.Equal(["DontRequirePreauth", "PasswordNeverExpires"], changed);
    }

    [Fact]
    public void Computer_LapsLocalAdminsAndSessions_AreEditedAndSeenByTheAudit()
    {
        var domain = BuildSmallDomain();
        var pc = Add(Find(domain, "Corp"), new ADObject("PC-01", ADObjectType.Computer) { Tier = "Tier 2" });
        var admin = Add(Find(domain, "Corp"), new ADObject("adm-x", ADObjectType.User) { Tier = "Tier 0" });
        Add(domain, new ADObject("Domain Admins", ADObjectType.Group) { Tier = "Tier 0", AdminCount = true });
        admin.MemberOf.Add("Domain Admins");
        var vm = new ObjectSecurityViewModel(pc);
        var audit = () => new SMADX.Services.Audit.ADSecurityAuditService().Run(domain).Findings.Select(f => f.Rule.Id).ToHashSet();
        Assert.True(vm.IsComputer);
        Assert.Contains("LAPS-01", audit());

        vm.Laps = true;
        Assert.NotNull(pc.LapsPasswordExpiration);
        Assert.Equal(pc.LapsPasswordExpiration, vm.LapsPasswordExpiration);
        Assert.DoesNotContain("LAPS-01", audit());

        vm.LocalAdminsText = " Domain Admins \n\nHelpdesk\nhelpdesk";
        Assert.Equal(["Domain Admins", "Helpdesk"], pc.LocalAdmins!);
        vm.SessionsText = "adm-x";
        Assert.Contains("TIER-04", audit());

        vm.SessionsText = "";
        Assert.Empty(pc.Sessions!);
        Assert.DoesNotContain("TIER-04", audit());
        vm.Laps = false;
        Assert.Null(pc.LapsPasswordExpiration);
    }

    [Fact]
    public void SpnText_IsTrimmedAndDeduplicated()
    {
        var computer = new ADObject("SRV01", ADObjectType.Computer);
        var vm = new ObjectSecurityViewModel(computer);

        vm.ServicePrincipalNamesText = "  HTTP/srv01 \r\n\r\nhttp/SRV01\nMSSQLSvc/srv01:1433\n";

        Assert.Equal(["HTTP/srv01", "MSSQLSvc/srv01:1433"], computer.ServicePrincipalNames);
        Assert.Equal($"HTTP/srv01{Environment.NewLine}MSSQLSvc/srv01:1433", vm.ServicePrincipalNamesText);
    }

    [Fact]
    public void Group_ExposesScopeCategoryButNoAccountOptions()
    {
        var group = new ADObject("GG-Test", ADObjectType.Group);
        var vm = new ObjectSecurityViewModel(group);

        vm.GroupScope = ADGroupScope.Universal;
        vm.Owner = "  Helpdesk ";

        Assert.True(vm.IsGroup);
        Assert.False(vm.IsAccount);
        Assert.Equal(ADGroupScope.Universal, group.GroupScope);
        Assert.Equal("Helpdesk", group.Owner);
    }

    [Fact]
    public void MainViewModel_EditsThePasswordPolicyOfTheDomainAndOfAPso()
    {
        var main = new MainWindowViewModel(new FakeDialogService());
        var domain = main.RootNodes[0];

        main.SelectedNode = domain;
        Assert.NotNull(main.SelectedPasswordPolicy);
        Assert.False(main.SelectedPasswordPolicy.IsPso);
        Assert.Equal(7, main.SelectedPasswordPolicy.MinPasswordLength); // politique par défaut d'AD
        main.SelectedPasswordPolicy.MinPasswordLength = 14;
        main.SelectedPasswordPolicy.LockoutThreshold = 10m;
        Assert.Equal(14, domain.Data.PSOMinPasswordLength);
        Assert.Equal(10, domain.Data.PSOLockoutThreshold);
        Assert.True(main.SelectedPasswordPolicy.IsDomain);
        main.SelectedPasswordPolicy.MachineAccountQuota = 0;
        Assert.Equal(0, domain.Data.MachineAccountQuota);

        main.SelectedNode = Flatten(main.RootNodes[0]).First(n => n.Data.Type == ADObjectType.PasswordSettingsObject);
        Assert.True(main.SelectedPasswordPolicy!.IsPso);

        main.SelectedNode = domain.Children.First(c => c.Data.Type == ADObjectType.Container);
        Assert.Null(main.SelectedPasswordPolicy);
    }

    private static IEnumerable<ADTreeNode> Flatten(ADTreeNode node) => new[] { node }.Concat(node.Children.SelectMany(Flatten));

    [Fact]
    public async Task ImportScript_ReadsTheDefaultDomainPasswordPolicy_LapsAndGmsaReaders()
    {
        var path = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(path));

        var script = await File.ReadAllTextAsync(path);
        Assert.Contains("Get-ADDefaultDomainPasswordPolicy", script);
        Assert.Contains("ms-DS-MachineAccountQuota", script);
        // LAPS vient d'une extension du schéma : ses attributs y sont cherchés, pour l'ancien LAPS comme pour Windows LAPS
        Assert.Contains("msLAPS-PasswordExpirationTime", script);
        Assert.Contains("ms-Mcs-AdmPwd", script);
        Assert.Contains("PrincipalsAllowedToRetrieveManagedPassword", script);
    }

    [Fact]
    public void MainViewModel_ExposesSecurityOfSelection()
    {
        var main = new MainWindowViewModel(new FakeDialogService());

        main.SelectedNode = main.RootNodes[0].Children.First(c => c.Data.Name == "Users");
        main.SelectedNode = main.SelectedNode.Children.First(c => c.Data.Name == "krbtgt");

        Assert.NotNull(main.SelectedSecurity);
        Assert.True(main.SelectedSecurity.AccountDisabled);
        Assert.Equal("kadmin/changepw", main.SelectedSecurity.ServicePrincipalNamesText);
    }
}

public class SecurityPowerShellTests
{
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ParsesWithoutErrors(string shell)
    {
        var path = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(path));

        var output = await PowerShellRunner.RunAsync(shell, "-Command",
            "$t=$null;$e=$null;" +
            $"[void][System.Management.Automation.Language.Parser]::ParseFile('{path}',[ref]$t,[ref]$e);" +
            "$e | ForEach-Object { \"$($_.Extent.StartLineNumber): $($_.Message)\" }");

        Assert.True(string.IsNullOrWhiteSpace(output), $"Erreurs d'analyse {shell} :\n{output}");
    }

    /// <summary>
    /// Classement des ACE par le contrôle qu'elles donnent : une lecture n'est pas une délégation, et un
    /// contrôle total limité aux ordinateurs n'atteint ni les utilisateurs ni les groupes.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ClassifiesAcesByTheControlTheyGive(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];

        const string None = "00000000-0000-0000-0000-000000000000";
        const string Computer = "bf967a86-0de6-11d0-a285-00aa003049e2";
        const string Member = "bf9679c0-0de6-11d0-a285-00aa003049e2";
        const string Spn = "f3a64788-5306-11d1-a9c5-0000f80367c1";
        const string Laps = "11111111-2222-3333-4444-555555555555"; // GUID propre à la forêt, lu dans le schéma
        const string LapsExpiration = "66666666-7777-8888-9999-000000000000";
        var cases = new (string Rights, string ObjectType, string Inherited, string Expected)[]
        {
            ("0x20094", None, None, "-"),                                        // GenericRead : lecture seule
            ("0xF01FF", None, None, "GenericAll|FullControl"),
            ("0xF01FF", None, Computer, "GenericAll:computer|ComputerManagement"),
            ("0x40000", None, None, "WriteDacl|WriteDacl"),
            ("0x80000", None, None, "WriteOwner|WriteOwner"),
            ("0x100", "00299570-246d-11d0-a768-00aa006e0529", None, "ResetPassword|PasswordReset"),
            ("0x100", None, None, "AllExtendedRights|AllExtendedRights"),
            ("0x100", "1131f6ad-9c07-11d1-f79f-00c04fc2dcd2", None, "DS-Replication-Get-Changes-All|Replication"),
            ("0x100", "1131f6aa-9c07-11d1-f79f-00c04fc2dcd2", None, "DS-Replication-Get-Changes|Other"),
            ("0x20", Member, None, "WriteProperty:member|WriteMembers"),
            ("0x8", Member, None, "Self:member|WriteMembers"),
            ("0x20028", None, None, "GenericWrite|GenericWrite"),
            ("0x20", "5b47d60f-6090-40b2-9f37-2a4de88f3063", None, "WriteProperty:msDS-KeyCredentialLink|WriteKeyCredentialLink"),
            ("0x20", "3f78c3e5-f79a-46bd-a0b8-9d18116ddc79", None, "WriteProperty:msDS-AllowedToActOnBehalfOfOtherIdentity|WriteAllowedToAct"),
            ("0x20", Spn, None, "WriteProperty:servicePrincipalName|WriteSpn"),
            ("0x8", Spn, None, "Self:servicePrincipalName|WriteSpn"),
            ("0x20", "f30e3bbe-9ff0-11d1-b603-0000f80367c1", None, "WriteProperty:gPLink|WriteGPLink"),
            ("0x10", Laps, Computer, "ReadProperty:ms-Mcs-AdmPwd|ReadLapsPassword"),
            ("0x110", Laps, Computer, "ReadProperty:ms-Mcs-AdmPwd|ReadLapsPassword"),
            ("0x10", None, None, "-"),                                           // lire tous les attributs : pas le mot de passe LAPS, confidentiel
            ("0x3", Computer, None, "CreateChild:computer|ComputerManagement"),
            ("0x3", "bf967aba-0de6-11d0-a285-00aa003049e2", None, "CreateChild:user|Other"),       // Account Operators sur Users
            ("0x20", "28630ebf-41d5-11d1-a9c1-0000f80367c1", None, "WriteProperty:lockoutTime|AccountUnlock"),
            // Droits étendus de tout domaine neuf : nommés, et pas des délégations de déverrouillage
            ("0x100", "280f369c-67c7-438e-ae98-1d46f3c6f541", None, "Update-Password-Not-Required-Bit|Other"),
            ("0x100", "3e0f7e18-2c7a-4c10-ba82-4d926db99a3e", None, "DS-Clone-Domain-Controller|Other"),
            ("0x20", "bf967a7f-0de6-11d0-a285-00aa003049e2", None, "WriteProperty:userCertificate|AttributeWrite"),
            // Contrôle total des seules informations de récupération BitLocker ou des contacts : aucun compte, aucun groupe
            ("0xF01FF", None, "ea715d30-8f53-40d0-bd1e-6109186d782c", "GenericAll:msFVE-RecoveryInformation|Other"),
            ("0xF01FF", None, "5cb41ed0-0e4c-11d0-a286-00aa003049e2", "GenericAll:contact|Other"),
            ("0xF01FF", None, "bf967aba-0de6-11d0-a285-00aa003049e2", "GenericAll:user|FullControl"),  // les utilisateurs, et eux seuls
            ("0xF01FF", None, "bf967a9c-0de6-11d0-a285-00aa003049e2", "GenericAll:group|FullControl"),
            ("0x20028", None, "bf967aba-0de6-11d0-a285-00aa003049e2", "GenericWrite:user|GenericWrite"),
            ("0x40000", None, "bf967aba-0de6-11d0-a285-00aa003049e2", "WriteDacl:user|WriteDacl"),
            ("0x80000", None, "bf967a9c-0de6-11d0-a285-00aa003049e2", "WriteOwner:group|WriteOwner"),
            ("0x40000", None, "5cb41ed0-0e4c-11d0-a286-00aa003049e2", "WriteDacl:contact|Other"),
            ("0xF01FF", None, "bf967aa5-0de6-11d0-a285-00aa003049e2", "GenericAll|FullControl"),       // les OU filles, et ce qu'elles contiennent
            ("0x3", "5cb41ed0-0e4c-11d0-a286-00aa003049e2", None, "CreateChild:contact|Other"),
            // Réinitialiser le mot de passe LAPS : écrire sa date d'expiration (GUID propre à la forêt, lu dans le schéma)
            ("0x20", LapsExpiration, Computer, "WriteProperty:ms-Mcs-AdmPwdExpirationTime|AttributeWrite"),
        };

        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine(helpers)
            .AppendLine($"$lapsPasswordGuids[[guid]'{Laps}'] = 'ms-Mcs-AdmPwd'")
            .AppendLine($"$attributeNames[[guid]'{LapsExpiration}'] = 'ms-Mcs-AdmPwdExpirationTime'");
        foreach (var c in cases)
            harness.AppendLine($"$r = Get-DelegationRight {c.Rights} '{c.ObjectType}' '{c.Inherited}'; if ($r) {{ $r -join '|' }} else {{ '-' }}");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal(cases.Select(c => c.Expected), lines);
    }

    /// <summary>
    /// Paramètres des GPO lus dans SYSVOL : refus d'ouverture de session et groupes restreints (GptTmpl.inf, en UTF-16
    /// comme ceux que Windows écrit), administrateurs locaux par les préférences (Groups.xml), filtre WMI.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ReadsGpoSettingsFromSysvol(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];

        var sysvol = Directory.CreateTempSubdirectory("smadx-sysvol").FullName;
        var restrictions = Directory.CreateDirectory(Path.Combine(sysvol, "{11111111-1111-1111-1111-111111111111}", "Machine", "Microsoft", "Windows NT", "SecEdit"));
        await File.WriteAllTextAsync(Path.Combine(restrictions.FullName, "GptTmpl.inf"), string.Join("\r\n",
            "[Unicode]", "Unicode=yes", "[Version]", "signature=\"$CHICAGO$\"", "Revision=1",
            "[Privilege Rights]",
            "SeDenyInteractiveLogonRight = *S-1-1-0,CONTOSO\\Tier2Admins",
            "SeDenyRemoteInteractiveLogonRight = Tier2Admins,*S-1-5-113",
            "SeDenyNetworkLogonRight = *S-1-5-32-546",
            "[Group Membership]", "*S-1-5-32-544__Memberof =", "*S-1-5-32-544__Members = Tier1ServerOperators", ""), Encoding.Unicode);
        var preferences = Directory.CreateDirectory(Path.Combine(sysvol, "{22222222-2222-2222-2222-222222222222}", "Machine", "Preferences", "Groups"));
        await File.WriteAllTextAsync(Path.Combine(preferences.FullName, "Groups.xml"), """
            <?xml version="1.0" encoding="utf-8"?>
            <Groups clsid="{3125E937-EB16-4b4c-9934-544FC6D24D26}">
              <Group clsid="{6D4A79E4-529C-4481-ABD0-F5BD7EA93BA7}" name="Administrators (built-in)" uid="{1}">
                <Properties action="U" groupSid="S-1-5-32-544" groupName="Administrators (built-in)" deleteAllUsers="0" deleteAllGroups="0">
                  <Members>
                    <Member name="CONTOSO\L-S-T1_LocalAdmins_Servers" action="ADD" sid=""/>
                    <Member name="CONTOSO\L-S_LocalAdmins_%ComputerName%" action="ADD" sid=""/>
                    <Member name="CONTOSO\Old-Admins" action="REMOVE" sid=""/>
                  </Members>
                </Properties>
              </Group>
            </Groups>
            """);

        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine(helpers)
            .AppendLine($"$r = Get-GpoSettingsJson '{Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(restrictions.FullName))))}' 'SELECT * FROM Win32_OperatingSystem WHERE ProductType = \"1\"'; if ($r) {{ $r }} else {{ '-' }}")
            .AppendLine($"$r = Get-GpoSettingsJson '{Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(preferences.FullName)))}' 'SELECT * FROM Win32_OperatingSystem WHERE ProductType <> 1'; if ($r) {{ $r }} else {{ '-' }}")
            .AppendLine($"$r = Get-GpoSettingsJson '{sysvol}' 'SELECT * FROM Win32_OperatingSystem WHERE Version LIKE \"10.%\"'; if ($r) {{ $r }} else {{ '-' }}")
            .AppendLine($"$r = Get-GpoSettingsJson '{sysvol}' ''; if ($r) {{ $r }} else {{ '-' }}");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal(
        [
            ",\"GpoDenyInteractiveLogon\":[\"Everyone\",\"Tier2Admins\"],\"GpoDenyRemoteInteractiveLogon\":[\"Tier2Admins\",\"Local account\"],"
                + "\"GpoLocalAdmins\":[\"Tier1ServerOperators\"],\"GpoReplaceLocalAdmins\":true,\"GpoWmiQuery\":\"SELECT * FROM Win32_OperatingSystem WHERE ProductType = \\\"1\\\"\"",
            ",\"GpoLocalAdmins\":[\"L-S-T1_LocalAdmins_Servers\"],\"GpoWmiQuery\":\"SELECT * FROM Win32_OperatingSystem WHERE ProductType <> 1\"",
            ",\"GpoWmiQuery\":\"SELECT * FROM Win32_OperatingSystem WHERE Version LIKE \\\"10.%\\\"\"",
            "-"
        ], lines);
        // Ce que le script écrit se relit dans SMAD-X, qui tire le type d'ordinateurs des requêtes à l'ouverture
        var gpo = System.Text.Json.JsonSerializer.Deserialize<ADObject>("{\"Name\":\"GPO\",\"Type\":\"Policy\"" + lines[0] + "}", ADDataService.SerializerOptions)!;
        Assert.Equal(["Tier2Admins", "Local account"], gpo.GpoDenyRemoteInteractiveLogon!);
        ADDataService.ApplyImportedWmiFilters(gpo);
        Assert.Equal(GpoComputerFilter.Workstations, gpo.GpoComputerFilter);
    }

    /// <summary>
    /// Registry.pol tel que Windows l'écrit, et filtrage de sécurité lu dans l'ACL de la GPO : ce que SMAD-X connaît est
    /// relevé, le reste ne sort pas du domaine.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ReadsPolicySettingsAndSecurityFiltering(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var functions = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];

        var gpo = Directory.CreateTempSubdirectory("smadx-pol").FullName;
        await WritePol(Path.Combine(gpo, "Machine"),
            (@"Software\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", 4, BitConverter.GetBytes(0)),
            (@"Software\Interne", "Secret", 1, Encoding.Unicode.GetBytes("mot de passe\0")),
            (@"Software\Policies\Microsoft\Windows\System", "UserPolicyMode", 4, BitConverter.GetBytes(2)));
        await WritePol(Path.Combine(gpo, "User"),
            (@"Software\Microsoft\Windows\CurrentVersion\Policies\System", "Wallpaper", 1, Encoding.Unicode.GetBytes(@"\\srv\fond [1];.jpg" + "\0")),
            (@"Software\Policies\Microsoft\Windows\Control Panel\Desktop", "ScreenSaveTimeOut", 1, Encoding.Unicode.GetBytes("600\0")));

        const string gpc = "(A;CI;CCDCLCSWRPWPDTLOSDRCWDWO;;;S-1-5-21-1-2-3-512)(A;CI;CCDCLCSWRPWPDTLOSDRCWDWO;;;SY)(A;CI;LCRPLORC;;;ED)";
        const string apply = "edacfd8f-ffb3-11d1-b41d-00a0c968f939";
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine(functions)
            .AppendLine("$wellKnownNames['S-1-5-21-1-2-3-1105'] = 'GG-Ventes'; $wellKnownNames['S-1-5-21-1-2-3-515'] = 'Domain Computers'")
            .AppendLine($"Get-GpoSettingsJson '{gpo}' ''");
        // Les listes de contrôle d'accès n'existent dans .NET que sous Windows, seul système où le script d'import sert
        if (OperatingSystem.IsWindows()) harness
            .AppendLine("function Read-Sddl([string]$sddl) { $sd = New-Object System.DirectoryServices.ActiveDirectorySecurity; $sd.SetSecurityDescriptorSddlForm($sddl); $r = Get-GpoFilteringJson $sd 'G'; if ($r) { $r } else { '-' } }")
            // Une GPO neuve : tout le monde la lit et se la voit appliquer, rien à dire
            .AppendLine($"Read-Sddl 'D:P{gpc}(A;CI;LCRPLORC;;;AU)(OA;CI;CR;{apply};;AU)'")
            .AppendLine($"Read-Sddl 'D:P{gpc}(A;CI;LCRPLORC;;;S-1-5-21-1-2-3-1105)(OA;CI;CR;{apply};;S-1-5-21-1-2-3-1105)(A;CI;LCRPLORC;;;S-1-5-21-1-2-3-515)'")
            .AppendLine($"Read-Sddl 'D:P{gpc}'");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var read = System.Text.Json.JsonSerializer.Deserialize<ADObject>("{\"Name\":\"G\",\"Type\":\"Policy\"" + lines[0] + "}", ADDataService.SerializerOptions)!;
        ADDataService.ApplyImportedWmiFilters(read);
        Assert.DoesNotContain("Secret", lines[0]);
        Assert.Equal(new Dictionary<string, string>
        {
            ["Loopback"] = GpoSetting.Replace, ["NoMulticastNames"] = GpoSetting.Enabled, ["ScreenSaverTimeout"] = "600", ["Wallpaper"] = @"\\srv\fond [1];.jpg"
        }, read.GpoSettings!);
        if (OperatingSystem.IsWindows()) Assert.Equal(["-", ",\"GpoAppliesTo\":[\"GG-Ventes\"],\"GpoReadableBy\":[\"Domain Computers\"]", ",\"GpoAppliesTo\":[]"], lines[1..]);
    }

    private static async Task WritePol(string folder, params (string Key, string Name, int Type, byte[] Data)[] values)
    {
        Directory.CreateDirectory(folder);
        using var stream = new MemoryStream();
        void Text(string s) => stream.Write(Encoding.Unicode.GetBytes(s));
        stream.Write("PReg\u0001\0\0\0"u8);
        foreach (var v in values)
        {
            Text($"[{v.Key}\0;{v.Name}\0;");
            stream.Write(BitConverter.GetBytes(v.Type));
            Text(";");
            stream.Write(BitConverter.GetBytes(v.Data.Length));
            Text(";");
            stream.Write(v.Data);
            Text("]");
        }
        await File.WriteAllBytesAsync(Path.Combine(folder, "Registry.pol"), stream.ToArray());
    }

    /// <summary>
    /// Silos d'authentification : les ordinateurs depuis lesquels la stratégie du silo laisse ses comptes s'authentifier
    /// (SID ou alias SDDL dans l'ACE conditionnelle), et le silo tel que le script l'écrit.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ReadsAuthenticationSilos(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine(helpers)
            .AppendLine("(Get-SddlPrincipals 'O:SYG:SYD:(XA;OICI;CR;;;WD;(Member_of_any {SID(DD), SID(S-1-1-0), SID(DD)}))') -join '|'")
            .AppendLine("ConvertTo-SiloJson 'Tier0' 'Comptes \"Tier 0\"' $true @('adm-x') @('DC01', 'Domain Controllers', 'DC01')");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.Equal("Domain Controllers|Everyone", lines[0]);
        var silo = System.Text.Json.JsonSerializer.Deserialize<ADAuthenticationSilo>(lines[1], ADDataService.SerializerOptions)!;
        Assert.Equal(("Tier0", "Comptes \"Tier 0\"", true), (silo.Name, silo.Description, silo.Enforced));
        Assert.Equal(["adm-x"], silo.Members);
        Assert.Equal(["DC01", "Domain Controllers"], silo.Computers);
    }

    /// <summary>
    /// Exécute la vraie fonction Build-NodeJson du script d'import, avec les cmdlets AD remplacées par
    /// des bouchons, sur un compte AS-REP roastable avec SPN ; le JSON produit doit se relire en ADObject.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_EmitsSecurityAttributesAsSmadxJson(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);

        // Les fonctions et tables d'aide, sans les prérequis ni la collecte sur un vrai domaine
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var builder = script[script.IndexOf("function Build-NodeJson", StringComparison.Ordinal)..script.IndexOf("# ── 9. Domain root", StringComparison.Ordinal)];

        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine("function Get-ADObject { @() }")
            .AppendLine("$gpoMap = @{}; $psoObjects = @()")
            .AppendLine(helpers)
            .AppendLine(builder)
            .AppendLine("$user = [pscustomobject]@{")
            .AppendLine("    Description = 'Compte de service'; WhenCreated = $null; WhenChanged = $null; MemberOf = @()")
            .AppendLine("    userAccountControl = 0x410200   # NORMAL_ACCOUNT + DONT_EXPIRE_PASSWORD + DONT_REQ_PREAUTH")
            .AppendLine("    servicePrincipalName = @('MSSQLSvc/sql01.contoso.com:1433', 'MSSQLSvc/sql01.contoso.com')")
            .AppendLine("    'msDS-AllowedToDelegateTo' = @('cifs/fs01.contoso.com')")
            .AppendLine("    adminCount = 1")
            .AppendLine("    lastLogonTimestamp = 134000000000000000   # FileTime")
            .AppendLine("    pwdLastSet = 0                            # 0 = doit changer à la prochaine connexion")
            .AppendLine("    nTSecurityDescriptor = [pscustomobject]@{ Owner = 'CONTOSO\\Helpdesk' }")
            .AppendLine("}")
            .AppendLine("Build-NodeJson -dn 'CN=svc-sql,OU=Services,DC=contoso,DC=com' -name 'svc-sql' -simType 'User' -adObj $user")
            .AppendLine("$group = [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; MemberOf = @(); groupType = -2147483640 }")
            .AppendLine("Build-NodeJson -dn 'CN=GU-Test,DC=contoso,DC=com' -name 'GU-Test' -simType 'Group' -adObj $group")
            // Windows LAPS déployé : l'expiration du mot de passe est lue ; un poste a Domain Admins pour administrateur local, un DC Administrators
            .AppendLine("$lapsExpirationAttrs = @('msLAPS-PasswordExpirationTime')")
            .AppendLine("$pc = [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; MemberOf = @(); userAccountControl = 0x1000; 'msLAPS-PasswordExpirationTime' = 134100000000000000 }")
            .AppendLine("Build-NodeJson -dn 'CN=PC-001,OU=Postes,DC=contoso,DC=com' -name 'PC-001' -simType 'Computer' -adObj $pc")
            .AppendLine("$dc = [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; MemberOf = @(); userAccountControl = 0x82000 }")
            .AppendLine("Build-NodeJson -dn 'CN=DC01,OU=Domain Controllers,DC=contoso,DC=com' -name 'DC01' -simType 'Computer' -adObj $dc");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var lines = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
        var user = JsonSerializer.Deserialize<ADObject>(lines[0], options)!;
        var group = JsonSerializer.Deserialize<ADObject>(lines[1], options)!;
        var pc = JsonSerializer.Deserialize<ADObject>(lines[2], options)!;
        var dc = JsonSerializer.Deserialize<ADObject>(lines[3], options)!;

        Assert.Equal(ADAccountFlags.PasswordNeverExpires | ADAccountFlags.DontRequirePreauth, user.AccountFlags);
        Assert.Equal(["MSSQLSvc/sql01.contoso.com:1433", "MSSQLSvc/sql01.contoso.com"], user.ServicePrincipalNames);
        Assert.Equal(["cifs/fs01.contoso.com"], user.AllowedToDelegateTo);
        Assert.True(user.AdminCount);
        Assert.Equal("Helpdesk", user.Owner);
        Assert.Equal(DateTime.FromFileTimeUtc(134000000000000000), user.LastLogonTimestamp!.Value.ToUniversalTime());
        Assert.Null(user.PwdLastSet);
        Assert.Null(user.GroupScope);
        // groupType -2147483640 = 0x80000008 : groupe de sécurité universel
        Assert.Equal(ADGroupScope.Universal, group.GroupScope);
        Assert.Equal(ADGroupCategory.Security, group.GroupCategory);
        Assert.False(group.AdminCount);
        Assert.Null(user.LapsPasswordExpiration);
        Assert.Null(user.LocalAdmins);
        Assert.Equal(DateTime.FromFileTimeUtc(134100000000000000), pc.LapsPasswordExpiration!.Value.ToUniversalTime());
        Assert.Equal(["Domain Admins"], pc.LocalAdmins!);
        Assert.Null(dc.LapsPasswordExpiration);
        Assert.Equal(["Administrators"], dc.LocalAdmins!);
    }

    /// <summary>
    /// Sur un compte, les ACE que sa classe donne partout (defaultSecurityDescriptor du schéma, CREATOR OWNER devenu le
    /// propriétaire) ne sont pas des délégations : seule l'ACE ajoutée est importée. Le groupe principal, quand ce n'est
    /// pas Domain Users, devient une appartenance. Il faut System.DirectoryServices : Windows seulement.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_LeavesOutTheClassDefaults_AndReadsThePrimaryGroup(string shell)
    {
        if (!OperatingSystem.IsWindows()) return;
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var builder = script[script.IndexOf("function Build-NodeJson", StringComparison.Ordinal)..script.IndexOf("# ── 9. Domain root", StringComparison.Ordinal)];

        const string owner = "S-1-5-21-1-2-3-512";
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine("Add-Type -AssemblyName System.DirectoryServices")
            // Le schéma ne connaît que la classe user ; aucun autre objet n'existe
            .AppendLine("function Get-ADObject { param($Filter, $SearchBase, $SearchScope, $Properties, $LDAPFilter, $Identity, $ErrorAction)")
            .AppendLine("    if ($LDAPFilter -eq '(lDAPDisplayName=user)') { [pscustomobject]@{ defaultSecurityDescriptor = 'D:(OA;;CR;ab721a53-1e2f-11d0-9819-00aa0040529b;;WD)(OA;;WP;4c164200-20c0-11d0-a768-00aa006e0529;;CO)' } } else { @() } }")
            .AppendLine("function Get-ADGroup { param($Identity, $ErrorAction) if ($Identity -eq 'S-1-5-21-1-2-3-514') { [pscustomobject]@{ SamAccountName = 'Domain Guests' } } }")
            .AppendLine("$gpoMap = @{}; $psoObjects = @()")
            .AppendLine(helpers)
            .AppendLine(builder)
            .AppendLine("$schemaNC = 'CN=Schema,CN=Configuration,DC=contoso,DC=com'")
            .AppendLine("$domainSid = 'S-1-5-21-1-2-3'")
            .AppendLine("$sd = New-Object System.DirectoryServices.ActiveDirectorySecurity")
            // Les deux ACE par défaut (CREATOR OWNER devenu le propriétaire), et une ACE ajoutée : Everyone écrit tous les attributs
            .AppendLine($"$sd.SetSecurityDescriptorSddlForm('O:{owner}D:(OA;;CR;ab721a53-1e2f-11d0-9819-00aa0040529b;;WD)(OA;;WP;4c164200-20c0-11d0-a768-00aa006e0529;;{owner})(A;;RPWP;;;WD)')")
            .AppendLine("$user = [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; MemberOf = @(); ObjectClass = 'user'; userAccountControl = 0x10222; primaryGroupID = 514; nTSecurityDescriptor = $sd }")
            .AppendLine("Build-NodeJson -dn 'CN=Guest,CN=Users,DC=contoso,DC=com' -name 'Guest' -simType 'User' -adObj $user");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var output = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath)).Trim();
        var guest = JsonSerializer.Deserialize<ADObject>(output, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } })!;

        var added = Assert.Single(guest.Delegations);
        Assert.Equal("Everyone", added.TrusteeName); // quel que soit la langue de Windows
        Assert.Equal(RightCategory.GenericWrite, added.RightCategory);
        Assert.Equal(["Domain Guests"], guest.MemberOf);
    }

    /// <summary>
    /// Le script note la version de Windows Server du plus ancien contrôleur, celui qui a promu le domaine : SMAD-X
    /// reconnaît alors les objets et les permissions par défaut de cette version.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ReadsTheServerVersionOfTheFirstDomainController(string shell)
    {
        if (!OperatingSystem.IsWindows()) return;
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var helpers = script[script.IndexOf("function ConvertTo-JsonString", StringComparison.Ordinal)..script.IndexOf("# ── 4. Collect GPOs", StringComparison.Ordinal)];
        var builder = script[script.IndexOf("function Build-NodeJson", StringComparison.Ordinal)..script.IndexOf("# ── 9. Domain root", StringComparison.Ordinal)];

        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine("function Get-ADObject { param($Filter, $SearchBase, $SearchScope, $Properties, $LDAPFilter, $Identity, $ErrorAction) @() }")
            // Le domaine a été promu par un Windows Server 2019, rejoint depuis par un 2022
            .AppendLine("function Get-ADComputer { param($Filter, $SearchBase, $Properties, $ErrorAction)")
            .AppendLine("    [pscustomobject]@{ operatingSystem = 'Windows Server 2022 Datacenter'; whenCreated = [datetime]'2024-03-01' }")
            .AppendLine("    [pscustomobject]@{ operatingSystem = 'Windows Server 2019 Standard'; whenCreated = [datetime]'2020-01-15' } }")
            .AppendLine("function Get-GPOLinksForDN { param($dn, [int]$Option) if ($Option -eq 2) { 'GPO A' } elseif ($Option -eq 1) { 'GPO B' } else { 'GPO A', 'GPO B' } }")
            .AppendLine("$gpoMap = @{}; $psoObjects = @()")
            .AppendLine(helpers)
            .AppendLine(builder)
            .AppendLine("$schemaNC = 'CN=Schema,CN=Configuration,DC=contoso,DC=com'")
            .AppendLine("$domain = [pscustomobject]@{ Description = ''; WhenCreated = $null; WhenChanged = $null; ObjectClass = 'domainDNS' }")
            .AppendLine("Build-NodeJson -dn 'DC=contoso,DC=com' -name 'contoso.com' -simType 'Domain' -adObj $domain");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        var output = (await PowerShellRunner.RunAsync(shell, "-File", harnessPath)).Trim();
        var domain = JsonSerializer.Deserialize<ADObject>(output, new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } })!;

        Assert.Equal(WindowsServerVersion.Server2019, domain.ServerVersion);
        Assert.Equal(["GPO A", "GPO B"], domain.LinkedGPOs);
        Assert.Equal(["GPO A"], domain.EnforcedGPOs);
        Assert.Equal(["GPO B"], domain.DisabledGPOs);
    }

    /// <summary>
    /// gPLink écrit la GPO la plus prioritaire (ordre de lien 1) en dernier ; dans SMAD-X, elle est la première. Le lien
    /// désactivé (option 1) et le lien appliqué (option 2) gardent leur état.
    /// </summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task ImportScript_ListsGpoLinksFromTheHighestPrecedence(string shell)
    {
        var scriptPath = TempFile(".ps1");
        Assert.True(await new ADImportPowerShellService().GenerateImportScriptAsync(scriptPath));
        var script = await File.ReadAllTextAsync(scriptPath);
        var function = script[script.IndexOf("function Get-GPOLinksForDN", StringComparison.Ordinal)..script.IndexOf("# ── 6. PSOs", StringComparison.Ordinal)];
        static string Link(string id, int options) => $"[LDAP://cn={{{id}}},cn=policies,cn=system,DC=contoso,DC=com;{options}]";
        var harness = new StringBuilder()
            .AppendLine("Set-StrictMode -Version 2.0")
            .AppendLine("$ErrorActionPreference = 'Stop'")
            .AppendLine("[Console]::OutputEncoding = [Text.Encoding]::UTF8")
            .AppendLine("function Get-ADObject { param($Identity, $Properties)")
            .AppendLine($"    if ($Identity -eq 'OU=Une') {{ return [pscustomobject]@{{ gpLink = '{Link("A", 0)}' }} }}")
            .AppendLine($"    [pscustomobject]@{{ gpLink = '{Link("D", 2)}{Link("C", 0)}{Link("X", 1)}{Link("Y", 3)}{Link("B", 2)}{Link("A", 0)}' }} }}")
            .AppendLine("$gpoMap = @{}")
            .AppendLine("foreach ($n in 'A', 'B', 'C', 'D', 'X', 'Y') { $gpoMap[\"cn={$n},cn=policies,cn=system,dc=contoso,dc=com\"] = \"GPO $n\" }")
            .AppendLine(function)
            .AppendLine("(@(Get-GPOLinksForDN 'OU=Corp') -join ',') + '|' + (@(Get-GPOLinksForDN 'OU=Une') -join ',') + '|' + (@(Get-GPOLinksForDN 'OU=Corp' -Option 2) -join ',') + '|' + (@(Get-GPOLinksForDN 'OU=Corp' -Option 1) -join ',') + '|' + @(Get-GPOLinksForDN 'OU=Une' -Option 2).Count");
        var harnessPath = TempFile(".ps1");
        await File.WriteAllTextAsync(harnessPath, harness.ToString(), new UTF8Encoding(true));

        Assert.Equal("GPO A,GPO B,GPO Y,GPO X,GPO C,GPO D|GPO A|GPO B,GPO Y,GPO D|GPO Y,GPO X|0", (await PowerShellRunner.RunAsync(shell, "-File", harnessPath)).Trim());
        Assert.Contains("\"GpoLinksByPrecedence\":true", script);
    }

    /// <summary>
    /// Un export d'avant la 0.24.1 gardait l'ordre de gPLink : il est remis dans l'ordre à l'ouverture, une seule fois.
    /// Default Domain Policy, liée à la création du domaine, a l'ordre de lien 1.
    /// </summary>
    [Fact]
    public async Task OlderRealExport_HasItsGpoLinksPutInOrderOnce()
    {
        var service = new ADDataService();
        var document = (await service.LoadDocumentAsync(Path.Combine(AppContext.BaseDirectory, "Fidelity", "hardenad-2025.smad-x.json"))).Document!;

        Assert.True(document.Domain.LinkedGPOs.Count > 1);
        Assert.Equal("Default Domain Policy", document.Domain.LinkedGPOs[0]);
        Assert.Equal("Default Domain Controllers Policy", Find(document.Domain, "Domain Controllers").LinkedGPOs[0]);

        var path = TempFile(".smad-x.json");
        Assert.True(await service.SaveDocumentAsync(document, path));
        Assert.Equal(document.Domain.LinkedGPOs, (await service.LoadDocumentAsync(path)).Document!.Domain.LinkedGPOs);
    }

    /// <summary>Un domaine fait dans SMAD-X est déjà dans l'ordre : l'ouvrir n'y touche pas.</summary>
    [Fact]
    public async Task DomainMadeInSmadX_KeepsItsGpoOrder()
    {
        var service = new ADDataService();
        var domain = BuildSmallDomain();
        domain.LinkedGPOs = ["Première", "Seconde"];
        var path = TempFile(".smad-x.json");
        Assert.True(await service.SaveDocumentAsync(new ADRootDocument { Domain = domain }, path));

        Assert.Equal(["Première", "Seconde"], (await service.LoadDocumentAsync(path)).Document!.Domain.LinkedGPOs);
    }
}
