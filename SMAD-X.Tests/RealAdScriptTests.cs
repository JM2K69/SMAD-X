using System.Text;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;

namespace SMADX.Tests;

/// <summary>
/// Les scripts du vrai domaine AD passés dans PowerShell. Rien ici ne touche à une machine : les modules ActiveDirectory et
/// GroupPolicy sont faux, comme Get-CimInstance, Update-LapsADSchema et les clés KDS. Avant de lancer un script, le banc
/// vérifie que chacune de ses commandes est fausse ou vient de PowerShell lui-même, et s'arrête sinon.
/// </summary>
public class RealAdScriptTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 16);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "smadx-realad-" + Guid.NewGuid().ToString("N"));

    public RealAdScriptTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static RealAdScenario Scenario(bool french, params string[] ids)
    {
        var labs = new LabService().BuiltInLabs();
        return RealAdScenario.Build(ids.Select(id => labs.Single(l => l.Id == id)).ToList(), Now, french);
    }

    /// <summary>LAPS, gMSA, PSO, GPO réglées et filtrées, délégations : tout ce que le script sait écrire.</summary>
    private static RealAdScenario Full(bool french) => french
        ? Scenario(true, "chemin-16-laps-gmsa", "decouverte-06-bilan", "gpo-03-filtrage", "chemin-08-owner")
        : Scenario(false, "path-16-laps-gmsa", "discovery-06-review", "policy-03-filtering", "path-08-owner");

    private string Write(string name, string script)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return path;
    }

    /// <summary>Lance un script du banc et rend les lignes qu'il écrit dans son fichier de sortie (UTF-8, quel que soit le moteur).</summary>
    private async Task<string[]> Run(string shell, string name, string script)
    {
        var output = Path.Combine(_folder, name + "." + shell + ".txt");
        var path = Write(name + "." + shell + ".ps1", $"$Output = {RealAdSetupScript.Q(output)}\n$Folder = {RealAdSetupScript.Q(_folder)}\n" + script);
        var policy = OperatingSystem.IsWindows() ? "Set-ExecutionPolicy -Scope Process Bypass -ErrorAction SilentlyContinue; " : "";
        await PowerShellRunner.RunAsync(shell, "-Command", $"{policy}& {RealAdSetupScript.Q(path)}");
        return File.ReadAllLines(output);
    }

    // ─── Lancement en -WhatIf ────────────────────────────────────────────

    private const string FakeActiveDirectory = """
        function Get-ADDomain {
            [pscustomobject]@{
                DistinguishedName = 'DC=essai,DC=test'; DNSRoot = 'essai.test'; PDCEmulator = 'SRV-ESSAI.essai.test'
                DomainSID = [pscustomobject]@{ Value = 'S-1-5-21-1-2-3' }
                ReplicaDirectoryServers = @('SRV-ESSAI.essai.test', 'SRV-DEUX.essai.test'); ReadOnlyReplicaDirectoryServers = @()
            }
        }
        function Get-ADRootDSE { [pscustomobject]@{ schemaNamingContext = 'CN=Schema,CN=Configuration,DC=essai,DC=test'; configurationNamingContext = 'CN=Configuration,DC=essai,DC=test' } }
        function Get-ADComputer { param($Identity, $Filter) [pscustomobject]@{ DistinguishedName = 'CN=SRV-ESSAI,OU=Domain Controllers,DC=essai,DC=test' } }
        function Get-ADUser { param($Filter) $global:Users | ForEach-Object { [pscustomobject]@{ SamAccountName = $_ } } }
        function Get-ADObject { param($Identity, $SearchBase, $LDAPFilter, $Properties) }
        function Get-ADFineGrainedPasswordPolicy { param($Filter) }
        """;

    private static readonly string[] AdChanges =
    [
        "New-ADOrganizationalUnit", "New-ADObject", "New-ADGroup", "New-ADUser", "New-ADComputer", "New-ADServiceAccount", "Set-ADServiceAccount",
        "New-ADFineGrainedPasswordPolicy", "Add-ADFineGrainedPasswordPolicySubject", "Set-ADObject", "Set-ADDefaultDomainPasswordPolicy", "Set-ADDomain",
        "Set-ADAccountControl", "Disable-ADAccount", "Enable-ADAccount", "Set-ADAccountPassword",
    ];
    private static readonly string[] GpoChanges = ["New-GPO", "Set-GPRegistryValue", "New-GPLink", "Set-GPLink", "Set-GPInheritance", "Set-GPPermission"];
    private static readonly string[] OtherChanges = ["Update-LapsADSchema", "Add-KdsRootKey", "Set-Acl"];

    private static string Forbidden(IEnumerable<string> names, string scope = "") =>
        string.Concat(names.Select(n => $"function {scope}{n} {{ $global:Changes.Add('{n}'); throw '{n}' }}\n"));

    private static readonly string Bench = """
        $ErrorActionPreference = 'Stop'
        $global:Changes = New-Object System.Collections.Generic.List[string]
        $env:PSModulePath = (Join-Path $Folder 'modules') + [System.IO.Path]::PathSeparator + $env:PSModulePath
        function global:Get-CimInstance { param([string]$ClassName) if ($WhatIfPreference) { throw 'Get-CimInstance sous -WhatIf : ses alias seraient annoncés' }; [pscustomobject]@{ DomainRole = $global:Role; Manufacturer = 'Essai'; Model = $global:Model } }
        function global:Get-KdsRootKey { }
        function global:Get-Acl { throw 'Get-Acl' }
        function global:Read-Host { param($Prompt) $global:Question = [string]$Prompt; 'autre.test' }

        """ + Forbidden(OtherChanges, "global:") + """
        # Aucune vraie commande d'administration : toutes doivent être les fausses, ou celles de PowerShell
        function Assert-Fakes([string]$Path) {
            $tokens = $null; $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
            $own = @($ast.FindAll({ $args[0] -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true) | ForEach-Object { $_.Name })
            foreach ($name in @($ast.FindAll({ $args[0] -is [System.Management.Automation.Language.CommandAst] }, $true) | ForEach-Object { $_.GetCommandName() } | Where-Object { $_ } | Sort-Object -Unique)) {
                if ($own -contains $name) { continue }
                $command = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
                if (-not $command) { throw "commande inconnue : $name" }
                if ([string]$command.CommandType -eq 'Function' -and ($command.Source -eq '' -or (Get-Module $command.Source).Path -like ('*' + (Split-Path $Folder -Leaf) + '*'))) { continue }
                if ($command.Source -notmatch '^Microsoft\.PowerShell\.(Core|Utility|Management|Security)$') { throw "vraie commande : $name ($($command.Source))" }
            }
        }
        $lines = New-Object System.Collections.Generic.List[string]
        function Invoke-Case([string]$Name, [string]$Script, [hashtable]$Options = @{}, [int]$Role = 5, [string]$Model = 'Virtual Machine', [object[]]$Users = @('Administrator')) {
            $path = Join-Path $Folder $Script
            $global:Role = $Role; $global:Model = $Model; $global:Users = $Users; $global:Question = ''; $global:Changes.Clear()
            $failure = ''; $said = ''
            try { $said = @(& $path @Options *>&1 | ForEach-Object { "$_" }) -join ' // ' } catch { $failure = $_.Exception.Message }
            $line = "$Name|$($global:Changes -join ',')|$failure|$said|$($global:Question)" -replace '[\r\n]+', ' '
            $lines.Add($line)
        }
        Import-Module ActiveDirectory, GroupPolicy

        """;

    private static string Many(int count, IEnumerable<string>? others = null) =>
        "@(" + string.Join(", ", Enumerable.Range(1, count).Select(i => $"'u{i}'").Concat((others ?? []).Select(RealAdSetupScript.Q))) + ")";

    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task Setup_runs_to_the_end_with_WhatIf_and_refuses_the_wrong_machine(string shell)
    {
        foreach (var (module, text) in new[] { ("ActiveDirectory", FakeActiveDirectory + "\n" + Forbidden(AdChanges)),
                     ("GroupPolicy", "function Get-GPO { }\nfunction Get-GPInheritance { }\n" + Forbidden(GpoChanges)) })
        {
            Directory.CreateDirectory(Path.Combine(_folder, "modules", module));
            Write(Path.Combine("modules", module, module + ".psm1"), text);
        }
        Write("fr.ps1", RealAdSetupScript.Generate(Full(true)));
        Write("en.ps1", RealAdSetupScript.Generate(Full(false)));
        // Sans LAPS, ni GPO, ni compte créé
        Write("petit.ps1", RealAdSetupScript.Generate(Scenario(true, "01-premier-audit")));
        var labUsers = Full(true).Objects.Where(o => o.IsNew && o.Type == ADObjectType.User).Select(o => RealAdScenario.SamAccountName(o, out _)).ToList();
        Assert.NotEmpty(labUsers);

        var lines = await Run(shell, "banc", Bench + $$"""
            Assert-Fakes (Join-Path $Folder 'fr.ps1'); Assert-Fakes (Join-Path $Folder 'en.ps1'); Assert-Fakes (Join-Path $Folder 'petit.ps1')
            Invoke-Case 'fr' 'fr.ps1' @{ WhatIf = $true }
            Invoke-Case 'en' 'en.ps1' @{ WhatIf = $true; Domain = 'essai.test' }
            Invoke-Case 'petit' 'petit.ps1' @{ WhatIf = $true }
            Invoke-Case 'poste' 'fr.ps1' @{ WhatIf = $true; DomaineDejaPeuple = $true } -Role 1
            Invoke-Case 'workstation' 'en.ps1' @{ WhatIf = $true; PopulatedDomain = $true } -Role 3
            Invoke-Case 'physique' 'fr.ps1' @{ WhatIf = $true; DomaineDejaPeuple = $true } -Model 'PowerEdge R650'
            Invoke-Case 'physical' 'en.ps1' @{ WhatIf = $true; PopulatedDomain = $true } -Model 'PowerEdge R650'
            Invoke-Case 'peuple' 'fr.ps1' @{ WhatIf = $true } -Users {{Many(201)}}
            Invoke-Case 'populated' 'en.ps1' @{ WhatIf = $true } -Users {{Many(201)}}
            Invoke-Case 'accepte' 'fr.ps1' @{ WhatIf = $true; DomaineDejaPeuple = $true } -Users {{Many(201)}}
            Invoke-Case 'relance' 'fr.ps1' @{ WhatIf = $true } -Users {{Many(200, labUsers)}}
            Invoke-Case 'question' 'fr.ps1' @{}
            Invoke-Case 'asked' 'en.ps1' @{ Domain = 'production.test' }
            [System.IO.File]::WriteAllLines($Output, $lines)
            """);

        var cases = lines.Select(l => l.Split('|')).ToDictionary(p => p[0], p => (Changes: p[1], Failure: p[2], Said: p[3], Question: p[4]));
        Assert.Equal(13, cases.Count);
        // Rien n'est jamais modifié : ni en -WhatIf, ni après un refus, ni avec un mauvais nom de domaine
        Assert.All(cases, c => Assert.Equal("", c.Value.Changes));
        foreach (var name in new[] { "fr", "petit", "accepte", "relance" })
        {
            Assert.Equal("", cases[name].Failure);
            Assert.Contains("0 étape(s) faite(s).", cases[name].Said);
        }
        Assert.Equal("", cases["en"].Failure);
        Assert.Contains("0 step(s) done.", cases["en"].Said);
        // Le contenu du domaine est montré, pas encore l'état à distribuer
        Assert.Contains($"2 contrôleur(s) de domaine, {200 + labUsers.Count} compte(s) utilisateur et 1 ordinateur(s)", cases["relance"].Said);
        Assert.DoesNotContain("point de contrôle", cases["fr"].Said);

        Assert.Contains("n'est pas un contrôleur de domaine", cases["poste"].Failure);
        Assert.Contains("not a domain controller", cases["workstation"].Failure);
        Assert.Contains("n'est pas une machine virtuelle", cases["physique"].Failure);
        Assert.Contains("not a virtual machine", cases["physical"].Failure);
        Assert.Contains("201 comptes", cases["peuple"].Failure);
        Assert.Contains("-DomaineDejaPeuple", cases["peuple"].Failure);
        Assert.Contains("-PopulatedDomain", cases["populated"].Failure);

        // La question ne donne pas la réponse, ni ce qui s'affiche avant elle
        Assert.Contains("Tapez le nom DNS", cases["question"].Question);
        Assert.Contains("Abandon", cases["question"].Said);
        Assert.Contains("Type the DNS name", cases["asked"].Question);
        Assert.Contains("Stopped", cases["asked"].Said);
        foreach (var name in new[] { "question", "asked" }) Assert.DoesNotContain("essai.test", cases[name].Said + cases[name].Question);
    }

    [Theory]
    [InlineData(true, "Mise-en-place.ps1", "point de contrôle de la VM")]
    [InlineData(false, "Setup.ps1", "checkpoint of the VM")]
    public void The_script_leaves_the_machine_before_its_checkpoint(bool french, string script, string checkpoint)
    {
        foreach (var text in new[] { RealAdPackage.Notice(Full(french), null), RealAdSetupScript.Generate(Full(french)) })
        {
            var delete = text.LastIndexOf(french ? "upprimez " : "elete ", StringComparison.Ordinal);
            Assert.True(delete > 0);
            Assert.True(text.IndexOf(checkpoint, delete, StringComparison.Ordinal) > delete);
        }
        Assert.Contains(french ? $"Supprimez `{script}`" : $"Delete `{script}`", RealAdPackage.Notice(Full(french), null));
    }

    [Fact]
    public void The_command_of_the_notice_quotes_an_odd_domain_name()
    {
        var service = new LabService();
        var lab = service.BuiltInLabs().Single(l => l.Id == "01-premier-audit");
        // Le nom du domaine et les DN ensemble
        var odd = service.Parse(service.Serialize(lab).Replace(lab.Start.Domain.Name.Split('.')[0], "a;Invoke-Piege", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("-Domaine 'a;Invoke-Piege.", RealAdPackage.Notice(RealAdScenario.Build([odd], Now, true), null));
        Assert.Contains("-Domaine " + Full(true).DomainName, RealAdPackage.Notice(Full(true), null));
    }

    // ─── Lecture par l'analyseur, sans exécution ─────────────────────────

    /// <summary>PowerShell confond $Domain et $domain : dans une même fonction, un nom n'a qu'une seule graphie.</summary>
    internal const string Collisions = """
        $found = New-Object System.Collections.Generic.List[string]
        $found.Add('lu')
        foreach ($file in (Get-ChildItem (Join-Path $Folder 'scripts'))) {
            $tokens = $null; $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
            foreach ($e in $errors) { $found.Add("$($file.Name):$($e.Extent.StartLineNumber) $($e.Message)") }
            $seen = @{}
            foreach ($v in $ast.FindAll({ $args[0] -is [System.Management.Automation.Language.VariableExpressionAst] }, $true)) {
                $scope = $v.Parent
                while ($scope.Parent -and $scope -isnot [System.Management.Automation.Language.FunctionDefinitionAst]) { $scope = $scope.Parent }
                $name = $v.VariablePath.UserPath -replace '^(script|global):', ''
                $key = "$($scope.Extent.StartOffset)|$name"
                if (-not $seen.ContainsKey($key)) { $seen[$key] = $name }
                elseif ($seen[$key] -cne $name) { $found.Add("$($file.Name):$($v.Extent.StartLineNumber) `$$name et `$$($seen[$key])") }
            }
        }
        [System.IO.File]::WriteAllLines($Output, $found)
        """;

    [Fact]
    public async Task No_generated_script_uses_one_variable_under_two_spellings()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "scripts"));
        foreach (var french in new[] { true, false })
        {
            var language = french ? "fr" : "en";
            Write(Path.Combine("scripts", $"mise-en-place.{language}.ps1"), RealAdSetupScript.Generate(Full(french)));
            Write(Path.Combine("scripts", $"correction.{language}.ps1"), RealAdPester.Tests(Full(french)));
            Write(Path.Combine("scripts", $"corriger.{language}.ps1"), RealAdPester.Runner(Full(french)));
            Write(Path.Combine("scripts", $"exercice-de-script.{language}.ps1"), SMADX.Services.ScriptLabs.ScriptLabPackage.Grader(french));
        }

        Assert.Equal(["lu"], await Run("pwsh", "collisions", Collisions));
    }

    /// <summary>De quoi sortir d'un commentaire, d'un bloc, d'une chaîne ou d'un nom de test.</summary>
    private static readonly string[] Traps =
    [
        "A\nInvoke-Piege\n", "B\rInvoke-Piege\r", "C#>\nInvoke-Piege\n<#", "D#>Invoke-Piege;<#", "E$(Invoke-Piege)", "F\"; Invoke-Piege; \"", "G'; Invoke-Piege; '",
        "H’; Invoke-Piege; ‘", "I`\"; Invoke-Piege #", "J<x); Invoke-Piege; (1>", "K')) { } }; Invoke-Piege; if (((('", "0; Invoke-Piege"
    ];

    private static LabDefinition Trapped(string trap)
    {
        var service = new LabService();
        var lab = service.BuiltInLabs().Single(l => l.Id == "decouverte-06-bilan");
        var domain = lab.Start.Domain;
        var ou = LabDomainBuilder.Add(domain, new ADObject("OU " + trap, ADObjectType.OrganizationalUnit) { Description = trap });
        var user = LabDomainBuilder.Add(ou, new ADObject("user " + trap, ADObjectType.User) { Description = trap });
        var group = LabDomainBuilder.Add(ou, new ADObject("group " + trap, ADObjectType.Group));
        LabDomainBuilder.Add(ou, new ADObject("computer-computer " + trap, ADObjectType.Computer));
        LabDomainBuilder.Add(ou, new ADObject("gmsa " + trap, ADObjectType.GMSA));
        var gpo = LabDomainBuilder.Add(LabDomainBuilder.Find(domain, "Policies"), new ADObject("gpo " + trap, ADObjectType.Policy)
        {
            GpoAppliesTo = [group.Name], GpoSettings = new() { ["NoMulticastNames"] = trap, ["Wallpaper"] = trap }
        });
        LabDomainBuilder.Add(ou, new ADObject("pso " + trap, ADObjectType.PasswordSettingsObject) { PSOAppliesTo = [group.Name] });
        user.MemberOf.Add(group.Name);
        user.ServicePrincipalNames.Add("HTTP/" + trap);
        user.AllowedToDelegateTo.Add("cifs/" + trap);
        ou.LinkedGPOs.Add(gpo.Name);
        ou.Owner = user.Name;
        ou.Delegations.Add(new ADDelegation { TrusteeName = user.Name, Right = "WriteProperty:" + trap, RightCategory = RightCategory.AttributeWrite });
        lab.Title = LocalizedText.Of(trap, trap);
        foreach (var o in lab.Objectives) o.Title = LocalizedText.Of(trap, trap);
        LabObjective Objective(string id, LabCheck check) => new() { Id = id, Title = LocalizedText.Of(trap, trap), Check = check };
        lab.Objectives.Add(Objective("p1", new LabCheck { Type = LabCheckType.NotMemberOf, Object = user.Name, Group = group.Name }));
        lab.Objectives.Add(Objective("p2", new LabCheck { Type = LabCheckType.NotModified, Object = user.Name }));
        lab.Objectives.Add(Objective("p3", new LabCheck { Type = LabCheckType.ObjectExists, Object = trap }));
        // Comme un fichier reçu : ce que la lecture laisse passer
        return service.Parse(service.Serialize(lab));
    }

    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task A_name_or_a_title_from_a_lab_never_becomes_a_command(string shell)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "scripts"));
        for (var i = 0; i < Traps.Length; i++)
            foreach (var french in new[] { true, false })
            {
                // Le second exercice, du même contenu, ajoute les avertissements de la réunion
                var second = Trapped(Traps[i]);
                second.Id = "second";
                var scenario = RealAdScenario.Build([Trapped(Traps[i]), second], Now, french);
                Write(Path.Combine("scripts", $"{i}.{french}.mise-en-place.ps1"), RealAdSetupScript.Generate(scenario));
                Write(Path.Combine("scripts", $"{i}.{french}.correction.ps1"), RealAdPester.Tests(scenario));
            }

        var lines = await Run(shell, "pieges", """
            $found = New-Object System.Collections.Generic.List[string]
            $files = @(Get-ChildItem (Join-Path $Folder 'scripts'))
            $names = 0
            foreach ($file in $files) {
                $tokens = $null; $errors = $null
                $ast = [System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
                foreach ($e in $errors) { $found.Add("$($file.Name):$($e.Extent.StartLineNumber) $($e.Message)") }
                foreach ($c in $ast.FindAll({ $args[0] -is [System.Management.Automation.Language.CommandAst] }, $true)) {
                    if ($c.GetCommandName() -eq 'Invoke-Piege') { $found.Add("$($file.Name):$($c.Extent.StartLineNumber) $($c.Extent.Text)") }
                    # Pester exécute ce qui est entre < et > dans le nom d'un test
                    if ($c.GetCommandName() -in 'It', 'Describe') { $names++; if ($c.CommandElements[1].Value -match '[<>\r\n]') { $found.Add("$($file.Name) nom de test : $($c.CommandElements[1].Value)") } }
                }
            }
            $found.Insert(0, "$($files.Count) fichiers, noms de test : $($names -gt 0)")
            [System.IO.File]::WriteAllLines($Output, $found)
            """);

        Assert.Equal([$"{Traps.Length * 4} fichiers, noms de test : True"], lines);
    }
}
