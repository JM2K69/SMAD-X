using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;

namespace SMADX.ViewModels
{
    // Travail non enregistré : confirmation à la fermeture et avant de remplacer le domaine et, en mode exercice, copie de secours
    public partial class MainWindowViewModel
    {
        /// <summary>Dossier des copies de secours ; les tests le remplacent par un dossier temporaire.</summary>
        public static string DefaultRecoveryFolder { get; set; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SMAD-X", "Recovery");

        public string RecoveryFolder { get; set; } = DefaultRecoveryFolder;

        /// <summary>État du document au dernier enregistrement (fichier ou copie), ou à son ouverture.</summary>
        private (string Domain, string Answers)? _savedState;

        /// <summary>État écrit dans la dernière copie de secours.</summary>
        private (string Domain, string Answers)? _recoveredState;

        public bool HasUnsavedChanges => RootObject != null && _savedState != null && WorkState() != _savedState;

        private void MarkSaved() => _savedState = RootObject != null ? WorkState() : null;

        /// <summary>Seul le domaine est enregistré (ou traduit) : des réponses qui ne sont dans aucune copie restent à enregistrer.</summary>
        private void MarkDomainSaved() => _savedState = RootObject != null ? (SerializeDocument(), _savedState?.Answers ?? "") : null;

        /// <summary>Le travail à ne pas perdre : le domaine et, pendant un exercice, les réponses aux questions.</summary>
        private (string Domain, string Answers) WorkState() => (SerializeDocument(), CurrentLab?.AnswersState() ?? "");

        private string RecoveryPath(LabViewModel lab)
        {
            var id = string.Concat(lab.Lab.Id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(RecoveryFolder, $"{id}_{lab.SessionId:N}{LabSubmissionService.FileExtension}");
        }

        /// <summary>
        /// Copie de secours, appelée chaque minute par la fenêtre et avant sa fermeture : en mode exercice, le
        /// travail non enregistré est écrit, scellé, dans le dossier des copies de secours. Si SMAD-X se ferme
        /// mal, la prochaine ouverture de l'exercice propose de le reprendre.
        /// </summary>
        public void AutoSave(DateTime? now = null)
        {
            if (!IsLabMode || CurrentLab == null || CurrentDocument() is not { } work || !HasUnsavedChanges) return;
            var state = WorkState();
            if (state == _recoveredState) return;
            try
            {
                PrivateFolder.Create(RecoveryFolder);
                File.WriteAllText(RecoveryPath(CurrentLab), new LabSubmissionService().Serialize(CurrentLab.Snapshot(work, now ?? DateTime.Now)));
                _recoveredState = state;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Copie de secours", ex);
            }
        }

        private void DeleteRecovery(LabViewModel lab)
        {
            try
            {
                // Copie enregistrée avant la première copie de secours : ni fichier, ni dossier (File.Delete lèverait
                // DirectoryNotFoundException, journalisée à chaque copie, issue #8)
                var path = RecoveryPath(lab);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ErrorReporter.Log("Copie de secours", ex);
            }
            _recoveredState = null;
        }

        /// <summary>
        /// Copie de secours à proposer pour cet exercice : la plus récente du même exercice (même domaine de
        /// départ), ou, pour une copie reprise, celle de sa session enregistrée après elle.
        /// </summary>
        private (LabSubmission Submission, string Path)? FindRecovery(LabDefinition lab, LabSubmission? resumed)
        {
            if (!Directory.Exists(RecoveryFolder)) return null;
            PurgeRecoveries();
            var fingerprint = LabSubmissionService.StartFingerprint(lab);
            var id = string.Concat(lab.Id.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            (LabSubmission Submission, string Path)? best = null;
            foreach (var path in Directory.GetFiles(RecoveryFolder, $"{id}_*{LabSubmissionService.FileExtension}"))
            {
                LabSubmission candidate;
                try { candidate = new LabSubmissionService().LoadFile(path); }
                catch (Exception ex) when (ex is LabFormatException or IOException or UnauthorizedAccessException) { continue; }

                var matches = resumed != null
                    ? candidate.SessionId == resumed.SessionId && candidate.SavedAt > resumed.SavedAt
                    : LabSubmissionService.StartFingerprint(candidate.Lab) == fingerprint;
                if (matches && (best == null || candidate.SavedAt > best.Value.Submission.SavedAt))
                    best = (candidate, path);
            }
            return best;
        }

        /// <summary>Copies de secours gardées au plus : au-delà, un poste partagé garderait le travail de chacun.</summary>
        public static readonly TimeSpan RecoveryMaxAge = TimeSpan.FromDays(14);

        /// <summary>Supprime les copies de secours de plus de deux semaines.</summary>
        private void PurgeRecoveries()
        {
            foreach (var path in Directory.GetFiles(RecoveryFolder, "*" + LabSubmissionService.FileExtension))
            {
                try
                {
                    if (DateTime.Now - File.GetLastWriteTime(path) > RecoveryMaxAge) File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ErrorReporter.Log("Copie de secours", ex);
                }
            }
        }

        /// <summary>
        /// Avant de fermer la fenêtre : vrai si elle peut se fermer. Des modifications non enregistrées font
        /// demander d'enregistrer le domaine, ou la copie en mode exercice.
        /// </summary>
        public Task<bool> ConfirmCloseAsync() => ConfirmLosingWorkAsync(_dialogs.AskUnsavedAsync);

        /// <summary>
        /// Avant de remplacer le domaine affiché : vrai s'il peut l'être. À appeler au dernier moment, une fois le fichier
        /// ou les options choisis : qui annule avant n'a pas à répondre.
        /// </summary>
        private Task<bool> ConfirmReplaceAsync() => ConfirmLosingWorkAsync(_dialogs.AskBeforeReplacingAsync);

        private async Task<bool> ConfirmLosingWorkAsync(Func<bool, Task<UnsavedChoice>> ask)
        {
            if (!HasUnsavedChanges) return true;

            // En mode libre aussi, des réponses nouvelles ne tiennent que dans la copie, qui contient aussi le domaine
            var submission = CurrentLab != null && (IsLabMode || CurrentLab.AnswersState() != _savedState?.Answers);
            switch (await ask(submission))
            {
                case UnsavedChoice.Discard:
                    return true; // la copie de secours reste : la prochaine ouverture proposera de la reprendre
                case UnsavedChoice.Save when submission:
                    if (!CurrentLab!.HasStudentName)
                    {
                        _dialogs.ShowLab(CurrentLab);
                        StatusMessage = CurrentLab.SubmissionStatus = Loc["Lab.Submission.NeedName"];
                        return false;
                    }
                    await CurrentLab.SaveSubmissionCommand.ExecuteAsync(null);
                    return !HasUnsavedChanges;
                case UnsavedChoice.Save:
                    await SaveToFileCommand.ExecuteAsync(null);
                    return !HasUnsavedChanges; // sélecteur de fichier annulé : rien ne se ferme, rien n'est remplacé
                default:
                    return false;
            }
        }
    }
}
