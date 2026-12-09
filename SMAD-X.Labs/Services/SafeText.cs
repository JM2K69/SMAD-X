using System;
using System.Globalization;
using System.Text;

namespace SMADX.Services
{
    /// <summary>
    /// Texte venu d'un fichier reçu (nom d'apprenant, domaine importé…) écrit dans un CSV, une console ou
    /// du Markdown : il s'affiche tel quel, sans être interprété comme une formule, une séquence de
    /// terminal ou un lien.
    /// </summary>
    public static class SafeText
    {
        /// <summary>Longueur maximale d'un nom affiché (apprenant, fichier).</summary>
        public const int MaxNameLength = 100;

        /// <summary>
        /// Nom sur une ligne : caractères de contrôle (sauts de ligne, échappements ANSI…) remplacés par
        /// une espace, caractères invisibles retirés (voir <see cref="Visible"/>), blancs d'extrémité retirés,
        /// longueur bornée.
        /// </summary>
        public static string Name(string? text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var clean = Visible(text).Trim();
            return clean.Length <= MaxNameLength ? clean : clean[..MaxNameLength].TrimEnd() + "…";
        }

        /// <summary>
        /// Cellule CSV. Une valeur qui commence par =, +, -, @, une tabulation ou un retour chariot est
        /// préfixée d'une apostrophe, pour qu'Excel ne l'évalue pas comme une formule (recommandation OWASP).
        /// </summary>
        public static string CsvCell(string? value, string separator, bool alwaysQuote = false)
        {
            value ??= string.Empty;
            if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
                value = "'" + value;
            var quote = alwaysQuote || value.Contains(separator) || value.IndexOfAny(['"', '\r', '\n']) >= 0;
            return quote ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
        }

        /// <summary>
        /// Texte inséré dans un tableau Markdown : sur une ligne, sans caractère invisible, et sans lien, image,
        /// balise ni mise en forme. Une adresse (https://…, www.…, courriel) reste du texte : les visionneuses ne
        /// la transforment pas en lien cliquable.
        /// </summary>
        public static string Markdown(string? text)
        {
            var visible = Visible((text ?? string.Empty).ReplaceLineEndings(" "));
            var sb = new StringBuilder();
            for (int i = 0; i < visible.Length; i++)
            {
                var c = visible[i];
                if ("\\`*_[]()!<>#|~".Contains(c) || MakesAutoLink(visible, i)) sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// Le texte sans ce qui trompe l'œil : un caractère de contrôle ou un séparateur de ligne (U+2028, U+2029)
        /// devient une espace ; un caractère de format invisible disparaît (espace de largeur nulle U+200B,
        /// changement du sens d'écriture comme U+202E ou U+2066, trait d'union conditionnel…). Deux noms qui ne
        /// diffèrent que par ces caractères deviennent identiques. Lettres accentuées, apostrophes et tirets restent.
        /// </summary>
        private static string Visible(string text)
        {
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                // Un caractère hors du plan de base (U+E0001…) s'écrit sur deux char : sa catégorie est celle du point de code
                var width = char.IsSurrogatePair(text, i) ? 2 : 1;
                switch (CharUnicodeInfo.GetUnicodeCategory(text, i))
                {
                    case UnicodeCategory.Control:
                    case UnicodeCategory.LineSeparator:
                    case UnicodeCategory.ParagraphSeparator:
                        sb.Append(' ');
                        break;
                    case UnicodeCategory.Format:
                        break;
                    default:
                        sb.Append(text, i, width);
                        break;
                }
                i += width - 1;
            }
            return sb.ToString();
        }

        /// <summary>
        /// Le caractère qui ferait d'une adresse un lien automatique : le « : » de « :// », le « . » de « www. »,
        /// l'arobase d'un courriel. Échappé, il s'affiche pareil, mais l'adresse reste du texte.
        /// </summary>
        private static bool MakesAutoLink(string text, int i) => text[i] switch
        {
            ':' => text.AsSpan(i + 1).StartsWith("//"),
            '.' => i >= 3 && text.AsSpan(i - 3, 3).Equals("www", StringComparison.OrdinalIgnoreCase),
            '@' => true,
            _ => false
        };
    }
}
