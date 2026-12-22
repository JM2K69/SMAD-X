using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using SMADX.Models;
using SMADX.Services;
using SMARX.Models;
using SMARX.Services.Labs;

namespace SMARX.ViewModels
{
    /// <summary>Ce que SMAR-X demande à l'apprenant avant d'effacer ou de fermer.</summary>
    public interface ISmarxDialogs
    {
        /// <summary>« Votre travail n'est pas enregistré » : l'enregistrer, le laisser, ou revenir.</summary>
        Task<UnsavedChoice> AskUnsavedAsync(string message);

        /// <summary>Enregistre la copie (exercice) ou les serveurs (mode libre) ; faux si l'apprenant renonce.</summary>
        Task<bool> SaveWorkAsync();

        Task<bool> ConfirmAsync(string title, string message, string yes, string no);
        Task ShowMessageAsync(string title, string message);
    }

    // Travail non enregistré : confirmation avant d'effacer ou de fermer, copie de secours et reprise d'une copie
    public sealed partial class MainWindowViewModel
    {
        /// <summary>Dossier des copies de secours ; les tests le remplacent par un dossier temporaire.</summary>
        public static string DefaultRecoveryFolder { get; set; } = RecoveryStore.DefaultFolder("SMAR-X");

        public RecoveryStore Recovery { get; init; } = new(DefaultRecoveryFolder, SmarxSubmission.FileExtension);

        /// <summary>Les questions posées à l'apprenant ; null (tests, captures) : rien n'est demandé.</summary>
        public ISmarxDialogs? Dialogs { get; set; }

        /// <summary>L'état au dernier enregistrement, ou à l'ouverture.</summary>
        private string? _savedState;

        /// <summary>L'état écrit dans la dernière copie de secours.</summary>
        private string? _recoveredState;

        private string WorkState() => Lab is { } lab
            ? LabWork(lab.Lab).Serialize() + "\n" + JsonSerializer.Serialize(lab.Answers.Where(a => !a.Value.IsEmpty).ToDictionary(a => a.Key, a => a.Value))
            : ToDocument().Serialize();

        public bool HasUnsavedWork => _savedState != null && WorkState() != _savedState;

        /// <summary>Le travail est à l'abri : ouvert à l'instant, ou enregistré.</summary>
        public void MarkSaved()
        {
            _savedState = WorkState();
            _recoveredState = null;
        }

        /// <summary>La copie de l'exercice est enregistrée : sa copie de secours ne sert plus.</summary>
        private void OnCopySaved(SmarxLabViewModel lab)
        {
            if (Lab != lab) return;
            MarkSaved();
            Recovery.Delete(lab.Lab.Id, lab.SessionId);
        }

        /// <summary>Copie de secours, chaque minute et avant la fermeture : le travail d'un exercice non enregistré, scellé.</summary>
        public void AutoSave(DateTime? now = null)
        {
            if (Lab is not { } lab || !HasUnsavedWork) return;
            var state = WorkState();
            if (state == _recoveredState) return;
            if (Recovery.Write(lab.Lab.Id, lab.SessionId, SmarxLabService.SerializeSubmission(lab.Submission(now)))) _recoveredState = state;
        }

