using System.Diagnostics;
using System.Text;
using SMAEX.Evaluation;
using SMAEX.PowerShell;
using SMAEX.Snapshots;

namespace SMAEX.Tests;

/// <summary>Lance un moteur PowerShell ; un moteur absent fait échouer le test au lieu de le laisser passer sans rien vérifier.</summary>
internal static class Shell
{
    /// <summary>PowerShell 7 partout, et Windows PowerShell 5.1 (celui des contrôleurs de domaine) sous Windows.</summary>
    public static TheoryData<string> Engines()
    {
        var shells = new TheoryData<string> { "pwsh" };
        if (OperatingSystem.IsWindows()) shells.Add("powershell");
        return shells;
    }

    public static Task<(int Code, string Out, string Err)> RunAsync(string shell, params string[] args) => RunAsync(shell, null, args);

    /// <summary>
    /// Le dossier de modules qui contient le vrai Pester (5 ou plus). Absent, le test échoue : la 0.24.0 est sortie avec
    /// un lanceur qui ne donnait aucune note, parce que rien ne l'avait exécuté avec le vrai Pester.
    /// </summary>
    public static async Task<string> PesterModulesAsync()
    {
        var (_, output, _) = await RunAsync("pwsh", "-Command",
            "(Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 } | Sort-Object Version -Descending | Select-Object -First 1).ModuleBase");
        var folder = output.Trim();
        Assert.True(folder.Length > 0, "Pester 5 est introuvable : Install-Module Pester -MinimumVersion 5.0 -Scope CurrentUser (dans PowerShell 7).");
        return Path.GetFullPath(Path.Combine(folder, "..", ".."));
    }

