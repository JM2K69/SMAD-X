using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>
/// « En PowerShell » : les commandes de ce qui a été fait. Leurs noms, leurs paramètres et ceux qui sont obligatoires se
/// contrôlent contre l'aide de Microsoft (Fidelity/ad-cmdlets.txt), et leur effet dans le module simulé.
/// </summary>
public class PowerShellCommandsTests
{
    /// <summary>Jeux de paramètres de chaque commande : nom → (type, obligatoire).</summary>
    private static readonly ILookup<string, Dictionary<string, (string Type, bool Mandatory)>> Help =
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fidelity", "ad-cmdlets.txt")).Where(l => !l.StartsWith('#')).Select(l => l.Split(' '))
            .ToLookup(w => w[0], w => w.Skip(1).Select(p => p.Split(':')).ToDictionary(p => p[0], p => (p[1].TrimEnd('!'), p[1].EndsWith('!')), StringComparer.OrdinalIgnoreCase));

    internal static Dictionary<string, HashSet<string>> ParameterNames() =>
        Help.ToDictionary(g => g.Key, g => g.SelectMany(set => set.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase));

    internal static void AssertKnown(string command)
    {
        foreach (var stage in Split(command, '|'))
        {
            var words = Split(stage.Trim(), ' ').Where(w => w.Length > 0).ToList();
            if (words[0].StartsWith("(Get-GPO")) { AssertKnown(words[0][1..words[0].IndexOf(')')]); continue; }
            var used = words.Skip(1).Where(w => w.StartsWith('-')).Select(w => w[1..]).ToList();
            Assert.True(Help.Contains(words[0]), $"commande inconnue : {command}");
            Assert.True(Help[words[0]].Any(set => used.All(set.ContainsKey)
                    && set.Where(p => p.Value.Mandatory).All(p => used.Contains(p.Key, StringComparer.OrdinalIgnoreCase) || (stage != command && p.Key == "Identity"))),
                $"paramètres refusés : {command}");
            foreach (var inner in words.Where(w => w.StartsWith('('))) AssertKnown(inner[1..^1]);
        }
    }

