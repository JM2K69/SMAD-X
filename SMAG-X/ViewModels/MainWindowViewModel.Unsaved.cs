using System.Text;
using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMAGX.Labs;

namespace SMAGX.ViewModels;

// Travail non enregistré : confirmation avant d'effacer ou de fermer, copie de secours et reprise d'une copie
public partial class MainWindowViewModel
{
    /// <summary>Dossier des copies de secours ; les tests le remplacent par un dossier temporaire.</summary>
    public static string DefaultRecoveryFolder { get; set; } = RecoveryStore.DefaultFolder("SMAG-X");

    public RecoveryStore Recovery { get; init; } = new(DefaultRecoveryFolder, SmagxSubmission.FileExtension);

    private string? _savedState, _recoveredState;

    /// <summary>Projets créés, branches poussées et clés ajoutées sur les forges de ce SMAG-X, depuis son lancement.</summary>
    private int _forgeChanges;

    /// <summary>Les postes (fichiers, dépôts, configuration), les forges et les réponses aux questions. Changer de dossier ou lire un état n'y change rien.</summary>
    private string WorkState()
    {
        var state = new StringBuilder().Append(_forgeChanges);
        foreach (var station in Stations)
        {
            var snapshot = StationSnapshot.Of(station.RoleId ?? station.Login, station.Workstation);
            snapshot.Cwd = "";
            state.Append('\n').Append(JsonSerializer.Serialize(snapshot));
        }
        // Les réponses aux questions sont du travail aussi, comme leurs vérifications
        if (Scenario is { HasQuestions: true } scenario)
            state.Append('\n').Append(scenario.QuestionChecksUsed).Append(JsonSerializer.Serialize(scenario.Answers));
        return state.ToString();
    }

    // Une commande tourne encore : ses fichiers changent, on les relira après
    private bool Running => Stations.Any(s => s.Busy);

    public bool HasUnsavedWork => _savedState != null && (Running || WorkState() != _savedState);

    private void MarkSaved()
    {
        _savedState = WorkState();
        _recoveredState = null;
    }

    /// <summary>
    /// Copie de secours, chaque minute et avant la fermeture : le travail d'un scénario non enregistré, scellé. Pas pour un
    /// scénario joué sur deux SMAG-X : l'autre moitié du travail est chez le camarade.
    /// </summary>
    public void AutoSave(DateTime? now = null)
    {
        if (Scenario is not { Mode: ScenarioMode.Here } scenario || Running) return;
        var state = WorkState();
        if (state == _savedState || state == _recoveredState) return;
        var work = SmagxWork.Capture(Stations.Where(s => s.RoleId is not null).ToDictionary(s => s.RoleId!, s => s.Workstation), ActiveForges);
        var copy = scenario.Copy(scenario.Student, scenario.StudentId, work, now ?? DateTime.Now);
        if (Recovery.Write(scenario.Lab.Id, scenario.SessionId, SmagxLabService.SerializeSubmission(copy))) _recoveredState = state;
    }

    /// <summary>Avant de remplacer le travail en cours ou de fermer : vrai si l'on peut continuer.</summary>
    public async Task<bool> ConfirmDiscardAsync()
    {
        if (!HasUnsavedWork) return true;
        if (Scenario is not { } scenario)
            return await _dialogs.ConfirmAsync(Text.T("Travail libre", "Free work"),
                Text.T("Vos postes et vos forges vont être effacés : le travail libre ne s'enregistre pas.", "Your workstations and forges will be erased: free work is not saved."),
                Text.T("Effacer", "Erase"), Text.T("Annuler", "Cancel"));
        var message = scenario.Mode == ScenarioMode.Here
            ? Text.T("Votre copie n'est pas enregistrée, ou votre travail a changé depuis. Une copie de secours reste sur ce poste : SMAG-X proposera de la reprendre à la prochaine ouverture du scénario.",
                "Your copy is not saved, or your work has changed since. A recovery copy stays on this computer: SMAG-X will offer to resume it the next time the scenario is opened.")
            : Text.T("Votre copie n'est pas enregistrée, ou votre travail a changé depuis. Un scénario joué sur deux SMAG-X n'a pas de copie de secours.",
                "Your copy is not saved, or your work has changed since. A scenario played on two SMAG-X has no recovery copy.");
        switch (await _dialogs.AskUnsavedAsync(message))
        {
            case UnsavedChoice.Discard:
                AutoSave();
                return true;
            case UnsavedChoice.Save:
                await SaveCopy();
                return !HasUnsavedWork;
            default:
                return false;
        }
    }

