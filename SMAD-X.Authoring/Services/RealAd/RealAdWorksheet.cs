using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services.Labs;
using SMADX.Services.Sheets;

namespace SMADX.Services.RealAd
{
    /// <summary>
    /// La fiche de travail des apprenants, au format des fiches professeur : le domaine (nom, contrôleur, compte à
    /// remplir à la main), les fichiers SMAD-X qui l'accompagnent, comment préparer le travail, puis une page par
    /// exercice avec son énoncé, ses tâches et ce qu'il faut garder. Ni solution, ni indice, ni correction.
    /// </summary>
    public static class RealAdWorksheet
    {
        public static string FileName(bool french) => french ? "Fiche-de-travail.pdf" : "Worksheet.pdf";

        public static void Save(RealAdScenario sc, string path, string? version)
        {
            var sheet = SheetDocument.Parse(Markdown(sc, version));
            SheetPdf.Save(sheet, Style(sc, version), path);
        }

        /// <summary>Le texte de la fiche, en Markdown : un titre, des repères, puis une section par titre de niveau 2.</summary>
        public static string Markdown(RealAdScenario sc, string? version)
        {
            string T(string fr, string en) => sc.T(fr, en);
            var culture = sc.Culture;
            string Menu(params string[] keys) => string.Join(" > ", keys.Select(k => LocalizationService.Instance.Translate(k, culture).TrimEnd('.', '…')));
            var points = sc.Labs.Sum(l => l.Lab.ObjectivePoints);
            var domain = sc.DomainName;
            var sb = new StringBuilder();
            void L(string line = "") => sb.Append(line).Append('\n');

            L($"# {T("Exercices sur un vrai domaine Active Directory", "Labs on a real Active Directory domain")}");
            L();
            L($"SMAD-X{(version is null ? "" : " " + version)} · {Day(sc)}");
            L();
            L(T($"Ce domaine Active Directory a été abîmé exprès : {Count(sc.Labs.Count, "exercice", "exercices")} y {(sc.Labs.Count > 1 ? "sont réunis" : "est installé")}, pour {points} points. Préparez votre travail dans SMAD-X avec les fichiers fournis, puis corrigez le vrai domaine.",
                $"This Active Directory domain was damaged on purpose: it holds {Count(sc.Labs.Count, "lab", "labs")}, for {points} points. Prepare your work in SMAD-X with the files you were given, then fix the real domain."));
            L();

            // ─── Le domaine ───
            L($"## {T("Le domaine", "The domain")}");
            L();
            L($"| {T("Repère", "Item")} | {T("Valeur", "Value")} |");
            L("|---|---|");
            L($"| {T("Domaine", "Domain")} | `{domain}` |");
            L($"| {T("Contrôleur de domaine", "Domain controller")} | `{RealAdScenario.LabDcName}` · {RealAdPackage.DcAddress} |");
            L($"| Windows Server | {sc.VersionYear} |");
            L($"| {T("Compte", "Account")} | {Blank(1)} |");
            L($"| {T("Mot de passe", "Password")} | {Blank(1)} |");
            L();
            L(T("Votre enseignant vous donne le compte et son mot de passe : notez-les ci-dessus.",
                "Your teacher gives you the account and its password: write them down above."));
            L();
            L($"**{T("Les fichiers SMAD-X", "The SMAD-X files")}**");
            L();
            L($"| {T("Fichier", "File")} | {T("Ce qu'il contient", "What it holds")} |");
            L("|---|---|");
            L($"| `{RealAdDomain.FileName(sc)}` | {T("le domaine tel qu'il vous est remis, tous les exercices réunis", "the domain as you get it, with every lab")} |");
            for (var i = 0; i < sc.Labs.Count; i++)
                L($"| `{SubjectFileName(sc, sc.Labs[i].Lab)}` | {T($"le sujet de l'exercice {i + 1} : énoncé, objectifs et questions", $"the subject of lab {i + 1}: statement, objectives and questions")} |");
            L();
            var others = sc.Labs.Select(l => l.Start.Name).Where(n => !n.Equals(domain, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (others.Count > 0)
            {
                L(T($"**Le sujet et le vrai domaine.** Le sujet d'un exercice décrit son propre domaine ({string.Join(", ", others.Select(n => $"`{n}`"))}…) ; dans le vrai domaine, ses comptes, ses groupes et ses OU sont sous `{domain}`.",
                    $"**The subject and the real domain.** A lab's subject describes its own domain ({string.Join(", ", others.Select(n => $"`{n}`"))}…); in the real domain, its accounts, groups and OUs are under `{domain}`."));
                L();
            }

            // ─── Préparer le travail ───
            L($"## {T("Préparer votre travail", "Prepare your work")}");
            L();
            L(T($"1. Dans SMAD-X, ouvrez `{RealAdDomain.FileName(sc)}` ({Menu("Menu.File", "Menu.File.Open")}) : lancez l'audit et regardez les chemins d'attaque. C'est le domaine que vous allez corriger.",
                $"1. In SMAD-X, open `{RealAdDomain.FileName(sc)}` ({Menu("Menu.File", "Menu.File.Open")}): run the audit and look at the attack paths. It is the domain you are going to fix."));
            L(T($"2. Ouvrez le sujet de chaque exercice ({Menu("Menu.Labs", "Menu.Labs.Open")}) : lisez l'énoncé et les objectifs, entraînez-vous dans la simulation et répondez aux questions.",
                $"2. Open each lab's subject ({Menu("Menu.Labs", "Menu.Labs.Open")}): read the statement and the objectives, practise in the simulation and answer the questions."));
            L(T("3. Pour chaque tâche, notez dans « Mon plan » ce que vous allez changer, et avec quel outil : la console (Utilisateurs et ordinateurs Active Directory, Gestion des stratégies de groupe) ou PowerShell.",
                "3. For each task, write down in “My plan” what you are going to change, and with which tool: the console (Active Directory Users and Computers, Group Policy Management) or PowerShell."));
            L(T("4. Corrigez le vrai domaine, sans toucher à ce qui doit rester (« À conserver ») : une règle enfreinte annule les tâches qui en dépendent.",
                "4. Fix the real domain without touching what must stay (“Keep”): a broken rule cancels the tasks that depend on it."));
            L(T($"5. Pour vérifier votre travail, exportez le vrai domaine : dans SMAD-X, {Menu("Menu.File", "Menu.File.GenerateImportScript")}, lancez le script sur le contrôleur de domaine, puis ouvrez le fichier obtenu dans SMAD-X.",
                $"5. To check your work, export the real domain: in SMAD-X, {Menu("Menu.File", "Menu.File.GenerateImportScript")}, run the script on the domain controller, then open the file you get in SMAD-X."));
            L();

            // ─── Une page par exercice ───
            for (var i = 0; i < sc.Labs.Count; i++)
            {
                var lab = sc.Labs[i].Original;
                L($"## {i + 1}. {lab.Title.Resolve(culture)}");
                L();
                // La série en tête (sa couleur colore la page) ; un exercice général n'en a pas
                var marks = new List<string>();
                if (Series(lab, sc) is { } series) marks.Add(series);
                marks.Add(LocalizationService.Instance.Translate($"Lab.Level.{lab.Level}", culture));
                marks.Add($"{lab.DurationMinutes} min");
                marks.Add($"{lab.ObjectivePoints} points");
                if (lab.Exam) marks.Add(T("Examen", "Exam"));
                var (subtitle, statement) = Statement(lab, culture);
                L(string.Join(" · ", marks) + (subtitle is null ? "" : ". " + subtitle));
                L();
                if (statement.Length > 0)
                {
                    L(statement);
                    L();
                }

                var tasks = lab.Objectives.Where(o => !o.Guard).ToList();
                L($"**{T("Tâches", "Tasks")}** ({lab.ObjectivePoints} points)");
                L();
                L($"| {T("N°", "No.")} | {T("Tâche", "Task")} | Points |");
                L("|---|---|---|");
                for (var t = 0; t < tasks.Count; t++)
                    L($"| {t + 1} | {Cell(tasks[t].Title.Resolve(culture))} | {tasks[t].Points} |");
                L();

                var guards = lab.Objectives.Where(o => o.Guard).ToList();
                if (guards.Count > 0)
                {
                    L($"**{T("À conserver", "Keep")}**");
                    L();
                    foreach (var guard in guards) L($"- {guard.Title.Resolve(culture)}");
                    L();
                }

                if (lab.Questions.Count > 0)
                {
                    L($"**{T("Questions", "Questions")}** ({lab.Questions.Sum(q => q.Points)} points)");
                    L();
                    L(T($"Le sujet a {Count(lab.Questions.Count, "question", "questions")} : répondez-y dans SMAD-X, en ouvrant le sujet.",
                        $"The subject has {Count(lab.Questions.Count, "question", "questions")}: answer them in SMAD-X, by opening the subject."));
                    L();
                }

                L($"**{T("Mon plan", "My plan")}**");
                L();
                L($"| {T("Tâche", "Task")} | {T("Ce que je change", "What I change")} | {T("Console ou commande", "Console or command")} |");
                L("|---|---|---|");
                for (var t = 0; t < tasks.Count; t++) L($"| {t + 1} | {Blank(2)} | {Blank(2)} |");
                L();
                L($"**{T("Fichier SMAD-X.", "SMAD-X file.")}** `{SubjectFileName(sc, lab)}`");
                L();
            }
            return sb.ToString();
        }

        /// <summary>
        /// L'énoncé de l'exercice pour la fiche : sans son titre (déjà en tête de page ; un autre titre devient l'accroche),
        /// ses intertitres sous le titre de la page, et sans « Vos outils » ni « Questions », qui parlent des fenêtres de
        /// SMAD-X, ni « Où agir », qui décrit son interface : la fiche a les siens.
        /// </summary>
        public static (string? Subtitle, string Text) Statement(LabDefinition lab, string culture)
        {
            var lines = (lab.Statement.Resolve(culture) ?? "").Replace("\r\n", "\n").Split('\n').ToList();
            string? subtitle = null;
            var firstIndex = lines.FindIndex(l => l.Trim().Length > 0);
            if (firstIndex >= 0 && Regex.Match(lines[firstIndex], @"^\s*#\s+(.*)$") is { Success: true } h1)
            {
                var heading = h1.Groups[1].Value.Trim();
                if (!heading.Equals(lab.Title.Resolve(culture)?.Trim(), StringComparison.OrdinalIgnoreCase)) subtitle = heading;
                lines.RemoveAt(firstIndex);
            }
            var kept = new List<string>();
            var skipping = false;
            foreach (var line in lines)
            {
                if (Regex.Match(line, @"^\s*#{1,6}\s+(.*)$") is { Success: true } heading)
                {
                    skipping = SkippedSections.Contains(heading.Groups[1].Value.Trim());
                    if (!skipping) kept.Add("### " + heading.Groups[1].Value.Trim());
                    continue;
                }
                if (!skipping) kept.Add(line);
            }
            return (subtitle, string.Join("\n", kept).Trim());
        }

        private static readonly HashSet<string> SkippedSections = new(StringComparer.OrdinalIgnoreCase)
            { "Vos outils", "Your tools", "Où agir", "Where to act", "Questions" };

        /// <summary>Une cellule vide à remplir à la main, haute de <paramref name="lines"/> lignes de plus.</summary>
        private static string Blank(int lines) => string.Concat(Enumerable.Repeat("<br>", lines));

        /// <summary>Le sujet d'un exercice, tel que Studio l'exporte pour les apprenants.</summary>
        public static string SubjectFileName(RealAdScenario sc, LabDefinition lab) => LabService.SubjectFileName(lab.Id, sc.Culture);

        private static SheetStyle Style(RealAdScenario sc, string? version)
        {
            string T(string fr, string en) => sc.T(fr, en);
            var points = sc.Labs.Sum(l => l.Lab.ObjectivePoints);
            var tool = "SMAD-X" + (version is null ? "" : " " + version);
            var pills = new List<(string, OfficeIMO.OfficeColor)> { (T("FICHE DE TRAVAIL", "WORKSHEET"), SheetColors.Navy), (T("VRAI AD", "REAL AD"), SheetColors.Blue) };
            if (sc.Labs.Any(l => l.Lab.Exam)) pills.Add((T("EXAMEN", "EXAM"), SheetColors.Red));
            return new SheetStyle
            {
                ToolName = "SMAD-X",
                Logo = Logo.Value,
                ItemLabel = T("Exercice", "Lab"),
                Main = SheetColors.SmadxBlue,
                Variant = meta => meta.StartsWith("Chemin d'attaque", StringComparison.Ordinal) || meta.StartsWith("Attack path", StringComparison.Ordinal) ? SheetColors.SmadxAttack
                    : meta.StartsWith("Découverte", StringComparison.Ordinal) || meta.StartsWith("AD discovery", StringComparison.Ordinal) ? SheetColors.SmadxDiscovery : null,
                BandSubtitle = T("Vrai domaine AD · suite SMA-X", "Real AD domain · SMA-X suite"),
                BandTitle = T("Fiche de travail", "Worksheet"),
                BandLine = $"{sc.DomainName} · {Day(sc)}",
                CoverPills = pills,
                Notice = new SheetNotice(T("Domaine de TP : ", "Training domain: "),
                    T("tout ce que vous changez se fait sur ce domaine seulement. Notez vos commandes au fur et à mesure : elles vous serviront à expliquer votre travail.",
                      "everything you change is done on this domain only. Write your commands down as you go: they will help you explain your work."),
                    SheetColors.Blue, SheetColors.BlueTint, SheetColors.SmadxBlue.Dark),
                Facts =
                [
                    (T("Domaine", "Domain"), $"`{sc.DomainName}`", null),
                    (T("Contenu", "Content"), T($"{Count(sc.Labs.Count, "exercice", "exercices")}, {points} points", $"{Count(sc.Labs.Count, "lab", "labs")}, {points} points"), null),
                    (T("Établie le", "Written on"), Day(sc), null),
                    (T("Logiciel", "Software"), $"{tool} · {T("suite SMA-X", "SMA-X suite")}", null),
                    ("Documentation", T("https://jm2k69.github.io/SMAD-X/", "https://jm2k69.github.io/SMAD-X/en/"), T("https://jm2k69.github.io/SMAD-X/", "https://jm2k69.github.io/SMAD-X/en/"))
                ],
                ContentsTitle = T("Sommaire", "Contents"),
                Footer = $"{tool} · {T("fiche de travail", "worksheet")} · {sc.DomainName}",
                Author = tool,
                Subject = T("Fiche de travail : exercices sur un vrai domaine Active Directory", "Worksheet: labs on a real Active Directory domain"),
                Keywords = T("SMAD-X, SMA-X, Active Directory, fiche de travail", "SMAD-X, SMA-X, Active Directory, worksheet"),
                French = sc.French
            };
        }

        private static string? Series(LabDefinition lab, RealAdScenario sc) => lab.Category switch
        {
            "attack-paths" => sc.T("Chemin d'attaque", "Attack path"),
            "discovery" => sc.T("Découverte d'AD", "AD discovery"),
            _ => null
        };

        private static string Day(RealAdScenario sc) =>
            sc.Now.ToString(sc.French ? "d MMMM yyyy" : "MMMM d, yyyy", CultureInfo.GetCultureInfo(sc.Culture));

        private static string Count(int n, string one, string many) => $"{n} {(n > 1 ? many : one)}";

        /// <summary>Le texte d'une cellule de tableau : sur une ligne, sans barre verticale.</summary>
        private static string Cell(string? text) => (text ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "\\|");

        private static readonly Lazy<byte[]> Logo = new(() =>
        {
            using var stream = typeof(ADObject).Assembly.GetManifestResourceStream("Sources/smadx-logo.png")
                ?? throw new InvalidOperationException("Embedded resource Sources/smadx-logo.png is missing");
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        });
    }
}
