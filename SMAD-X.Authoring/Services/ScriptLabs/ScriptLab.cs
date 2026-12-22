using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using SMADX.Models;

namespace SMADX.Services.ScriptLabs
{
    /// <summary>
    /// Un exercice de script PowerShell : l'énoncé et son domaine, que les élèves reçoivent ; le corrigé et un second
    /// domaine, qu'ils ne voient pas. Une réponse est juste si elle fait la même chose que le corrigé sur le domaine caché.
    /// </summary>
    public sealed record ScriptLab(string Title, string Statement, string Solution, ADRootDocument Domain, ADRootDocument Hidden, bool French)
    {
        public string T(string french, string english) => French ? french : english;
    }

    /// <summary>Le second domaine : la même organisation sous d'autres noms, avec d'autres nombres de comptes.</summary>
    public static class HiddenDomain
    {
        /// <summary>
        /// Fabrique le domaine caché. Les noms que l'énoncé cite restent (la question porte sur eux) ; le corrigé, lui,
        /// n'est pas lu : un nom écrit en dur dans le corrigé doit échouer à l'essai.
        /// </summary>
        public static ADRootDocument Build(ADRootDocument document, string statement, bool french, int seed)
        {
            var options = ADDataService.SerializerOptions;
            var copy = JsonSerializer.Deserialize<ADRootDocument>(JsonSerializer.Serialize(document, options), options)!;
            var number = 0;
            foreach (var parent in Flatten(copy.Domain).ToList())
            {
                // Un compte de plus par sorte de compte (même OU, mêmes options, mêmes groupes) : les nombres changent, pas les cas
                var kinds = parent.Children
                    .Where(o => o.Type is ADObjectType.User or ADObjectType.Computer && !DomainPseudonymizer.IsBuiltInName(o.Name) && !IsDomainController(o))
                    .GroupBy(o => (o.Type, o.AccountFlags, string.IsNullOrEmpty(o.Description), string.Join(";", o.MemberOf.Order(StringComparer.OrdinalIgnoreCase))))
                    .Select(g => g.First()).ToList();
                foreach (var model in kinds)
                {
                    var added = JsonSerializer.Deserialize<ADObject>(JsonSerializer.Serialize(model, options), options)!;
                    added.Id = Guid.NewGuid();
                    added.Name = $"smadx-{++number}-{seed}";
                    added.DistinguishedName = $"CN={added.Name},{parent.DistinguishedName}";
                    // Un SPN est unique dans la forêt
                    added.ServicePrincipalNames.Clear();
                    added.Children.Clear();
                    parent.Children.Add(added);
                }
            }
            return DomainPseudonymizer.RenameAll(copy, CitedNames(document, statement), french ? "fr-FR" : "en-US", seed);
        }

        /// <summary>Les objets du domaine que le texte nomme, hors objets intégrés.</summary>
        public static IReadOnlyList<string> CitedNames(ADRootDocument document, string text) =>
            Flatten(document.Domain).Where(o => o.Type != ADObjectType.Domain).Select(o => o.Name)
                .Where(n => n is { Length: > 1 } && !DomainPseudonymizer.IsBuiltInName(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => Regex.IsMatch(text, $@"(?<![\w-]){Regex.Escape(n)}(?![\w-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                .Order(StringComparer.CurrentCultureIgnoreCase).ToList();

        internal static bool IsDomainController(ADObject o) =>
            o.Type == ADObjectType.Computer && o.DistinguishedName?.Contains("OU=Domain Controllers,", StringComparison.OrdinalIgnoreCase) == true;

        internal static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
