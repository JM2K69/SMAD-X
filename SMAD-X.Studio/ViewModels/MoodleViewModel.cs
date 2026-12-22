using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SMADX.Services.Moodle;

namespace SMADX.Studio.ViewModels
{
    /// <summary>Une copie corrigée, vue par Moodle : son fichier, l'apprenant, sa note et l'appréciation du formateur.</summary>
    public sealed record MoodleCopy(string Path, string Student, double Grade, DateTime SavedAt, int ToReview, string? Comment);

    /// <summary>Ce que l'aller-retour Moodle demande à l'exercice ouvert, quel que soit l'outil.</summary>
    public sealed record MoodleSource(
        string Extension,
        Func<string?> SubmissionsFolder,
        Action<IReadOnlyList<string>> Add,
        Func<IReadOnlyList<MoodleCopy>> Copies,
        Action<string, string> WriteReport,
        Func<string> LabId,
        Func<int> Scale,
        Func<string> Culture,
        Action<string> Status);

    /// <summary>
    /// L'aller-retour avec un devoir Moodle, par fichiers seulement (rien n'est écrit en ligne) : les copies entrent par le
    /// ZIP des travaux remis, les notes repartent dans la feuille d'évaluation et les comptes rendus dans un ZIP de
    /// feedback. Le numéro de participant, que Moodle met dans le nom des fichiers, relie les deux.
    /// </summary>
    public sealed partial class MoodleViewModel(IStudioDialogs dialogs, MoodleSource source) : ObservableObject
    {
        private static StudioText Text => StudioText.Instance;

        private void Say(string key, params object[] values) => source.Status(string.Format(Text[key], values));

        [RelayCommand]
        private async Task AddZipAsync()
        {
            if (await dialogs.OpenFileAsync(Text["Moodle.AddZip"], Text["File.Zip"], "*.zip") is { } zip) AddZip(zip);
        }

        /// <summary>Range les copies du ZIP dans 3-copies-rendues, ou à côté du ZIP si l'exercice n'a pas de dossier, et corrige.</summary>
        public void AddZip(string zip) => Guard(() =>
        {
            var folder = source.SubmissionsFolder() ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(zip))!, Path.GetFileNameWithoutExtension(zip));
            var result = MoodleZip.ExtractInto(zip, folder, name => name.EndsWith(source.Extension, StringComparison.OrdinalIgnoreCase));
            if (result.Files.Count == 0)
            {
                Say("Moodle.NoCopy", source.Extension, result.Skipped.Count);
                return;
            }
            source.Add(result.Files);
            Say("Moodle.Added", result.Files.Count, folder, result.Skipped.Count);
        });

        [RelayCommand]
        private async Task FillWorksheetAsync()
        {
            if (Copies() is not { Count: > 0 } copies) return;
            if (await dialogs.OpenFileAsync(Text["Moodle.Fill"], Text["File.Csv"], "*.csv") is not { } sheet) return;
            MoodleWorksheetResult result;
            try { result = MoodleWorksheet.Fill(await File.ReadAllTextAsync(sheet), Grades(copies)); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                Say("Moodle.NotASheet", ex.Message);
                return;
            }
            var name = Path.GetFileNameWithoutExtension(sheet) + Text.T("-notes", "-grades") + ".csv";
            if (await dialogs.SaveFileAsync(Text["Moodle.Fill"], name, Text["File.Csv"], "*.csv") is not { } path) return;
            Guard(() =>
            {
                MoodleWorksheet.Save(path, result);
                source.Status(string.Format(Text["Moodle.Filled"], result.Filled, path)
                    + (result.WithoutGrade.Count > 0 ? " " + string.Format(Text["Moodle.Missing"], result.WithoutGrade.Count, string.Join(", ", result.WithoutGrade)) : "")
                    + (result.NotInSheet.Count > 0 ? " " + string.Format(Text["Moodle.NotInSheet"], string.Join(", ", result.NotInSheet)) : "")
                    + Provisional(copies));
            });
        }

        [RelayCommand]
        private async Task CreateWorksheetAsync()
        {
            if (Copies() is not { Count: > 0 } copies) return;
            if (await dialogs.SaveFileAsync(Text["Moodle.Create"], source.LabId() + "-moodle.csv", Text["File.Csv"], "*.csv") is not { } path) return;
            Guard(() =>
            {
                var result = MoodleWorksheet.Create(Grades(copies), !source.Culture().StartsWith("en", StringComparison.OrdinalIgnoreCase));
                MoodleWorksheet.Save(path, result);
                source.Status(string.Format(Text["Moodle.Filled"], result.Filled, path) + Provisional(copies));
            });
        }

        [RelayCommand]
        private async Task ExportFeedbackAsync()
        {
            if (Copies() is not { Count: > 0 } copies) return;
            if (await dialogs.SaveFileAsync(Text["Moodle.Feedback"], source.LabId() + "-feedback.zip", Text["File.Zip"], "*.zip") is not { } path) return;
            Guard(() =>
            {
                var temp = Directory.CreateTempSubdirectory("smadx-moodle-").FullName;
                try
                {
                    var reports = new List<(MoodleParticipant, string)>();
                    foreach (var (participant, copy) in copies)
                    {
                        var folder = Directory.CreateDirectory(Path.Combine(temp, participant.Id)).FullName;
                        var file = Path.Combine(folder, MoodleZip.Clean($"{Text.T("compte-rendu", "report")}-{source.LabId()}.pdf"));
                        source.WriteReport(copy.Path, file);
                        reports.Add((participant, file));
                    }
                    Say("Moodle.FeedbackSaved", MoodleZip.WriteFeedback(path, reports), path);
                }
                finally { Directory.Delete(temp, recursive: true); }
            });
        }

        /// <summary>
        /// Les copies corrigées dont le nom porte un numéro de participant ; plusieurs copies pour un participant : la plus
        /// récente. Aucune : le dit et explique d'où viennent les numéros.
        /// </summary>
        private IReadOnlyList<(MoodleParticipant Participant, MoodleCopy Copy)> Copies()
        {
            var copies = source.Copies().Select(c => (Participant: MoodleParticipant.OfFile(c.Path), Copy: c)).Where(c => c.Participant != null)
                .GroupBy(c => c.Participant!.Id).Select(g => g.OrderByDescending(c => c.Copy.SavedAt).First())
                .Select(c => (c.Participant!, c.Copy)).ToList();
            if (copies.Count == 0) source.Status(Text["Moodle.NoParticipant"]);
            return copies;
        }

        private List<MoodleGrade> Grades(IReadOnlyList<(MoodleParticipant Participant, MoodleCopy Copy)> copies) =>
            copies.Select(c => new MoodleGrade(c.Participant.Id, c.Participant.Name, c.Copy.Grade, source.Scale(), c.Copy.Comment?.Trim() ?? "")).ToList();

        private static string Provisional(IReadOnlyList<(MoodleParticipant Participant, MoodleCopy Copy)> copies) =>
            copies.Count(c => c.Copy.ToReview > 0) is > 0 and var n ? " " + string.Format(Text["Moodle.Provisional"], n) : "";

        private void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { Say("Status.Error", ex.Message); }
        }
    }
}
