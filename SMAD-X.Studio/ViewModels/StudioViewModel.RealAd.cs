using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using SMADX.Models;
using SMADX.Services.RealAd;

namespace SMADX.Studio.ViewModels
{
    // Exercices sur un vrai domaine AD : script de mise en place, correction Pester et blueprint HV-LAB
    public sealed partial class StudioViewModel
    {
        /// <summary>
        /// Fichier > Préparer un vrai domaine AD : l'exercice ouvert et les exercices fournis cochés sont réunis dans un
        /// seul domaine ; Studio écrit leur dossier (script, correction, blueprint, notice) et l'ouvre.
        /// </summary>
        [RelayCommand]
        private async Task PrepareRealAdAsync()
        {
            var current = HasLab ? CurrentLab() : null;
            if (await _dialogs.ChooseRealAdLabsAsync(current, LoadBuiltInLabs()) is not { Count: > 0 } labs) return;
            var settings = StudioSettings.Load();
            var start = settings.LabsFolder is { } last && Directory.Exists(last) ? last : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (await _dialogs.PickFolderAsync(Text["RealAd.PickFolder"], start) is not { } chosen) return;
            await RunAsync(async () =>
            {
                var french = Text.Culture.StartsWith("fr", StringComparison.OrdinalIgnoreCase);
                var scenario = RealAdScenario.Build(labs, DateTime.Today, french);
                var folder = RealAdPackage.FreeFolder(Path.Combine(chosen, RealAdFolderName(labs, french, DateTime.Now)));
                RealAdPackage.Write(scenario, folder, StudioVersion());
                Status = string.Format(Text["RealAd.Written"], folder, scenario.Labs.Sum(l => l.Gaps.Count), scenario.Warnings.Count);
                await _dialogs.ShowFolderAsync(folder);
            });
        }

        /// <summary>Le dossier d'un scénario : « chemin-13-dcsync-vrai-ad » pour un exercice, « examen-vrai-ad-20261216-1430 » pour plusieurs.</summary>
        public static string RealAdFolderName(IReadOnlyList<LabDefinition> labs, bool french, DateTime now) =>
            labs.Count == 1
                ? labs[0].Id + (french ? "-vrai-ad" : "-real-ad")
                : (french ? "examen-vrai-ad-" : "exam-real-ad-") + now.ToString("yyyyMMdd-HHmm");

        private static string StudioVersion() =>
            (typeof(StudioViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?").Split('+')[0];
    }
}
