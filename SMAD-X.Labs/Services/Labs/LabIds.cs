using System;
using System.IO;
using System.Linq;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Identifiant d'un exercice : Studio en fait un nom de dossier, et les trois outils le début du nom de la copie. Un
    /// exercice reçu d'ailleurs (un forum, un collègue) ne doit pas pouvoir sortir du dossier choisi : « ..\..\Bureau\x »
    /// ou « C:\Users\prof\Projets » sont refusés à la lecture, et ne servent jamais tels quels dans un chemin.
    /// </summary>
    public static class LabIds
    {
        /// <summary>Longueur au plus d'un identifiant valide (Studio).</summary>
        public const int MaxLength = 64;

        // Interdits dans un nom de fichier sous Windows, quel que soit le système où tourne l'outil
        private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

        // Noms de périphériques de Windows : un dossier « CON » ou « nul.txt » n'est pas un fichier ordinaire
        private static readonly string[] Devices =
            ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
             "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

        /// <summary>
        /// Identifiant valide pour Studio : lettres, chiffres, « . », « _ » et « - », 64 caractères au plus, une lettre ou
        /// un chiffre au début, ni « .. » ni point à la fin.
        /// </summary>
        public static bool IsValid(string? id) =>
            !string.IsNullOrEmpty(id) && id.Length <= MaxLength && char.IsLetterOrDigit(id[0]) && !id.EndsWith('.')
            && !id.Contains("..", StringComparison.Ordinal) && !IsDevice(id)
            && id.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-');

        /// <summary>
        /// Identifiant sans danger dans un chemin : rien qui sorte du dossier (séparateur, « .. », lecteur), ni caractère
        /// interdit dans un nom de fichier. Un identifiant vide est laissé au validateur. Les exercices qui ne le sont pas
        /// sont refusés à la lecture.
        /// </summary>
        public static bool IsHarmless(string? id) => string.IsNullOrEmpty(id) || ForFileName(id) == id;

        /// <summary>
        /// L'identifiant tel qu'il peut entrer dans un nom de fichier ou de dossier : un identifiant sans danger ne change
        /// pas ; sinon, les caractères interdits deviennent « _ », « .. » devient « _ », les points et espaces des bords
        /// tombent, et un nom de périphérique de Windows prend un « _ » devant.
        /// </summary>
        public static string ForFileName(string? id)
        {
            if (string.IsNullOrEmpty(id)) return "exercice";
            var name = new string(id.Select(c => char.IsControl(c) || Forbidden.Contains(c) ? '_' : c).ToArray());
            while (name.Contains("..", StringComparison.Ordinal)) name = name.Replace("..", "_", StringComparison.Ordinal);
            name = name.Trim(' ', '.');
            if (name.Length > 100) name = name[..100].TrimEnd(' ', '.');
            if (name.Length == 0) return "exercice";
            return IsDevice(name) ? "_" + name : name;
        }

        /// <summary>
        /// Le chemin <paramref name="path"/> reste dans <paramref name="folder"/> (ou est ce dossier) : vérifié sur les
        /// chemins complets, comme pour le rangement des copies.
        /// </summary>
        public static bool IsInside(string folder, string path)
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return string.Equals(full, root, comparison) || full.StartsWith(root + Path.DirectorySeparatorChar, comparison);
        }

        /// <summary>Le sous-dossier <paramref name="name"/> de <paramref name="folder"/>, qui ne peut pas en sortir.</summary>
        /// <exception cref="InvalidOperationException">Le chemin sortirait du dossier.</exception>
        public static string Under(string folder, string name)
        {
            var path = Path.Combine(folder, ForFileName(name));
            return IsInside(folder, path) && !string.Equals(Path.GetFullPath(path), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)
                ? path
                : throw new InvalidOperationException($"« {name} » sortirait du dossier {folder}.");
        }

        /// <summary>Message du validateur pour un identifiant invalide.</summary>
        public static (string Fr, string En) InvalidMessage =>
            ($"L'identifiant de l'exercice doit être fait de lettres, de chiffres, « . », « _ » ou « - », commencer par une lettre ou un chiffre, sans « .. », {MaxLength} caractères au plus : il sert de nom de dossier et de début du nom des copies.",
             $"The lab identifier must be made of letters, digits, \".\", \"_\" or \"-\", start with a letter or a digit, without \"..\", {MaxLength} characters at most: it is used as a folder name and to start the name of submissions.");

        private static bool IsDevice(string name)
        {
            var stem = name.Split('.')[0].TrimEnd(' ');
            return Devices.Contains(stem, StringComparer.OrdinalIgnoreCase);
        }
    }
}
