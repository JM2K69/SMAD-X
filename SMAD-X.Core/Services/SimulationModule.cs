using System;
using System.IO;
using System.Text;

namespace SMADX.Services
{
    /// <summary>
    /// Le module PowerShell d'entraînement : les commandes du module ActiveDirectory, sur un domaine simulé. SMAD-X le pose
    /// dans un dossier avec le domaine affiché ; l'apprenant s'en sert dans un vrai PowerShell, sans vrai domaine.
    /// </summary>
    public static class SimulationModule
    {
        public const string FileName = "SmadxSimulation.psm1";

        public static string FirstStepsFileName(bool french) => french ? "Premiers-pas.txt" : "First-steps.txt";

        public static string Text
        {
            get
            {
                using var stream = typeof(SimulationModule).Assembly.GetManifestResourceStream("PowerShell/" + FileName)
                                   ?? throw new InvalidOperationException(FileName + " missing");
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return reader.ReadToEnd();
            }
        }

        /// <summary>Les commandes à taper pour commencer.</summary>
        public static string FirstSteps(string domainFile, bool french) => string.Join("\r\n",
            $"# {(french ? "Dans PowerShell, depuis ce dossier :" : "In PowerShell, from this folder:")}",
            "Set-ExecutionPolicy -Scope Process Bypass   # " + (french ? "pour cette fenêtre seulement (Windows)" : "for this window only (Windows)"),
            $"Import-Module .{Path.DirectorySeparatorChar}{FileName}",
            $"Connect-SmadxDomain {PowerShellText.Quote("." + Path.DirectorySeparatorChar + domainFile)}",
            "",
            "Get-ADUser -Filter *",
            "Show-Pipeline { Get-ADUser -Filter * | Where-Object Enabled -eq $false | Select-Object Name }",
            "");

        /// <summary>Écrit le module et ses premiers pas dans <paramref name="folder"/>. Windows PowerShell 5.1 veut la marque d'ordre des octets.</summary>
        public static void Write(string folder, string domainFile, bool french)
        {
            var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            File.WriteAllText(Path.Combine(folder, FileName), Text, utf8);
            File.WriteAllText(Path.Combine(folder, FirstStepsFileName(french)), FirstSteps(domainFile, french), utf8);
        }
    }
}
