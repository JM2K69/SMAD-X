using System.Globalization;
using System.Text;
using SMAEX.PowerShell;
using SMAEX.Snapshots;

namespace SMAEX.Evaluation;

/// <summary>
/// Le dossier de correction d'une évaluation : les tests Pester, le script qui les lance, le script de collecte,
/// la notice et l'évaluation elle-même, à rouvrir dans SMAE-X.
/// </summary>
public static class EvaluationPackage
{
    public static string NoticeFileName(bool french) => french ? "LISEZMOI.md" : "README.md";

    /// <summary>Le nom du dossier : « evaluation-tp-partages-20261217-1030 ».</summary>
    public static string FolderName(EvaluationProject project, DateTime now) =>
        $"evaluation-{Slug(project.Title)}-{now:yyyyMMdd-HHmm}";

    public static string ProjectFileName(EvaluationProject project) => Slug(project.Title) + EvaluationProject.Extension;

    /// <summary>Un chemin libre : le dossier demandé, ou suivi de -2, -3… s'il existe déjà.</summary>
    public static string FreeFolder(string path)
    {
        var free = path;
        for (var i = 2; Directory.Exists(free) || File.Exists(free); i++) free = $"{path}-{i}";
        return free;
    }

    /// <summary>« TP Partages – Lyon » → « tp-partages-lyon ».</summary>
    public static string Slug(string title)
    {
        var normalized = (string.IsNullOrWhiteSpace(title) ? "evaluation" : title).Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var slug = sb.ToString().Trim('-');
        return slug.Length == 0 ? "evaluation" : slug.Length > 40 ? slug[..40].TrimEnd('-') : slug;
    }

