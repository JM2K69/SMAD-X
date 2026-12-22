using System.Text;

namespace SMADX.Services
{
    /// <summary>Écrire du texte dans une commande PowerShell sans qu'il puisse en sortir.</summary>
    public static class PowerShellText
    {
        /// <summary>Une chaîne PowerShell entre apostrophes ; les apostrophes typographiques aussi sont doublées.</summary>
        public static string Quote(string? value)
        {
            var sb = new StringBuilder("'");
            foreach (var c in value ?? "")
            {
                // Une copie ne doit pas couper la commande en deux lignes
                sb.Append(c is '\r' or '\n' ? ' ' : c);
                if (c is '\'' or '‘' or '’' or '‚' or '‛') sb.Append(c);
            }
            return sb.Append('\'').ToString();
        }
    }
}
