using System.Globalization;
using SMADX.Services;

namespace SMAEX.App;

/// <summary>
/// Textes de l'interface de SMAE-X, en français et en anglais, sur la traduction du socle commun. Les vues les lisent
/// par ressource ({DynamicResource Clé}), réécrites à chaque changement de langue (voir App). Les scripts générés
/// prennent la langue de l'interface.
/// </summary>
public sealed class SmaexText : Localizer
{
    private static readonly Lazy<SmaexText> Shared = new(() => new SmaexText());

    public static SmaexText Instance => Shared.Value;

    private SmaexText()
    {
        var fr = new Dictionary<string, string>();
        var en = new Dictionary<string, string>();
        foreach (var (key, (f, e)) in Texts)
        {
            fr[key] = f;
            en[key] = e;
        }
        AddTranslations("fr-FR", fr);
        AddTranslations("en-US", en);
        CurrentCulture = CultureInfo.GetCultureInfo(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr-FR" : "en-US");
    }

    public bool French => CurrentCulture.Name == "fr-FR";

    public string T(string fr, string en) => French ? fr : en;

    private static readonly Dictionary<string, (string Fr, string En)> Texts = new()
    {
        ["App.Title"] = ("SMAE-X : évaluer un environnement", "SMAE-X: evaluate an environment"),
        ["App.Subtitle"] = ("Deux instantanés, les différences à cocher, la correction Pester",
            "Two snapshots, the differences to tick, the Pester grading"),
        ["Button.Collector"] = ("Script de collecte…", "Collection script…"),
        ["Button.OpenEval"] = ("Ouvrir une évaluation…", "Open an evaluation…"),
        ["Button.SaveEval"] = ("Enregistrer l'évaluation…", "Save the evaluation…"),
        ["Button.Generate"] = ("Générer la correction…", "Write the grading…"),
        ["Button.Language"] = ("English", "Français"),
        ["Button.Theme"] = ("Thème", "Theme"),
        ["Button.Choose"] = ("Choisir…", "Choose…"),
        ["Button.OpenFolder"] = ("Ouvrir le dossier", "Open the folder"),
        ["Snap.Initial"] = ("État initial", "Initial state"),
        ["Snap.Final"] = ("État final", "Final state"),
        ["Snap.None"] = ("aucun instantané", "no snapshot"),
        ["Eval.Title"] = ("Titre de l'évaluation", "Evaluation title"),
        ["Eval.TitleHint"] = ("TP Partages et GPO – Lyon", "Shares and GPO lab – Lyon"),
        ["Filter.All"] = ("Tout", "All"),
        ["Filter.Search"] = ("Rechercher un compte, un chemin, un paramètre…", "Search an account, a path, a setting…"),
        ["List.CheckShown"] = ("Cocher ce qui est affiché", "Tick what is shown"),
        ["List.UncheckShown"] = ("Décocher ce qui est affiché", "Untick what is shown"),
        ["List.Points"] = ("points", "points"),
        ["Kind.Added"] = ("créé", "created"),
        ["Kind.Removed"] = ("supprimé", "removed"),
        ["Kind.Modified"] = ("modifié", "changed"),
        ["Empty.Title"] = ("Évaluer un environnement réel en trois étapes", "Evaluate a real environment in three steps"),
        ["Empty.Step1"] = ("1. « Script de collecte… » enregistre Collecter.ps1. Lancez-le sur la VM de départ, sur le contrôleur de domaine, en administrateur du domaine : il écrit l'instantané initial (*.smae-x.json).",
            "1. “Collection script…” saves Collect.ps1. Run it on the starting VM, on the domain controller, as a domain administrator: it writes the initial snapshot (*.smae-x.json)."),
        ["Empty.Step2"] = ("2. Faites le TP sur cette VM, ou sur une copie, puis relancez le script : c'est l'instantané final.",
            "2. Do the lab on this VM, or on a copy, then run the script again: that is the final snapshot."),
        ["Empty.Step3"] = ("3. Choisissez les deux instantanés ci-dessus : SMAE-X montre leurs différences. Cochez celles à évaluer, donnez-leur des points, puis « Générer la correction… » écrit les tests Pester à lancer sur la VM de chaque apprenant.",
            "3. Choose both snapshots above: SMAE-X shows their differences. Tick the ones to evaluate, give them points, then “Write the grading…” writes the Pester tests to run on each learner's VM."),
        ["Empty.Same"] = ("Les deux instantanés sont identiques : rien à évaluer.", "Both snapshots are identical: nothing to evaluate."),
        ["Warnings.Title"] = ("Avertissements du relevé", "Collection warnings"),
        ["Scheme.Title"] = ("Barème par question", "Marking scheme by question"),
        ["Scheme.Hint"] = ("Facultatif. Choisissez une question, puis cliquez sur « + question » en face des vérifications à y ranger. Une question partage ses points entre ses vérifications, selon le poids de chacune, ou les donne en tout ou rien.",
            "Optional. Choose a question, then click “+ question” next to the checks to put in it. A question shares its points between its checks, according to each one's weight, or gives them all or nothing."),
        ["Scheme.Question"] = ("question", "question"),
        ["Scheme.Add"] = ("Ajouter une question", "Add a question"),
        ["Scheme.AllOrNothing"] = ("Tout ou rien", "All or nothing"),
        ["Scheme.AssignShown"] = ("Y ranger ce qui est coché et affiché", "Put what is ticked and shown in it"),
        ["Scheme.Remove"] = ("Retirer", "Remove"),
        ["Button.Class"] = ("Corriger une classe…", "Grade a class…"),
        ["Class.Title"] = ("Corriger une classe", "Grade a class"),
        ["Class.Empty1"] = ("1. Sur la VM de chaque apprenant, lancez Collecter.ps1 -Apprenant \"Nom Prénom\" : il écrit un instantané à son nom. Prenez le script du dossier de correction ou de « Script de collecte… » : il relève les dossiers et les machines de cette évaluation.",
            "1. On each learner's VM, run Collect.ps1 -Learner \"Full Name\": it writes a snapshot under that name. Take the script from the grading folder or from “Collection script…”: it reads the folders and computers of this evaluation."),
        ["Class.Empty2"] = ("2. Rassemblez les fichiers : un dossier, ou un devoir Moodle dont vous téléchargez le ZIP des travaux remis.",
            "2. Gather the files: a folder, or a Moodle assignment whose submissions you download as a ZIP."),
        ["Class.Empty3"] = ("3. Ajoutez-les ici. Ce qui n'a pas pu être lu sur une VM est montré à part, sans point : à vous de trancher.",
            "3. Add them here. What could not be read on a VM is shown apart, without points: you decide."),
        ["Class.Add"] = ("Ajouter des instantanés…", "Add snapshots…"),
        ["Class.AddFolder"] = ("Un dossier…", "A folder…"),
        ["Class.AddZip"] = ("Un ZIP de Moodle…", "A Moodle ZIP…"),
        ["Class.Remove"] = ("Retirer de la liste", "Remove from the list"),
        ["Class.Scale"] = ("Note sur", "Grade out of"),
        ["Class.Csv"] = ("Tableau CSV…", "CSV table…"),
        ["Class.Reports"] = ("Comptes rendus PDF…", "PDF reports…"),
        ["Class.Moodle"] = ("Pour Moodle", "For Moodle"),
        ["Class.Fill"] = ("Remplir la feuille d'évaluation de Moodle…", "Fill in Moodle's grading worksheet…"),
        ["Class.NewSheet"] = ("Créer une feuille d'évaluation…", "Create a grading worksheet…"),
        ["Class.Feedback"] = ("ZIP des comptes rendus…", "ZIP of the reports…"),
        ["Class.NoMoodle"] = ("Aucun instantané ne vient de Moodle : ajoutez le ZIP des travaux remis, dont les noms portent le numéro de chaque participant.",
            "No snapshot comes from Moodle: add the ZIP of the submissions, whose names carry each participant's number."),
        ["Class.TabLearner"] = ("Apprenant", "Learner"),
        ["Class.TabSuccess"] = ("Réussite par vérification", "Success by check"),
        ["Class.Others"] = ("Hors question", "Outside questions"),
        ["Class.Accept"] = ("Compter juste", "Mark right"),
        ["Class.Refuse"] = ("Compter faux", "Mark wrong"),
        ["Class.Undecide"] = ("Revenir au relevé", "Back to the reading"),
        ["Class.Decided"] = ("décidé par vous", "decided by you"),
        ["Class.SaveReminder"] = ("Vos décisions sont gardées dans l'évaluation : enregistrez-la pour les retrouver.",
            "Your decisions are kept in the evaluation: save it to find them again."),
        ["Unsaved.Title"] = ("Évaluation non enregistrée", "Evaluation not saved"),
        ["Unsaved.Evaluation"] = ("Cette évaluation a des modifications qui ne sont pas enregistrées : cases, points, questions ou décisions.",
            "This evaluation has changes that are not saved: ticks, points, questions or decisions."),
        ["Unsaved.Decisions"] = ("Vos décisions sur cette classe ne sont pas enregistrées dans l'évaluation. « Ne pas enregistrer » ne les garde que jusqu'à la fermeture de SMAE-X.",
            "Your decisions on this class are not saved in the evaluation. “Don't save” keeps them only until SMAE-X is closed."),
        ["Unsaved.Save"] = ("Enregistrer", "Save"),
        ["Unsaved.Discard"] = ("Ne pas enregistrer", "Don't save"),
        ["Unsaved.Cancel"] = ("Annuler", "Cancel"),
        ["Error.Title"] = ("Erreur inattendue", "Unexpected error"),
        ["Button.Faults"] = ("Pannes…", "Faults…"),
        ["Faults.Title"] = ("Pannes : une séance de gestion d'incidents", "Faults: an incident management session"),
        ["Faults.DefaultTitle"] = ("TP Gestion d'incidents", "Incident management lab"),
        ["Faults.Intro"] = ("Chaque apprenant reçoit un ticket et une vraie VM en panne. Il cherche la cause, répare et rédige un compte rendu ; Pester vérifie la réparation.",
            "Each learner gets a ticket and a real broken VM. They find the cause, repair it and write a report; Pester checks the repair."),
        ["Faults.Warning"] = ("Pour une VM de labo dont vous avez un point de contrôle, jamais pour un domaine en service. Ces scripts n'ont pas encore été joués sur un vrai contrôleur de domaine : essayez-les d'abord sur une VM à vous.",
            "For a lab VM that has a checkpoint, never for a domain in use. These scripts have not yet been played on a real domain controller: try them on a VM of your own first."),
        ["Faults.List"] = ("Pannes au tirage", "Faults to draw from"),
        ["Faults.Session"] = ("Titre de la séance", "Session title"),
        ["Faults.PerLearner"] = ("Pannes par apprenant", "Faults per learner"),
        ["Faults.Seed"] = ("Graine du tirage", "Draw seed"),
        ["Faults.SeedTip"] = ("La même graine et la même liste redonnent le même tirage.", "The same seed and the same list give the same draw again."),
        ["Faults.Learners"] = ("Apprenants, un par ligne", "Learners, one per line"),
        ["Faults.LearnersHint"] = ("Nom Prénom", "Full Name"),
        ["Faults.Draw"] = ("Tirage", "Draw"),
        ["Faults.Write"] = ("Écrire le dossier…", "Write the folder…"),
        ["Faults.Folder"] = ("Dossier où écrire la séance", "Folder to write the session to"),
        ["Faults.NoFault"] = ("Cochez au moins une panne.", "Tick at least one fault."),
        ["Faults.NoLearner"] = ("Écrivez au moins un nom d'apprenant.", "Write at least one learner name."),
        ["FileType.Snapshot"] = ("Instantané SMAE-X", "SMAE-X snapshot"),
        ["FileType.Eval"] = ("Évaluation SMAE-X", "SMAE-X evaluation"),
        ["FileType.Script"] = ("Script PowerShell", "PowerShell script"),
        ["Dialog.Folder"] = ("Dossier où écrire la correction", "Folder to write the grading to"),
        ["Dialog.Initial"] = ("Instantané de l'état initial", "Snapshot of the initial state"),
        ["Dialog.Final"] = ("Instantané de l'état final", "Snapshot of the final state"),
    };
}