    public static async Task<(int Code, string Out, string Err)> RunAsync(string shell, string? modules, string[] args)
    {
        var psi = new ProcessStartInfo(shell, ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", .. args])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Windows PowerShell lancé par un programme de PowerShell 7 (dotnet test en CI, un outil de l'enseignant) hérite
        // de ses dossiers de modules et n'y trouve plus Get-FileHash ni Get-Acl : les scripts doivent s'en passer
        var pwsh7Modules = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "Modules");
        if (shell == "powershell" && Directory.Exists(pwsh7Modules))
            psi.Environment["PSModulePath"] = pwsh7Modules + Path.PathSeparator + Environment.GetEnvironmentVariable("PSModulePath");
        if (modules is not null)
            psi.Environment["PSModulePath"] = modules + Path.PathSeparator
                + (psi.Environment.TryGetValue("PSModulePath", out var current) ? current : null);
        Process process;
        try
        {
            process = Process.Start(psi)!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Fail($"« {shell} » est introuvable : il doit être installé et dans le PATH pour valider les scripts de SMAE-X.");
            throw;
        }
        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, await stdout, await stderr);
        }
    }

    public static string Temp(string name)
    {
        var dir = Path.Combine(Path.GetTempPath(), "smaex-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    public static void Write(string path, string text) =>
        File.WriteAllText(path, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    /// <summary>Le script qui dit si des fichiers PowerShell se lisent sans erreur de syntaxe.</summary>
    public const string ParseScript = """
        param([string[]]$Paths)
        foreach ($p in $Paths) {
            $tokens = $null; $errors = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($p, [ref]$tokens, [ref]$errors)
            foreach ($e in $errors) { "{0}:{1} {2}" -f (Split-Path $p -Leaf), $e.Extent.StartLineNumber, $e.Message }
        }
        'parsed'
        """;

    /// <summary>
    /// Un Pester minimal pour exécuter les tests générés là où Pester 5 n'est pas installé : BeforeAll s'exécute dans la
    /// portée du script, Describe et It appellent leur bloc, Should connaît -Be et -BeNullOrEmpty comme Pester.
    /// </summary>
    public const string MiniPester = """
        param([string]$Tests)
        $code = [System.IO.File]::ReadAllText($Tests)
        $code = $code -replace '(?m)^#Requires.*$', ''
        $code = $code -replace '(?m)^BeforeAll \{', '. {'
        $global:SmaexResults = New-Object System.Collections.Generic.List[string]
        function Describe { param([string]$Name, [string[]]$Tag, [scriptblock]$Fixture) & $Fixture }
        function It {
            param([string]$Name, [string[]]$Tag, [scriptblock]$Test)
            try { & $Test; $global:SmaexResults.Add("PASS|$Name") }
            catch { $global:SmaexResults.Add("FAIL|$Name|$($_.Exception.Message)") }
        }
        function Set-ItResult { param([switch]$Inconclusive, [string]$Because) throw "inconclusive: $Because" }
        function Should {
            param([Parameter(ValueFromPipeline = $true)]$ActualValue, $Be, [switch]$BeNullOrEmpty)
            begin { $items = New-Object System.Collections.Generic.List[object] }
            process { $items.Add($ActualValue) }
            end {
                $actual = if ($items.Count -eq 1) { $items[0] } elseif ($items.Count -eq 0) { $null } else { $items.ToArray() }
                if ($BeNullOrEmpty) { if ($null -ne $actual -and "$actual" -ne '') { throw "expected nothing, got '$actual'" } }
                elseif (-not ($actual -eq $Be)) { throw "expected '$Be', got '$actual'" }
            }
        }
        . ([scriptblock]::Create($code))
        $global:SmaexResults
        """;
}

public class PowerShellTests
{
    [Theory]
    [MemberData(nameof(Shell.Engines), MemberType = typeof(Shell))]
    public async Task Generated_scripts_parse(string shell)
    {
        var folder = Path.GetDirectoryName(Shell.Temp("x"))!;
        var paths = EvaluationPackage.Write(Sample.Project(french: true), Path.Combine(folder, "fr"), DateTime.Now)
            .Concat(EvaluationPackage.Write(Sample.Project(french: false), Path.Combine(folder, "en"), DateTime.Now))
            .Where(p => p.EndsWith(".ps1")).ToList();
        var parse = Path.Combine(folder, "parse.ps1");
        Shell.Write(parse, Shell.ParseScript);
        var (code, output, error) = await Shell.RunAsync(shell, ["-File", parse, .. paths]);
        Assert.True(code == 0, error);
        Assert.Equal("parsed", output.Trim());
    }

    /// <summary>
    /// Lus par PowerShell sans être exécutés : un titre piégé ne devient jamais une commande, et un nom de variable n'a
    /// qu'une graphie par fonction (PowerShell confond $Domain et $domain).
    /// </summary>
    [Theory]
    [MemberData(nameof(Shell.Engines), MemberType = typeof(Shell))]
    public async Task A_title_never_becomes_a_command_and_no_variable_has_two_spellings(string shell)
    {
        var folder = Path.GetDirectoryName(Shell.Temp("x"))!;
        string[] traps = ["A#>\nInvoke-Piege\n<#", "B#>Invoke-Piege;<#", "C\rInvoke-Piege\r", "D$(Invoke-Piege)", "E\"; Invoke-Piege; \"", "F’; Invoke-Piege; ‘", "G<x); Invoke-Piege; (1>"];
        for (var i = 0; i < traps.Length; i++)
            foreach (var french in new[] { true, false })
            {
                var project = Sample.Project(french);
                project.Title = traps[i];
                project.Questions.Add(new EvalQuestion { Id = "q1", Title = traps[i], Points = 2 });
                project.Checks[0].Question = "q1";
                project.Checks.Add(new EvalCheck { Area = "ad", Subject = "user:" + traps[i], Property = "exists", Expected = "true" });
                Shell.Write(Path.Combine(folder, $"{i}.{french}.collecte.ps1"), SmaexScripts.Collector(french, project));
                Shell.Write(Path.Combine(folder, $"{i}.{french}.tests.ps1"), SmaexScripts.Tests(project, DateTime.Now));
                Shell.Write(Path.Combine(folder, $"{i}.{french}.lanceur.ps1"), SmaexScripts.Runner(project));
            }
        var check = Path.Combine(folder, "verifier.ps1");
        Shell.Write(check, """
            param([string]$Folder)
            $files = @(Get-ChildItem $Folder -Filter '*.ps1' | Where-Object { $_.Name -ne 'verifier.ps1' })
            foreach ($file in $files) {
                $tokens = $null; $errors = $null
                $ast = [System.Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$tokens, [ref]$errors)
                foreach ($e in $errors) { "$($file.Name):$($e.Extent.StartLineNumber) $($e.Message)" }
                foreach ($c in $ast.FindAll({ $args[0] -is [System.Management.Automation.Language.CommandAst] }, $true)) {
                    if ($c.GetCommandName() -eq 'Invoke-Piege') { "$($file.Name):$($c.Extent.StartLineNumber) $($c.Extent.Text)" }
                }
                $seen = @{}
                foreach ($v in $ast.FindAll({ $args[0] -is [System.Management.Automation.Language.VariableExpressionAst] }, $true)) {
                    $scope = $v.Parent
                    while ($scope.Parent -and $scope -isnot [System.Management.Automation.Language.FunctionDefinitionAst]) { $scope = $scope.Parent }
                    $name = $v.VariablePath.UserPath -replace '^(script|global):', ''
                    $key = "$($scope.Extent.StartOffset)|$name"
                    if (-not $seen.ContainsKey($key)) { $seen[$key] = $name }
                    elseif ($seen[$key] -cne $name) { "$($file.Name):$($v.Extent.StartLineNumber) `$$name et `$$($seen[$key])" }
                }
            }
            "$($files.Count) fichiers lus"
            """);
        var (code, output, error) = await Shell.RunAsync(shell, "-File", check, "-Folder", folder);
        Assert.True(code == 0, error);
        Assert.Equal($"{traps.Length * 6} fichiers lus", output.Trim());
    }

    /// <summary>
    /// De bout en bout, sur un dossier de cette machine : le script de collecte relève l'état initial puis l'état final,
    /// SMAE-X compare, les tests générés passent sur l'état final et échouent quand on revient en arrière.
    /// </summary>
    [Theory]
    [MemberData(nameof(Shell.Engines), MemberType = typeof(Shell))]
    public async Task Collect_compare_and_grade_a_folder_tree(string shell)
    {
        if (!OperatingSystem.IsWindows()) return; // fichiers et droits NTFS : Windows seulement
        var work = Path.GetDirectoryName(Shell.Temp("x"))!;
        var root = Path.Combine(work, "Partages");
        Directory.CreateDirectory(Path.Combine(root, "RH"));
        File.WriteAllText(Path.Combine(root, "RH", "note.txt"), "v1");
        File.WriteAllText(Path.Combine(root, "Vieux.txt"), "à supprimer");
        var collector = Path.Combine(work, "Collecter.ps1");
        Shell.Write(collector, SmaexScripts.Collector(true));

        async Task<Snapshot> Collect(string name)
        {
            var output = Path.Combine(work, name);
            var (code, _, error) = await Shell.RunAsync(shell, "-File", collector, "-SansAd", "-SansGpo", "-SansPartages",
                "-Dossiers", root, "-Sortie", output);
            Assert.True(code == 0, error);
            return Snapshot.Load(output);
        }

        var initial = await Collect("initial.smae-x.json");
        var machine = Environment.MachineName.ToUpperInvariant();
        Assert.Equal(["file", "ntfs"], initial.AreasCollected);
        Assert.Equal([root], initial.Folders[machine]);
        Assert.Contains(initial.Facts, f => f is { Area: "file", Property: "sha256" } && f.Subject.EndsWith("note.txt"));

        // Le travail demandé : un dossier Direction réservé aux Utilisateurs (héritage coupé), la note mise à jour, le vieux fichier supprimé
        var direction = Path.Combine(root, "Direction");
        Directory.CreateDirectory(direction);
        Protect(direction);
        File.WriteAllText(Path.Combine(root, "RH", "note.txt"), "v2");
        File.Delete(Path.Combine(root, "Vieux.txt"));
        var final = await Collect("final.smae-x.json");

        var changes = SnapshotDiff.Compare(initial, final);
        Assert.Contains(changes, c => c is { Area: "file", Kind: SubjectChangeKind.Added } && c.Subject == direction);
        Assert.Contains(changes, c => c is { Area: "file", Kind: SubjectChangeKind.Removed } && c.Subject.EndsWith("Vieux.txt"));
        Assert.Contains(changes, c => c is { Area: "file", Kind: SubjectChangeKind.Modified } && c.Subject.EndsWith("note.txt"));
        var ntfs = Assert.Single(changes, c => c is { Area: "ntfs" } && c.Subject == direction);
        Assert.Contains(ntfs.Properties, p => p.Property == "protected");
        // Le nom du groupe Utilisateurs dépend de la langue de Windows : on reconnaît le droit Modification hérité par tout
        Assert.Contains(ntfs.Properties, p => p.Property.StartsWith("ace:") && p.After!.Contains("A;0x1301BF;3"));

        var project = new EvaluationProject { Title = "Test", Initial = initial, Final = final };
        foreach (var c in changes)
            foreach (var p in c.Properties.Where(p => EvalDefaults.IsChecked(c, p)))
                project.Checks.Add(EvalDefaults.CheckFor(c, p));
        // Un barème : les droits au prorata, les fichiers en tout ou rien, le dossier Direction hors question
        project.Questions.Add(new EvalQuestion { Id = "q1", Title = "1. Droits l'équipe", Points = 5 });
        project.Questions.Add(new EvalQuestion { Id = "q2", Title = "2. Fichiers", Points = 3, AllOrNothing = true });
        foreach (var c in project.Checks)
            c.Question = c.Area == "ntfs" ? "q1" : c.Subject.EndsWith(".txt") ? "q2" : null;
        var package = EvaluationPackage.Write(project, Path.Combine(work, "evaluation"), DateTime.Now);
        var tests = package.Single(p => p.EndsWith("Evaluation.Tests.ps1"));
        var runner = Path.Combine(work, "mini-pester.ps1");
        Shell.Write(runner, Shell.MiniPester);

        async Task<string[]> Grade()
        {
            var (code, output, error) = await Shell.RunAsync(shell, "-File", runner, tests);
            Assert.True(code == 0, error);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        // Le lanceur remis à l'enseignant, avec le vrai Pester : le tableau, la note et le rapport CSV
        var launcher = package.Single(p => p.EndsWith("Evaluer.ps1"));
        var modules = await Shell.PesterModulesAsync();
        async Task<(string[] Rows, string Out)> Evaluate(string name)
        {
            var report = Path.Combine(work, name);
            var (code, output, error) = await Shell.RunAsync(shell, modules, ["-File", launcher, "-Rapport", report, "-Apprenant", "Camille"]);
            Assert.True(code == 0 && File.Exists(report), output + error);
            return (File.ReadAllLines(report)[1..], output);
        }

        // La correction d'une classe, sur un instantané de la même VM, donne la même note que Pester
        async Task<LearnerResult> SameGrade(string name, string output, params string[] options)
        {
            var path = Path.Combine(work, name);
            var (code, said, error) = await Shell.RunAsync(shell, ["-File", collector, "-SansAd", "-SansGpo", "-SansPartages",
                "-Dossiers", root, "-Sortie", path, "-Apprenant", "Camille", .. options]);
            Assert.True(code == 0, error);
            var result = ClassGrader.Grade(project, path);
            Assert.Null(result.Error);
            Assert.Equal("Camille", result.Learner);
            Assert.Contains(result.Fingerprint, said);
            var note = System.Text.RegularExpressions.Regex.Match(output, @"Points : (\S+) / (\S+)   Note : (\S+) / 20");
            Assert.True(note.Success, output);
            double N(int i) => double.Parse(note.Groups[i].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal((result.Earned, result.Max, result.Grade(20)), (N(1), N(2), N(3)));
            return result;
        }

        var results = await Grade();
        Assert.Equal(project.Checks.Count, results.Length);
        Assert.All(results, r => Assert.StartsWith("PASS|", r));
        var evaluated = await Evaluate("complet.csv");
        Assert.Equal(project.Checks.Count, evaluated.Rows.Length);
        Assert.All(evaluated.Rows, r => Assert.EndsWith("\"Passed\"", r));
        // Chaque ligne nomme sa zone : c'est elle qui manquait
        Assert.All(evaluated.Rows, r => Assert.Matches("^\"Camille\";\"[^\"]+\";", r));
        Assert.Contains("Note : 20 / 20", evaluated.Out);
        await SameGrade("camille-complet.smae-x.json", evaluated.Out);

        // Une copie où le travail n'est pas fait : le dossier Direction manque, le vieux fichier est encore là
        Directory.Delete(direction);
        File.WriteAllText(Path.Combine(root, "Vieux.txt"), "à supprimer");
        results = await Grade();
        Assert.Contains(results, r => r.StartsWith("FAIL|") && r.Contains("Direction"));
        Assert.Contains(results, r => r.StartsWith("FAIL|") && r.Contains("Vieux.txt n'existe plus"));
        Assert.Contains(results, r => r.StartsWith("PASS|") && r.Contains("note.txt"));
        evaluated = await Evaluate("incomplet.csv");
        Assert.Equal(results.Count(r => r.StartsWith("FAIL|")), evaluated.Rows.Count(r => r.EndsWith("\"Failed\"")));
        Assert.Contains("Note : ", evaluated.Out);
        Assert.DoesNotContain("Note : 20 / 20", evaluated.Out);
        var incomplete = await SameGrade("camille-incomplet.smae-x.json", evaluated.Out);
        Assert.Equal(0, incomplete.Unread);
        Assert.Equal(0, incomplete.Questions.Single(q => q.Question?.Id == "q2").Earned);

        // Un relevé tronqué ne dit rien de ce qu'il n'a pas vu : « non lu » des deux côtés, pas « faux » ni « supprimé »
        project.Final.MaxItems = 1;
        package = EvaluationPackage.Write(project, Path.Combine(work, "tronquee"), DateTime.Now);
        launcher = package.Single(p => p.EndsWith("Evaluer.ps1"));
        evaluated = await Evaluate("tronque.csv");
        var truncated = await SameGrade("camille-tronque.smae-x.json", evaluated.Out, "-MaxElements", "1");
        Assert.True(truncated.Unread > 0);
        Assert.Equal(truncated.Unread, evaluated.Rows.Count(r => r.EndsWith("\"Non lu\"")));
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void Protect(string folder)
    {
        var info = new DirectoryInfo(folder);
        var acl = info.GetAccessControl();
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);
        acl.AddAccessRule(new System.Security.AccessControl.FileSystemAccessRule(
            new System.Security.Principal.SecurityIdentifier("S-1-5-32-545"),
            System.Security.AccessControl.FileSystemRights.Modify,
            System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.None,
            System.Security.AccessControl.AccessControlType.Allow));
        info.SetAccessControl(acl);
    }
}
