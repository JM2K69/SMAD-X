using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SMADX.Services.ScriptLabs
{
    /// <summary>
    /// Ce que le corrigé fait sur un domaine : ce qu'il renvoie, ce qu'il change (« + » ajouté, « - » retiré, « ~ » modifié),
    /// son erreur s'il s'arrête, et s'il donne deux fois le même résultat.
    /// </summary>
    public sealed record TrialRun(string Domain, string? Error, IReadOnlyList<string> Output, IReadOnlyList<string> Changes, bool Stable)
    {
        public bool DoesNothing => Error is null && Output.Count == 0 && Changes.Count == 0;
    }

    /// <summary>L'essai du corrigé sur le domaine de l'énoncé et sur le domaine caché ; Failure : rien n'a pu être essayé.</summary>
    public sealed record TrialResult(TrialRun? Statement, TrialRun? Hidden, string? Failure)
    {
        /// <summary>Le corrigé ne fait que renvoyer des valeurs, et les mêmes des deux côtés : une réponse écrite en dur passerait.</summary>
        public bool SameAnswer => Statement is { Error: null } a && Hidden is { Error: null } b && a.Changes.Count == 0 && b.Changes.Count == 0
                                  && a.Output.Count > 0 && a.Output.SequenceEqual(b.Output);

        public bool Passed => Failure is null && !SameAnswer
                              && new[] { Statement, Hidden }.All(r => r is { Error: null, Stable: true, DoesNothing: false });
    }

    /// <summary>
    /// Joue le corrigé dans PowerShell, avec le module d'entraînement, dans un dossier temporaire. Le domaine est simulé, mais
    /// le script s'exécute vraiment : c'est celui de l'enseignant, lancé à sa demande.
    /// </summary>
    public static class ScriptLabTrial
    {
        private const string Script = """
            param([string]$Folder)
            $ErrorActionPreference = 'Stop'
            Set-Location -LiteralPath $Folder
            $result = @{ Failure = $null; Runs = @() }
            try {
                Import-Module (Join-Path $Folder 'SmadxSimulation.psm1')
                foreach ($file in 'statement.json', 'hidden.json') {
                    $run = @{ Error = $null; Output = @(); Added = @(); Removed = @(); Stable = $true }
                    try {
                        $r = Compare-SmadxScript (Join-Path $Folder 'empty.ps1') (Join-Path $Folder 'solution.ps1') (Join-Path $Folder $file)
                        $run.Output = @($r.OutputMissing); $run.Added = @($r.DomainMissing); $run.Removed = @($r.DomainExtra)
                        $run.Stable = [bool](Compare-SmadxScript (Join-Path $Folder 'solution.ps1') (Join-Path $Folder 'solution.ps1') (Join-Path $Folder $file)).Same
                    } catch { $run.Error = $_.Exception.Message }
                    $result.Runs += $run
                }
            } catch { $result.Failure = $_.Exception.Message }
            [System.IO.File]::WriteAllText((Join-Path $Folder 'result.json'), ($result | ConvertTo-Json -Depth 5))
            """;

        private sealed record RawRun(string? Error, string[]? Output, string[]? Added, string[]? Removed, bool Stable);
        private sealed record RawResult(string? Failure, RawRun[]? Runs);

        public static async Task<TrialResult> RunAsync(ScriptLab lab, CancellationToken cancellation = default, TimeSpan? timeout = null)
        {
            var folder = Directory.CreateTempSubdirectory("smadx-script-lab-").FullName;
            try
            {
                await ScriptLabPackage.SaveDomainAsync(lab.Domain, Path.Combine(folder, "statement.json"));
                await ScriptLabPackage.SaveDomainAsync(lab.Hidden, Path.Combine(folder, "hidden.json"));
                ScriptLabPackage.WriteText(Path.Combine(folder, SimulationModule.FileName), SimulationModule.Text);
                ScriptLabPackage.WriteText(Path.Combine(folder, "solution.ps1"), lab.Solution);
                ScriptLabPackage.WriteText(Path.Combine(folder, "empty.ps1"), "");
                ScriptLabPackage.WriteText(Path.Combine(folder, "trial.ps1"), Script);
                var output = await PlayAsync(folder, lab, timeout ?? TimeSpan.FromMinutes(1), cancellation);
                if (output.Failure != null) return new TrialResult(null, null, output.Failure);

                var path = Path.Combine(folder, "result.json");
                if (!File.Exists(path)) return new TrialResult(null, null, output.Errors.Trim() is { Length: > 0 } text ? text : lab.T("PowerShell n'a rien renvoyé.", "PowerShell returned nothing."));
                var raw = JsonSerializer.Deserialize<RawResult>(await File.ReadAllTextAsync(path, cancellation))!;
                if (raw.Failure != null || raw.Runs is not { Length: 2 }) return new TrialResult(null, null, raw.Failure ?? output.Errors.Trim());
                return new TrialResult(Read(lab.Domain.Domain.Name, raw.Runs[0]), Read(lab.Hidden.Domain.Name, raw.Runs[1]), null);
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        private static async Task<(string? Failure, string Errors)> PlayAsync(string folder, ScriptLab lab, TimeSpan timeout, CancellationToken cancellation)
        {
            var windows = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var info = new ProcessStartInfo(OperatingSystem.IsWindows() && File.Exists(windows) ? windows : "pwsh")
            {
                WorkingDirectory = folder, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive" }) info.ArgumentList.Add(a);
            if (OperatingSystem.IsWindows()) foreach (var a in new[] { "-ExecutionPolicy", "Bypass" }) info.ArgumentList.Add(a);
            foreach (var a in new[] { "-File", Path.Combine(folder, "trial.ps1"), "-Folder", folder }) info.ArgumentList.Add(a);
            // Lancé depuis PowerShell 7, Studio transmettrait les dossiers de modules de celui-ci à Windows PowerShell
            info.Environment.Remove("PSModulePath");

            Process process;
            try { process = Process.Start(info)!; }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                return (lab.T("PowerShell est introuvable sur cette machine : l'exercice peut être écrit, mais pas essayé ici.",
                              "PowerShell was not found on this computer: the exercise can be written, but not tried here."), "");
            }
            using (process)
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
            {
                limit.CancelAfter(timeout);
                process.StandardInput.Close();
                var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
                var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
                try { await process.WaitForExitAsync(limit.Token); }
                catch (OperationCanceledException)
                {
                    try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                    await process.WaitForExitAsync(CancellationToken.None);
                    cancellation.ThrowIfCancellationRequested();
                    return (lab.T($"Le corrigé ne s'est pas terminé en {timeout.TotalSeconds:0} secondes : attend-il une saisie, ou tourne-t-il en boucle ?",
                                  $"The solution did not finish within {timeout.TotalSeconds:0} seconds: does it wait for input, or loop forever?"), "");
                }
                await output;
                return (null, await errors);
            }
        }

        private static TrialRun Read(string domain, RawRun run) =>
            new(domain, run.Error, run.Output ?? [], Changes(run.Added ?? [], run.Removed ?? []), run.Stable);

        /// <summary>
        /// Les lignes d'état (« User | CN=…,DC=… | nom | … ») deviennent des changements : le même objet avant et après est
        /// modifié, sinon ajouté ou retiré. Un déplacement est un retrait et un ajout.
        /// </summary>
        internal static IReadOnlyList<string> Changes(IReadOnlyList<string> added, IReadOnlyList<string> removed)
        {
            static string Key(string line)
            {
                var parts = line.Split(" | ");
                return parts.Length > 2 ? $"{parts[0]} {parts[1]}" : line;
            }
            var before = removed.Select(Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var after = added.Select(Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return added.Select(Key).Select(k => (before.Contains(k) ? "~ " : "+ ") + k)
                .Concat(removed.Select(Key).Where(k => !after.Contains(k)).Select(k => "- " + k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(l => l[0] switch { '+' => 0, '-' => 1, _ => 2 }).ToList();
        }
    }
}