    /// <summary>Coupe hors des apostrophes, des parenthèses et des accolades.</summary>
    private static List<string> Split(string text, char separator)
    {
        var parts = new List<string>();
        int start = 0, depth = 0;
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\'') quoted = !quoted;
            else if (quoted) continue;
            else if (text[i] is '(' or '{') depth++;
            else if (text[i] is ')' or '}') depth--;
            else if (text[i] == separator && depth == 0) { parts.Add(text[start..i]); start = i + 1; }
        }
        parts.Add(text[start..]);
        return parts;
    }

    /// <summary>Windows refuse d'exiger un mot de passe d'un compte qui n'en a pas : la commande du mot de passe passe avant.</summary>
    [Fact]
    public void Requiring_a_password_gives_one_first()
    {
        var (before, after) = Twice(d => Find(d, "alice").AccountFlags = ADAccountFlags.PasswordNotRequired);
        Find(after, "alice").AccountFlags = ADAccountFlags.None;

        Assert.Equal(["Set-ADAccountPassword -Identity 'alice' -Reset -NewPassword (Read-Host -AsSecureString 'Nouveau mot de passe')",
                      "Set-ADAccountControl -Identity 'alice' -PasswordNotRequired $false"], Commands(before, after));
    }

    private static (ADObject Before, ADObject After) Twice(Action<ADObject>? prepare = null)
    {
        var domain = new ADDataService().CreateFreshDomainStructure("lab.local", enableTiering: false);
        var ou = Add(domain, new ADObject("Services", ADObjectType.OrganizationalUnit));
        Add(ou, new ADObject("alice", ADObjectType.User));
        Add(ou, new ADObject("GG_Compta", ADObjectType.Group) { GroupScope = ADGroupScope.Global });
        Add(ou, new ADObject("PC01", ADObjectType.Computer));
        prepare?.Invoke(domain);
        UpdateDns(domain);
        var after = JsonSerializer.Deserialize<ADObject>(JsonSerializer.Serialize(domain, ADDataService.SerializerOptions), ADDataService.SerializerOptions)!;
        ADDataService.RestoreParentReferences(after, null);
        return (domain, after);
    }

    private static List<string> Commands(ADObject before, ADObject after)
    {
        UpdateDns(after);
        var translation = PowerShellCommands.Translate(before, after, "fr-FR");
        Assert.All(translation.Commands, c => AssertKnown(c.Command));
        return translation.Commands.Select(c => c.Command).ToList();
    }

    /// <summary>Tout ce qui cite un compte le suit par son SID : le renommer ou le supprimer ne demande rien d'autre.</summary>
    [Fact]
    public void RenamingOrDeletingAnAccount_AsksForNothingElse()
    {
        static void Cite(ADObject domain)
        {
            var ou = Find(domain, "Services");
            ou.Owner = "alice";
            ou.Delegations.Add(new ADDelegation { TrusteeName = "alice", Right = "GenericAll", TargetDN = ou.DistinguishedName });
            var pc = Find(domain, "PC01");
            pc.LocalAdmins = ["alice"];
            pc.Sessions = ["alice"];
            Add(domain, new ADObject("GPO-T0", ADObjectType.Policy)
            {
                GpoDenyInteractiveLogon = ["alice"], GpoDenyRemoteInteractiveLogon = ["alice"], GpoLocalAdmins = ["alice"], GpoAppliesTo = ["alice"], GpoReadableBy = ["alice"]
            });
            Add(domain, new ADObject("PSO-T0", ADObjectType.PasswordSettingsObject) { PSOAppliesTo = ["alice"] });
            domain.AuthenticationSilos = [new ADAuthenticationSilo { Name = "T0", Members = ["alice"] }];
        }

        var (before, after) = Twice(Cite);
        Assert.Null(ADDomainEditor.Rename(after, Find(after, "alice"), "alice2", null, out _));
        Assert.Equal(2, Commands(before, after).Count);
        Assert.Empty(PowerShellCommands.Translate(before, after, "fr-FR").WithoutCommand);

        (before, after) = Twice(Cite);
        var alice = Find(after, "alice");
        alice.Parent!.Children.Remove(alice);
        ADDomainEditor.RemoveReferences(after, alice, null);
        Assert.Single(PowerShellCommands.Translate(before, after, "fr-FR").Commands, c => c.Command.StartsWith("Remove-ADUser"));
        Assert.Empty(PowerShellCommands.Translate(before, after, "fr-FR").WithoutCommand);
    }

    [Fact]
    public void NothingDone_NoCommand()
    {
        var (before, after) = Twice();
        Assert.Empty(Commands(before, after));
    }

    [Fact]
    public void NewObjects_AreCreatedFromTheTop_ThenFilled()
    {
        var (before, after) = Twice();
        var ou = Add(after, new ADObject("Compta", ADObjectType.OrganizationalUnit));
        var user = Add(ou, new ADObject("l'été", ADObjectType.User) { Description = "Stage", AccountFlags = ADAccountFlags.PasswordNeverExpires });
        Add(ou, new ADObject("GDL_Compta_L", ADObjectType.Group) { GroupScope = ADGroupScope.DomainLocal });
        Find(after, "GG_Compta").MemberOf.Add("GDL_Compta_L");
        user.MemberOf.Add("GG_Compta");
        user.MemberOf.Add("Domain Users"); // le groupe principal vient avec le compte
        Find(after, "PC01").MemberOf.Add("GG_Compta");

        Assert.Equal(
        [
            "New-ADOrganizationalUnit -Name 'Compta' -Path 'DC=lab,DC=local'",
            "New-ADUser -Name 'l''été' -SamAccountName 'l''été' -UserPrincipalName 'l''été@lab.local' -Path 'OU=Compta,DC=lab,DC=local' -Description 'Stage' -AccountPassword (Read-Host -AsSecureString 'Mot de passe de l''été') -Enabled $true",
            "New-ADGroup -Name 'GDL_Compta_L' -SamAccountName 'GDL_Compta_L' -GroupScope DomainLocal -GroupCategory Security -Path 'OU=Compta,DC=lab,DC=local'",
            "Set-ADAccountControl -Identity 'l''été' -PasswordNeverExpires $true",
            "Add-ADGroupMember -Identity 'GDL_Compta_L' -Members 'GG_Compta'",
            "Add-ADGroupMember -Identity 'GG_Compta' -Members 'PC01$', 'l''été'"
        ], Commands(before, after));
    }

    [Fact]
    public void MoveRenameDelete_UseTheNameOfTheMoment()
    {
        var (before, after) = Twice();
        var archive = Add(after, new ADObject("Archives", ADObjectType.OrganizationalUnit));
        var ou = Find(after, "Services");
        after.Children.Remove(ou);
        Add(archive, ou);
        ou.Name = "Anciens";
        var alice = Find(after, "alice");
        alice.Name = "alice.martin";
        ou.Children.Remove(Find(after, "PC01"));

        Assert.Equal(
        [
            "New-ADOrganizationalUnit -Name 'Archives' -Path 'DC=lab,DC=local'",
            "Set-ADOrganizationalUnit -Identity 'OU=Services,DC=lab,DC=local' -ProtectedFromAccidentalDeletion $false",
            "Move-ADObject -Identity 'OU=Services,DC=lab,DC=local' -TargetPath 'OU=Archives,DC=lab,DC=local'",
            "Set-ADOrganizationalUnit -Identity 'OU=Services,OU=Archives,DC=lab,DC=local' -ProtectedFromAccidentalDeletion $true",
            "Rename-ADObject -Identity 'OU=Services,OU=Archives,DC=lab,DC=local' -NewName 'Anciens'",
            "Rename-ADObject -Identity 'CN=alice,OU=Anciens,OU=Archives,DC=lab,DC=local' -NewName 'alice.martin'",
            "Set-ADUser -Identity 'alice' -SamAccountName 'alice.martin'",
            "Remove-ADComputer -Identity 'PC01$'"
        ], Commands(before, after));
    }

    [Fact]
    public void ABranchDeleted_IsOneCommand_AndWhatLeftItIsNotLost()
    {
        var (before, after) = Twice(d => Add(Find(d, "Services"), new ADObject("Sous", ADObjectType.OrganizationalUnit)));
        var ou = Find(after, "Services");
        var alice = Find(after, "alice");
        ou.Children.Remove(alice);
        Add(after, alice);
        after.Children.Remove(ou);
        Assert.Equal(
        [
            "Move-ADObject -Identity 'CN=alice,OU=Services,DC=lab,DC=local' -TargetPath 'DC=lab,DC=local'",
            "Get-ADOrganizationalUnit -Filter * -SearchBase 'OU=Services,DC=lab,DC=local' | Set-ADOrganizationalUnit -ProtectedFromAccidentalDeletion $false",
            "Remove-ADOrganizationalUnit -Identity 'OU=Services,DC=lab,DC=local' -Recursive"
        ], Commands(before, after));
    }

    [Fact]
    public void GroupScope_GoesThroughUniversal_AndARenamedGroupKeepsItsMembers()
    {
        var (before, after) = Twice(d => Find(d, "alice").MemberOf.Add("GG_Compta"));
        var group = Find(after, "GG_Compta");
        group.Name = "GDL_Compta";
        group.GroupScope = ADGroupScope.DomainLocal;
        Find(after, "alice").MemberOf[0] = "GDL_Compta";
        Assert.Equal(
        [
            "Rename-ADObject -Identity 'CN=GG_Compta,OU=Services,DC=lab,DC=local' -NewName 'GDL_Compta'",
            "Set-ADGroup -Identity 'GG_Compta' -SamAccountName 'GDL_Compta'",
            "Set-ADGroup -Identity 'GDL_Compta' -GroupScope Universal",
            "Set-ADGroup -Identity 'GDL_Compta' -GroupScope DomainLocal"
        ], Commands(before, after));
    }

    [Fact]
    public void Gpos_AreCreated_Set_Filtered_Linked_AndOrdered()
    {
        void Prepare(ADObject d)
        {
            foreach (var name in new[] { "G1", "G2" }) Add(d, new ADObject(name, ADObjectType.Policy));
            Find(d, "Services").LinkedGPOs.Add("G1");
            Find(d, "Services").LinkedGPOs.Add("G2");
        }
        var (before, after) = Twice(Prepare);
        var ou = Find(after, "Services");
        Add(after, new ADObject("G3", ADObjectType.Policy) { GpoSettings = new() { ["NoRun"] = "Enabled" }, GpoAppliesTo = ["GG_Compta"], GpoReadableBy = ["Authenticated Users"] });
        ou.LinkedGPOs.Insert(0, "G3");
        ou.Unlink("G1");
        ou.SetEnforced("G2", true);
        ou.SetLinkDisabled("G2", true);
        Find(after, "G2").GpoStatus = GpoStatus.UserSettingsDisabled;
        ou.BlockGpoInheritance = true;
        const string target = "-Target 'OU=Services,DC=lab,DC=local'";
        Assert.Equal(
        [
            "New-GPO -Name 'G3'",
            "(Get-GPO -Name 'G2').GpoStatus = 'UserSettingsDisabled'",
            @"Set-GPRegistryValue -Name 'G3' -Key 'HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer' -ValueName 'NoRun' -Type DWord -Value 1",
            "Set-GPPermission -Name 'G3' -TargetName 'Authenticated Users' -TargetType Group -PermissionLevel GpoRead -Replace",
            "Set-GPPermission -Name 'G3' -TargetName 'GG_Compta' -TargetType Group -PermissionLevel GpoApply -Replace",
            $"Remove-GPLink -Name 'G1' {target}",
            $"New-GPLink -Name 'G3' {target}",
            $"Set-GPLink -Name 'G3' {target} -Order 1",
            $"Set-GPLink -Name 'G2' {target} -Enforced Yes",
            $"Set-GPLink -Name 'G2' {target} -LinkEnabled No",
            $"Set-GPInheritance {target} -IsBlocked Yes"
        ], Commands(before, after));
    }

    [Fact]
    public void Accounts_PasswordPolicies_AndDomain()
    {
        var (before, after) = Twice(d => Find(d, "alice").ServicePrincipalNames.Add("HTTP/web"));
        var alice = Find(after, "alice");
        alice.AccountFlags = ADAccountFlags.AccountDisabled | ADAccountFlags.DontRequirePreauth;
        alice.ServicePrincipalNames.Clear();
        alice.PwdLastSet = DateTime.Now;
        alice.AdminCount = true;
        Find(after, "PC01").AllowedToDelegateTo.Add("cifs/SRV");
        Add(after, new ADObject("PSO", ADObjectType.PasswordSettingsObject)
        {
            PSOPrecedence = 5, PSOMinPasswordLength = 16, PSOComplexityEnabled = true, PSOMaxPasswordAgeDays = 0, PSOLockoutDurationMinutes = 30, PSOAppliesTo = ["GG_Compta"]
        });
        after.PSOMinPasswordLength = 14;
        after.MachineAccountQuota = 0;
        Assert.Equal(
        [
            "New-ADFineGrainedPasswordPolicy -Name 'PSO' -Precedence 5 -MinPasswordLength 16 -ComplexityEnabled $true -MaxPasswordAge '0' -LockoutDuration (New-TimeSpan -Minutes 30)",
            "Disable-ADAccount -Identity 'alice'",
            "Set-ADAccountPassword -Identity 'alice' -Reset -NewPassword (Read-Host -AsSecureString 'Nouveau mot de passe')",
            "Set-ADAccountControl -Identity 'alice' -DoesNotRequirePreAuth $true",
            "Set-ADUser -Identity 'alice' -ServicePrincipalNames @{Remove = 'HTTP/web'}",
            "Set-ADUser -Identity 'alice' -Replace @{adminCount = 1}",
            "Set-ADComputer -Identity 'PC01$' -Add @{'msDS-AllowedToDelegateTo' = 'cifs/SRV'}",
            "Add-ADFineGrainedPasswordPolicySubject -Identity 'PSO' -Subjects 'GG_Compta'",
            "Set-ADDefaultDomainPasswordPolicy -Identity 'lab.local' -MinPasswordLength 14",
            "Set-ADDomain -Identity 'lab.local' -Replace @{'ms-DS-MachineAccountQuota' = 0}"
        ], Commands(before, after));
    }

    [Fact]
    public void WhatHasNoSimpleCommand_IsSaid()
    {
        var (before, after) = Twice();
        var ou = Find(after, "Services");
        ou.Delegations.Add(new ADDelegation { TrusteeName = "GG_Compta", Right = "ResetPassword", TargetDN = ou.DistinguishedName });
        Find(after, "PC01").LocalAdmins = ["alice"];
        var french = PowerShellCommands.Translate(before, after, "fr-FR");
        var english = PowerShellCommands.Translate(before, after, "en-US");
        Assert.Empty(french.Commands);
        Assert.StartsWith("Services : délégations", french.WithoutCommand[0]);
        Assert.StartsWith("Services: delegations", english.WithoutCommand[0]);
        Assert.Equal(2, english.WithoutCommand.Count);
    }

    /// <summary>Du départ à la solution de chaque exercice fourni : que des commandes et des paramètres qui existent.</summary>
    [Fact]
    public void EveryBuiltInLab_GivesCommandsMicrosoftDocuments()
    {
        var service = new LabService();
        var count = 0;
        foreach (var lab in service.BuiltInLabs())
        {
            var start = LabSession.Begin(lab, new DateTime(2026, 12, 22));
            var fresh = new ADDataService().CreateFreshDomainStructure(start.Start.Domain.Name);
            foreach (var (a, b) in new[] { (fresh, start.Start.Domain), (start.Start.Domain, fresh) })
                foreach (var command in PowerShellCommands.Translate(a, b, "en-US").Commands)
                {
                    AssertKnown(command.Command);
                    count++;
                }
        }
        Assert.True(count > 2000, $"{count} commandes");
    }
}

