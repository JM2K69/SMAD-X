using System.Globalization;
using System.Reflection;
using System.Text;
using SMAEX.Evaluation;
using SMAEX.Snapshots;

namespace SMAEX.PowerShell;

/// <summary>
/// Les scripts PowerShell de SMAE-X : le script de collecte (l'instantané d'un environnement), les tests Pester d'une
/// évaluation et le script qui les lance et compte les points. Tous embarquent la même bibliothèque de relevé
/// (SmaexFacts.ps1) : un test relit exactement ce que l'instantané a relevé.
/// </summary>
public static class SmaexScripts
{
    private static readonly Lazy<string> LibraryText = new(() =>
    {
        using var stream = typeof(SmaexScripts).Assembly.GetManifestResourceStream("SmaexFacts.ps1")
                           ?? throw new InvalidOperationException("SmaexFacts.ps1 missing");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd() + "\n";
    });

    /// <summary>La bibliothèque de relevé, commune à la collecte et à la correction.</summary>
    public static string Library => LibraryText.Value;

    public static string CollectorFileName(bool french) => french ? "Collecter.ps1" : "Collect.ps1";
    public static string TestsFileName(bool french) => "Evaluation.Tests.ps1";
    public static string RunnerFileName(bool french) => french ? "Evaluer.ps1" : "Evaluate.ps1";
    public static string InstallSwitch(bool french) => french ? "InstallerPester" : "InstallPester";

    /// <summary>
    /// Une chaîne PowerShell entre apostrophes. Windows PowerShell prend aussi les apostrophes typographiques (‘ ’ ‚ ‛)
    /// pour des délimiteurs : elles se doublent comme l'apostrophe droite.
    /// </summary>
    public static string Q(string? value)
    {
        var sb = new StringBuilder("'");
        foreach (var c in value ?? "")
        {
            sb.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') sb.Append(c);
        }
        return sb.Append('\'').ToString();
    }

    /// <summary>Le nom d'un test : Pester 5 remplace les &lt;…&gt; d'un nom par des données, il n'en faut pas.</summary>
    private static string TestName(string text) => text.Replace('<', '‹').Replace('>', '›').Replace('\n', ' ').Replace('\r', ' ');

    public static string Version =>
        typeof(SmaexScripts).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    // ─── Le script de collecte ───────────────────────────────────────────

