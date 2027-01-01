using System.Text;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>Le module d'entraînement, joué dans Windows PowerShell 5.1 et PowerShell 7.</summary>
public sealed class SimulationModuleTests : IDisposable
{
    public static TheoryData<string> Engines => PowerShellRunner.Shells();

    private readonly string _folder = Directory.CreateTempSubdirectory("smadx-sim-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string SaveDomain(ADObject domain, string name)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, JsonSerializer.Serialize(new ADRootDocument { Domain = domain }, ADDataService.SerializerOptions));
        return path;
    }

    private static ADObject Domain(string fqdn, params (string Sam, string Ou, bool Disabled)[] users)
    {
        var domain = new ADDataService().CreateFreshDomainStructure(fqdn, enableTiering: false);
        foreach (var ou in users.Select(u => u.Ou).Distinct()) Add(domain, new ADObject(ou, ADObjectType.OrganizationalUnit));
        foreach (var (sam, ou, disabled) in users)
            Add(Find(domain, ou), new ADObject(sam, ADObjectType.User) { AccountFlags = disabled ? ADAccountFlags.AccountDisabled : ADAccountFlags.None });
        UpdateDns(domain);
        return domain;
    }

    /// <summary>Joue des lignes et rend ce qu'elles écrivent, ligne à ligne.</summary>
    private async Task<string[]> Play(string shell, string domain, string script)
    {
        SimulationModule.Write(_folder, Path.GetFileName(domain), french: false);
        var file = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(file, $$"""
            $ErrorActionPreference = 'Stop'
            [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
            {{(OperatingSystem.IsWindows() ? "Set-ExecutionPolicy -Scope Process Bypass -ErrorAction SilentlyContinue" : "")}}
            Import-Module '{{Path.Combine(_folder, SimulationModule.FileName)}}'
            Connect-SmadxDomain '{{domain}}' -Language en -Quiet
            function Try-It([scriptblock]$What) { try { & $What } catch { "ERR $($_.Exception.Message)" } }
            $secret = ConvertTo-SecureString 'Azerty-2026' -AsPlainText -Force
            {{script}}
            """, new UTF8Encoding(true));
        var output = await PowerShellRunner.RunAsync(shell, "-File", file);
        return output.Split('\n').Select(l => l.TrimEnd('\r', ' ')).Where(l => l.Length > 0).ToArray();
    }

    /// <summary>
    /// Export d'un AD en français : groupe principal, SID et protection des objets intégrés suivent le SID et non le nom,
    /// pour les groupes du domaine comme pour ceux de Builtin.
    /// </summary>
    [Theory]
    [MemberData(nameof(Engines))]
    public async Task AFrenchDomain_IsRecognisedByItsSids(string shell)
    {
        var domain = (await new ADDataService().LoadDocumentAsync(Path.Combine(AppContext.BaseDirectory, "Fidelity", "windows-server-2022.smad-x.json"))).Document!.Domain;
        Add(Find(domain, "Users"), new ADObject("alice", ADObjectType.User));
        Add(Find(domain, "Users"), new ADObject("Domain Admins", ADObjectType.Group)); // un homonyme anglais, sans rien d'intégré
        BuiltInSidTests.Translate(domain, sids: true);
        var twin = Flatten(domain).Where(o => o.BuiltInSid == "S-1-5-21-domain-512").Skip(1).Single();
        twin.BuiltInSid = null;
        twin.Name = "Domain Admins";
        UpdateDns(domain);

        Assert.Equal(
        [
            "Utilisateurs du domaine", "512", "S-1-5-32-544", "Administrateurs", "Admins du domaine", "True",
            "ERR Access is denied", "ERR Access is denied", "removed"
        ], await Play(shell, SaveDomain(domain, "fr.smad-x.json"), """
            (Get-ADPrincipalGroupMembership alice).Name
            ([string](Get-ADGroup 'Admins du domaine').SID -split '-')[-1]
            [string](Get-ADGroup Administrateurs).SID
            (Get-ADGroup 'S-1-5-32-544').Name
            (Get-ADGroup "$((Get-ADDomain).DomainSID)-512").Name
            [int]([string](Get-ADGroup 'Domain Admins').SID -split '-')[-1] -ge 1103
            Try-It { Remove-ADGroup 'Admins du domaine' -Confirm:$false }
            Try-It { Remove-ADGroup Administrateurs -Confirm:$false }
            Try-It { Remove-ADGroup 'Domain Admins' -Confirm:$false; 'removed' }
            """));
    }

