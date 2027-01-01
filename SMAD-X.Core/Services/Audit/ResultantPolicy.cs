using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services.Audit
{
    /// <summary>Où une GPO est liée.</summary>
    public enum GpoLinkLevel
    {
        Site,
        Domain,
        OrganizationalUnit
    }

    /// <summary>Pourquoi une GPO liée ne s'applique pas.</summary>
    public enum GpoRefusal
    {
        /// <summary>Elle s'applique.</summary>
        None,
        /// <summary>Une OU plus proche bloque l'héritage, et le lien n'est pas appliqué (« Enforced »).</summary>
        InheritanceBlocked,
        /// <summary>L'utilisateur ou l'ordinateur n'est pas dans le filtrage de sécurité.</summary>
        SecurityFiltering,
        /// <summary>L'utilisateur est visé, mais l'ordinateur, qui lit la GPO à sa place, n'en a pas le droit (MS16-072).</summary>
        ComputerCannotRead,
        /// <summary>Le filtre WMI ne vise pas l'ordinateur.</summary>
        WmiFilter,
        /// <summary>La même GPO s'applique déjà par un lien plus prioritaire.</summary>
        AlreadyApplied,
        /// <summary>Le lien est désactivé.</summary>
        LinkDisabled,
        /// <summary>La GPO est désactivée, en entier ou pour cette moitié (ordinateur ou utilisateur).</summary>
        GpoDisabled
    }

    /// <summary>
    /// Un lien de GPO qui concerne un utilisateur ou un ordinateur, et son sort. <paramref name="BlockedBy"/> : le conteneur
    /// qui bloque l'héritage. <paramref name="FromComputer"/> : lien de l'ordinateur, ajouté par le traitement en boucle.
    /// </summary>
    public sealed record GpoLinkResult(ADObject Gpo, IGpoLinkHolder Holder, GpoLinkLevel Level, int Order, bool Enforced,
                                       GpoRefusal Refusal, ADObject? BlockedBy = null, bool FromComputer = false)
    {
        public bool Applies => Refusal == GpoRefusal.None;

        public string HolderName => Holder switch
        {
            ADObject o => o.Name,
            ADSite s => s.Name,
            _ => ""
        };
    }

    /// <summary>Valeur d'un paramètre dans une GPO.</summary>
    public sealed record GpoValue(ADObject Gpo, string Value);

    /// <summary>Un paramètre effectif : sa valeur, la GPO qui l'emporte et celles qu'elle bat, de la plus à la moins prioritaire.</summary>
    public sealed record ResultantSetting(GpoSetting Setting, string Value, ADObject Winner, IReadOnlyList<GpoValue> Overridden);

    /// <summary>
    /// Le jeu de stratégie résultant d'un utilisateur sur un ordinateur (l'équivalent de gpresult) : les liens de chaque
    /// moitié, du plus prioritaire au moins prioritaire, et les paramètres qui en sortent.
    /// </summary>
    /// <param name="Loopback">Mode du traitement en boucle (<see cref="GpoSetting.Merge"/> ou <see cref="GpoSetting.Replace"/>), null sans.</param>
    public sealed record ResultantPolicyReport(ADObject Computer, ADObject? User, ADSite? Site, string? Loopback,
                                               IReadOnlyList<GpoLinkResult> ComputerLinks, IReadOnlyList<GpoLinkResult> UserLinks,
                                               IReadOnlyList<ResultantSetting> Settings)
    {
        public ResultantSetting? Setting(string id) => Settings.FirstOrDefault(s => s.Setting.Id == id);

        /// <summary>La GPO s'applique-t-elle à l'une des deux moitiés ?</summary>
        public bool Applies(string gpo, GpoSettingSide side) =>
            (side == GpoSettingSide.Computer ? ComputerLinks : UserLinks).Any(l => l.Applies && string.Equals(l.Gpo.Name, gpo, StringComparison.OrdinalIgnoreCase));
    }

    public sealed partial class GroupPolicyEffects
    {
        /// <summary>
        /// Liens qui concernent la cible, du plus prioritaire au moins prioritaire. Une GPO passe dans l'ordre site, domaine,
        /// OU, et la dernière l'emporte : l'OU la plus proche vient donc en tête. Un lien appliqué passe devant tous les liens
        /// ordinaires et, entre eux, le plus haut placé l'emporte (site, domaine, OU). Le conteneur le plus proche qui bloque
        /// l'héritage écarte les liens ordinaires placés au-dessus de lui, site compris ; ses propres liens s'appliquent.
        /// </summary>
        /// <param name="target">Celui dont la place dans l'annuaire donne les liens.</param>
        /// <param name="account">Celui que vise le filtrage de sécurité : la cible, ou l'utilisateur en traitement en boucle.</param>
        private List<GpoLinkResult> Links(ADObject target, ADObject account, ADObject computer, ADSite? site, bool fromComputer, ISet<ADObject> applied, GpoSettingSide side)
        {
            var containers = new List<ADObject>();
            for (var container = target.Parent; container != null; container = container.Parent) containers.Add(container);
            var block = containers.FindIndex(c => c.BlockGpoInheritance);

            var holders = containers.Select((c, i) => (Holder: (IGpoLinkHolder)c, Level: c.Type == ADObjectType.Domain ? GpoLinkLevel.Domain : GpoLinkLevel.OrganizationalUnit,
                                                       Blocked: block >= 0 && i > block)).ToList();
            if (site != null) holders.Add((site, GpoLinkLevel.Site, block >= 0));

            var result = new List<GpoLinkResult>();
            void AddAll((IGpoLinkHolder Holder, GpoLinkLevel Level, bool Blocked) from, bool enforced)
            {
                for (var i = 0; i < from.Holder.LinkedGPOs.Count; i++)
                {
                    var name = from.Holder.LinkedGPOs[i];
                    if (from.Holder.IsEnforced(name) != enforced || !_gpos.TryGetValue(name, out var gpo)) continue;
                    var refusal = from.Holder.IsLinkDisabled(name) ? GpoRefusal.LinkDisabled
                        : !enforced && from.Blocked ? GpoRefusal.InheritanceBlocked
                        : IsDisabled(gpo, side) ? GpoRefusal.GpoDisabled
                        : applied.Contains(gpo) ? GpoRefusal.AlreadyApplied
                        : !IsTarget(gpo.GpoAppliesTo, account) ? GpoRefusal.SecurityFiltering
                        : account != computer && !IsTarget(gpo.GpoAppliesTo, computer) && !IsReader(gpo, computer) ? GpoRefusal.ComputerCannotRead
                        : !Targets(gpo, computer) ? GpoRefusal.WmiFilter
                        : GpoRefusal.None;
                    if (refusal == GpoRefusal.None) applied.Add(gpo);
                    result.Add(new GpoLinkResult(gpo, from.Holder, from.Level, i + 1, enforced, refusal,
                                                 refusal == GpoRefusal.InheritanceBlocked ? containers[block] : null, fromComputer));
                }
            }
            foreach (var holder in Enumerable.Reverse(holders)) AddAll(holder, true);
            foreach (var holder in holders) AddAll(holder, false);
            return result;
        }

        private static bool IsDisabled(ADObject gpo, GpoSettingSide side) => gpo.GpoStatus switch
        {
            GpoStatus.AllSettingsDisabled => true,
            GpoStatus.UserSettingsDisabled => side == GpoSettingSide.User,
            GpoStatus.ComputerSettingsDisabled => side == GpoSettingSide.Computer,
            _ => false
        };

        /// <summary>
        /// Jeu de stratégie résultant. La partie utilisateur suit la place de l'utilisateur ; le traitement en boucle, réglé
        /// dans la partie ordinateur, la remplace par celle de l'ordinateur (Remplacer) ou fait passer celle-ci devant (Fusionner).
        /// </summary>
        /// <param name="site">Site de l'ordinateur, qui donne les liens de site ; null : liens de site ignorés.</param>
        public ResultantPolicyReport Resultant(ADObject computer, ADObject? user, ADSite? site = null)
        {
            var computerLinks = Links(computer, computer, computer, site, false, new HashSet<ADObject>(), GpoSettingSide.Computer);
            var settings = Settle(computerLinks, GpoSettingSide.Computer);
            var loopback = settings.FirstOrDefault(s => s.Setting.Id == GpoSettings.LoopbackId)?.Value;

            var userLinks = new List<GpoLinkResult>();
            if (user != null)
            {
                var applied = new HashSet<ADObject>();
                if (loopback != null) userLinks.AddRange(Links(computer, user, computer, site, true, applied, GpoSettingSide.User));
                if (loopback != GpoSetting.Replace) userLinks.AddRange(Links(user, user, computer, site, false, applied, GpoSettingSide.User));
                settings.AddRange(Settle(userLinks, GpoSettingSide.User));
            }
            return new ResultantPolicyReport(computer, user, site, loopback, computerLinks, userLinks, settings);
        }

        /// <summary>
        /// Paramètres d'une moitié : la GPO la plus prioritaire qui définit un paramètre l'emporte. Les autres paramètres des
        /// GPO moins prioritaires s'ajoutent : une GPO n'en efface pas une autre, elle ne la contredit que là où elle parle.
        /// </summary>
        private static List<ResultantSetting> Settle(IEnumerable<GpoLinkResult> links, GpoSettingSide side)
        {
            var gpos = links.Where(l => l.Applies).Select(l => l.Gpo).ToList();
            return GpoSettings.All.Where(s => s.Side == side)
                .Select(s => (Setting: s, Values: gpos.Where(g => g.GpoSettings?.ContainsKey(s.Id) == true)
                                                      .Select(g => new GpoValue(g, g.GpoSettings![s.Id])).ToList()))
                .Where(s => s.Values.Count > 0)
                .Select(s => new ResultantSetting(s.Setting, s.Values[0].Value, s.Values[0].Gpo, s.Values.Skip(1).ToList()))
                .ToList();
        }

        /// <summary>Droit Lire sur la GPO sans celui de l'appliquer. Les contrôleurs de domaine lisent toutes les GPO.</summary>
        private bool IsReader(ADObject gpo, ADObject computer) =>
            AuditContext.IsDomainController(computer) || gpo.GpoReadableBy is { } readers && IsTarget(readers, computer);

        /// <summary>
        /// Une liste de filtrage vise-t-elle le compte : par son nom, par l'un de ses groupes de sécurité, imbriqués ou non,
        /// ou par son groupe principal ? Null : Authenticated Users, donc tout le monde.
        /// </summary>
        private bool IsTarget(ICollection<string>? principals, ADObject account)
        {
            if (principals == null) return true;
            HashSet<string>? names = null;
            foreach (var principal in principals)
            {
                var name = principal[(principal.LastIndexOf('\\') + 1)..];
                if (Everyone.Contains(name) || (names ??= Names(account)).Contains(name)) return true;
            }
            return false;
        }

        /// <summary>
        /// Le compte et ses groupes, tels que son jeton les porte : groupe principal compris (SMAD-X ne l'inscrit pas dans
        /// MemberOf), groupes de distribution exclus.
        /// </summary>
        private HashSet<string> Names(ADObject account)
        {
            var primary = account.Type == ADObjectType.User ? "Domain Users"
                : AuditContext.IsDomainController(account) ? "Domain Controllers" : "Domain Computers";
            var groups = _context.EffectiveGroups(account).AsEnumerable();
            if (_context.Group(primary) is { } group) groups = groups.Concat(_context.EffectiveGroups(group));
            var names = groups.Where(g => g.GroupCategory != ADGroupCategory.Distribution).Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            names.Add(_context.BuiltIn.Local(primary));
            names.Add(account.Name);
            return names;
        }

        /// <summary>
        /// Site d'un ordinateur : celui du document, celui qui le cite parmi ses contrôleurs, sinon le seul du domaine. Null
        /// quand rien ne le dit : dans un vrai AD, c'est l'adresse IP du poste, rapprochée des sous-réseaux.
        /// </summary>
        public static ADSite? SiteOf(ADObject computer, ADSitesTopology? topology) =>
            topology == null ? null
            : topology.Sites.FirstOrDefault(s => string.Equals(s.Name, computer.SiteName, StringComparison.OrdinalIgnoreCase))
              ?? topology.Sites.FirstOrDefault(s => s.DomainControllers.Any(dc => string.Equals(dc.Split('.')[0], computer.Name, StringComparison.OrdinalIgnoreCase)))
              ?? (topology.Sites.Count == 1 ? topology.Sites[0] : null);
    }
}