    public static string Collector(bool french)
    {
        string T(string fr, string en) => french ? fr : en;
        var output = T("Sortie", "Output");
        var folders = T("Dossiers", "Folders");
        var computers = T("Ordinateurs", "Computers");
        var noAd = T("SansAd", "NoAd");
        var noGpo = T("SansGpo", "NoGpo");
        var noShares = T("SansPartages", "NoShares");
        var noFiles = T("SansFichiers", "NoFiles");
        var maxItems = T("MaxElements", "MaxItems");
        var s = new StringBuilder();
        void L(string line = "") => s.Append(line).Append('\n');
        L("#Requires -Version 5.1");
        L("<#");
        L(".SYNOPSIS");
        L(T("    Relève l'état d'un environnement pour SMAE-X : Active Directory, GPO, partages, fichiers et droits NTFS.",
            "    Records the state of an environment for SMAE-X: Active Directory, GPOs, shares, files and NTFS permissions."));
        L();
        L(".DESCRIPTION");
        L(T($"    Écrit par SMAE-X {Version}. Écrit un instantané (*.smae-x.json) à ouvrir dans SMAE-X : un relevé de l'état",
            $"    Written by SMAE-X {Version}. Writes a snapshot (*.smae-x.json) to open in SMAE-X: one of the initial state,"));
        L(T("    initial, un de l'état final, et SMAE-X montre les différences à évaluer.",
            "    one of the final state, and SMAE-X shows the differences to evaluate."));
        L(T("    À lancer en administrateur du domaine sur le contrôleur de domaine (ou sur un serveur qui a les outils RSAT",
            "    Run it as a domain administrator on the domain controller (or on a server with the RSAT Active Directory"));
        L(T("    Active Directory et Gestion des stratégies de groupe). Les autres machines sont relevées à distance (WinRM).",
            "    and Group Policy Management tools). The other computers are read remotely (WinRM)."));
        L(T("    Les fichiers et les droits NTFS relevés : ceux des dossiers partagés (SYSVOL mis à part) et des dossiers donnés.",
            "    Files and NTFS permissions are read in the shared folders (except SYSVOL) and in the folders given."));
        L(T("    Ce script ne contient aucune solution.", "    This script contains no answer."));
        L();
        L($".PARAMETER {output}");
        L(T("    Le fichier à écrire. Par défaut : <MACHINE>-<date>.smae-x.json dans le dossier courant.",
            "    The file to write. By default: <COMPUTER>-<date>.smae-x.json in the current folder."));
        L($".PARAMETER {folders}");
        L(T("    D'autres dossiers à relever (fichiers et droits NTFS), sur chaque machine où ils existent.",
            "    Other folders to read (files and NTFS permissions), on every computer where they exist."));
        L($".PARAMETER {computers}");
        L(T("    D'autres machines dont relever les partages, les fichiers et les droits NTFS (par PowerShell Remoting).",
            "    Other computers whose shares, files and NTFS permissions to read (through PowerShell Remoting)."));
        L($".PARAMETER {maxItems}");
        L(T("    Le nombre maximal d'éléments relevés sous chaque dossier (5000 par défaut).",
            "    The maximum number of items read under each folder (5000 by default)."));
        L();
        L(".EXAMPLE");
        L($"    .\\{CollectorFileName(french)} -{computers} SRV-FIC -{folders} C:\\Scripts");
        L("#>");
        L("param(");
        L($"    [string]${output},");
        L($"    [string[]]${folders} = @(),");
        L($"    [string[]]${computers} = @(),");
        L($"    [switch]${noAd},");
        L($"    [switch]${noGpo},");
        L($"    [switch]${noShares},");
        L($"    [switch]${noFiles},");
        L($"    [int]${maxItems} = 5000");
        L(")");
        L("$ErrorActionPreference = 'Stop'");
        L();
        s.Append(Library);
        L();
        L(T("# ─── Relevé ───", "# ─── Collection ───"));
        L("$facts = New-Object System.Collections.Generic.List[object]");
        L("$warnings = New-Object System.Collections.Generic.List[string]");
        L("$areas = New-Object System.Collections.Generic.List[string]");
        L("$here = $env:COMPUTERNAME.ToUpperInvariant()");
        L($"$machines = @(@($here) + @(${computers} | Where-Object {{ $_ }} | ForEach-Object {{ $_.Split('.')[0].ToUpperInvariant() }}) | Select-Object -Unique)");
        L("$domainName = $null; $netbios = $null");
        L($"if (-not ${noAd}) {{");
        L("    Write-Host 'Active Directory...' -ForegroundColor Cyan");
        L("    try {");
        L("        Get-SmaexAdFacts $facts $warnings");
        L("        $areas.Add('ad')");
        L("        $d = Get-ADDomain; $domainName = $d.DNSRoot; $netbios = $d.NetBIOSName");
        L("    }");
        L("    catch { $warnings.Add('ad|' + $_.Exception.Message); Write-Warning ('Active Directory : ' + $_.Exception.Message) }");
        L("}");
        L($"if (-not ${noGpo}) {{");
        L(T("    Write-Host 'Stratégies de groupe...' -ForegroundColor Cyan", "    Write-Host 'Group Policy...' -ForegroundColor Cyan"));
        L("    try { Get-SmaexGpoFacts $facts $warnings; $areas.Add('gpo') }");
        L("    catch { $warnings.Add('gpo||' + $_.Exception.Message); Write-Warning ('GPO : ' + $_.Exception.Message) }");
        L("}");
        L("$folderMap = [ordered]@{}");
        L("foreach ($m in $machines) {");
        L($"    if (-not ${noShares}) {{");
        L(T("        Write-Host \"Partages de $m...\" -ForegroundColor Cyan", "        Write-Host \"Shares of $m...\" -ForegroundColor Cyan"));
        L("        try {");
        L("            foreach ($f in (Get-SmaexFacts -Area share -Machine $m -Warnings $warnings)) { $facts.Add($f) }");
        L("            if (-not $areas.Contains('share')) { $areas.Add('share') }");
        L("        }");
        L("        catch { $warnings.Add('unreachable|' + $m + '|' + $_.Exception.Message); Write-Warning (\"$m : \" + $_.Exception.Message) }");
        L("    }");
        L($"    if (-not ${noFiles}) {{");
        L("        $list = New-Object System.Collections.Generic.List[string]");
        L($"        foreach ($d in ${folders}) {{ if ($d) {{ $list.Add($d) }} }}");
        L(T("        # Les dossiers partagés de la machine, sauf SYSVOL : ses dossiers de GPO changent de nom d'un domaine à l'autre",
            "        # The computer's shared folders, except SYSVOL: its GPO folders change names from one domain to another"));
        L("        foreach ($f in $facts) { if ($f.area -eq 'share' -and $f.machine -eq $m -and $f.property -eq 'path' -and $f.subject -ne 'SYSVOL') { $list.Add($f.value) } }");
        L("        $roots = Get-SmaexRoots $list.ToArray()");
        L("        if ($roots.Count -eq 0) { continue }");
        L("        $folderMap[$m] = $roots");
        L(T("        Write-Host \"Fichiers et droits NTFS de $m ($($roots -join ', '))...\" -ForegroundColor Cyan",
            "        Write-Host \"Files and NTFS permissions of $m ($($roots -join ', '))...\" -ForegroundColor Cyan"));
        L("        try {");
        L($"            foreach ($f in (Get-SmaexFacts -Area file -Machine $m -Folders $roots -MaxItems ${maxItems} -Warnings $warnings)) {{ $facts.Add($f) }}");
        L("            if (-not $areas.Contains('file')) { $areas.Add('file'); $areas.Add('ntfs') }");
        L("        }");
        L("        catch { $warnings.Add('unreachable|' + $m + '|' + $_.Exception.Message); Write-Warning (\"$m : \" + $_.Exception.Message) }");
        L("    }");
        L("}");
        L();
        L($"if (-not ${output}) {{ ${output} = '{{0}}-{{1}}.smae-x.json' -f $here, (Get-Date -Format 'yyyyMMdd-HHmm') }}");
        L($"$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(${output})");
        L("$snapshot = [ordered]@{");
        L("    format = 'smae-x-snapshot'; version = 1");
        L("    collectedAt = (Get-Date -Format 'yyyy-MM-dd HH:mm'); collectedOn = $here");
        L("    domain = $domainName; netbios = $netbios");
        L("    areas = $areas.ToArray(); folders = $folderMap; warnings = $warnings.ToArray(); facts = $facts.ToArray()");
        L("}");
        L("[System.IO.File]::WriteAllText($path, ($snapshot | ConvertTo-Json -Depth 6 -Compress), (New-Object System.Text.UTF8Encoding($false)))");
        L(T("Write-Host (\"Instantané écrit : {0} ({1} faits)\" -f $path, $facts.Count) -ForegroundColor Green",
            "Write-Host (\"Snapshot written: {0} ({1} facts)\" -f $path, $facts.Count) -ForegroundColor Green"));
        L("foreach ($w in $warnings) { Write-Warning $w }");
        return s.ToString();
    }