        /// <summary>
        /// Avant de remplacer le travail en cours ou de fermer : vrai si l'on peut continuer. Rien n'est demandé quand il
        /// n'a pas changé depuis son dernier enregistrement.
        /// </summary>
        public async Task<bool> ConfirmDiscardAsync()
        {
            if (Dialogs is not { } dialogs || !HasUnsavedWork) return true;
            var message = Lab == null
                ? Text.T("Les modifications de vos serveurs ne sont pas enregistrées.", "The changes to your servers are not saved.")
                : Text.T("Votre copie n'est pas enregistrée, ou elle a changé depuis. Une copie de secours reste sur ce poste : SMAR-X proposera de la reprendre à la prochaine ouverture de l'exercice.",
                         "Your copy is not saved, or it has changed since. A recovery copy stays on this computer: SMAR-X will offer to resume it the next time the lab is opened.");
            switch (await dialogs.AskUnsavedAsync(message))
            {
                case UnsavedChoice.Discard:
                    AutoSave();
                    return true;
                case UnsavedChoice.Save:
                    return await dialogs.SaveWorkAsync() && !HasUnsavedWork;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Ouvre un exercice comme l'apprenant le demande : son travail en cours d'abord, puis la copie de secours de cet
        /// exercice, s'il y en a une. Faux si rien n'a été ouvert.
        /// </summary>
        public async Task<bool> OpenLabAsync(SmarxLab lab)
        {
            if (IsExam || !await ConfirmDiscardAsync()) return false;
            if (Dialogs is { } dialogs && FindRecovery(lab, null) is { } recovery)
            {
                var name = string.IsNullOrWhiteSpace(recovery.Copy.Student) ? "—" : recovery.Copy.Student;
                var date = recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture);
                if (await dialogs.ConfirmAsync(Text.T("Copie de secours", "Recovery copy"),
                        Text.T($"SMAR-X s'est fermé sans que ce travail soit enregistré. Une copie de secours du {date} (au nom de {name}) existe pour cet exercice.\n\nReprendre ce travail ? Sinon, elle est supprimée.",
                               $"SMAR-X closed before this work was saved. A recovery copy from {date} (in the name of {name}) exists for this lab.\n\nResume this work? Otherwise it is deleted."),
                        Text.T("Reprendre", "Resume"), Text.T("Repartir du début", "Start from the beginning")))
                {
                    Start(recovery.Copy.Lab, recovery.Copy, name);
                    _savedState = string.Empty; // le travail repris n'est pas encore dans la copie de l'apprenant
                    return true;
                }
                Recovery.Delete(recovery.Path);
            }
            return OpenLab(lab);
        }

        /// <summary>
        /// Rouvre une copie enregistrée pour continuer : même session, temps cumulé, indices et vérifications déjà comptés.
        /// Une copie retouchée hors de SMAR-X (sceau rompu ou absent) ne se reprend pas : SMAR-X la rescellerait.
        /// </summary>
        public async Task<bool> ResumeAsync(SmarxSubmission copy)
        {
            if (IsExam || !await ConfirmDiscardAsync()) return false;
            if (copy.SealCheck != SubmissionSeal.Valid)
            {
                if (Dialogs != null)
                    await Dialogs.ShowMessageAsync(Text.T("Copie modifiée", "Changed copy"),
                        Text.T("Cette copie a été modifiée hors de SMAR-X, ou n'a pas de sceau : elle ne peut pas être reprise.",
                               "This copy was changed outside SMAR-X, or has no seal: it cannot be resumed."));
                return false;
            }
            // La copie de secours de la même session, écrite après elle, a le travail le plus récent
            if (Dialogs is { } dialogs && FindRecovery(copy.Lab, copy) is { } recovery
                && await dialogs.ConfirmAsync(Text.T("Copie de secours", "Recovery copy"),
                    Text.T($"Une copie de secours plus récente existe pour cette copie ({recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture)}). La reprendre ?",
                           $"A more recent recovery copy exists for this copy ({recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture)}). Resume it?"),
                    Text.T("Reprendre la copie de secours", "Resume the recovery copy"), Text.T("Garder ma copie", "Keep my copy")))
            {
                Start(recovery.Copy.Lab, recovery.Copy, recovery.Copy.Student);
                _savedState = string.Empty;
                return true;
            }
            Start(copy.Lab, copy, null);
            return true;
        }

        /// <summary>La copie de secours la plus récente du même exercice (même départ), ou, pour une copie rouverte, de sa session.</summary>
        private (SmarxSubmission Copy, string Path)? FindRecovery(SmarxLab lab, SmarxSubmission? resumed)
        {
            var fingerprint = SmarxLabService.StartFingerprint(lab);
            (SmarxSubmission Copy, string Path)? best = null;
            foreach (var path in Recovery.For(lab.Id))
            {
                SmarxSubmission copy;
                try { copy = SmarxLabService.ParseSubmission(File.ReadAllText(path)); }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { continue; }
                // Retouchée hors de SMAR-X : jamais proposée
                if (copy.SealCheck != SubmissionSeal.Valid) continue;
                var matches = resumed != null
                    ? copy.SessionId == resumed.SessionId && copy.SavedAt > resumed.SavedAt
                    : copy.Lab.Exam == lab.Exam && SmarxLabService.StartFingerprint(copy.Lab) == fingerprint;
                if (matches && (best == null || copy.SavedAt > best.Value.Copy.SavedAt)) best = (copy, path);
            }
            return best;
        }
    }
}