    /// <summary>Un domaine fait dans SMAD-X n'écrit pas les SID : ses objets intégrés se reconnaissent à leur nom anglais, même renommés ensuite.</summary>
    [Theory]
    [MemberData(nameof(Engines))]
    public async Task ABuiltInGroup_KeepsItsSid_WhenRenamed(string shell)
    {
        var path = SaveDomain(Domain("lab.local", ("alice", "Compta", false)), "r.smad-x.json");
        Assert.Equal(["S-1-5-32-544", "Domain Users", "Tous", "513", "ERR Access is denied"], await Play(shell, path, $$"""
            [string](Get-ADGroup Administrators).SID
            Set-ADGroup 'Domain Users' -SamAccountName Tous
            Save-SmadxDomain '{{path}}' -Force | Out-Null
            Connect-SmadxDomain '{{path}}' -Language en -Quiet
            (Get-ADPrincipalGroupMembership alice).Name
            (Get-ADPrincipalGroupMembership alice).SamAccountName
            ([string](Get-ADGroup Tous).SID -split '-')[-1]
            Try-It { Remove-ADGroup Tous -Confirm:$false }
            """));
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Commands_ReadAndFilter_LikeTheRealOnes(string shell)
    {
        var domain = SaveDomain(Domain("lab.local", ("alice", "Compta", false), ("bob", "Compta", true), ("chloe", "Ventes", true)), "d.smad-x.json");
        Assert.Equal(
        [
            "bob,chloe,Guest,krbtgt", "bob", "alice,bob", "alice", "chloe",
            "10 properties, Description absent", "Description present",
            "ERR Cannot find an object with identity: 'zoe' under: 'DC=lab,DC=local'.",
            "ERR Error parsing query: 'Name -match \"a\"' Error Message: 'Operator Not supported: -match'.",
            "ERR Error parsing query: unknown attribute 'Nmae'.",
            "DC=lab,DC=local", "Administrator"
        ], await Play(shell, domain, """
            function Names { (@($input | ForEach-Object SamAccountName | Sort-Object) -join ',') }
            Get-ADUser -Filter 'Enabled -eq $false' | Names
            Get-ADUser -Filter { Enabled -eq $false -and DistinguishedName -like '*Compta*' } | Names
            Get-ADUser -Filter * -SearchBase 'OU=Compta,DC=lab,DC=local' | Names
            $who = 'ali'; Get-ADUser -Filter "SamAccountName -like '$who*'" | Names
            Get-ADUser -Filter '(Name -eq "chloe") -or -not (Name -like "*")' | Names
            $u = Get-ADUser alice
            "$(@($u.PSObject.Properties).Count) properties, Description $(if ($u.PSObject.Properties['Description']) { 'present' } else { 'absent' })"
            "Description $(if ((Get-ADUser alice -Properties Description).PSObject.Properties['Description']) { 'present' } else { 'absent' })"
            Try-It { Get-ADUser zoe }
            Try-It { Get-ADUser -Filter 'Name -match "a"' }
            Try-It { Get-ADUser -Filter 'Nmae -eq "a"' }
            (Get-ADDomain).DistinguishedName
            Get-ADGroupMember 'Domain Admins' | Names
            """));
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Commands_Write_AndRefuseWhatActiveDirectoryRefuses(string shell)
    {
        var domain = SaveDomain(Domain("lab.local", ("alice", "Compta", false)), "d.smad-x.json");
        var result = Path.Combine(_folder, "apres.smad-x.json");
        Assert.Equal(
        [
            "ERR The password does not meet the length, complexity, or history requirement of the domain.",
            "nopass False", "ERR A global group cannot have a local group as a member.",
            "ERR A global group cannot be converted directly to a local group.",
            "alice,dora", "ERR Access is denied", "ERR The specified user already exists"
        ], await Play(shell, domain, $$"""
            $ou = 'OU=Compta,DC=lab,DC=local'
            Import-Csv '{{Csv()}}' | ForEach-Object { New-ADUser -Name $_.Nom -SamAccountName $_.Login -Path $ou -AccountPassword $secret -Enabled $true }
            Try-It { New-ADUser -Name nopass -Path $ou -Enabled $true }
            "nopass $((Get-ADUser nopass).Enabled)"
            New-ADGroup -Name GG -GroupScope Global -Path $ou
            New-ADGroup -Name GDL -GroupScope DomainLocal -Path $ou
            Add-ADGroupMember GG -Members alice, dora
            Add-ADGroupMember GDL -Members GG
            Try-It { Add-ADGroupMember GG -Members GDL }
            Try-It { Set-ADGroup GG -GroupScope DomainLocal }
            (Get-ADGroupMember GDL -Recursive | ForEach-Object SamAccountName | Sort-Object) -join ','
            Try-It { Remove-ADOrganizationalUnit $ou -Recursive -Confirm:$false }
            Try-It { New-ADUser -Name autre -SamAccountName alice }
            Get-ADUser -Filter "Name -eq 'nopass'" | Remove-ADUser -Confirm:$false
            [void](Save-SmadxDomain '{{result}}')
            """));

        var saved = (await new ADDataService().LoadFromFileAsync(result))!;
        var dora = Find(saved, "dora");
        Assert.Equal("CN=Dora Émond,OU=Compta,DC=lab,DC=local", dora.DistinguishedName);
        Assert.Equal(["GG"], dora.MemberOf);
        Assert.Equal(ADGroupScope.DomainLocal, Find(saved, "GDL").GroupScope);
        Assert.DoesNotContain(Flatten(saved), o => o.Name == "nopass");
        Assert.NotEmpty(Find(saved, "Domain Admins").DistinguishedName);
    }

    /// <summary>Windows PowerShell 5.1 aligne le JSON sous chaque accolade : le fichier enregistré doublait de taille.</summary>
    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Save_KeepsTheContent_AndTheSize(string shell)
    {
        var start = Domain("lab.local", ("alice", "Compta", false));
        Find(start, "alice").Description = "un \"test\":  { [ C:\\Partages\\ \n deux lignes }";
        var domain = SaveDomain(start, "d.smad-x.json");
        var result = Path.Combine(_folder, "apres.smad-x.json");
        await Play(shell, domain, $"[void](Save-SmadxDomain '{result}')");
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(domain)), System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(result))));
        Assert.InRange(new FileInfo(result).Length, 1, new FileInfo(domain).Length * 11 / 10);
    }

    private string Csv()
    {
        var path = Path.Combine(_folder, "comptes.csv");
        File.WriteAllText(path, "Nom,Login\r\nDora Émond,dora\r\n", new UTF8Encoding(true));
        return path;
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task ShowPipeline_GivesTheObjectsAfterEachStep(string shell)
    {
        var domain = SaveDomain(Domain("lab.local", ("alice", "Compta", false), ("bob", "Compta", true)), "d.smad-x.json");
        var lines = await Play(shell, domain, """
            $state = $false
            Show-Pipeline { Get-ADUser -Filter * | Where-Object Enabled -eq $state | Select-Object Name | Format-Table } 6>&1 | ForEach-Object { "$_" }
            Show-Pipeline { Get-ADUser -Filter * | Where-Object Name -eq 'x' | Select-Object Name } 6>&1 | ForEach-Object { "$_" }
            Try-It { Show-Pipeline { 1; 2 } }
            """);
        Assert.Equal("  5 object(s), type Microsoft.ActiveDirectory.Management.ADUser", lines[1]);
        Assert.Contains("| Where-Object Enabled -eq $state", lines);
        Assert.Contains("  3 object(s), type Microsoft.ActiveDirectory.Management.ADUser", lines);
        Assert.Contains(lines, l => l.StartsWith("  Laid out for the screen"));
        Assert.Contains("  0 objects: the next step gets nothing.", lines);
        Assert.StartsWith("ERR Give one pipeline", lines[^1]);
    }

    /// <summary>Le script qui a les noms de l'exercice en dur réussit sur son domaine et échoue sur un autre.</summary>
    [Theory]
    [MemberData(nameof(Engines))]
    public async Task CompareScript_OnASecondDomain_CatchesAHardCodedAnswer(string shell)
    {
        var first = SaveDomain(Domain("lab.local", ("alice", "Compta", false), ("bob", "Compta", true)), "un.smad-x.json");
        var second = SaveDomain(Domain("autre.test", ("eva", "RH", true), ("bob", "RH", false)), "deux.smad-x.json");
        string Script(string name, string text)
        {
            var path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, new UTF8Encoding(true));
            return path;
        }
        var reference = Script("ref.ps1", "$d = (Get-ADDomain).DistinguishedName\nGet-ADUser -Filter 'Enabled -eq $false' -SearchBase $d | Where-Object DistinguishedName -like '*OU=*' | ForEach-Object { Set-ADUser $_ -Description 'A supprimer'; $_.SamAccountName }");
        var good = Script("bon.ps1", "foreach ($u in Get-ADUser -Filter *) { if (-not $u.Enabled -and $u.DistinguishedName -match 'OU=') { $u | Set-ADUser -Description 'A supprimer'; $u.SamAccountName } }");
        var hard = Script("dur.ps1", "Set-ADUser bob -Description 'A supprimer'; 'bob'");
        var wrong = Script("faux.ps1", "Set-ADUser bob -Description \"une`ndeux\"; New-ADGrup GG_X");
        Assert.Equal(["True", "True", "True", "False", "eva", "bob", "1", "False", "True"], await Play(shell, first, $$"""
            foreach ($domain in '{{first}}', '{{second}}') { (Compare-SmadxScript '{{good}}' '{{reference}}' $domain).Same }
            (Compare-SmadxScript '{{hard}}' '{{reference}}' '{{first}}').Same
            $r = Compare-SmadxScript '{{hard}}' '{{reference}}' '{{second}}'
            $r.Same; $r.OutputMissing; $r.OutputExtra
            @(Get-ADUser -Filter 'Name -eq "alice"').Count
            # Un tableau de résultats reste lisible : la cause seule, et des écarts d'une ligne
            $r = Compare-SmadxScript '{{wrong}}' '{{reference}}' '{{first}}'
            $r.Error -match 'InvokeScript' -or $r.Error -notmatch 'New-ADGrup'
            @($r.DomainExtra -match "`n").Count -eq 0
            """));
    }

    /// <summary>Les paramètres du module simulé existent tous dans le vrai : on n'y apprend rien de faux.</summary>
    [Fact]
    public async Task EveryParameter_ExistsInTheRealModule()
    {
        var domain = SaveDomain(Domain("lab.local"), "d.smad-x.json");
        var lines = await Play("pwsh", domain, """
            $common = [System.Management.Automation.PSCmdlet]::CommonParameters + [System.Management.Automation.PSCmdlet]::OptionalCommonParameters
            foreach ($c in Get-Command -Module SmadxSimulation -Name *-AD*) { "$($c.Name) $(@($c.Parameters.Keys | Where-Object { $common -notcontains $_ } | ForEach-Object { "-$_ 1" }) -join ' ')" }
            """);
        Assert.True(lines.Length > 30);
        var help = PowerShellCommandsTests.ParameterNames();
        foreach (var line in lines)
        {
            var words = line.Split(' ');
            Assert.All(words.Where(w => w.StartsWith('-')), p => Assert.True(help[words[0]].Contains(p[1..]), $"{words[0]} {p}"));
        }
    }

    /// <summary>Renommé ou supprimé par le module, un objet laisse les mêmes références que dans SMAD-X, champ par champ.</summary>
    [Theory]
    [MemberData(nameof(Engines))]
    public async Task RenamingAndRemoving_UpdateTheSameFieldsAsSmadX(string shell)
    {
        static List<string> References(ADObject root, ADSitesTopology? sites)
        {
            var names = new List<string>();
            DomainReferences.Update(root, sites, (target, name) => { names.Add($"{target} {name}"); return name; });
            return names;
        }
        var script = new StringBuilder();
        var expected = new List<(string Path, List<string> References)>();
        foreach (var type in new[] { ADObjectType.User, ADObjectType.Group, ADObjectType.Computer })
            foreach (var remove in new[] { false, true })
            {
                if (type == ADObjectType.Computer && !remove) continue; // le module ne renomme pas un ordinateur
                var (domain, sites, target, holder) = DomainReferencesTests.Cited(type);
                if (type != ADObjectType.Group) holder.MemberOf.Clear();
                holder.LocalAdmins!.Add("Autre");
                var path = Path.Combine(_folder, $"{type}-{remove}.json");
                File.WriteAllText(path, JsonSerializer.Serialize(new ADRootDocument { Domain = domain, SitesTopology = sites }, ADDataService.SerializerOptions));
                script.AppendLine($"Connect-SmadxDomain '{path}' -Quiet");
                if (remove)
                {
                    script.AppendLine($"Remove-AD{type} Cible{(type == ADObjectType.Computer ? "$" : "")} -Confirm:$false");
                    target.Parent!.Children.Remove(target);
                    ADDomainEditor.RemoveReferences(domain, target, sites);
                }
                else
                {
                    script.AppendLine($"Set-AD{type} Cible -SamAccountName Neuf");
                    Assert.Null(ADDomainEditor.Rename(domain, target, "Neuf", sites, out _));
                }
                script.AppendLine($"[void](Save-SmadxDomain '{path}.apres')");
                expected.Add((path + ".apres", References(domain, sites)));
            }

        Assert.Empty(await Play(shell, SaveDomain(Domain("x.y"), "x.json"), script.ToString()));

        foreach (var (path, references) in expected)
        {
            var document = (await new ADDataService().LoadDocumentAsync(path)).Document!;
            Assert.Equal(references, References(document.Domain, document.SitesTopology));
        }
    }

    /// <summary>
    /// Les commandes que SMAD-X affiche, jouées dans le module sur le domaine d'avant, donnent le domaine d'après : le
    /// contrôle croisé des deux.
    /// </summary>
    [Fact]
    public async Task TheCommandsOfSmadX_RebuildTheDomainInTheModule()
    {
        var labs = new LabService().BuiltInLabs().Where((_, i) => i % 6 == 0).ToList();
        var script = new StringBuilder("function Read-Host { param([switch]$AsSecureString, $Prompt) $secret }\n");
        var expected = new List<(string Path, ADObject After)>();
        foreach (var lab in labs)
        {
            var after = LabSession.Begin(lab, new DateTime(2026, 12, 22)).Start.Domain;
            var before = new ADDataService().CreateFreshDomainStructure(after.Name, enableTiering: false);
            var commands = AdOnly(PowerShellCommands.Translate(before, after, "en-US"));
            Assert.True(commands.Count > 5, lab.Id);
            var result = Path.Combine(_folder, lab.Id + ".apres.json");
            script.AppendLine($"Connect-SmadxDomain '{SaveDomain(before, lab.Id + ".json")}' -Quiet");
            foreach (var command in commands) script.AppendLine(command + (command.StartsWith("Remove-AD") ? " -Confirm:$false" : ""));
            script.AppendLine($"[void](Save-SmadxDomain '{result}')");
            expected.Add((result, after));
        }
        Assert.Empty(await Play("pwsh", SaveDomain(Domain("x.y"), "x.json"), script.ToString()));
        foreach (var (path, after) in expected)
        {
            var result = (await new ADDataService().LoadFromFileAsync(path))!;
            Assert.Equal([], AdOnly(PowerShellCommands.Translate(result, after, "en-US")));
        }
    }

    /// <summary>Ce que le module simule : ni les GPO, ni les PSO, ni les gMSA, ni la stratégie du domaine ; un mot de passe se date du jour.</summary>
    private static List<string> AdOnly(PowerShellTranslation translation) => translation.Commands.Select(c => c.Command)
        .Where(c => !System.Text.RegularExpressions.Regex.IsMatch(c, "^(\\S+-(GP|ADFine|ADDomain|ADDefault|ADServiceAccount)|Rename-Computer|\\(Get-GPO|Set-ADAccountPassword)")).ToList();
}