    /// <summary>Lance le scénario choisi, après avoir proposé de reprendre sa copie de secours s'il y en a une.</summary>
    public async Task OpenScenarioAsync(SmagxLab lab, ScenarioMode mode)
    {
        if (InExam || !await ConfirmDiscardAsync()) return;
        if (mode == ScenarioMode.Here && FindRecovery(lab, null) is { } recovery)
        {
            var name = string.IsNullOrWhiteSpace(recovery.Copy.Student) ? "—" : recovery.Copy.Student;
            var date = recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture);
            if (await _dialogs.ConfirmAsync(Text.T("Copie de secours", "Recovery copy"),
                    Text.T($"SMAG-X s'est fermé sans que ce travail soit enregistré. Une copie de secours du {date} (au nom de {name}) existe pour ce scénario.\n\nReprendre ce travail ? Sinon, elle est supprimée.",
                        $"SMAG-X closed before this work was saved. A recovery copy from {date} (in the name of {name}) exists for this scenario.\n\nResume this work? Otherwise it is deleted."),
                    Text.T("Reprendre", "Resume"), Text.T("Repartir du début", "Start from the beginning")))
            {
                if (await RestoreAsync(recovery.Copy, name)) _savedState = "";
                return;
            }
            Recovery.Delete(recovery.Path);
        }
        await StartScenarioAsync(lab, mode);
    }

    /// <summary>
    /// Rouvre une copie enregistrée pour continuer : même session, temps cumulé et indices déjà comptés. Refusée si elle a
    /// été retouchée hors de SMAG-X (il la rescellerait), ou si le scénario se jouait sur deux SMAG-X.
    /// </summary>
    public async Task<bool> ResumeAsync(SmagxSubmission copy)
    {
        if (InExam || !await ConfirmDiscardAsync()) return false;
        if (copy.SealCheck != SubmissionSeal.Valid || copy.Mode != nameof(ScenarioMode.Here))
        {
            await _dialogs.ShowMessageAsync(Text.T("Reprise impossible", "Cannot resume"), copy.SealCheck != SubmissionSeal.Valid
                ? Text.T("Cette copie a été modifiée hors de SMAG-X, ou n'a pas de sceau : elle ne peut pas être reprise.",
                    "This copy was changed outside SMAG-X, or has no seal: it cannot be resumed.")
                : Text.T("Ce scénario se jouait sur deux SMAG-X : la forge était partagée avec votre camarade. Cette copie ne se reprend pas.",
                    "This scenario was played on two SMAG-X: the forge was shared with your classmate. This copy cannot be resumed."));
            return false;
        }
        if (FindRecovery(copy.Lab, copy) is { } recovery
            && await _dialogs.ConfirmAsync(Text.T("Copie de secours", "Recovery copy"),
                Text.T($"Une copie de secours plus récente existe pour cette copie ({recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture)}). La reprendre ?",
                    $"A more recent recovery copy exists for this copy ({recovery.Copy.SavedAt.ToString("g", Text.CurrentCulture)}). Resume it?"),
                Text.T("Reprendre la copie de secours", "Resume the recovery copy"), Text.T("Garder ma copie", "Keep my copy")))
        {
            if (!await RestoreAsync(recovery.Copy, recovery.Copy.Student)) return false;
            _savedState = "";
            return true;
        }
        return await RestoreAsync(copy, null);
    }

    /// <summary>Recrée les postes et les forges de la copie, puis reprend son scénario. Une copie illisible ne change rien.</summary>
    private async Task<bool> RestoreAsync(SmagxSubmission copy, string? recoveredFrom)
    {
        var forges = EmptyForges();
        var stations = new List<StationViewModel>();
        try
        {
            var keys = copy.Work.Stations.SelectMany(s => s.Files).Where(f => f.Key.EndsWith(".pub", StringComparison.Ordinal))
                .Select(f => Encoding.UTF8.GetString(Convert.FromBase64String(f.Value))).ToList();
            foreach (var snapshot in copy.Work.Forges)
                forges.FirstOrDefault(f => f.Host == snapshot.Host)?.Load(snapshot, keys);
            foreach (var snapshot in copy.Work.Stations)
            {
                var station = new StationViewModel(new SmagxSettings { Name = snapshot.FullName, Email = snapshot.Email, Login = snapshot.User }, forges, _dialogs) { RoleId = snapshot.Role };
                station.Load(snapshot);
                stations.Add(station);
            }
            if (stations.Count == 0) throw new InvalidDataException(Text.T("aucun poste", "no workstation"));
        }
        catch (Exception e) when (e is not (OutOfMemoryException or StackOverflowException))
        {
            ErrorReporter.Log("SMAG-X reprise", e);
            await _dialogs.ShowMessageAsync(Text.T("Reprise impossible", "Cannot resume"),
                Text.T("Cette copie n'a pas pu être relue : ", "This copy could not be read: ") + e.Message);
            return false;
        }
        OpeningExam(copy.Lab.Exam);
        try
        {
            StopServer();
            if (Joined) await Leave();
            UseForges(forges);
            Scenario = null;
            Stations.Clear();
            foreach (var station in stations) Add(station);
            ShowScenario(copy.Lab, new ScenarioViewModel(copy.Lab, ScenarioMode.Here, copy.SessionId, copy, recoveredFrom));
        }
        finally
        {
            OpeningExam(false);
        }
        await RefreshForgeAsync();
        MarkSaved();
        return true;
    }

    /// <summary>La copie de secours la plus récente du même scénario (même départ), ou, pour une copie rouverte, de sa session.</summary>
    private (SmagxSubmission Copy, string Path)? FindRecovery(SmagxLab lab, SmagxSubmission? resumed)
    {
        var fingerprint = SmagxLabService.StartFingerprint(lab);
        (SmagxSubmission Copy, string Path)? best = null;
        foreach (var path in Recovery.For(lab.Id))
        {
            SmagxSubmission copy;
            try { copy = SmagxLabService.ParseSubmission(File.ReadAllText(path)); }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException) { continue; }
            // Retouchée hors de SMAG-X : jamais proposée
            if (copy.SealCheck != SubmissionSeal.Valid) continue;
            var matches = resumed != null
                ? copy.SessionId == resumed.SessionId && copy.SavedAt > resumed.SavedAt
                : copy.Lab.Exam == lab.Exam && SmagxLabService.StartFingerprint(copy.Lab) == fingerprint;
            if (matches && (best == null || copy.SavedAt > best.Value.Copy.SavedAt)) best = (copy, path);
        }
        return best;
    }
}
