using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services
{
    /// <summary>
    /// Les noms de comptes, de groupes et de machines d'un état et du suivant, ramenés aux mêmes : dans un vrai AD, renommer
    /// ou supprimer un compte ne modifie pas les objets qui le citent par son SID. Une comparaison qui lit ces noms passe
    /// par ici pour ne pas y voir un changement de plus.
    /// </summary>
    internal sealed class FollowedNames
    {
        private readonly string _domain;
        private readonly Dictionary<string, string> _renamed;
        private readonly HashSet<string> _gone;
        private readonly HashSet<string> _present;

        public FollowedNames(IEnumerable<(ADObject Before, ADObject After)> pairs, IEnumerable<ADObject> removed, ADObject after)
        {
            _domain = after.Name;
            _present = ADDiffService.Flatten(after).Where(IsPrincipal).Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var kept = pairs.Where(p => IsPrincipal(p.Before)).ToList();
            // Un nom que porte encore un autre objet reste le sien
            var unchanged = kept.Where(p => Same(p.Before.Name, p.After.Name)).Select(p => p.Before.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _renamed = kept.Where(p => !unchanged.Contains(p.Before.Name)).GroupBy(p => p.Before.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().After.Name, StringComparer.OrdinalIgnoreCase);
            _gone = removed.Where(IsPrincipal).Select(o => o.Name).Where(n => !_present.Contains(n) && !_renamed.ContainsKey(n))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static bool IsPrincipal(ADObject o) =>
            o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA;

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Un nom de l'état d'avant, sous son nom d'après ; null si l'objet est supprimé.</summary>
        public string? Before(string name) => _gone.Contains(name) ? null : _renamed.GetValueOrDefault(name, name);

        /// <summary>
        /// Un nom de l'état d'après. Une copie faite avec un SMAD-X plus ancien y garde parfois le nom d'avant : plus aucun
        /// objet ne le porte, il désigne toujours l'objet renommé ou supprimé.
        /// </summary>
        public string? After(string name) => _present.Contains(name) ? name : Before(name);

        /// <summary>Une liste de noms d'un état, « DOMAINE\nom » compris ; null reste null.</summary>
        public static List<string>? Names(IEnumerable<string>? names, Func<string, string?> follow) =>
            names?.Select(n => DomainReferences.MapAccountName(n, follow)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Les SPN des services délégués suivent la machine renommée ; une machine supprimée y reste, comme dans AD.</summary>
        public List<string> Services(IEnumerable<string> spns, Func<string, string?> follow) =>
            spns.Select(s => DomainReferences.MapServiceHost(s, _domain, (_, n) => follow(n) ?? n)).OfType<string>().ToList();
    }
}
