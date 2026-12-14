using System;
using System.IO;
using System.Text.Json;

namespace SMADX.Services.Updates
{
    /// <summary>
    /// Les réglages de la mise à jour, communs à SMAD-X, SMAR-X et SMAG-X sur ce poste (%LocalAppData%\SMA-X\updates.json) :
    /// une vérification par jour suffit pour toute la suite, ce qui ménage la limite de l'API GitHub pour une salle entière.
    /// </summary>
    public sealed class UpdatePreferences
    {
        /// <summary>L'intervalle entre deux demandes à GitHub.</summary>
        public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(20);

        /// <summary>La variable d'environnement qui coupe la vérification automatique sur tout un parc (SMAX_NO_UPDATE=1).</summary>
        public const string DisableVariable = "SMAX_NO_UPDATE";

        /// <summary>Le fichier des réglages ; les tests le remplacent par un fichier temporaire.</summary>
        public static string DefaultPath { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SMA-X", "updates.json");

        /// <summary>Faux si l'utilisateur a coupé la vérification au lancement.</summary>
        public bool AutoCheck { get; set; } = true;

        /// <summary>La dernière demande à GitHub (UTC).</summary>
        public DateTime? LastCheckUtc { get; set; }

        /// <summary>Le tag de la dernière release lue (« v0.23.0 »), pour proposer la mise à jour sans redemander.</summary>
        public string? LatestTag { get; set; }

        /// <summary>Une version que l'utilisateur a choisi d'ignorer : elle n'est plus proposée au lancement.</summary>
        public string? SkippedTag { get; set; }

        /// <summary>Vrai si la variable SMAX_NO_UPDATE vaut 1, true ou yes.</summary>
        public static bool DisabledByEnvironment =>
            Environment.GetEnvironmentVariable(DisableVariable)?.Trim().ToLowerInvariant() is "1" or "true" or "yes";

        /// <summary>Vrai s'il faut redemander à GitHub : jamais demandé, ou plus de 20 heures (une horloge qui recule aussi).</summary>
        public bool CheckDue(DateTime nowUtc) =>
            LastCheckUtc is not { } last || nowUtc - last >= CheckInterval || last > nowUtc;

        public static UpdatePreferences Load()
        {
            try
            {
                return File.Exists(DefaultPath)
                    ? JsonSerializer.Deserialize<UpdatePreferences>(File.ReadAllText(DefaultPath)) ?? new UpdatePreferences()
                    : new UpdatePreferences();
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return new UpdatePreferences();
            }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DefaultPath)!);
                File.WriteAllText(DefaultPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
