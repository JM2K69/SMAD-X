using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SMADX.Models
{
    /// <summary>La moitié d'une GPO où se règle un paramètre : Configuration ordinateur ou Configuration utilisateur.</summary>
    public enum GpoSettingSide
    {
        Computer,
        User
    }

    /// <summary>Comment se saisit la valeur d'un paramètre.</summary>
    public enum GpoSettingKind
    {
        /// <summary>Activé ou désactivé, comme un modèle d'administration.</summary>
        Toggle,
        Number,
        Text,
        /// <summary>Traitement en boucle : Fusionner ou Remplacer.</summary>
        Loopback
    }

    /// <summary>
    /// Un paramètre de stratégie de groupe que SMAD-X connaît. Tous sont des modèles d'administration : la GPO les range dans
    /// Registry.pol sous <paramref name="Key"/> et <paramref name="ValueName"/>, ce que lit l'import et qu'écrit
    /// Set-GPRegistryValue.
    /// </summary>
    /// <param name="On">Donnée du registre quand le paramètre est activé (<paramref name="Off"/> : désactivé).</param>
    public sealed record GpoSetting(string Id, GpoSettingSide Side, GpoSettingKind Kind, LocalizedText Name, string Key, string ValueName,
                                    string RegistryType = "DWord", string On = "1", string Off = "0")
    {
        public const string Enabled = "Enabled";
        public const string Disabled = "Disabled";
        public const string Merge = "Merge";
        public const string Replace = "Replace";

        public string Hive => Side == GpoSettingSide.Computer ? "HKLM" : "HKCU";

        /// <summary>Les valeurs à choisir ; vide pour un nombre ou un texte.</summary>
        public IReadOnlyList<string> Choices => Kind switch
        {
            GpoSettingKind.Toggle => [Enabled, Disabled],
            GpoSettingKind.Loopback => [Merge, Replace],
            _ => []
        };

        public bool Accepts(string value) => Kind switch
        {
            GpoSettingKind.Number => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            GpoSettingKind.Text => !string.IsNullOrWhiteSpace(value),
            _ => Choices.Contains(value)
        };

        /// <summary>La valeur telle que l'affiche l'éditeur de stratégie de groupe.</summary>
        public string Display(string value, string culture)
        {
            var english = culture.StartsWith("en", StringComparison.OrdinalIgnoreCase);
            return value switch
            {
                Enabled when Kind == GpoSettingKind.Toggle => english ? "Enabled" : "Activé",
                Disabled when Kind == GpoSettingKind.Toggle => english ? "Disabled" : "Désactivé",
                Merge when Kind == GpoSettingKind.Loopback => english ? "Enabled (Merge)" : "Activé (Fusionner)",
                Replace when Kind == GpoSettingKind.Loopback => english ? "Enabled (Replace)" : "Activé (Remplacer)",
                _ => value
            };
        }

        /// <summary>La donnée à écrire dans le registre.</summary>
        public string ToRegistry(string value) => value switch
        {
            Enabled => On,
            Disabled => Off,
            Merge => "1",
            Replace => "2",
            _ => value
        };

        /// <summary>La valeur lue dans Registry.pol ; null si elle ne se reconnaît pas.</summary>
        public string? FromRegistry(string data) => Kind switch
        {
            GpoSettingKind.Toggle => data == On ? Enabled : data == Off ? Disabled
                // Une option en plus (« aussi en mode silencieux », « scripts compris ») écrit une autre valeur que 0
                : int.TryParse(data, out _) && Off == "0" ? Enabled : null,
            GpoSettingKind.Loopback => data == "1" ? Merge : data == "2" ? Replace : null,
            _ => Accepts(data) ? data : null
        };
    }

    /// <summary>
    /// Les paramètres de GPO de SMAD-X : une vingtaine, courants, choisis parce qu'on voit leur effet sur un poste. Leurs
    /// noms sont ceux de l'éditeur de gestion des stratégies de groupe, dans chaque langue.
    /// </summary>
    public static class GpoSettings
    {
        private const string PolicySystem = @"Software\Microsoft\Windows\CurrentVersion\Policies\System";
        private const string PolicyExplorer = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        private const string Desktop = @"Software\Policies\Microsoft\Windows\Control Panel\Desktop";

        private static GpoSetting Computer(string id, string fr, string en, string key, string name, string on = "1", string off = "0",
                                           GpoSettingKind kind = GpoSettingKind.Toggle) =>
            new(id, GpoSettingSide.Computer, kind, LocalizedText.Of(fr, en), key, name, "DWord", on, off);

        private static GpoSetting User(string id, string fr, string en, string key, string name, GpoSettingKind kind = GpoSettingKind.Toggle,
                                       string type = "DWord", string on = "1") =>
            new(id, GpoSettingSide.User, kind, LocalizedText.Of(fr, en), key, name, type, on);

        /// <summary>Le traitement en boucle : il change la liste des GPO de la partie utilisateur.</summary>
        public const string LoopbackId = "Loopback";

        public static IReadOnlyList<GpoSetting> All { get; } =
        [
            Computer("Firewall", "Pare-feu Windows Defender, profil du domaine : protéger toutes les connexions réseau", "Windows Defender Firewall, domain profile: Protect all network connections",
                @"Software\Policies\Microsoft\WindowsFirewall\DomainProfile", "EnableFirewall"),
            Computer("RemoteDesktop", "Autoriser les utilisateurs à se connecter à distance à l'aide des services Bureau à distance", "Allow users to connect remotely by using Remote Desktop Services",
                @"Software\Policies\Microsoft\Windows NT\Terminal Services", "fDenyTSConnections", "0", "1"),
            Computer("AutomaticUpdates", "Configuration du service Mises à jour automatiques", "Configure Automatic Updates",
                @"Software\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", "0", "1"),
            Computer("SmartScreen", "Configurer Windows Defender SmartScreen", "Configure Windows Defender SmartScreen",
                @"Software\Policies\Microsoft\Windows\System", "EnableSmartScreen"),
            Computer("NoMulticastNames", "Désactiver la résolution de noms multidiffusion (LLMNR)", "Turn off multicast name resolution (LLMNR)",
                @"Software\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast", "0", "1"),
            Computer("ScriptBlockLogging", "Activer la journalisation de blocs de scripts PowerShell", "Turn on PowerShell Script Block Logging",
                @"Software\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging", "EnableScriptBlockLogging"),
            Computer("RemovableStorageDenied", "Toutes les classes de stockage amovible : refuser tous les accès", "All Removable Storage classes: Deny all access",
                @"Software\Policies\Microsoft\Windows\RemovableStorageDevices", "Deny_All"),
            Computer("InstallElevated", "Toujours installer avec des droits élevés", "Always install with elevated privileges",
                @"Software\Policies\Microsoft\Windows\Installer", "AlwaysInstallElevated"),
            Computer("WaitForNetwork", "Toujours attendre le réseau lors du démarrage de l'ordinateur et de l'ouverture de session", "Always wait for the network at computer startup and logon",
                @"Software\Policies\Microsoft\Windows NT\CurrentVersion\Winlogon", "SyncForegroundPolicy"),
            Computer(LoopbackId, "Configurer le mode de traitement en boucle de la stratégie de groupe utilisateur", "Configure user Group Policy loopback processing mode",
                @"Software\Policies\Microsoft\Windows\System", "UserPolicyMode", kind: GpoSettingKind.Loopback),

            User("Wallpaper", "Papier peint du Bureau (fichier)", "Desktop Wallpaper (file)", PolicySystem, "Wallpaper", GpoSettingKind.Text, "String"),
            User("NoControlPanel", "Interdire l'accès au Panneau de configuration et à l'application Paramètres du PC", "Prohibit access to Control Panel and PC settings", PolicyExplorer, "NoControlPanel"),
            User("NoCommandPrompt", "Désactiver l'accès à l'invite de commandes", "Prevent access to the command prompt",
                @"Software\Policies\Microsoft\Windows\System", "DisableCMD", on: "2"),
            User("NoRegistryTools", "Empêcher l'accès aux outils de modifications du Registre", "Prevent access to registry editing tools", PolicySystem, "DisableRegistryTools"),
            User("NoTaskManager", "Supprimer le Gestionnaire des tâches", "Remove Task Manager", PolicySystem, "DisableTaskMgr"),
            User("NoRun", "Supprimer le menu Exécuter du menu Démarrer", "Remove Run menu from Start Menu", PolicyExplorer, "NoRun"),
            User("ScreenSaverPassword", "Un mot de passe protège l'écran de veille", "Password protect the screen saver", Desktop, "ScreenSaverIsSecure", type: "String"),
            User("ScreenSaverTimeout", "Dépassement du délai d'expiration de l'écran de veille (secondes)", "Screen saver timeout (seconds)", Desktop, "ScreenSaveTimeOut", GpoSettingKind.Number, "String")
        ];

        private static readonly Dictionary<string, GpoSetting> ById = All.ToDictionary(s => s.Id, StringComparer.Ordinal);

        public static GpoSetting? Find(string id) => ById.GetValueOrDefault(id);

        /// <summary>
        /// Les paramètres reconnus parmi les valeurs de Registry.pol relevées par l'import, une par ligne :
        /// « HKLM\clé|valeur|donnée ». Les autres paramètres de la GPO ne sont pas gardés.
        /// </summary>
        public static SortedDictionary<string, string>? FromRegistry(IEnumerable<string> lines)
        {
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in lines)
            {
                var parts = line.Split('|', 3);
                if (parts.Length < 3) continue;
                if (All.FirstOrDefault(s => string.Equals($@"{s.Hive}\{s.Key}", parts[0], StringComparison.OrdinalIgnoreCase)
                                            && string.Equals(s.ValueName, parts[1], StringComparison.OrdinalIgnoreCase)) is { } setting
                    && setting.FromRegistry(parts[2]) is { } value)
                    found[setting.Id] = value;
            }
            return found.Count > 0 ? found : null;
        }
    }
}