    /// <summary>
    /// Écrit le dossier et rend les chemins des fichiers. Les scripts sont en UTF-8 avec BOM : Windows PowerShell 5.1
    /// lit alors bien les accents.
    /// </summary>
    public static IReadOnlyList<string> Write(EvaluationProject project, string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var plain = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var french = project.French;
        var files = new List<(string Name, string Text, Encoding Encoding)>
        {
            (SmaexScripts.RunnerFileName(french), SmaexScripts.Runner(project), bom),
            (SmaexScripts.TestsFileName(french), SmaexScripts.Tests(project, now), bom),
            (SmaexScripts.CollectorFileName(french), SmaexScripts.Collector(french, project), bom),
            (NoticeFileName(french), Notice(project, now), plain),
            (ProjectFileName(project), project.Serialize(), plain),
        };
        var paths = new List<string>();
        foreach (var (name, text, encoding) in files)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), encoding);
            paths.Add(path);
        }
        return paths;
    }

    public static string Notice(EvaluationProject project, DateTime now)
    {
        var french = project.French;
        string T(string fr, string en) => french ? fr : en;
        var runner = SmaexScripts.RunnerFileName(french);
        var tests = SmaexScripts.TestsFileName(french);
        var collector = SmaexScripts.CollectorFileName(french);
        var install = SmaexScripts.InstallSwitch(french);
        var s = new StringBuilder();
        void L(string line = "") => s.Append(line).Append('\n');
        L(T($"# Évaluation SMAE-X : {project.Title}", $"# SMAE-X evaluation: {project.Title}"));
        L();
        L(T($"Générée par SMAE-X {SmaexScripts.Version} le {now:dd/MM/yyyy}. **Réservée à l'enseignant** : les tests décrivent l'état attendu, ne les distribuez pas.",
            $"Written by SMAE-X {SmaexScripts.Version} on {now:yyyy-MM-dd}. **For the teacher only**: the tests describe the expected state, do not hand them out."));
        L();
        L(T("## Les fichiers", "## The files"));
        L();
        L(T("| Fichier | Rôle |", "| File | Purpose |"));
        L("| --- | --- |");
        L(T($"| `{runner}` | Lance les tests Pester et compte les points |", $"| `{runner}` | Runs the Pester tests and adds up the points |"));
        L(T($"| `{tests}` | Les tests : un par vérification |", $"| `{tests}` | The tests: one per check |"));
        L(T($"| `{collector}` | Le script de collecte : relève un instantané, sans solution |", $"| `{collector}` | The collection script: records a snapshot, with no answer |"));
        L(T($"| `{ProjectFileName(project)}` | L'évaluation, à rouvrir dans SMAE-X |", $"| `{ProjectFileName(project)}` | The evaluation, to open again in SMAE-X |"));
        L();
        L(T("## Évaluer la VM d'un apprenant", "## Evaluating a learner's VM"));
        L();
        L(T($"1. À la fin de l'évaluation, copiez `{runner}` et `{tests}` sur le contrôleur de domaine de sa VM, par exemple dans `C:\\Evaluation`.",
            $"1. At the end of the evaluation, copy `{runner}` and `{tests}` to the domain controller of their VM, for instance into `C:\\Evaluation`."));
        L(T("2. Ouvrez PowerShell en administrateur du domaine, puis :", "2. Open PowerShell as a domain administrator, then:"));
        L();
        L("   ```powershell");
        L("   Set-ExecutionPolicy -Scope Process Bypass");
        L(T($"   C:\\Evaluation\\{runner} -Apprenant \"Nom Prénom\" -Rapport C:\\Evaluation\\nom.csv",
            $"   C:\\Evaluation\\{runner} -Learner \"First Last\" -Report C:\\Evaluation\\name.csv"));
        L("   ```");
        L();
        L(T($"3. Le résultat s'affiche : chaque vérification, ses points, puis le total et la note sur 20 (`-Sur 10` pour une note sur 10). Le rapport CSV garde une ligne par vérification.",
            $"3. The result shows each check and its points, then the total and the grade out of 20 (`-Scale 10` for a grade out of 10). The CSV report keeps one line per check."));
        L(T($"4. Si la VM doit resservir à un apprenant, supprimez-en ces fichiers, corbeille comprise : `{tests}` décrit l'état attendu.",
            $"4. If a learner will use the VM again, delete these files from it, recycle bin included: `{tests}` describes the expected state."));
        L();
        L(T($"Pester 5 est nécessaire ; Windows n'est livré qu'avec Pester 3.4. Avec un accès à Internet, `{runner} -{install}` l'installe. Sans Internet : sur un poste connecté, `Save-Module Pester -Path C:\\Temp`, puis copiez `C:\\Temp\\Pester` dans `C:\\Program Files\\WindowsPowerShell\\Modules` de la VM. Le mieux : l'installer dans la VM de base, avant son point de contrôle.",
            $"Pester 5 is required; Windows only ships Pester 3.4. With Internet access, `{runner} -{install}` installs it. Without Internet: on a connected computer, `Save-Module Pester -Path C:\\Temp`, then copy `C:\\Temp\\Pester` into `C:\\Program Files\\WindowsPowerShell\\Modules` on the VM. Best: install it in the base VM, before its checkpoint."));
        L();
        var machines = project.Checks.Select(c => c.Machine).Where(m => m.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(m => m).ToList();
        L(T("## L'environnement", "## The environment"));
        L();
        if (!string.IsNullOrEmpty(project.Final.Domain))
            L(T($"- Domaine : `{project.Final.Domain}` ; l'état final a été relevé sur `{project.Final.CollectedOn}` le {project.Final.CollectedAt}.",
                $"- Domain: `{project.Final.Domain}`; the final state was recorded on `{project.Final.CollectedOn}` on {project.Final.CollectedAt}."));
        if (machines.Count > 0)
            L(T($"- Machines lues par les tests : {string.Join(", ", machines.Select(m => $"`{m}`"))}. Celles autres que la machine où tourne `{runner}` sont lues à distance (PowerShell Remoting, activé par défaut sur Windows Server) : elles doivent porter le même nom que dans la VM de l'enseignant.",
                $"- Computers read by the tests: {string.Join(", ", machines.Select(m => $"`{m}`"))}. Those other than the computer running `{runner}` are read remotely (PowerShell Remoting, on by default on Windows Server): they must have the same name as in the teacher's VM."));
        foreach (var (machine, folders) in project.Final.Folders.Where(f => machines.Contains(f.Key, StringComparer.OrdinalIgnoreCase)))
            L(T($"- Dossiers relevés sur `{machine}` : {string.Join(", ", folders.Select(f => $"`{f}`"))}.",
                $"- Folders read on `{machine}`: {string.Join(", ", folders.Select(f => $"`{f}`"))}."));
        L();
        L(T("## Les vérifications", "## The checks"));
        L();
        L(T("| # | Zone | Vérification | Points |", "| # | Area | Check | Points |"));
        L("| ---: | --- | --- | ---: |");
        var n = 0;
        foreach (var c in project.Checks.OrderBy(c => Areas.Order(c.Area)))
        {
            n++;
            var text = FactText.Check(c.Area, c.Machine, c.Subject, c.Property, c.Expected, french).Replace("|", "\\|");
            L($"| {n} | {FactText.AreaName(c.Area, french)} | {text} | {c.Points.ToString("0.##", CultureInfo.InvariantCulture)} |");
        }
        L();
        L(T($"Total : **{project.TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} points**.",
            $"Total: **{project.TotalPoints.ToString("0.##", CultureInfo.InvariantCulture)} points**."));
        L();
        L(T("## Bon à savoir", "## Good to know"));
        L();
        L(T("- Une vérification compare la valeur relevée sur la VM à celle de l'état final, sans tenir compte de la casse.",
            "- A check compares the value read on the VM with the final state's value, ignoring case."));
        L(T("- Les comptes sont reconnus par leur nom d'ouverture de session (sAMAccountName), les OU par leur chemin, les GPO par leur nom : un apprenant doit utiliser les mêmes noms.",
            "- Accounts are matched by their logon name (sAMAccountName), OUs by their path, GPOs by their name: a learner must use the same names."));
        L(T("- Les droits NTFS et les délégations comparent les ACE explicites d'un compte : les mêmes droits, le même héritage.",
            "- NTFS permissions and delegations compare an account's explicit ACEs: the same rights, the same inheritance."));
        L(T("- Les paramètres des GPO viennent de leur rapport (Get-GPOReport) : la VM doit avoir la même langue que celle de l'enseignant.",
            "- GPO settings come from their report (Get-GPOReport): the VM must have the same language as the teacher's."));
        return s.ToString();
    }
}
