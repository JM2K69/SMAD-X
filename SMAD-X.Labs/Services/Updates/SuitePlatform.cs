using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace SMADX.Services.Updates
{
    /// <summary>
    /// La suite SMA-X telle que la release la publie : une archive par système (Windows, Linux, macOS) qui contient
    /// SMAD-X, SMAR-X et SMAG-X, chacun en un seul exécutable, et leurs licences. L'archive macOS a un dossier par
    /// processeur, « Apple Silicon » et « Intel » ; les deux autres ont leurs fichiers à la racine.
    /// </summary>
    /// <param name="ArchiveName">Le nom de l'archive dans la release (« SMA-X-Windows.zip »).</param>
    /// <param name="Folder">Le dossier de l'archive qui sert à ce poste, ou une chaîne vide pour la racine.</param>
    /// <param name="Windows">Vrai si les exécutables portent l'extension .exe.</param>
    public sealed record SuitePlatform(string ArchiveName, string Folder, bool Windows)
    {
        /// <summary>Le dépôt GitHub de la suite, dont la dernière release est la référence.</summary>
        public const string Repository = "JM2K69/SMAD-X";

        /// <summary>Les empreintes SHA-256 des archives, jointes à chaque release.</summary>
        public const string ChecksumsName = "SHA256SUMS.txt";

        public const string MacArmFolder = "Apple Silicon";
        public const string MacIntelFolder = "Intel";

        /// <summary>Les trois logiciels de la suite publique (SMAD-X Studio est distribué à part, aux enseignants).</summary>
        public static readonly string[] Programs = ["SMAD-X", "SMAR-X", "SMAG-X"];

        /// <summary>Les fichiers de licence qui accompagnent les exécutables.</summary>
        public static readonly string[] LicenseFiles = ["LICENSE", "NOTICE", "THIRD-PARTY-NOTICES.md", "OFL.txt"];

        public static SuitePlatform WindowsX64 { get; } = new("SMA-X-Windows.zip", "", true);
        public static SuitePlatform LinuxX64 { get; } = new("SMA-X-Linux.zip", "", false);
        public static SuitePlatform MacArm { get; } = new("SMA-X-macOS.zip", MacArmFolder, false);
        public static SuitePlatform MacIntel { get; } = new("SMA-X-macOS.zip", MacIntelFolder, false);

        /// <summary>La plateforme de ce poste, ou null quand la release n'en publie pas (Linux ARM, par exemple).</summary>
        public static SuitePlatform? Current { get; } = Detect();

        private static SuitePlatform? Detect()
        {
            var arch = RuntimeInformation.OSArchitecture;
            if (OperatingSystem.IsWindows()) return arch == Architecture.X64 ? WindowsX64 : null;
            if (OperatingSystem.IsLinux()) return arch == Architecture.X64 ? LinuxX64 : null;
            if (OperatingSystem.IsMacOS()) return arch == Architecture.Arm64 ? MacArm : arch == Architecture.X64 ? MacIntel : null;
            return null;
        }

        /// <summary>Le nom de fichier d'un logiciel de la suite sur ce système (« SMAG-X.exe » sous Windows).</summary>
        public string Executable(string program) => Windows ? program + ".exe" : program;

        /// <summary>Vrai pour un exécutable de la suite (« SMAD-X.exe »), faux pour une licence.</summary>
        public bool IsProgram(string fileName) => Programs.Any(p => string.Equals(Executable(p), fileName, StringComparison.Ordinal));

        /// <summary>
        /// Les seuls fichiers qu'une mise à jour accepte de poser : les trois exécutables et les licences, sans dossier.
        /// Un autre nom dans l'archive (chemin, lien, fichier inconnu) est ignoré.
        /// </summary>
        public bool IsSuiteFile(string fileName) => IsProgram(fileName) || LicenseFiles.Contains(fileName, StringComparer.Ordinal);

        /// <summary>La version de la suite qui tourne (celle de Directory.Build.props, commune aux trois logiciels).</summary>
        public static Version CurrentVersion { get; } = ReadVersion();

        private static Version ReadVersion()
        {
            var text = typeof(SuitePlatform).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return ParseVersion(text) ?? typeof(SuitePlatform).Assembly.GetName().Version ?? new Version(0, 0, 0);
        }

        /// <summary>« v0.23.0 », « 0.23.0 » ou « 0.23.0+abc » → 0.23.0 ; null pour un autre texte.</summary>
        public static Version? ParseVersion(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var value = text.Trim();
            if (value.StartsWith('v') || value.StartsWith('V')) value = value[1..];
            var end = value.IndexOfAny(['+', '-', ' ']);
            if (end >= 0) value = value[..end];
            return Version.TryParse(value, out var version) && version.Build >= 0 ? new Version(version.Major, version.Minor, version.Build) : null;
        }

        /// <summary>
        /// Vrai pour un exécutable publié (un seul fichier, lancé sous le nom d'un logiciel de la suite) : un SMAD-X lancé
        /// depuis Visual Studio ou « dotnet run » ne se met pas à jour.
        /// </summary>
        public static bool IsPublishedCopy(string? processPath)
        {
            if (Current is not { } platform || string.IsNullOrEmpty(processPath)) return false;
            // Dans un exécutable « un seul fichier », les assemblys n'ont pas d'emplacement sur le disque
            if (!string.IsNullOrEmpty(Assembly.GetEntryAssembly()?.Location)) return false;
            return platform.IsProgram(System.IO.Path.GetFileName(processPath));
        }
    }
}
