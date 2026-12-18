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
        ["FileType.Snapshot"] = ("Instantané SMAE-X", "SMAE-X snapshot"),
        ["FileType.Eval"] = ("Évaluation SMAE-X", "SMAE-X evaluation"),
        ["FileType.Script"] = ("Script PowerShell", "PowerShell script"),
        ["Dialog.Folder"] = ("Dossier où écrire la correction", "Folder to write the grading to"),
        ["Dialog.Initial"] = ("Instantané de l'état initial", "Snapshot of the initial state"),
        ["Dialog.Final"] = ("Instantané de l'état final", "Snapshot of the final state"),
    };
}
