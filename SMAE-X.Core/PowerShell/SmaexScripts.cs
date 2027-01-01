using System.Globalization;
using System.Reflection;
using System.Text;
using SMADX.Services;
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
    private static readonly Lazy<string> LibraryText = new(() => Resource("SmaexFacts.ps1"));

    /// <summary>Un script embarqué, en fins de ligne Unix.</summary>
    internal static string Resource(string name)
    {
        using var stream = typeof(SmaexScripts).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " missing");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd() + "\n";
    }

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

    /// <inheritdoc cref="ScriptText.TestName"/>
    internal static string TestName(string text) => ScriptText.TestName(text);

    public static string Version =>
        typeof(SmaexScripts).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    // ─── Le script de collecte ───────────────────────────────────────────

    /// <summary>
    /// Le script de collecte. Avec une évaluation, il reprend les dossiers, les machines et la limite de son état final :
    /// relevé sur la VM d'un apprenant, il regarde aux mêmes endroits que celui de l'enseignant.
    /// </summary>
    public static string Collector(bool french, EvaluationProject? project = null)
    {
        var final = project?.Final;
        var presetFolders = final?.Folders.Values.SelectMany(f => f).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var presetComputers = final is null ? [] : SnapshotNames.Machines(final)
            .Where(m => !string.Equals(m, final.CollectedOn, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        string List(List<string> values) => $"@({string.Join(", ", values.Select(Q))})";
        string T(string fr, string en) => french ? fr : en;
        var output = T("Sortie", "Output");
        var folders = T("Dossiers", "Folders");
        var computers = T("Ordinateurs", "Computers");
        var noAd = T("SansAd", "NoAd");
        var noGpo = T("SansGpo", "NoGpo");
        var noShares = T("SansPartages", "NoShares");
        var noFiles = T("SansFichiers", "NoFiles");
        var maxItems = T("MaxElements", "MaxItems");
        var learner = T("Apprenant", "Learner");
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
        if (presetFolders.Count + presetComputers.Count == 0)
            L(T("    Ce script ne contient aucune solution.", "    This script contains no answer."));
        else
        {
            L(T("    Préparé pour une évaluation : il relève les mêmes dossiers et les mêmes machines que l'enseignant.",
                "    Prepared for an evaluation: it reads the same folders and computers as the teacher did."));
            L(T("    Il ne contient pas les réponses, mais nomme ces dossiers : donnez-le à la fin de l'épreuve, pas au début.",
                "    It does not contain the answers, but it names those folders: hand it out at the end of the exam, not at the start."));
        }
        L();
        L($".PARAMETER {learner}");
        L(T("    Le nom de l'apprenant dont la VM est relevée : il sert à la correction de la classe et au nom du fichier.",
            "    The name of the learner whose VM is read: used to grade the class and to name the file."));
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
        L($"    [string[]]${folders} = {List(presetFolders)},");
        L($"    [string[]]${computers} = {List(presetComputers)},");
        L($"    [string]${learner},");
        L($"    [switch]${noAd},");
        L($"    [switch]${noGpo},");
        L($"    [switch]${noShares},");
        L($"    [switch]${noFiles},");
        L($"    [int]${maxItems} = {final?.MaxItems ?? 5000}");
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
        L($"$name = if (${learner}) {{ (${learner} -replace '[\\\\/:*?\"<>|]', '-').Trim() }} else {{ $here }}");
        L($"if (-not ${output}) {{ ${output} = '{{0}}-{{1}}.smae-x.json' -f $name, (Get-Date -Format 'yyyyMMdd-HHmm') }}");
        L($"$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(${output})");
        L("$snapshot = [ordered]@{");
        L("    format = 'smae-x-snapshot'; version = 1");
        L("    collectedAt = (Get-Date -Format 'yyyy-MM-dd HH:mm'); collectedOn = $here");
        L("    domain = $domainName; netbios = $netbios");
        L($"    learner = $(if (${learner}) {{ ${learner} }} else {{ $null }}); maxItems = ${maxItems}");
        L("    areas = $areas.ToArray(); folders = $folderMap; warnings = $warnings.ToArray(); facts = $facts.ToArray()");
        L("}");
        L("$bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes(($snapshot | ConvertTo-Json -Depth 6 -Compress))");
        L("[System.IO.File]::WriteAllBytes($path, $bytes)");
        L("$sha = [System.Security.Cryptography.SHA256]::Create()");
        L("$hex = [System.BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', ''); $sha.Dispose()");
        L(T("Write-Host (\"Instantané écrit : {0} ({1} faits)\" -f $path, $facts.Count) -ForegroundColor Green",
            "Write-Host (\"Snapshot written: {0} ({1} facts)\" -f $path, $facts.Count) -ForegroundColor Green"));
        L(T("# À noter pendant une épreuve : SMAE-X montre la même empreinte si le fichier n'a pas changé depuis",
            "# Write it down during an exam: SMAE-X shows the same fingerprint when the file has not changed since"));
        L(T("Write-Host (\"Empreinte : {0}-{1}-{2}\" -f $hex.Substring(0, 4), $hex.Substring(4, 4), $hex.Substring(8, 4)) -ForegroundColor Green",
            "Write-Host (\"Fingerprint: {0}-{1}-{2}\" -f $hex.Substring(0, 4), $hex.Substring(4, 4), $hex.Substring(8, 4)) -ForegroundColor Green"));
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
        L(T($"    Évaluation SMAE-X « {ScriptText.Comment(project.Title)} » : un test Pester par vérification.",
            $"    SMAE-X evaluation “{ScriptText.Comment(project.Title)}”: one Pester test per check."));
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
        L("    $script:SmaexCache = @{}; $script:SmaexWarnings = @{}");
        L($"    $script:SmaexMaxItems = {project.Final.MaxItems ?? 5000}");
        L(T("    # Un domaine créé sous un autre nom que celui de l'enseignant : ses noms sont lus comme ceux de l'évaluation",
            "    # A domain created under another name than the teacher's: its names are read as those of the evaluation"));
        L($"    $script:SmaexNames = @(); $expectedDomain = {Q(project.Final.Domain)}; $expectedNetbios = {Q(project.Final.NetBios)}");
        L("    try {");
        L("        $vm = Get-ADDomain -ErrorAction Stop");
        L("        if ($expectedDomain -and $vm.DNSRoot -ne $expectedDomain) {");
        L("            $script:SmaexNames += , @(([regex]::Escape($vm.DistinguishedName) + '(?![\\w-])'), ('DC=' + $expectedDomain.Replace('.', ',DC=')))");
        L("            $script:SmaexNames += , @(('(?<![\\w-])' + [regex]::Escape($vm.DNSRoot) + '(?![\\w-])'), $expectedDomain)");
        L("        }");
        L("        if ($expectedNetbios -and $vm.NetBIOSName -ne $expectedNetbios) {");
        L("            $script:SmaexNames += , @(('(?<![\\w.\\-\\\\])' + [regex]::Escape($vm.NetBIOSName) + '(?=\\\\)'), $expectedNetbios)");
        L("        }");
        L("    }");
        L("    catch { $script:SmaexNames = @() }");
        if (SnapshotNames.Machines(project.Final) is { Count: 1 } only && project.Final.CollectedOn is { } collectedOn && only.Contains(collectedOn))
        {
            L(T("    # Une seule machine en jeu : celle où ce script se lance tient sa place, même sous un autre nom",
                "    # Only one computer involved: the one running this script takes its place, even under another name"));
            L($"    $script:SmaexRenamed = @{{ {Q(only.First())} = $env:COMPUTERNAME }}");
        }
        else L("    $script:SmaexRenamed = @{}");
        L("    function ConvertTo-SmaexName([string]$Text) {");
        L("        foreach ($r in $script:SmaexNames) { $Text = $Text -ireplace $r[0], $r[1] }");
        L("        return $Text");
        L("    }");
        L(T("    # La valeur d'une propriété relevée sur cette VM ($null si elle n'existe pas) ; chaque domaine n'est relevé qu'une fois",
            "    # The value of a property read on this VM ($null when it does not exist); each area is read once"));
        L("    function Get-SmaexFact([string]$Area, [string]$Machine, [string]$Subject, [string]$Property) {");
        L("        $scan = if ($Area -eq 'ntfs') { 'file' } else { $Area }");
        L("        $key = $scan + '|' + $Machine");
        L("        if (-not $script:SmaexCache.ContainsKey($key)) {");
        L("            try {");
        L("                $index = @{}");
        L("                $folders = @($script:SmaexFolders[$Machine])");
        L("                $computer = if ($script:SmaexRenamed.ContainsKey($Machine)) { $script:SmaexRenamed[$Machine] } else { $Machine }");
        L("                $warnings = New-Object System.Collections.Generic.List[string]");
        L("                foreach ($f in (Get-SmaexFacts -Area $scan -Machine $computer -Folders $folders -MaxItems $script:SmaexMaxItems -Warnings $warnings)) {");
        L("                    $k = $f.area + '|' + $(if ($f.area -eq 'ad') { ConvertTo-SmaexName $f.subject } else { $f.subject })");
        L("                    if (-not $index.ContainsKey($k)) { $index[$k] = @{} }");
        L("                    $index[$k][(ConvertTo-SmaexName $f.property)] = ConvertTo-SmaexName $f.value");
        L("                }");
        L("                $script:SmaexWarnings[$key] = $warnings");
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
        L(T("    # Absent du relevé n'est pas absent de la VM : la raison pour laquelle la propriété n'a peut-être pas été lue, ou $null",
            "    # Missing from the reading is not missing from the VM: why the property may not have been read, or $null"));
        L("    function Get-SmaexUnread([string]$Area, [string]$Machine, [string]$Subject, [string]$Property) {");
        L("        $key = $(if ($Area -eq 'ntfs') { 'file' } else { $Area }) + '|' + $Machine");
        L("        $seen = $script:SmaexCache[$key] -is [hashtable] -and $script:SmaexCache[$key].ContainsKey($Area + '|' + $Subject)");
        L("        $inside = { param($folder) $Subject -eq $folder -or $Subject.StartsWith($folder.TrimEnd('\\') + '\\', [System.StringComparison]::OrdinalIgnoreCase) }");
        L("        foreach ($w in @($script:SmaexWarnings[$key])) {");
        L("            if (-not $w) { continue }");
        L("            $p = $w.Split('|')");
        L("            $hit = switch ($p[0]) {");
        L("                'sites' { $Area -eq 'ad' -and $Subject -match '^(site|subnet|sitelink):' }");
        L("                'gpo' { $Area -eq 'gpo' -and $seen -and $p[1] -eq $Subject -and $Property -match '^(apply|setting):' }");
        L("                'acl' { $Area -eq 'ntfs' -and $seen -and $p[2] -eq $Subject }");
        L("                'hash' { $Area -eq 'file' -and $Property -eq 'sha256' -and $p[2] -eq $Subject }");
        L("                'list' { $Area -in 'file', 'ntfs' -and -not $seen -and (& $inside $p[2]) }");
        L("                'truncated' { $Area -in 'file', 'ntfs' -and -not $seen -and (& $inside $p[2]) }");
        L("                default { $false }");
        L("            }");
        L("            if ($hit) { return $w }");
        L("        }");
        L("        return $null");
        L("    }");
        L(T("    # La valeur à vérifier ; ce qui n'a pas pu être lu rend le test « Inconclusive » : ni juste, ni faux, à trancher",
            "    # The value to check; what could not be read makes the test “Inconclusive”: neither right nor wrong, for the teacher to settle"));
        L("    function Read-SmaexCheck([string]$Area, [string]$Machine, [string]$Subject, [string]$Property) {");
        L("        $value = $null; $reason = $null");
        L("        try { $value = Get-SmaexFact $Area $Machine $Subject $Property }");
        L("        catch { $reason = $_.Exception.Message }");
        L("        if ($null -eq $value -and -not $reason) { $reason = Get-SmaexUnread $Area $Machine $Subject $Property }");
        L("        if ($reason) { Set-ItResult -Inconclusive -Because $reason }");
        L("        return $value");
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
                L($"    It {Q(TestName(label))} -Tag {Q("area:" + check.Area)}, {Q("check:c" + n)}, {Q("points:" + points)}{(project.QuestionOf(check) is { } q ? ", " + Q("question:" + q.Id) : "")} {{");
                var read = $"Read-SmaexCheck {Q(check.Area)} {Q(check.Machine)} {Q(check.Subject)} {Q(check.Property)}";
                L(check.Expected is null
                    ? $"        {read} | Should -BeNullOrEmpty"
                    : $"        {read} | Should -Be {Q(check.Expected)}");
                L("    }");
            }
            L("}");
        }
        return s.ToString();
    }

    /// <summary>L'état d'un test dans la langue du rapport : les valeurs de Pester, sauf « non lu ».</summary>
    private static string UnreadName(bool french) => french ? "Non lu" : "Not read";

    // ─── Le lanceur ──────────────────────────────────────────────────────

    public static string Runner(EvaluationProject project) =>
        Runner(project.French, project.Title, project.UsedQuestions, Areas.All.Select(a => (a, FactText.AreaName(a, project.French))));

    /// <summary>Le lanceur : les tests portent leurs points, leur zone et leur question en étiquettes.</summary>
    internal static string Runner(bool french, string title, IEnumerable<EvalQuestion> questions, IEnumerable<(string Id, string Name)> areas)
    {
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
        L(T($"    Évalue la VM de l'apprenant : « {ScriptText.Comment(title)} ». Lance les tests Pester et compte les points.",
            $"    Evaluates the learner's VM: “{ScriptText.Comment(title)}”. Runs the Pester tests and adds up the points."));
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
        foreach (var (id, name) in areas) L($"    {Q(id)} = {Q(name)}");
        L("}");
        L(T("# Le barème : les points d'une question se partagent entre ses vérifications, ou se gagnent en tout ou rien",
            "# The marking scheme: a question's points are shared between its checks, or earned all or nothing"));
        L("$questions = [ordered]@{");
        foreach (var q in questions)
            L($"    {Q(q.Id)} = @{{ Title = {Q(q.Title)}; Points = {q.Points.ToString("0.##", CultureInfo.InvariantCulture)}; AllOrNothing = ${(q.AllOrNothing ? "true" : "false")} }}");
        L("}");
        L("function Get-Tag($Test, [string]$Name) { ($Test.Tag | Where-Object { $_ -like \"$($Name):*\" } | Select-Object -First 1) -replace \"^$($Name):\", '' }");
        L("$rows = foreach ($t in $result.Tests) {");
        L("    $points = [double](Get-Tag $t 'points')");
        L("    $id = \"$(Get-Tag $t 'question')\"");
        L("    [pscustomobject]@{");
        L($"        {learner} = ${learner}");
        L($"        Zone = $areas[(Get-Tag $t 'area')]");
        L("        Id = $id");
        L("        Question = $(if ($questions.Contains($id)) { $questions[$id].Title } else { '' })");
        L($"        {T("Vérification", "Check")} = $t.ExpandedName");
        L("        Points = $points");
        L($"        {earned} = $(if ($t.Result -eq 'Passed') {{ $points }} else {{ 0 }})");
        L($"        {state} = $(if ($t.Result -eq 'Inconclusive' -or $t.Result -eq 'Skipped') {{ {Q(UnreadName(french))} }} else {{ $t.Result }})");
        L("    }");
        L("}");
        L("$rows | Format-Table Zone, " + T("Vérification", "Check") + $", Points, {earned}, {state} -AutoSize");
        L("$max = 0.0; $got = 0.0");
        L("$marks = @(foreach ($id in $questions.Keys) {");
        L("    $q = $questions[$id]");
        L("    $mine = @($rows | Where-Object { $_.Id -eq $id })");
        L("    if ($mine.Count -eq 0) { continue }");
        L("    $weight = ($mine | Measure-Object -Property Points -Sum).Sum");
        L("    $right = @($mine | Where-Object { $_." + state + " -eq 'Passed' })");
        L($"    $share = if ($weight -gt 0) {{ [double](($right | Measure-Object -Property Points -Sum).Sum) / $weight }} else {{ $right.Count / $mine.Count }}");
        L("    if ($q.AllOrNothing -and $share -lt 1 - 1e-9) { $share = 0 }");
        L("    $max += $q.Points; $got += $q.Points * $share");
        L($"    [pscustomobject]@{{ Question = $q.Title; {earned} = [math]::Round($q.Points * $share, 2); Points = $q.Points }}");
        L("})");
        L("foreach ($r in @($rows | Where-Object { -not $_.Id })) { $max += $r.Points; $got += $r." + earned + " }");
        L("if ($marks.Count -gt 0) { $marks | Format-Table -AutoSize }");
        L($"$grade = if ($max -gt 0) {{ [math]::Round($got / $max * ${scale}, 2) }} else {{ 0 }}");
        L("$got = [math]::Round($got, 2)");
        L($"$who = if (${learner}) {{ ${learner} + ' : ' }} else {{ '' }}");
        L(T($"Write-Host (\"{{0}}Points : {{1}} / {{2}}   Note : {{3}} / {{4}}\" -f $who, $got, $max, $grade, ${scale}) -ForegroundColor Cyan",
            $"Write-Host (\"{{0}}Points: {{1}} / {{2}}   Grade: {{3}} / {{4}}\" -f $who, $got, $max, $grade, ${scale}) -ForegroundColor Cyan"));
        L($"$unread = @($rows | Where-Object {{ $_.{state} -eq {Q(UnreadName(french))} }}).Count");
        L(T("if ($unread) { Write-Host (\"{0} vérification(s) non lue(s) : sans point, à trancher vous-même (voir les messages ci-dessus).\" -f $unread) -ForegroundColor Yellow }",
            "if ($unread) { Write-Host (\"{0} check(s) not read: no points given, for you to settle (see the messages above).\" -f $unread) -ForegroundColor Yellow }"));
        L($"if (${report}) {{ $rows | Select-Object -Property * -ExcludeProperty Id | Export-Csv -Path ${report} -NoTypeInformation -Encoding UTF8 -Delimiter ';' }}");
        return s.ToString();
    }
}
