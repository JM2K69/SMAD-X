using System.Threading.Tasks;
using SMADX.Models;
using SMADX.Services;

namespace SMADX.Studio.ViewModels
{
    // Un domaine tiré d'un vrai AD : Studio prévient avant qu'il parte chez chaque apprenant avec le sujet
    public sealed partial class StudioViewModel
    {
        /// <summary>
        /// Domaine exporté d'un vrai AD par le script d'import et pas encore pseudonymisé : avant qu'il devienne le départ
        /// d'un exercice, Studio prévient le formateur et propose de le pseudonymiser (voir <see cref="DomainPseudonymizer"/>).
        /// Pseudonymisé, le domaine ne donne plus son titre au fichier d'origine, qui porte souvent le nom du domaine. Le
        /// formateur peut aussi garder le domaine tel quel. Le fichier d'origine ne change pas.
        /// </summary>
        /// <param name="title">Titre tiré du nom du fichier.</param>
        private Task<(ADRootDocument Document, string Title)> ProtectRealDomainAsync(ADRootDocument document, string title) =>
            ProtectRealDomainAsync(_dialogs, document, title, EditCulture);

        internal static async Task<(ADRootDocument Document, string Title)> ProtectRealDomainAsync(IStudioDialogs dialogs, ADRootDocument document, string title, string culture)
        {
            var text = StudioText.Instance;
            if (!DomainPseudonymizer.NeedsPseudonymization(document.Domain)) return (document, title);
            var pseudonymize = await dialogs.ConfirmAsync(
                text.T("Domaine tiré d'un vrai Active Directory", "Domain exported from a real Active Directory"),
                text.T("Ce domaine vient de l'export d'un vrai Active Directory et n'a pas été pseudonymisé. Il contient les noms des personnes, " +
                       "les descriptions telles qu'elles ont été saisies (téléphones, parfois des mots de passe), le nom du domaine et la carte " +
                       "de ses chemins d'attaque. Le sujet de l'exercice l'enverrait à chaque apprenant.\n\n" +
                       "Pseudonymiser remplace les noms, les descriptions et les DN par des pseudonymes. Les objets intégrés, les appartenances, " +
                       "les permissions et les dates restent : l'audit et les chemins d'attaque ne changent pas. Le fichier d'origine n'est pas modifié.",
                       "This domain comes from an export of a real Active Directory and has not been pseudonymized. It holds people's names, " +
                       "descriptions as they were typed (phone numbers, sometimes passwords), the domain name and the map of its attack paths. " +
                       "The lab's subject would send it to every learner.\n\n" +
                       "Pseudonymizing replaces names, descriptions and DNs with pseudonyms. Built-in objects, memberships, permissions and " +
                       "dates stay: the audit and the attack paths do not change. The original file is not modified."),
                text.T("Pseudonymiser", "Pseudonymize"),
                text.T("Garder les vrais noms", "Keep the real names"));
            if (!pseudonymize) return (document, title);
            var pseudonymized = DomainPseudonymizer.Pseudonymize(document, culture).Document;
            return (pseudonymized, pseudonymized.Domain.Name.Split('.')[0]);
        }
    }
}
