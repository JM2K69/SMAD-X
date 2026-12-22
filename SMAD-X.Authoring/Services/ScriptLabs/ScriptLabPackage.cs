using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SMADX.Models;

namespace SMADX.Services.ScriptLabs
{
    /// <summary>
    /// Le dossier d'un exercice de script : ce que l'on distribue aux élèves, et ce que l'enseignant garde (corrigé,
    /// domaine caché, correction de la classe). Il se rouvre dans Studio : aucun autre fichier n'est nécessaire.
    /// </summary>
    public static class ScriptLabPackage
    {
        public static string LearnersFolder(bool french) => french ? "eleves" : "learners";
        public static string TeacherFolder(bool french) => french ? "corrige-enseignant" : "teacher-solution";
        public static string StatementFile(bool french) => french ? "ENONCE.md" : "STATEMENT.md";
        public static string SolutionFile(bool french) => french ? "corrige.ps1" : "solution.ps1";
        public static string HiddenFile(bool french) => french ? "domaine-cache.smad-x.json" : "hidden-domain.smad-x.json";
        public static string GraderFile(bool french) => french ? "corriger.ps1" : "grade.ps1";
        public static string HandedInFolder(bool french) => french ? "rendus" : "handed-in";
        public static string ResultsFile(bool french) => french ? "resultats.csv" : "results.csv";

        private const string DomainExtension = ".smad-x.json";
        /// <summary>Avec marque d'ordre des octets : Windows PowerShell 5.1 lit alors bien les accents.</summary>
        private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);

        /// <summary>
        /// Écrit ou met à jour l'exercice dans ce dossier. Les scripts rendus par les élèves et les autres fichiers qui s'y
        /// trouvent ne sont pas touchés.
        /// </summary>
        public static async Task WriteAsync(ScriptLab lab, string folder)
        {
            var french = lab.French;
            var learners = Directory.CreateDirectory(Path.Combine(folder, LearnersFolder(french))).FullName;
            var teacher = Directory.CreateDirectory(Path.Combine(folder, TeacherFolder(french))).FullName;
            Directory.CreateDirectory(Path.Combine(teacher, HandedInFolder(french)));

            var domainFile = SafeName(lab.Domain.Domain.Name.Split('.')[0], "domain") + DomainExtension;
            // Le domaine d'avant s'en va si son nom a changé ; un autre domaine posé là par l'enseignant reste
            if (StatementDomain(learners, french) is { } old && !Path.GetFileName(old).Equals(domainFile, StringComparison.OrdinalIgnoreCase)) File.Delete(old);
            await SaveDomainAsync(lab.Domain, Path.Combine(learners, domainFile));
            await SaveDomainAsync(lab.Hidden, Path.Combine(teacher, HiddenFile(french)));
            SimulationModule.Write(learners, domainFile, french);
            WriteText(Path.Combine(teacher, SimulationModule.FileName), SimulationModule.Text);
            WriteText(Path.Combine(learners, StatementFile(french)), $"# {lab.Title.Trim()}\n\n{lab.Statement.Trim()}\n");
            WriteText(Path.Combine(teacher, SolutionFile(french)), lab.Solution.Trim() + "\n");
            WriteText(Path.Combine(teacher, GraderFile(french)), Grader(french));
        }

