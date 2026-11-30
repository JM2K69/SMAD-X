using System.Text;

namespace SMAGX.Labs;

/// <summary>
/// Le dossier d'un scénario SMAG-X, rangé par rôle comme ceux de SMAD-X et de SMAR-X : ce que garde le formateur, ce
/// qui se distribue, les copies rendues et les résultats.
/// <code>
/// publier-examen/
///   LISEZMOI.md
///   1-formateur/       publier-examen.smagx-lab.json (l'exemplaire), notes-formateur.md
///   2-a-distribuer/    publier-examen.smagx-lab.json (le sujet)
///   3-copies-rendues/  les copies (.smagx-submission.json)
///   4-resultats/       notes.csv, notes-moodle.csv
/// </code>
/// </summary>
public sealed class SmagxLabProject
{
    private static readonly (string Fr, string En) Trainer = ("1-formateur", "1-trainer");
    private static readonly (string Fr, string En) HandOut = ("2-a-distribuer", "2-to-hand-out");
    private static readonly (string Fr, string En) Submissions = ("3-copies-rendues", "3-submissions");
    private static readonly (string Fr, string En) Results = ("4-resultats", "4-results");

    private SmagxLabProject(string root, bool french)
    {
        Root = Path.GetFullPath(root);
        French = french;
    }

    public string Root { get; }
    public bool French { get; }

    private string N((string Fr, string En) name) => French ? name.Fr : name.En;
    private string N(string fr, string en) => French ? fr : en;

    public string TrainerFolder => Path.Combine(Root, N(Trainer));
    public string HandOutFolder => Path.Combine(Root, N(HandOut));
    public string SubmissionsFolder => Path.Combine(Root, N(Submissions));
    public string ResultsFolder => Path.Combine(Root, N(Results));
    public string ReadMePath => Path.Combine(Root, N("LISEZMOI.md", "README.md"));
    public string NotesPath => Path.Combine(TrainerFolder, N("notes-formateur.md", "trainer-notes.md"));
    public string GradesPath => Path.Combine(ResultsFolder, N("notes.csv", "grades.csv"));
    public string MoodlePath => Path.Combine(ResultsFolder, N("notes-moodle.csv", "grades-moodle.csv"));

    public string LabPath(string labId) => Path.Combine(TrainerFolder, labId + SmagxLab.FileExtension);
    public string SubjectPath(string labPath) => Path.Combine(HandOutFolder, Path.GetFileName(labPath));

    public static SmagxLabProject Create(string root, string culture)
    {
        var project = new SmagxLabProject(root, !culture.StartsWith("en", StringComparison.OrdinalIgnoreCase));
        foreach (var folder in new[] { project.TrainerFolder, project.HandOutFolder, project.SubmissionsFolder, project.ResultsFolder })
            Directory.CreateDirectory(folder);
        return project;
    }

    /// <summary>Le dossier d'exercice d'un exemplaire rangé dans 1-formateur (ou 1-trainer), sinon null.</summary>
    public static SmagxLabProject? Of(string labPath)
    {
        if (!labPath.EndsWith(SmagxLab.FileExtension, StringComparison.OrdinalIgnoreCase)) return null;
        var folder = Path.GetDirectoryName(Path.GetFullPath(labPath));
        var name = Path.GetFileName(folder);
        if (folder == null || Path.GetDirectoryName(folder) is not { } root) return null;
        if (string.Equals(name, Trainer.Fr, StringComparison.OrdinalIgnoreCase)) return new SmagxLabProject(root, french: true);
        if (string.Equals(name, Trainer.En, StringComparison.OrdinalIgnoreCase)) return new SmagxLabProject(root, french: false);
        return null;
    }

    /// <summary>Un dossier d'exercice SMAG-X : son dossier du formateur contient un .smagx-lab.json. Sinon null.</summary>
    public static SmagxLabProject? OfRoot(string root)
    {
        foreach (var (name, french) in new[] { (Trainer.Fr, true), (Trainer.En, false) })
        {
            var trainer = Path.Combine(root, name);
            if (Directory.Exists(trainer) && Directory.EnumerateFiles(trainer, "*" + SmagxLab.FileExtension).Any())
                return new SmagxLabProject(root, french);
        }
        return null;
    }

