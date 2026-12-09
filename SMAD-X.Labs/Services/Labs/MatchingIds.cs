using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SMADX.Models;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Identifiants des éléments et des propositions d'une association. Le sujet distribué garde ces identifiants (il
    /// retire seulement les réponses et mélange les propositions) : des identifiants qui suivent l'ordre des paires
    /// (p1↔a, p2↔b…) donneraient le corrigé à qui ouvre le sujet dans un éditeur. Studio les tire donc au hasard.
    /// </summary>
    public static partial class MatchingIds
    {
        /// <summary>Lettres et chiffres sans ambiguïté de lecture (ni l, ni o, ni 0, ni 1).</summary>
        private const string Alphabet = "abcdefghijkmnpqrstuvwxyz23456789";

        /// <summary>Longueur des identifiants tirés.</summary>
        public const int Length = 5;

        /// <summary>Un identifiant tiré au hasard, absent de <paramref name="used"/> (sans tenir compte de la casse).</summary>
        public static string Random(IEnumerable<string> used)
        {
            var taken = used.ToHashSet(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                var id = new string(RandomNumberGenerator.GetItems<char>(Alphabet, Length));
                if (!taken.Contains(id)) return id;
            }
        }

        /// <summary>
        /// L'association se devine à ses identifiants : les éléments sont numérotés (p1, p2…), les propositions lettrées
        /// (a, b… puis c27, c28…), et en rangeant les éléments par numéro, leurs propositions arrivent dans l'ordre des
        /// lettres. C'est le cas des paires créées par Studio avant la version qui tire les identifiants au hasard, avec ou
        /// sans intrus.
        /// </summary>
        public static bool IsGuessable(LabQuestion question)
        {
            if (question.Kind != LabQuestionKind.Matching || question.Prompts is not { Count: >= 2 } prompts) return false;
            var ranks = new List<(int Prompt, int Choice)>();
            foreach (var prompt in prompts)
            {
                if (PromptRank(prompt.Id) is not { } p || ChoiceRank(prompt.Match) is not { } c) return false;
                ranks.Add((p, c));
            }
            var ordered = ranks.OrderBy(r => r.Prompt).Select(r => r.Choice).ToList();
            return ordered.Zip(ordered.Skip(1)).All(pair => pair.First < pair.Second);
        }

        /// <summary>
        /// Avertissement du validateur pour une association d'examen qui se devine à ses identifiants (hors examen, le
        /// fichier distribué contient de toute façon le corrigé).
        /// </summary>
        public static string GuessableWarning(string culture) =>
            culture.StartsWith("en", StringComparison.OrdinalIgnoreCase)
                ? "The identifiers of this matching question follow the order of the pairs (p1↔a, p2↔b…): the subject handed out gives away the answer key. Before handing out the subject, click Renumber the pairs under the question, in Studio: it draws new identifiers at random."
                : "Les identifiants de cette association suivent l'ordre des paires (p1↔a, p2↔b…) : le sujet distribué laisse deviner le corrigé. Avant de distribuer le sujet, cliquez sur Renuméroter les paires, sous la question, dans Studio : il tire de nouveaux identifiants au hasard.";

        /// <summary>« p3 » → 3 ; null pour un autre identifiant.</summary>
        private static int? PromptRank(string? id) =>
            id != null && PromptPattern().Match(id) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? n : null;

        /// <summary>« c » → 3, « c28 » → 28 (après z, Studio numérotait c27, c28…) ; null pour un autre identifiant.</summary>
        private static int? ChoiceRank(string? id) =>
            id == null ? null
            : id.Length == 1 && char.IsAsciiLetter(id[0]) ? char.ToLowerInvariant(id[0]) - 'a' + 1
            : ChoicePattern().Match(id) is { Success: true } m && int.TryParse(m.Groups[1].Value, out var n) ? n
            : null;

        [GeneratedRegex(@"^p(\d{1,4})$", RegexOptions.IgnoreCase)]
        private static partial Regex PromptPattern();

        [GeneratedRegex(@"^c(\d{1,4})$", RegexOptions.IgnoreCase)]
        private static partial Regex ChoicePattern();
    }
}