        /// <summary>Relit un exercice écrit par <see cref="WriteAsync"/>, dans l'une ou l'autre langue ; null si le dossier n'en est pas un.</summary>
        public static async Task<ScriptLab?> ReadAsync(string folder)
        {
            // Le dossier de l'exercice, ou l'un de ses deux sous-dossiers
            foreach (var root in new[] { folder, Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) })
                foreach (var french in new[] { true, false })
                {
                    if (root is null) continue;
                    var statement = Path.Combine(root, LearnersFolder(french), StatementFile(french));
                    var solution = Path.Combine(root, TeacherFolder(french), SolutionFile(french));
                    var hidden = Path.Combine(root, TeacherFolder(french), HiddenFile(french));
                    if (!File.Exists(statement) || !File.Exists(solution) || !File.Exists(hidden)) continue;
                    var domain = StatementDomain(Path.Combine(root, LearnersFolder(french)), french);
                    if (domain is null) continue;
                    var text = File.ReadAllText(statement).Replace("\r\n", "\n").TrimStart();
                    var end = text.IndexOf('\n');
                    var first = end < 0 ? text : text[..end];
                    var titled = first.StartsWith("# ", StringComparison.Ordinal);
                    return new ScriptLab(titled ? first[2..].Trim() : Path.GetFileName(root), (titled ? text[first.Length..] : text).Trim(),
                        File.ReadAllText(solution).Replace("\r\n", "\n").Trim(), await LoadDomainAsync(domain), await LoadDomainAsync(hidden), french);
                }
            return null;
        }

        /// <summary>Le domaine de l'énoncé : celui que « Premiers-pas.txt » ouvre.</summary>
        private static string? StatementDomain(string learners, bool french)
        {
            var steps = Path.Combine(learners, SimulationModule.FirstStepsFileName(french));
            if (!File.Exists(steps)) return null;
            var text = File.ReadAllText(steps);
            return Directory.GetFiles(learners, "*" + DomainExtension)
                .FirstOrDefault(f => text.Contains(Path.DirectorySeparatorChar + Path.GetFileName(f), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Le dossier de l'exercice à partir du dossier choisi : lui-même, ou son parent si c'est « eleves » ou « corrige-enseignant ».</summary>
        public static string RootOf(string folder)
        {
            var name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return new[] { true, false }.Any(f => name.Equals(LearnersFolder(f), StringComparison.OrdinalIgnoreCase) || name.Equals(TeacherFolder(f), StringComparison.OrdinalIgnoreCase))
                ? Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))! : folder;
        }

        /// <summary>« le-groupe-d-accueil » : le nom du dossier d'un nouvel exercice, sans accent ni signe.</summary>
        public static string FolderName(string title, bool french) => SafeName(title, french ? "exercice-powershell" : "powershell-lab");

        private static string SafeName(string text, string fallback)
        {
            var sb = new StringBuilder();
            foreach (var c in text.Normalize(NormalizationForm.FormD))
                if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
                else if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark && sb.Length > 0 && sb[^1] != '-') sb.Append('-');
            var name = sb.ToString().Trim('-');
            if (name.Length > 60) name = name[..60].Trim('-');
            return name.Length == 0 ? fallback : name;
        }

        /// <summary>Le script qui corrige toute la classe : chaque script rendu est comparé au corrigé, sur le domaine caché.</summary>
        public static string Grader(bool french)
        {
            string T(string fr, string en) => french ? fr : en;
            return $$"""
                # {{T("corriger.ps1 : lancez-le dans ce dossier, après avoir lu les scripts des élèves. Ils s'exécutent avec vos droits :", "grade.ps1: run it in this folder, after reading the learners' scripts. They run with your rights:")}}
                # {{T("corrigez dans une machine virtuelle sans données.", "grade in a virtual machine that holds no data.")}}
                Import-Module .\{{SimulationModule.FileName}}
                Get-ChildItem .\{{HandedInFolder(french)}} -Recurse -Filter *.ps1 | ForEach-Object {
                    $r = Compare-SmadxScript $_.FullName .\{{SolutionFile(french)}} .\{{HiddenFile(french)}}
                    $missing = @($r.OutputMissing) + @($r.DomainMissing)
                    [pscustomobject]@{
                        {{T("Eleve", "Learner")}} = if ($_.Directory.Name -eq '{{HandedInFolder(french)}}') { $_.BaseName } else { $_.Directory.Name.Split('_')[0] }
                        {{T("Juste", "Right")}} = $r.Same
                        {{T("Ecarts", "Differences")}} = $missing.Count + @($r.OutputExtra).Count + @($r.DomainExtra).Count
                        {{T("Manque", "Missing")}} = $missing -join ' ; '
                        {{T("Erreur", "Error")}} = $r.Error -replace '\s+', ' '
                    }
                } | Export-Csv .\{{ResultsFile(french)}} -NoTypeInformation -Delimiter ';' -Encoding UTF8

                """;
        }

        internal static void WriteText(string path, string text) =>
            File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n").TrimStart('\uFEFF'), Utf8Bom);

        internal static async Task SaveDomainAsync(ADRootDocument document, string path)
        {
            if (!await new ADDataService().SaveDocumentAsync(document, path)) throw new IOException(path);
        }

        private static async Task<ADRootDocument> LoadDomainAsync(string path)
        {
            var result = await new ADDataService().LoadDocumentAsync(path);
            return result.Document ?? throw new InvalidDataException($"{Path.GetFileName(path)}: {result.Error}");
        }
    }
}