    public string? FindLab()
    {
        if (!Directory.Exists(TrainerFolder)) return null;
        var labs = Directory.GetFiles(TrainerFolder, "*" + SmagxLab.FileExtension);
        return labs.Length == 1 ? labs[0]
            : labs.FirstOrDefault(l => string.Equals(Path.GetFileName(l), Path.GetFileName(Root) + SmagxLab.FileExtension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Dossier d'un nouvel exercice dans le dossier choisi : lui-même s'il est vide, sinon un sous-dossier numéroté.</summary>
    public static string RootForNew(string chosen, string labId)
    {
        if (!Directory.Exists(chosen) || !Directory.EnumerateFileSystemEntries(chosen).Any()) return chosen;
        var root = Path.Combine(chosen, labId);
        for (var n = 2; Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any(); n++)
            root = Path.Combine(chosen, $"{labId}-{n}");
        return root;
    }

    public IReadOnlyList<string> SubmissionFiles() =>
        Directory.Exists(SubmissionsFolder)
            ? Directory.GetFiles(SubmissionsFolder, "*" + SmagxSubmission.FileExtension, SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList()
            : [];

    /// <summary>
    /// Range une copie reçue d'ailleurs (une clé USB, un devoir de l'ENT) dans 3-copies-rendues, avec les notes du
    /// formateur qui l'accompagnent ; une copie déjà rangée n'est pas recopiée, un autre fichier du même nom est numéroté.
    /// </summary>
    public string ImportSubmission(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(Path.GetFullPath(SubmissionsFolder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return full;
        Directory.CreateDirectory(SubmissionsFolder);
        var name = Path.GetFileName(full);
        var stem = name.EndsWith(SmagxSubmission.FileExtension, StringComparison.OrdinalIgnoreCase) ? name[..^SmagxSubmission.FileExtension.Length] : name;
        var target = Path.Combine(SubmissionsFolder, name);
        for (var n = 2; File.Exists(target); n++)
        {
            if (File.ReadAllBytes(target).AsSpan().SequenceEqual(File.ReadAllBytes(full))) return target;
            target = Path.Combine(SubmissionsFolder, $"{stem}-{n}{SmagxSubmission.FileExtension}");
        }
        File.Copy(full, target);
        if (File.Exists(SmagxMarksService.MarksPath(full)) && !File.Exists(SmagxMarksService.MarksPath(target)))
            File.Copy(SmagxMarksService.MarksPath(full), SmagxMarksService.MarksPath(target));
        return target;
    }

    /// <summary>Enregistre l'exemplaire, les notes du formateur, le sujet à distribuer et le LISEZMOI.</summary>
    public string Save(SmagxLab lab, string labPath, string? notes)
    {
        foreach (var folder in new[] { TrainerFolder, HandOutFolder, SubmissionsFolder, ResultsFolder })
            Directory.CreateDirectory(folder);
        File.WriteAllText(labPath, SmagxLabService.Serialize(lab));
        if (!string.IsNullOrWhiteSpace(notes)) File.WriteAllText(NotesPath, notes.ReplaceLineEndings("\n"));
        File.WriteAllText(SubjectPath(labPath), SmagxLabService.SerializeSubject(lab));
        File.WriteAllText(ReadMePath, ReadMe(lab, Path.GetFileName(labPath)));
        return labPath;
    }

    public string ReadMe(SmagxLab lab, string labFile)
    {
        var title = lab.Title.Resolve(French ? "fr-FR" : "en-US");
        var trainer = Path.GetFileName(TrainerFolder);
        var handOut = Path.GetFileName(HandOutFolder);
        var submissions = Path.GetFileName(SubmissionsFolder);
        var results = Path.GetFileName(ResultsFolder);
        var text = French
            ? $"""
              # {title}

              Dossier du scénario SMAG-X `{lab.Id}`, rangé par SMAD-X Studio. Chaque dossier a un rôle :

              | Dossier | Rôle |
              |---|---|
              | `{trainer}` | **à garder pour vous** : l'exemplaire `{labFile}` (vérifications, indices et corrigé) et les notes du formateur. Ouvrez l'exemplaire dans SMAD-X Studio. |
              | `{handOut}` | **le seul fichier à donner** aux élèves : le sujet `{labFile}`, à ouvrir dans SMAG-X (Scénarios… > Ouvrir un fichier). En examen, il n'a ni indices ni, sans « Vérifier », les vérifications. |
              | `{submissions}` | déposez ici les copies (`.smagx-submission.json`) rendues par les élèves : Studio les corrige à l'ouverture de l'exercice. |
              | `{results}` | les notes (CSV pour Excel et l'ENT, import Moodle), exportées depuis l'onglet Copies. |

              Ne distribuez jamais le dossier `{trainer}`.
              """
            : $"""
              # {title}

              Folder of the SMAG-X scenario `{lab.Id}`, laid out by SMAD-X Studio. Each folder has a role:

              | Folder | Role |
              |---|---|
              | `{trainer}` | **keep it to yourself**: your copy `{labFile}` (checks, hints and answer key) and the trainer notes. Open your copy in SMAD-X Studio. |
              | `{handOut}` | **the only file to give** learners: the subject `{labFile}`, to open in SMAG-X (Scenarios… > Open a file). In an exam, it has no hints nor, without Check, the checks. |
              | `{submissions}` | drop here the copies (`.smagx-submission.json`) handed in by learners: Studio grades them when the lab opens. |
              | `{results}` | the grades (CSV for Excel and the school platform, Moodle import), exported from the Submissions tab. |

              Never hand out the `{trainer}` folder.
              """;
        return text.ReplaceLineEndings("\n") + "\n";
    }
}