    // ─── Les tests Pester d'une évaluation ───────────────────────────────

    public static string Tests(EvaluationProject project, DateTime now)
    {
        var french = project.French;
        string T(string fr, string en) => french ? fr : en;
        var s = new StringBuilder();
        void L(string line = "") => s.Append(line).Append('\n');
        L("#Requires -Version 5.1");
        L("#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }");
        L("<#");
        L(".SYNOPSIS");
        L(T($"    Évaluation SMAE-X « {project.Title} » : un test Pester par vérification.",
            $"    SMAE-X evaluation “{project.Title}”: one Pester test per check."));
        L();
        L(".DESCRIPTION");
        L(T($"    Écrit par SMAE-X {Version} le {now:yyyy-MM-dd}. RÉSERVÉ À L'ENSEIGNANT : les tests décrivent l'état attendu.",
            $"    Written by SMAE-X {Version} on {now:yyyy-MM-dd}. FOR THE TEACHER ONLY: the tests describe the expected state."));
        L(T($"    Lancez {RunnerFileName(true)} sur la VM de l'apprenant (sur le contrôleur de domaine, en administrateur du domaine) :",
            $"    Run {RunnerFileName(false)} on the learner's VM (on the domain controller, as a domain administrator):"));
        L(T("    il lance Pester et compte les points. Les autres machines sont relevées à distance (WinRM).",
            "    it runs Pester and adds up the points. The other computers are read remotely (WinRM)."));
        L("#>");
        L();
        L("BeforeAll {");
        s.Append(Library);
        L();
        L(T("    # Les dossiers relevés par machine, comme dans l'instantané final", "    # The folders read on each computer, as in the final snapshot"));
        L("    $script:SmaexFolders = @{");
        foreach (var (machine, list) in project.Final.Folders.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
            L($"        {Q(machine)} = @({string.Join(", ", list.Select(Q))})");
        L("    }");
        L("    $script:SmaexCache = @{}");
        L(T("    # La valeur d'une propriété relevée sur cette VM ($null si elle n'existe pas) ; chaque domaine n'est relevé qu'une fois",
            "    # The value of a property read on this VM ($null when it does not exist); each area is read once"));
        L("    function Get-SmaexFact([string]$Area, [string]$Machine, [string]$Subject, [string]$Property) {");
        L("        $scan = if ($Area -eq 'ntfs') { 'file' } else { $Area }");
        L("        $key = $scan + '|' + $Machine");
        L("        if (-not $script:SmaexCache.ContainsKey($key)) {");
        L("            try {");
        L("                $index = @{}");
        L("                $folders = @($script:SmaexFolders[$Machine])");
        L("                foreach ($f in (Get-SmaexFacts -Area $scan -Machine $Machine -Folders $folders)) {");
        L("                    $k = $f.area + '|' + $f.subject");
        L("                    if (-not $index.ContainsKey($k)) { $index[$k] = @{} }");
        L("                    $index[$k][$f.property] = $f.value");
        L("                }");
        L("                $script:SmaexCache[$key] = $index");
        L("            }");
        L("            catch { $script:SmaexCache[$key] = $_.Exception }");
        L("        }");
        L("        $cached = $script:SmaexCache[$key]");
        L("        if ($cached -is [System.Exception]) { throw $cached }");
        L("        $props = $cached[$Area + '|' + $Subject]");
        L("        if ($null -eq $props) { return $null }");
        L("        return $props[$Property]");
        L("    }");
        L("}");

        var n = 0;
        foreach (var group in project.Checks.GroupBy(c => c.Area).OrderBy(g => Areas.Order(g.Key)))
        {
            L();
            L($"Describe {Q(FactText.AreaName(group.Key, french))} -Tag {Q("area:" + group.Key)} {{");
            foreach (var check in group)
            {
                n++;
                var title = FactText.Check(check.Area, check.Machine, check.Subject, check.Property, check.Expected, french);
                var points = check.Points.ToString("0.##", CultureInfo.InvariantCulture);
                var label = $"{title} ({points} pt{(check.Points > 1 ? "s" : "")})";
                // Pester ne recopie pas sur un test les étiquettes de son bloc : le lanceur lit la zone sur chaque test
                L($"    It {Q(TestName(label))} -Tag {Q("area:" + check.Area)}, {Q("check:c" + n)}, {Q("points:" + points)} {{");
                var read = $"Get-SmaexFact {Q(check.Area)} {Q(check.Machine)} {Q(check.Subject)} {Q(check.Property)}";
                L(check.Expected is null
                    ? $"        {read} | Should -BeNullOrEmpty"
                    : $"        {read} | Should -Be {Q(check.Expected)}");
                L("    }");
            }
            L("}");
        }
        return s.ToString();
    }

    // ─── Le lanceur ──────────────────────────────────────────────────────

    public static string Runner(EvaluationProject project)
    {
        var french = project.French;
        string T(string fr, string en) => french ? fr : en;
        var s = new StringBuilder();
        void L(string line = "") => s.Append(line).Append('\n');
        var install = InstallSwitch(french);
        var runner = RunnerFileName(french);
        var scale = T("Sur", "Scale");
        var report = T("Rapport", "Report");
        var learner = T("Apprenant", "Learner");
        var state = T("État", "State");
        var earned = T("Obtenu", "Earned");
        L("#Requires -Version 5.1");
        L("<#");
        L(".SYNOPSIS");
        L(T($"    Évalue la VM de l'apprenant : « {project.Title} ». Lance les tests Pester et compte les points.",
            $"    Evaluates the learner's VM: “{project.Title}”. Runs the Pester tests and adds up the points."));
        L(".DESCRIPTION");
        L(T("    À lancer sur le contrôleur de domaine de la VM, en administrateur du domaine, à la fin de l'évaluation.",
            "    Run it on the VM's domain controller, as a domain administrator, at the end of the evaluation."));
        L($".PARAMETER {scale}");
        L(T("    Barème de la note (20 par défaut).", "    Grade scale (20 by default)."));
        L($".PARAMETER {report}");
        L(T("    Fichier CSV où écrire une ligne par vérification.", "    CSV file to write one line per check to."));
        L($".PARAMETER {learner}");
        L(T("    Le nom de l'apprenant, écrit dans le résultat et le rapport.", "    The learner's name, written in the result and the report."));
        L($".PARAMETER {install}");
        L(T("    Installe Pester 5 depuis PowerShell Gallery s'il manque (accès à Internet et droits d'administrateur).",
            "    Installs Pester 5 from the PowerShell Gallery when it is missing (Internet access and administrator rights)."));
        L(T("    Windows n'est livré qu'avec Pester 3.4, trop ancien.", "    Windows only ships Pester 3.4, which is too old."));
        L("#>");
        L("param(");
        L($"    [double]${scale} = 20,");
        L($"    [string]${report},");
        L($"    [string]${learner},");
        L($"    [switch]${install}");
        L(")");
        L("$ErrorActionPreference = 'Stop'");
        L("if (-not (Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 })) {");
        L("    $old = (Get-Module -ListAvailable Pester | Sort-Object Version -Descending | Select-Object -First 1).Version");
        L($"    if (-not ${install}) {{");
        L(T("        $found = if ($old) { \"Pester $old, celui livré avec Windows\" } else { 'aucun Pester' }",
            "        $found = if ($old) { \"Pester $old, the one Windows ships\" } else { 'no Pester' }"));
        L(T("        Write-Host \"Pester 5 est nécessaire ; cette machine n'a que $found.\" -ForegroundColor Yellow",
            "        Write-Host \"Pester 5 is required; this machine only has $found.\" -ForegroundColor Yellow"));
        L(T($"        Write-Host 'Avec un accès à Internet, relancez en administrateur : .\\{runner} -{install}'",
            $"        Write-Host 'With Internet access, run it again as an administrator: .\\{runner} -{install}'"));
        L(T("        Write-Host 'Sans Internet : sur un poste connecté, Save-Module Pester -Path C:\\Temp, puis copiez le dossier C:\\Temp\\Pester dans C:\\Program Files\\WindowsPowerShell\\Modules de cette machine.'",
            "        Write-Host 'Without Internet: on a connected computer, Save-Module Pester -Path C:\\Temp, then copy the folder C:\\Temp\\Pester into C:\\Program Files\\WindowsPowerShell\\Modules on this machine.'"));
        L("        exit 1");
        L("    }");
        L(T("    Write-Host 'Installation de Pester 5 depuis PowerShell Gallery...' -ForegroundColor Cyan",
            "    Write-Host 'Installing Pester 5 from the PowerShell Gallery...' -ForegroundColor Cyan"));
        L("    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12");
        L("    if (-not (Get-PackageProvider -ListAvailable | Where-Object { $_.Name -eq 'NuGet' -and $_.Version -ge [version]'2.8.5.201' })) {");
        L("        Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null");
        L("    }");
        L(T("    # -SkipPublisherCheck : Pester 5 n'est pas signé par le même éditeur que le Pester 3.4 de Windows",
            "    # -SkipPublisherCheck: Pester 5 is not signed by the same publisher as Windows' Pester 3.4"));
        L("    Install-Module Pester -MinimumVersion 5.0.0 -Force -SkipPublisherCheck");
        L("}");
        L("Remove-Module Pester -ErrorAction SilentlyContinue");
        L("Import-Module Pester -MinimumVersion 5.0.0");
        L("$configuration = New-PesterConfiguration");
        L($"$configuration.Run.Path = Join-Path $PSScriptRoot {Q(TestsFileName(french))}");
        L("$configuration.Run.PassThru = $true");
        L("$configuration.Output.Verbosity = 'Detailed'");
        L("$result = Invoke-Pester -Configuration $configuration");
        L();
        L("$areas = @{");
        foreach (var area in Areas.All) L($"    {Q(area)} = {Q(FactText.AreaName(area, french))}");
        L("}");
        L("function Get-Tag($Test, [string]$Name) { ($Test.Tag | Where-Object { $_ -like \"$($Name):*\" } | Select-Object -First 1) -replace \"^$($Name):\", '' }");
        L("$rows = foreach ($t in $result.Tests) {");
        L("    $points = [double](Get-Tag $t 'points')");
        L("    [pscustomobject]@{");
        L($"        {learner} = ${learner}");
        L($"        Zone = $areas[(Get-Tag $t 'area')]");
        L($"        {T("Vérification", "Check")} = $t.ExpandedName");
        L("        Points = $points");
        L($"        {earned} = $(if ($t.Result -eq 'Passed') {{ $points }} else {{ 0 }})");
        L($"        {state} = $t.Result");
        L("    }");
        L("}");
        L("$rows | Format-Table Zone, " + T("Vérification", "Check") + $", Points, {earned}, {state} -AutoSize");
        L($"$max = ($rows | Measure-Object -Property Points -Sum).Sum");
        L($"$got = ($rows | Measure-Object -Property {earned} -Sum).Sum");
        L("if (-not $max) { $max = 0 }; if (-not $got) { $got = 0 }");
        L($"$grade = if ($max -gt 0) {{ [math]::Round($got / $max * ${scale}, 2) }} else {{ 0 }}");
        L($"$who = if (${learner}) {{ ${learner} + ' : ' }} else {{ '' }}");
        L(T($"Write-Host (\"{{0}}Points : {{1}} / {{2}}   Note : {{3}} / {{4}}\" -f $who, $got, $max, $grade, ${scale}) -ForegroundColor Cyan",
            $"Write-Host (\"{{0}}Points: {{1}} / {{2}}   Grade: {{3}} / {{4}}\" -f $who, $got, $max, $grade, ${scale}) -ForegroundColor Cyan"));
        L($"if (${report}) {{ $rows | Export-Csv -Path ${report} -NoTypeInformation -Encoding UTF8 -Delimiter ';' }}");
        return s.ToString();
    }
}
