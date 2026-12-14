using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SMADX.Services.Updates
{
    /// <summary>Une mise à jour qui n'a pas pu se faire ; rien n'a été remplacé.</summary>
    public sealed class UpdateException(UpdateFailure failure, string message, Exception? inner = null) : Exception(message, inner)
    {
        public UpdateFailure Failure { get; } = failure;
    }

    public enum UpdateFailure
    {
        /// <summary>Le dossier des exécutables n'accepte pas l'écriture (Program Files, clé USB protégée…).</summary>
        ReadOnlyFolder,
        /// <summary>Le téléchargement a échoué ou a été interrompu.</summary>
        Download,
        /// <summary>L'empreinte SHA-256 de l'archive ne correspond pas à celle de la release.</summary>
        Checksum,
        /// <summary>L'archive n'a pas les fichiers attendus pour ce poste.</summary>
        Archive,
        /// <summary>Un nouvel exécutable ne passe pas son « --self-test ».</summary>
        SelfTest,
        /// <summary>Un fichier n'a pas pu être remplacé (antivirus, fichier verrouillé) : l'ancienne version est remise.</summary>
        Replace
    }

    /// <summary>Les étapes d'une mise à jour, pour la barre de progression.</summary>
    public enum UpdateStage { Download, Verify, Install }

    /// <summary>
    /// Installe une release de la suite à la place des exécutables, dans leur dossier : il n'y a pas d'installation, la
    /// suite tient dans un dossier décompressé. Les étapes : télécharger l'archive du système dans ce dossier, comparer son
    /// empreinte à SHA256SUMS.txt, extraire les exécutables et les licences (aucun autre fichier), lancer « --self-test »
    /// sur chaque nouvel exécutable, puis échanger les fichiers. Un exécutable en cours d'exécution ne peut pas être
    /// écrasé sous Windows, mais il peut être renommé : l'ancien devient « SMAG-X.exe.old », effacé au lancement suivant.
    /// Au moindre échec, les anciens fichiers reprennent leur place.
    /// </summary>
    public sealed class UpdateInstaller
    {
        /// <summary>Le dossier de travail d'une mise à jour, à côté des exécutables (même disque : les échanges sont des renommages).</summary>
        public const string StagingFolder = ".sma-x-update";

        /// <summary>Une archive plus grosse est refusée (les trois logiciels pour deux processeurs pèsent environ 350 Mo).</summary>
        public const long MaxArchiveBytes = 1024L * 1024 * 1024;

        private readonly HttpClient _http;
        private readonly SuitePlatform _platform;

        /// <param name="installDirectory">Le dossier des exécutables de la suite.</param>
        public UpdateInstaller(HttpClient http, SuitePlatform platform, string installDirectory)
        {
            _http = http;
            _platform = platform;
            InstallDirectory = installDirectory;
        }

        public string InstallDirectory { get; }

        private string Staging => Path.Combine(InstallDirectory, StagingFolder);

        /// <summary>Le contrôle d'un nouvel exécutable avant l'échange : « --self-test », code 0. Remplaçable par les tests.</summary>
        public Func<string, CancellationToken, Task<bool>> SelfTest { get; set; } = RunSelfTestAsync;

        /// <summary>Télécharge, vérifie et installe la release ; rend les fichiers remplacés ou ajoutés.</summary>
        public async Task<IReadOnlyList<string>> InstallAsync(ReleaseInfo release, IProgress<(UpdateStage Stage, double Fraction)>? progress = null,
            CancellationToken cancellation = default)
        {
            if (!CanWrite(InstallDirectory))
                throw new UpdateException(UpdateFailure.ReadOnlyFolder, $"Le dossier {InstallDirectory} n'accepte pas l'écriture.");
            ResetStaging();
            try
            {
                var archive = Path.Combine(Staging, _platform.ArchiveName);
                await DownloadAsync(release.Archive, archive, release.ArchiveSize, f => progress?.Report((UpdateStage.Download, f)), cancellation)
                    .ConfigureAwait(false);
                progress?.Report((UpdateStage.Verify, 0));
                var sums = await DownloadTextAsync(release.Checksums, cancellation).ConfigureAwait(false);
                VerifyChecksum(archive, _platform.ArchiveName, sums);
                var extracted = Extract(archive, Path.Combine(Staging, "new"));
                File.Delete(archive);
                var files = Select(extracted);
                var programs = files.Where(_platform.IsProgram).ToList();
                for (var i = 0; i < programs.Count; i++)
                {
                    progress?.Report((UpdateStage.Verify, (double)i / programs.Count));
                    if (!await SelfTest(Path.Combine(Staging, "new", programs[i]), cancellation).ConfigureAwait(false))
                        throw new UpdateException(UpdateFailure.SelfTest, $"{programs[i]} {release.Version} ne passe pas sa vérification.");
                }
                progress?.Report((UpdateStage.Install, 0));
                Replace(files);
                progress?.Report((UpdateStage.Install, 1));
                return files;
            }
            finally
            {
                TryDelete(Staging);
            }
        }

        /// <summary>
        /// Les fichiers à poser : les exécutables de la suite déjà présents dans le dossier (un dossier qui n'a que SMAG-X
        /// ne reçoit pas SMAD-X), plus les licences.
        /// </summary>
        private List<string> Select(IReadOnlyCollection<string> extracted)
        {
            var programs = extracted.Where(f => _platform.IsProgram(f) && File.Exists(Path.Combine(InstallDirectory, f))).ToList();
            if (programs.Count == 0)
                throw new UpdateException(UpdateFailure.Archive, $"L'archive {_platform.ArchiveName} n'a aucun des exécutables de ce dossier.");
            return programs.Concat(extracted.Where(f => !_platform.IsProgram(f))).ToList();
        }

        private async Task DownloadAsync(Uri url, string path, long expectedSize, Action<double> progress, CancellationToken cancellation)
        {
            try
            {
                using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? expectedSize;
                if (total > MaxArchiveBytes) throw new UpdateException(UpdateFailure.Archive, $"Archive trop grosse : {total} octets.");
                await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
                await using var target = File.Create(path);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
                {
                    done += read;
                    if (done > MaxArchiveBytes) throw new UpdateException(UpdateFailure.Archive, "Archive trop grosse.");
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                    if (total > 0) progress(Math.Min(1, (double)done / total));
                }
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                throw new UpdateException(UpdateFailure.Download, $"Le téléchargement de {url} a échoué : {e.Message}", e);
            }
        }

        private async Task<string> DownloadTextAsync(Uri url, CancellationToken cancellation)
        {
            try
            {
                return await _http.GetStringAsync(url, cancellation).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                throw new UpdateException(UpdateFailure.Download, $"Le téléchargement de {url} a échoué : {e.Message}", e);
            }
        }

        /// <summary>Compare l'empreinte SHA-256 du fichier à la ligne « &lt;empreinte&gt;  &lt;nom&gt; » de SHA256SUMS.txt.</summary>
        public static void VerifyChecksum(string path, string name, string sums)
        {
            var expected = sums.Split('\n')
                .Select(line => line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length == 2 && parts[1].TrimStart('*') == name)
                .Select(parts => parts[0].ToLowerInvariant())
                .FirstOrDefault();
            if (expected is null)
                throw new UpdateException(UpdateFailure.Checksum, $"{name} n'a pas d'empreinte dans {SuitePlatform.ChecksumsName}.");
            using var stream = File.OpenRead(path);
            var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            if (actual != expected)
                throw new UpdateException(UpdateFailure.Checksum, $"L'empreinte de {name} ne correspond pas : {actual} au lieu de {expected}.");
        }

        /// <summary>
        /// Extrait, du dossier de ce poste dans l'archive, les exécutables de la suite et les licences, et rien d'autre :
        /// un chemin (« ../ », sous-dossier), un lien ou un nom inconnu est ignoré. Sous Linux et macOS, les exécutables
        /// reçoivent le droit d'exécution.
        /// </summary>
        /// <returns>Les noms des fichiers extraits.</returns>
        public IReadOnlyList<string> Extract(string archive, string destination)
        {
            Directory.CreateDirectory(destination);
            var prefix = _platform.Folder.Length == 0 ? "" : _platform.Folder + "/";
            var names = new List<string>();
            try
            {
                using var zip = ZipFile.OpenRead(archive);
                foreach (var entry in zip.Entries)
                {
                    var full = entry.FullName.Replace('\\', '/');
                    if (!full.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var name = full[prefix.Length..];
                    if (name.Length == 0 || name.Contains('/') || !_platform.IsSuiteFile(name) || names.Contains(name)) continue;
                    // Un lien symbolique (mode Unix 120000) n'est pas un fichier de la suite
                    var unixType = (entry.ExternalAttributes >> 16) & 0xF000;
                    if (unixType == 0xA000) continue;
                    var path = Path.Combine(destination, name);
                    entry.ExtractToFile(path, overwrite: true);
                    if (!OperatingSystem.IsWindows() && _platform.IsProgram(name))
                        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                                   UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                    names.Add(name);
                }
            }
            catch (InvalidDataException e)
            {
                throw new UpdateException(UpdateFailure.Archive, $"L'archive {_platform.ArchiveName} est illisible : {e.Message}", e);
            }
            if (!names.Any(_platform.IsProgram))
                throw new UpdateException(UpdateFailure.Archive, $"L'archive {_platform.ArchiveName} n'a pas d'exécutable pour ce poste.");
            return names;
        }

        /// <summary>
        /// L'échange : chaque fichier en place est renommé « nom.old », puis le nouveau prend son nom. Au premier échec,
        /// tout ce qui a été fait est défait, dans l'ordre inverse.
        /// </summary>
        private void Replace(IReadOnlyList<string> files)
        {
            var done = new List<(string Target, string? Old)>();
            try
            {
                foreach (var name in files)
                {
                    var target = Path.Combine(InstallDirectory, name);
                    string? old = null;
                    if (File.Exists(target))
                    {
                        old = FreeOldName(target);
                        File.Move(target, old);
                    }
                    done.Add((target, old));
                    File.Move(Path.Combine(Staging, "new", name), target);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                for (var i = done.Count - 1; i >= 0; i--)
                {
                    var (target, old) = done[i];
                    try
                    {
                        if (File.Exists(target) && old != null) File.Delete(target);
                        if (old != null) File.Move(old, target);
                        else if (File.Exists(target)) File.Delete(target);
                    }
                    catch (Exception undo) when (undo is IOException or UnauthorizedAccessException)
                    {
                        ErrorReporter.Log("Mise à jour : retour en arrière", undo);
                    }
                }
                throw new UpdateException(UpdateFailure.Replace, $"Un fichier n'a pas pu être remplacé : {e.Message}", e);
            }
        }

        /// <summary>« SMAG-X.exe.old », ou « SMAG-X.exe.old2 »… si l'ancien est encore utilisé (un autre SMAG-X ouvert).</summary>
        private static string FreeOldName(string target)
        {
            for (var n = 1; ; n++)
            {
                var old = target + (n == 1 ? ".old" : ".old" + n);
                if (!File.Exists(old)) return old;
                try
                {
                    File.Delete(old);
                    return old;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        /// <summary>
        /// Au lancement : efface les anciens exécutables d'une mise à jour précédente (« .old ») et son dossier de
        /// travail. Un ancien encore ouvert (un autre logiciel de la suite) reste jusqu'au lancement suivant.
        /// </summary>
        public static void CleanUp(string installDirectory, SuitePlatform platform)
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(installDirectory, "*.old*"))
                {
                    var name = Path.GetFileName(path);
                    var at = name.LastIndexOf(".old", StringComparison.Ordinal);
                    var suffix = name[(at + 4)..];
                    if (at <= 0 || !platform.IsSuiteFile(name[..at]) || !suffix.All(char.IsAsciiDigit)) continue;
                    try { File.Delete(path); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
                TryDelete(Path.Combine(installDirectory, StagingFolder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        /// <summary>Vrai si le dossier accepte la création d'un fichier.</summary>
        public static bool CanWrite(string directory)
        {
            try
            {
                var probe = Path.Combine(directory, $".sma-x-write-{Guid.NewGuid():N}");
                File.WriteAllBytes(probe, []);
                File.Delete(probe);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void ResetStaging()
        {
            TryDelete(Staging);
            Directory.CreateDirectory(Staging);
        }

        private static void TryDelete(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        /// <summary>Lance « exécutable --self-test » sans fenêtre ; vrai si le code de sortie est 0 dans les deux minutes.</summary>
        public static async Task<bool> RunSelfTestAsync(string executable, CancellationToken cancellation)
        {
            var start = new ProcessStartInfo(executable, "--self-test")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(executable)!
            };
            try
            {
                using var process = Process.Start(start);
                if (process is null) return false;
                // Les sorties sont lues pour que le processus ne bloque pas sur un tampon plein
                var output = process.StandardOutput.ReadToEndAsync(cancellation);
                var error = process.StandardError.ReadToEndAsync(cancellation);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromMinutes(2));
                try
                {
                    await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                    process.Kill(entireProcessTree: true);
                    return false;
                }
                await Task.WhenAll(output, error).ConfigureAwait(false);
                if (process.ExitCode != 0)
                    ErrorReporter.Log("Mise à jour : --self-test", new InvalidOperationException($"{executable} : code {process.ExitCode}\n{output.Result}\n{error.Result}"));
                return process.ExitCode == 0;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                ErrorReporter.Log("Mise à jour : --self-test", e);
                return false;
            }
        }

        /// <summary>Lance la nouvelle version d'un exécutable de la suite (après la fermeture de l'ancienne fenêtre).</summary>
        public static void Start(string executable)
        {
            Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable)!
            });
        }
    }
}