public class PowerShellWindowTests
{
    private readonly FakeDialogService _dialogs = new();
    private readonly MainWindowViewModel _vm;

    public PowerShellWindowTests() => _vm = new MainWindowViewModel(_dialogs);

    private void Delete(string name)
    {
        _vm.SelectedNode = _vm.RootNodes.SelectMany(n => new[] { n }.Concat(All(n))).First(n => n.Data.Name == name);
        _vm.DeleteObjectCommand.Execute(null);
    }

    private static IEnumerable<ADTreeNode> All(ADTreeNode node) => node.Children.SelectMany(c => new[] { c }.Concat(All(c)));

    [Fact]
    public async Task Training_PutsTheDomainAndTheModuleTogether()
    {
        var folder = Directory.CreateTempSubdirectory("smadx-training-").FullName;
        try
        {
            _dialogs.SavePath = Path.Combine(folder, "d'essai.smad-x.json");
            await _vm.PowerShellTrainingCommand.ExecuteAsync(null);
            Assert.Equal(3, Directory.GetFiles(folder).Length);
            Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(Path.Combine(folder, SimulationModule.FileName)).Take(3));
            var steps = File.ReadAllText(Directory.GetFiles(folder, "*.txt")[0]);
            Assert.Contains("d''essai.smad-x.json'", steps);
            Assert.NotNull(await new ADDataService().LoadFromFileAsync(_dialogs.SavePath));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Window_FollowsTheWork_UndoIncluded()
    {
        _vm.ShowPowerShellCommand.Execute(null);
        var window = _dialogs.LastPowerShell!;
        Assert.True(window.IsEmpty);

        Delete("Domain Admins");
        Assert.Contains(window.Commands, c => c.Command == "Remove-ADGroup -Identity 'Domain Admins'");
        Assert.Contains("# ", window.Script);

        _vm.UndoCommand.Execute(null);
        Assert.True(window.IsEmpty);

        window.Dispose();
        Delete("Domain Admins");
        Assert.True(window.IsEmpty);
    }
}
