using System.Text;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;

namespace SMADX.Tests;

/// <summary>
/// La correction sur vrai AD, lancée pour de vrai contre un annuaire factice tiré d'un domaine SMAD-X : chaque objectif doit
/// donner la même réponse que la correction de SMAD-X. Les modules ActiveDirectory, GroupPolicy et Pester sont faux : rien ne
/// touche à une machine.
/// </summary>
public class RealAdGradingTests : IDisposable
{
    private static readonly DateTime Now = new(2027, 1, 2);
    private static readonly IReadOnlyList<LabDefinition> BuiltIn = new LabService().BuiltInLabs();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "smadx-grading-" + Guid.NewGuid().ToString("N"));

    public RealAdGradingTests() => Directory.CreateDirectory(Path.Combine(_folder, "modules"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static RealAdScenario Scenario(string id, Action<LabDefinition>? change = null)
    {
        var service = new LabService();
        var lab = service.Parse(service.Serialize(BuiltIn.Single(l => l.Id == id)));
        change?.Invoke(lab);
        return RealAdScenario.Build([lab], Now, lab.Language?.StartsWith("en") != true);
    }

    private static ADObject Copy(ADObject domain)
    {
        // Clone ajoute « (Copy) » aux noms : on remet ceux d'origine
        static void Rename(ADObject from, ADObject to)
        {
            to.Name = from.Name;
            foreach (var (a, b) in from.Children.Zip(to.Children)) Rename(a, b);
        }
        var copy = domain.Clone();
        Rename(domain, copy);
        copy.UpdateDistinguishedNameTree();
        return copy;
    }

    // ─── L'annuaire factice ──────────────────────────────────────────────

    private const string DomainSid = "S-1-5-21-1-2-3";

    /// <summary>Le domaine tel que l'AD le rendrait : attributs LDAP, GPO, PSO, droits des GPO.</summary>
    private static object Snapshot(ADObject domain)
    {
        var context = new AuditContext(domain, Now);
        var all = RealAdScenario.Flatten(domain).ToList();
        var gpos = all.Where(o => o.Type == ADObjectType.Policy).Select((o, i) => (o, id: new Guid(i + 1, 0, 0, new byte[8]))).ToList();
        string GpoDn(Guid id) => $"cn={{{id.ToString().ToUpperInvariant()}}},cn=policies,cn=system,{domain.DistinguishedName}";
        var sids = new Dictionary<ADObject, string>();
        foreach (var (o, i) in all.Where(o => o.IsAccount || o.Type == ADObjectType.Group).Select((o, i) => (o, i)))
        {
            var known = o.Name is "Everyone" or "Authenticated Users" ? null : RealAdSetupScript.WellKnownSids.GetValueOrDefault(o.Name);
            sids[o] = known is null ? $"{DomainSid}-{5000 + i}" : known.StartsWith("D-") ? $"{DomainSid}-{known[2..]}" : known;
        }
        var byName = sids.GroupBy(s => s.Key.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        string? Sid(string name) => name switch { "Everyone" => "S-1-1-0", "Authenticated Users" => "S-1-5-11", _ => byName.TryGetValue(name, out var s) ? s.Value : null };
        string? Dn(string name) => byName.TryGetValue(name, out var s) ? s.Key.DistinguishedName : null;

        List<string> Chain(ADObject o)
        {
            var found = new List<string>();
            var next = new Queue<string>(o.MemberOf);
            while (next.Count > 0)
                if (byName.TryGetValue(next.Dequeue(), out var g) && !found.Contains(g.Key.DistinguishedName))
                {
                    found.Add(g.Key.DistinguishedName);
                    foreach (var parent in g.Key.MemberOf) next.Enqueue(parent);
                }
            return found;
        }

        object Entry(ADObject o) => new
        {
            o.DistinguishedName, o.Name,
            Kind = o.Type switch { ADObjectType.OrganizationalUnit => "ou", ADObjectType.Container => o.Name == "Builtin" ? "builtinDomain" : "container", _ => "other" },
            sAMAccountName = sids.ContainsKey(o) ? o.Name + (o.Type is ADObjectType.Computer or ADObjectType.GMSA ? "$" : "") : null,
            objectSid = sids.GetValueOrDefault(o),
            tokenGroups = sids.ContainsKey(o)
                ? context.EffectiveGroups(o).Where(g => g.GroupCategory != ADGroupCategory.Distribution).Select(g => sids[g])
                    .Concat(AuditContext.IsDomainController(o) ? [$"{DomainSid}-516"] : []).ToArray()
                : [],
            primaryGroupID = !o.IsAccount ? 0 : AuditContext.IsDomainController(o) ? 516 : o.Type == ADObjectType.User ? 513 : 515,
            memberOf = o.MemberOf.Select(Dn).OfType<string>().ToArray(),
            member = all.Where(m => m.MemberOf.Contains(o.Name, StringComparer.OrdinalIgnoreCase)).Select(m => m.DistinguishedName).ToArray(),
            Chain = Chain(o),
            userAccountControl = o.IsAccount ? (long)o.AccountFlags : 0,
            groupType = o.Type != ADObjectType.Group ? (long?)null
                : (o.GroupScope switch { ADGroupScope.DomainLocal => 4, ADGroupScope.Universal => 8, _ => 2 }) + (o.GroupCategory == ADGroupCategory.Distribution ? 0 : int.MinValue),
            gPOptions = o.BlockGpoInheritance ? 1 : (int?)null,
            // gPLink écrit les liens du moins prioritaire au plus prioritaire
            gPLink = o.LinkedGPOs.Count == 0 ? null : string.Concat(o.LinkedGPOs.Reverse().Select(name => (name, gpo: gpos.FirstOrDefault(g => g.o.Name == name))).Where(x => x.gpo.o != null)
                .Select(x => $"[LDAP://{GpoDn(x.gpo.id)};{(o.IsLinkDisabled(x.name) ? 1 : 0) + (o.IsEnforced(x.name) ? 2 : 0)}]")),
            Pso = o.Type == ADObjectType.User && context.EffectivePasswordPolicy(o) is { Type: ADObjectType.PasswordSettingsObject } pso ? pso.Name : null
        };

        return new
        {
            Domain = domain.Name, domain.DistinguishedName, MinLength = domain.PSOMinPasswordLength ?? 7, MaxAge = domain.PSOMaxPasswordAgeDays ?? 42,
            Objects = all.Where(o => o.Type != ADObjectType.Policy).Select(Entry).ToArray(),
            Psos = all.Where(o => o.Type == ADObjectType.PasswordSettingsObject).Select(o => new
            {
                o.Name, o.DistinguishedName, AppliesTo = o.PSOAppliesTo.Select(Dn).OfType<string>().ToArray(), MinLength = o.PSOMinPasswordLength ?? 7, MaxAge = o.PSOMaxPasswordAgeDays ?? 42
            }).ToArray(),
            Gpos = gpos.Select(g => new
            {
                g.o.Name, g.id, Path = GpoDn(g.id), Status = g.o.GpoStatus?.ToString() ?? "AllSettingsEnabled",
                // Appliquer = lire (0x10) et « Appliquer la stratégie » (0x100) ; les administrateurs et les contrôleurs lisent
                Apply = (g.o.GpoAppliesTo?.AsEnumerable() ?? ["Authenticated Users"]).Select(Sid).OfType<string>().ToArray(),
                Read = (g.o.GpoReadableBy ?? []).Select(Sid).OfType<string>().Append($"{DomainSid}-512").Append("S-1-5-9").ToArray(),
                Settings = (g.o.GpoSettings ?? []).Select(s => (setting: GpoSettings.Find(s.Key)!, s.Value))
                    .Select(s => new { Key = $@"{s.setting.Hive}\{s.setting.Key}", s.setting.ValueName, Data = s.setting.ToRegistry(s.Value) }).ToArray()
            }).ToArray()
        };
    }

    private const string FakeActiveDirectory = """
        function Get-ADDomain {
            [pscustomobject]@{ DistinguishedName = $global:Directory.DistinguishedName; DNSRoot = $global:Directory.Domain; PDCEmulator = "DC01.$($global:Directory.Domain)"; DomainSID = [pscustomobject]@{ Value = 'S-1-5-21-1-2-3' } }
        }
        function Get-ADRootDSE { [pscustomobject]@{ schemaNamingContext = "CN=Schema,CN=Configuration,$($global:Directory.DistinguishedName)" } }
        function Get-ADComputer { param($Identity, $SearchBase, $Filter) if ($Identity) { Get-ADObject -LDAPFilter "(&(objectSid=*)(|(sAMAccountName=$Identity)(sAMAccountName=$Identity$)(cn=$Identity)))" } }
        function Get-ADFineGrainedPasswordPolicy { param($Filter) $global:Directory.Psos | ForEach-Object { [pscustomobject]@{ Name = $_.Name; DistinguishedName = $_.DistinguishedName; AppliesTo = $_.AppliesTo; MinPasswordLength = $_.MinLength; MaxPasswordAge = [timespan]::FromDays($_.MaxAge) } } }
        function Get-ADDefaultDomainPasswordPolicy { [pscustomobject]@{ MinPasswordLength = $global:Directory.MinLength; MaxPasswordAge = [timespan]::FromDays($global:Directory.MaxAge) } }
        function Get-ADUserResultantPasswordPolicy { param($Identity) $pso = (Get-ADObject -Identity $Identity).Pso; if ($pso) { Get-ADFineGrainedPasswordPolicy -Filter * | Where-Object { $_.Name -eq $pso } } }
        function Get-ADObject {
            param($Identity, $SearchBase, $SearchScope, $LDAPFilter, $Properties)
            if ($Identity) {
                $gpo = $global:Directory.Gpos | Where-Object { $_.Path -eq $Identity }
                if ($gpo) {
                    $rules = @(foreach ($sid in $gpo.Apply) { New-Rule $sid 0x10 ([guid]::Empty); New-Rule $sid 0x100 ([guid]'edacfd8f-ffb3-11d1-b41d-00a0c968f939') }) + @(foreach ($sid in $gpo.Read) { New-Rule $sid 0x10 ([guid]::Empty) })
                    $sd = [pscustomobject]@{ Rules = $rules }
                    $sd | Add-Member -MemberType ScriptMethod -Name GetAccessRules -Value { param($explicit, $inherited, $type) $this.Rules }
                    return [pscustomobject]@{ DistinguishedName = $gpo.Path; nTSecurityDescriptor = $sd }
                }
                if (-not $global:Index.ContainsKey([string]$Identity)) { throw "introuvable : $Identity" }
                return $global:Index[[string]$Identity]
            }
            if ($LDAPFilter -match '^\(objectSid=(.+)\)$') { $value = $Matches[1]; return $global:Directory.Objects | Where-Object { $_.objectSid -eq $value } }
            if ($LDAPFilter -match '^\(lDAPDisplayName=') { return }
            $plain = { param($text) $text.Replace('\28', '(').Replace('\29', ')').Replace('\2a', '*').Replace('\5c', '\') }
            if ($LDAPFilter -match '^\(memberOf:1\.2\.840\.113556\.1\.4\.1941:=(.+)\)$') { $value = & $plain $Matches[1]; return Get-ADObject -Identity $SearchBase | Where-Object { $_.Chain -contains $value } }
            if ($LDAPFilter -match '^\(&\(objectSid=\*\)\(\|\(sAMAccountName=(.*?)\)') { $value = & $plain $Matches[1]; return $global:Directory.Objects | Where-Object { $_.objectSid -and ($_.Name -eq $value -or $_.sAMAccountName -eq $value) } }
            if ($LDAPFilter -match '^\(\|\(ou=(.*?)\)\(&\(\|\(objectClass=container\)\(objectClass=builtinDomain\)\)\(cn=\1\)\)\)$') { $value = & $plain $Matches[1]; return $global:Directory.Objects | Where-Object { $_.Kind -ne 'other' -and $_.Name -eq $value } }
            throw "filtre inconnu du banc : $LDAPFilter"
        }
        function New-Rule($Sid, $Rights, $ObjectType) { [pscustomobject]@{ IdentityReference = $Sid; ActiveDirectoryRights = $Rights; ObjectType = $ObjectType; AccessControlType = 'Allow'; PropagationFlags = 'None' } }
        """;

    private const string FakeGroupPolicy = """
        function Get-GPO { param([switch]$All) $global:Directory.Gpos | ForEach-Object { [pscustomobject]@{ DisplayName = $_.Name; Id = [guid]$_.id; Path = $_.Path; GpoStatus = $_.Status; WmiFilter = $null } } }
        function Get-GPRegistryValue {
            [CmdletBinding()] param($Guid, $Key, $ValueName)
            $found = ($global:Directory.Gpos | Where-Object { [guid]$_.id -eq [guid]$Guid }).Settings | Where-Object { $_.Key -eq $Key -and $_.ValueName -eq $ValueName }
            if (-not $found) { throw 'The following Group Policy registry setting was not found' }
            [pscustomobject]@{ Value = $found.Data; PolicyState = 'Set' }
        }
        """;

    /// <summary>Ce qu'il faut de Pester : Describe, It, Should et Set-ItResult, qui écrivent une ligne par test.</summary>
    private const string FakePester = """
        function Describe { param([string]$Name, [string[]]$Tag, [scriptblock]$Body) & $Body }
        function It {
            param([string]$Name, [string[]]$Tag, [scriptblock]$Body)
            $id = ($Tag | Where-Object { $_ -like 'objective:*' }) -replace '^objective:', ''
            $state = 'Passed'; $why = ''
            try { [void](& $Body) } catch { $state = if ($_.Exception.Message -like 'IGNORE*') { 'Skipped' } else { 'Failed' }; $why = $_.Exception.Message -replace '[\r\n]+', ' ' }
            $global:Lines.Add("$global:Case|$id|$state|$why")
        }
        function Set-ItResult { param([switch]$Skipped, [string]$Because) throw "IGNORE $Because" }
        function Should {
            param([Parameter(ValueFromPipeline)]$Actual, $Be, [switch]$BeTrue, [switch]$BeFalse, [switch]$BeNullOrEmpty, [string]$Because)
            begin { $all = New-Object System.Collections.Generic.List[object] }
            process { $all.Add($Actual) }
            end {
                $value = if ($all.Count -eq 1) { $all[0] } else { $all.ToArray() }
                $ok = if ($BeTrue) { [bool]$value } elseif ($BeFalse) { -not $value } elseif ($BeNullOrEmpty) { $null -eq $value -or $value.Count -eq 0 -or ($value -is [string] -and $value -eq '') } else { $value -eq $Be }
                if (-not $ok) { throw "ATTENDU $Because (obtenu : $value)" }
            }
        }
        """;

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text, new UTF8Encoding(true));

    /// <summary>Les tests générés, joués sur chaque domaine : l'état de chaque objectif, et la raison d'un refus.</summary>
    private async Task<Dictionary<(string Case, string Objective), (string State, string Why)>> Grade(string shell, IReadOnlyList<(string Case, RealAdScenario Scenario, ADObject Domain)> cases)
    {
        foreach (var (module, text) in new[] { ("ActiveDirectory", FakeActiveDirectory), ("GroupPolicy", FakeGroupPolicy), ("Pester", FakePester) })
        {
            Directory.CreateDirectory(Path.Combine(_folder, "modules", module));
            Write(Path.Combine("modules", module, module + ".psm1"), text);
        }
        var scripts = new Dictionary<RealAdScenario, string>();
        var run = new StringBuilder();
        for (var i = 0; i < cases.Count; i++)
        {
            if (!scripts.TryGetValue(cases[i].Scenario, out var script))
            {
                scripts[cases[i].Scenario] = script = $"tests{scripts.Count}.ps1";
                // BeforeAll rend ses fonctions aux tests : ici, le même effet en retirant son bloc
                var lines = RealAdPester.Tests(cases[i].Scenario).ReplaceLineEndings("\n").Split('\n').Where(l => !l.StartsWith("#Requires -Modules")).ToList();
                var open = lines.IndexOf("BeforeAll {");
                lines.RemoveAt(lines.IndexOf("}", open));
                lines.RemoveAt(open);
                Write(script, string.Join("\n", lines));
            }
            Write($"case{i}.json", JsonSerializer.Serialize(Snapshot(cases[i].Domain)));
            run.Append($"Invoke-Case {RealAdSetupScript.Q(cases[i].Case)} '{script}' 'case{i}.json'\n");
        }
        Write("banc.ps1", $$"""
            $ErrorActionPreference = 'Stop'
            $Folder = {{RealAdSetupScript.Q(_folder)}}
            $env:PSModulePath = (Join-Path $Folder 'modules') + [System.IO.Path]::PathSeparator + $env:PSModulePath
            $global:Lines = New-Object System.Collections.Generic.List[string]
            Import-Module (Join-Path $Folder 'modules/Pester/Pester.psm1')
            function Invoke-Case([string]$Name, [string]$Script, [string]$Json) {
                $global:Case = $Name
                $global:Directory = [System.IO.File]::ReadAllText((Join-Path $Folder $Json)) | ConvertFrom-Json
                $global:Index = @{}
                foreach ($o in $global:Directory.Objects) { $global:Index[$o.DistinguishedName] = $o }
                & (Join-Path $Folder $Script)
            }
            {{run}}
            [System.IO.File]::WriteAllLines((Join-Path $Folder 'sortie.txt'), $global:Lines)
            """);
        var policy = OperatingSystem.IsWindows() ? "Set-ExecutionPolicy -Scope Process Bypass -ErrorAction SilentlyContinue; " : "";
        await PowerShellRunner.RunAsync(shell, "-Command", $"{policy}& {RealAdSetupScript.Q(Path.Combine(_folder, "banc.ps1"))}");
        return File.ReadAllLines(Path.Combine(_folder, "sortie.txt")).Select(l => l.Split('|', 4)).ToDictionary(p => (p[0], p[1]), p => (p[2], p[3]));
    }

    /// <summary>Chaque objectif seul : les gardes ne s'annulent pas entre elles ici, c'est le script de note qui le fait.</summary>
    private static Dictionary<string, (bool Passed, string Feedback)> Expected(RealAdScenario scenario, ADObject domain)
    {
        var service = new LabService();
        var lab = service.Parse(service.Serialize(scenario.Labs[0].Lab));
        foreach (var o in lab.Objectives) o.Guard = false;
        return new LabGrader().Grade(lab, scenario.Labs[0].RealLike, domain, Now).Objectives.ToDictionary(o => o.Objective.Id, o => (o.Passed, o.Feedback));
    }

    private async Task<List<(LabCheckType Type, string State, string Why)>> SameAnswers(string shell, List<(string Case, RealAdScenario Scenario, ADObject Domain)> cases, Func<LabCheck, bool>? compared = null)
    {
        var found = await Grade(shell, cases);
        var wrong = new List<string>();
        var seen = new List<(LabCheckType, string, string)>();
        foreach (var (name, scenario, domain) in cases)
        {
            var expected = Expected(scenario, domain);
            foreach (var o in scenario.Labs[0].Lab.Objectives.Where(o => compared?.Invoke(o.Check) != false))
            {
                var (state, why) = found[(name, o.Id)];
                seen.Add((o.Check.Type, state, why));
                if (state == "Skipped" || state == "Passed" != expected[o.Id].Passed || state == "Failed" && !why.StartsWith("ATTENDU") && !why.Contains("existe plus") && !why.Contains("is gone"))
                    wrong.Add($"{name} {o.Id} ({o.Check.Type}) : {state} [{why}], SMAD-X : {expected[o.Id]}");
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} écart(s)\n" + string.Join("\n", wrong.Take(25)));
        return seen;
    }

    // ─── Les exercices fournis ───────────────────────────────────────────

    /// <summary>Les séries « Stratégies de groupe » et « Découverte d'AD » : chaque objectif s'y vérifie sur un vrai domaine.</summary>
    private static readonly string[] Series =
    [
        "gpo-01-ordre", "gpo-02-heritage", "gpo-03-filtrage", "gpo-04-boucle", "policy-01-order", "policy-02-inheritance", "policy-03-filtering", "policy-04-loopback",
        "decouverte-01-visite", "decouverte-02-objets", "decouverte-03-etendues", "decouverte-04-uo", "decouverte-05-pso", "decouverte-06-bilan",
        "discovery-04-ous", "discovery-05-pso", "discovery-06-review"
    ];

    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task The_start_and_the_solution_get_the_same_answers_as_in_SMAD_X(string shell)
    {
        var cases = new List<(string, RealAdScenario, ADObject)>();
        foreach (var id in Series)
        {
            var scenario = Scenario(id);
            var solved = LabSolver.Propose(scenario.Labs[0].Lab).Solution.Domain;
            Assert.All(Expected(scenario, solved), o => Assert.True(o.Value.Passed, $"{id} {o.Key} : {o.Value.Feedback}"));
            Assert.All(RealAdPester.Coverage(scenario), c => Assert.Empty(c.Skipped));
            cases.Add((id + " départ", scenario, scenario.Labs[0].RealLike));
            cases.Add((id + " solution", scenario, solved));
        }
        await SameAnswers(shell, cases);
    }

    /// <summary>Des domaines changés au hasard : liens, filtrage, paramètres, objets déplacés, renommés ou supprimés.</summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task A_domain_changed_at_random_gets_the_same_answers_as_in_SMAD_X(string shell)
    {
        var random = new Random(20270102);
        var cases = new List<(string, RealAdScenario, ADObject)>();
        foreach (var id in Series.Where(s => s.StartsWith("gpo") || s.StartsWith("decouverte")))
        {
            var scenario = Scenario(id);
            var solved = LabSolver.Propose(scenario.Labs[0].Lab).Solution.Domain;
            for (var i = 0; i < 16; i++)
            {
                var domain = Copy(i % 2 == 0 ? scenario.Labs[0].RealLike : solved);
                for (var n = random.Next(1, 7); n > 0; n--) Change(domain, scenario.Labs[0].Lab, random);
                cases.Add(($"{id} #{i}", scenario, domain));
            }
        }
        // Un constat d'audit ou « rien n'a changé » se jugent autrement dans le vrai AD : sur ce qui était là au départ
        var seen = await SameAnswers(shell, cases, c => c.Type is not (LabCheckType.RuleClear or LabCheckType.NotModified));
        // Le tirage couvre les deux réponses de chaque vérification, et les raisons de refus les plus courantes
        foreach (var type in seen.Select(s => s.Type).Distinct())
            Assert.Equal(["Failed", "Passed"], seen.Where(s => s.Type == type).Select(s => s.State).Distinct().Order());
        foreach (var refusal in new[] { "NotLinked", "InheritanceBlocked", "SecurityFiltering", "ComputerCannotRead", "LinkDisabled", "GpoDisabled" })
            Assert.Contains(seen, s => s.Why.Contains(LocalizationService.Instance.Translate("Gpo.Refusal." + refusal, "fr-FR")));
    }

    /// <summary>Sans aucun point vérifiable, pas de « 0 / 20 » : l'apprenant n'a pas échoué. Un vrai zéro reste un zéro.</summary>
    [Theory]
    [MemberData(nameof(PowerShellRunner.Shells), MemberType = typeof(PowerShellRunner))]
    public async Task Without_any_point_to_check_the_runner_gives_no_grade(string shell)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "modules", "Pester"));
        Write(Path.Combine("modules", "Pester", "Pester.psd1"), "@{ ModuleVersion = '5.9.0'; RootModule = 'Pester.psm1'; GUID = '5f0c1c5e-8a55-4c37-9f0f-7b1f6d2f0a11'; FunctionsToExport = '*' }");
        Write(Path.Combine("modules", "Pester", "Pester.psm1"), """
            function New-PesterConfiguration { [pscustomobject]@{ Run = [pscustomobject]@{ Path = ''; PassThru = $false }; Output = [pscustomobject]@{ Verbosity = '' } } }
            function Invoke-Pester { param($Configuration) [pscustomobject]@{ Tests = @(foreach ($state in $global:States) { [pscustomobject]@{ Tag = 'lab:x', 'objective:o1', 'points:4'; Result = $state; ExpandedName = 'test' } }) } }
            """);
        Write("corriger.ps1", RealAdPester.Runner(Scenario("chemin-15-rbcd")));
        Write("banc.ps1", $$"""
            $env:PSModulePath = (Join-Path $PSScriptRoot 'modules') + [System.IO.Path]::PathSeparator + $env:PSModulePath
            $lines = foreach ($case in 'Skipped,Skipped', 'Failed,Skipped', 'Passed,Failed') {
                $global:States = $case -split ','
                "== $case"
                & (Join-Path $PSScriptRoot 'corriger.ps1') *>&1 | Where-Object { $_ -is [System.Management.Automation.InformationRecord] } | ForEach-Object { [string]$_ }
            }
            [System.IO.File]::WriteAllLines((Join-Path $PSScriptRoot 'sortie.txt'), [string[]]$lines)
            """);
        var policy = OperatingSystem.IsWindows() ? "Set-ExecutionPolicy -Scope Process Bypass -ErrorAction SilentlyContinue; " : "";
        await PowerShellRunner.RunAsync(shell, "-Command", $"{policy}& {RealAdSetupScript.Q(Path.Combine(_folder, "banc.ps1"))}");

        var cases = File.ReadAllText(Path.Combine(_folder, "sortie.txt")).Split("== ", StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("Pas de note", cases[0]);
        Assert.DoesNotContain("/ 20", cases[0]);
        Assert.Contains("Points : 0 / 4   Note : 0 / 20", cases[1]);
        Assert.Contains("Points : 4 / 8   Note : 10 / 20", cases[2]);
    }

    /// <summary>Un changement au hasard, deux fois sur trois sur un objet que nomme un objectif.</summary>
    private static void Change(ADObject domain, LabDefinition lab, Random random)
    {
        var named = lab.Objectives.SelectMany(o => new[] { o.Check.Object, o.Check.Target, o.Check.Computer, o.Check.Group }).OfType<string>().ToHashSet();
        T Pick<T>(IReadOnlyList<T> from) =>
            random.Next(3) > 0 && from is IReadOnlyList<ADObject> objects && objects.Where(o => named.Contains(o.Name)).ToList() is { Count: > 0 } first
                ? (T)(object)first[random.Next(first.Count)] : from[random.Next(from.Count)];
        var all = RealAdScenario.Flatten(domain).ToList();
        var ous = all.Where(o => o.Type == ADObjectType.OrganizationalUnit && o.Name != "Domain Controllers").ToList();
        var gpos = all.Where(o => o.Type == ADObjectType.Policy).ToList();
        var people = all.Where(o => o.Type is ADObjectType.User or ADObjectType.Computer && !AuditContext.IsDomainController(o) && o.Name is not ("Administrator" or "Guest" or "krbtgt")).ToList();
        var groups = all.Where(o => o.Type == ADObjectType.Group && !RealAdSetupScript.WellKnownSids.ContainsKey(o.Name) && o.DistinguishedName.Contains("OU=")).ToList();
        var holder = Pick(ous.Append(domain).ToList());
        var gpo = Pick(gpos);
        switch (random.Next(16))
        {
            case 0 or 1 when !holder.LinkedGPOs.Contains(gpo.Name): holder.LinkedGPOs.Insert(random.Next(holder.LinkedGPOs.Count + 1), gpo.Name); break;
            case 0 or 1: holder.LinkedGPOs.Remove(gpo.Name); break;
            case 2 or 3 when all.Where(o => o.LinkedGPOs.Count > 0).ToList() is { Count: > 0 } linked:
                var at = Pick(linked);
                var name = Pick(at.LinkedGPOs);
                if (random.Next(3) == 0) at.SetLinkDisabled(name, !at.IsLinkDisabled(name)); else at.SetEnforced(name, !at.IsEnforced(name));
                break;
            case 4 or 5: holder.BlockGpoInheritance = !holder.BlockGpoInheritance; break;
            case 6: gpo.GpoStatus = Pick<GpoStatus?>([null, GpoStatus.UserSettingsDisabled, GpoStatus.ComputerSettingsDisabled, GpoStatus.AllSettingsDisabled]); break;
            case 7 or 8:
                var targets = groups.Select(g => g.Name).Concat(people.Select(p => p.Name)).Append("Domain Users").Append("Domain Computers").ToList();
                gpo.GpoAppliesTo = random.Next(4) == 0 ? null : [Pick(targets), Pick(targets)];
                gpo.GpoReadableBy = Pick<string?>([null, "Domain Computers", "Authenticated Users"]) is { } reader ? [reader] : null;
                break;
            case 9:
                var setting = Pick(GpoSettings.All);
                (gpo.GpoSettings ??= new())[setting.Id] = setting.Kind switch { GpoSettingKind.Number => Pick(["600", "900"]), GpoSettingKind.Text => @"C:\fond.jpg", _ => Pick(setting.Choices) };
                break;
            case 10 when people.Count > 0 || groups.Count > 0:
                var moved = Pick(people.Concat(groups).ToList());
                if (random.Next(4) == 0) { moved.Parent!.Children.Remove(moved); break; }
                moved.Parent!.Children.Remove(moved);
                TestHelpers.Add(holder, moved);
                break;
            case 11 or 12 when groups.Count > 0 && people.Count > 0:
                var (member, group) = (Pick(people), Pick(groups));
                if (!member.MemberOf.Remove(group.Name)) member.MemberOf.Add(group.Name);
                break;
            case 13 when groups.Count > 0: Pick(groups).GroupCategory = Pick([ADGroupCategory.Security, ADGroupCategory.Distribution]); break;
            case 14 when groups.Count > 0: Pick(groups).GroupScope = Pick([ADGroupScope.Global, ADGroupScope.DomainLocal, ADGroupScope.Universal]); break;
            case 15 when ous.Count > 0: Pick(ous).Name += "-bis"; domain.UpdateDistinguishedNameTree(); break;
        }
    }
}
