using System.Text;

namespace SMADX.Services
{
    /// <summary>
    /// Du texte venu d'un fichier (titre, nom d'objet) écrit dans un script PowerShell ailleurs que dans une chaîne. Ce
    /// fichier est aussi compilé dans SMAE-X.Core : une seule parade pour les scripts de Studio et de SMAE-X.
    /// </summary>
    internal static class ScriptText
    {
        /// <summary>
        /// Un texte mis en commentaire, « # » ou « &lt;# #> » : une seule ligne, et rien qui ferme le bloc. Sans cela, la
        /// suite du texte serait une commande.
        /// </summary>
        public static string Comment(string? text)
        {
            var sb = new StringBuilder();
            foreach (var c in text ?? "") sb.Append(char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c);
            return sb.ToString().Replace("#>", "# >").Replace("<#", "< #");
        }

        /// <summary>
        /// Le nom d'un bloc ou d'un test Pester : Pester 5 exécute ce qui est entre &lt; et > dans un nom, il n'en faut pas.
        /// </summary>
        public static string TestName(string text) => text.Replace('<', '‹').Replace('>', '›').Replace('\n', ' ').Replace('\r', ' ');
    }
}
