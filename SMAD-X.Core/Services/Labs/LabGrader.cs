using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;
using SMADX.Services.Audit;
using SMADX.Services.AttackPaths;

namespace SMADX.Services.Labs
{
    /// <summary>Résultat d'un objectif : réussi ou non, et pourquoi (pour guider l'apprenant).</summary>
    public sealed record LabObjectiveResult(LabObjective Objective, bool Passed, string Feedback)
    {
        /// <summary>Part atteinte, de 0 à 1 : 1 s'il est atteint ; entre les deux pour un objectif à crédit partiel.</summary>
        public double Fraction { get; init; } = Passed ? 1 : 0;

        /// <summary>Une garde ne rapporte pas de point.</summary>
        public double EarnedPoints => Objective.Guard ? 0 : Math.Round(Objective.Points * Fraction, 2);
    }

    public sealed record LabResult(LabDefinition Lab, IReadOnlyList<LabObjectiveResult> Objectives, AuditReport Audit, DateTime GradedAt)
    {
        /// <summary>Questions de compréhension, dans l'ordre de l'exercice.</summary>
        public IReadOnlyList<LabQuestionResult> Questions { get; init; } = [];

        public double Points => Math.Round(Objectives.Sum(o => o.EarnedPoints) + Questions.Sum(q => q.EarnedPoints), 2);
        public int MaxPoints => Lab.MaxPoints;

        /// <summary>Tous les objectifs du domaine sont atteints (ce qu'obtient le domaine corrigé).</summary>
        public bool ObjectivesCompleted => Objectives.All(o => o.Passed);

        public bool Completed => ObjectivesCompleted && Questions.All(q => q.Passed);
    }

    /// <summary>
    /// Corrige un exercice : chaque objectif est une vérification déclarative évaluée sur le domaine
    /// de l'apprenant, avec l'audit de sécurité et la comparaison avec le domaine de départ.
    /// Une garde violée (le compte vulnérable supprimé au lieu d'être corrigé…) annule les objectifs qui
    /// concernaient l'objet protégé au départ : son constat, les chemins d'attaque qui le traversaient et
    /// les vérifications qui le nomment. La solution brutale ne rapporte donc rien.
    /// <para>
    /// Un objectif à crédit partiel rapporte la part du chemin parcouru depuis le départ : constats ou chemins
    /// levés, score gagné. Les questions sont corrigées par <see cref="LabQuestionGrader"/>.
    /// </para>
    /// </summary>
    public sealed class LabGrader
    {
        private static LocalizationService Loc => LocalizationService.Instance;

        /// <param name="start">Domaine de départ préparé (le même que celui donné à l'apprenant).</param>
        /// <param name="current">Domaine dans son état actuel.</param>
        /// <param name="answers">Réponses aux questions, par identifiant (aucune : les questions valent 0).</param>
        public LabResult Grade(LabDefinition lab, ADObject start, ADObject current, DateTime now, IReadOnlyDictionary<string, LabAnswer>? answers = null)
        {
            var audit = new ADSecurityAuditService().Run(current, now);
            var attackPaths = new Lazy<AttackPathService>(() => new AttackPathService(current, now));
            var context = new AuditContext(current, now);
            var changes = new Lazy<List<ADChangeItem>>(() => ADDiffService.Compare(
                new DomainSnapshot { Root = start }, new DomainSnapshot { Root = current }));

            var lazyAudit = new Lazy<AuditReport>(() => audit);
            var scope = new StartScope(start, now);
            var results = lab.Objectives
                .Select(o =>
                {
                    var (passed, feedback) = Evaluate(o.Check, lazyAudit, context, start, changes, attackPaths);
                    if (passed || !o.Partial || !LabAuthoring.CanBePartial(o.Check))
                        return new LabObjectiveResult(o, passed, feedback);
                    var fraction = Progress(o.Check, scope, audit, attackPaths.Value);
                    return new LabObjectiveResult(o, false, fraction > 0 ? string.Format(Loc["Lab.Feedback.Partial"], feedback, Math.Round(100 * fraction)) : feedback)
                    {
                        Fraction = fraction
                    };
                })
                .ToList();

            var broken = results.Where(r => r.Objective.Guard && !r.Passed).ToList();
            if (broken.Count > 0)
            {
                var culture = Loc.CurrentCulture.Name;
                results = results.Select(r =>
                {
                    if (r.Objective.Guard || r.Fraction == 0) return r;
                    var involved = scope.Involved(r.Objective.Check);
                    var guard = broken.FirstOrDefault(g => Protected(g.Objective.Check).Overlaps(involved));
                    return guard == null ? r : r with
                    {
                        Passed = false,
                        Fraction = 0,
                        Feedback = string.Format(Loc["Lab.Feedback.GuardBroken"], guard.Objective.Title.Resolve(culture), guard.Feedback)
                    };
                }).ToList();
            }
            var questions = lab.Questions.Select(q => LabQuestionGrader.Grade(q, answers?.GetValueOrDefault(q.Id))).ToList();
            return new LabResult(lab, results, audit, now) { Questions = questions };
        }

        /// <summary>
        /// Part du chemin parcouru depuis le départ (0 à 1, jamais 1 pour un objectif non atteint) : constats ou chemins
        /// restants comparés à ceux du départ, ou score gagné vers le score visé.
        /// </summary>
        private static double Progress(LabCheck check, StartScope scope, AuditReport audit, AttackPathService paths)
        {
            if (check.Type == LabCheckType.ScoreAtLeast)
            {
                var startScore = scope.Audit.Score;
                var target = check.Score ?? 100;
                return target <= startScore ? 0 : Math.Clamp((audit.Score - startScore) / (double)(target - startScore), 0, 0.99);
            }
            var atStart = Remaining(check, scope.Audit, scope.Paths);
            var now = Remaining(check, audit, paths);
            return atStart == 0 ? 0 : Math.Clamp(1 - now / (double)atStart, 0, 1);
        }

        /// <summary>Ce qui reste à lever pour une vérification qui se compte : objets en constat, constats, chemins.</summary>
        private static int Remaining(LabCheck check, AuditReport audit, AttackPathService paths) => check.Type switch
        {
            LabCheckType.RuleClear => audit.Findings.Where(f => f.Rule.Id == check.RuleId).Select(f => f.Object.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            LabCheckType.NoFindingAtOrAbove => audit.Findings.Count(f => f.Severity <= (check.Severity ?? AuditSeverity.Critical)),
            LabCheckType.NoAttackPath when check.Object is null => paths.PathsOutsideTier0().Count,
            LabCheckType.NoAttackPath => paths.PathsToDomainControl().Count(p => p.Start.IsAnyUser),
            _ => 0
        };

        /// <summary>Vrai si la vérification est atteinte sur ce domaine (comparé à lui-même pour « non modifié ») : sert à reconnaître les gardes.</summary>
        public static bool IsMet(LabCheck check, ADObject domain, DateTime now)
        {
            var audit = new Lazy<AuditReport>(() => new ADSecurityAuditService().Run(domain, now));
            var paths = new Lazy<AttackPathService>(() => new AttackPathService(domain, now));
            return Evaluate(check, audit, new AuditContext(domain, now), domain, new Lazy<List<ADChangeItem>>(() => new()), paths).Passed;
        }

        /// <summary>Objets que protège une garde : celui qu'elle nomme, ou le mandataire d'une délégation.</summary>
        private static HashSet<string> Protected(LabCheck check) =>
            new[] { check.Object, check.Trustee }.OfType<string>()
                .Where(n => !string.Equals(n, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        /// <summary>Objets qu'une vérification concernait au départ : ceux qu'elle nomme, ses constats et ses chemins d'attaque.</summary>
        private sealed class StartScope(ADObject start, DateTime now)
        {
            private readonly Lazy<AuditReport> _audit = new(() => new ADSecurityAuditService().Run(start, now));
            private readonly Lazy<AttackPathService> _paths = new(() => new AttackPathService(start, now));
            private readonly Lazy<AuditContext> _context = new(() => new AuditContext(start, now));

            public AuditReport Audit => _audit.Value;
            public AttackPathService Paths => _paths.Value;

            public HashSet<string> Involved(LabCheck check)
            {
                var names = new[] { check.Object, check.Group, check.Trustee, check.Target, check.Container, check.Computer }.OfType<string>()
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                switch (check.Type)
                {
                    case LabCheckType.RuleClear:
                        names.UnionWith(_audit.Value.Findings
                            .Where(f => f.Rule.Id == check.RuleId && (check.Object is null || string.Equals(f.Object.Name, check.Object, StringComparison.OrdinalIgnoreCase)))
                            .Select(f => f.Object.Name));
                        break;
                    case LabCheckType.NoFindingAtOrAbove:
                        names.UnionWith(_audit.Value.Findings.Where(f => f.Severity <= (check.Severity ?? AuditSeverity.Critical)).Select(f => f.Object.Name));
                        break;
                    case LabCheckType.ScoreAtLeast:
                        names.UnionWith(_audit.Value.Findings.Select(f => f.Object.Name));
                        break;
                    case LabCheckType.NoAttackPath:
                        IEnumerable<AttackPath> paths = check.Object is null ? _paths.Value.PathsOutsideTier0()
                            : string.Equals(check.Object, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase)
                                ? _paths.Value.PathsToDomainControl().Where(p => p.Start.IsAnyUser)
                            : Find(_context.Value, check) is { } source && _paths.Value.PathFrom(source) is { } path ? [path] : [];
                        foreach (var p in paths)
                            names.UnionWith(new[] { p.Start }.Concat(p.Steps.Select(s => s.To)).Select(n => n.Object?.Name).OfType<string>());
                        break;
                }
                return names;
            }
        }

        private static (bool Passed, string Feedback) Evaluate(LabCheck check, Lazy<AuditReport> lazyAudit,
            AuditContext context, ADObject start, Lazy<List<ADChangeItem>> changes, Lazy<AttackPathService> attackPaths)
        {
            return check.Type switch
            {
                LabCheckType.RuleClear => RuleClear(check, lazyAudit.Value),
                LabCheckType.NoFindingAtOrAbove => NoFindingAtOrAbove(check, lazyAudit.Value),
                LabCheckType.ScoreAtLeast => lazyAudit.Value.Score >= (check.Score ?? 100)
                    ? Ok()
                    : Fail("Lab.Feedback.Score", lazyAudit.Value.Score, check.Score ?? 100),
                LabCheckType.ObjectExists => Find(context, check) != null ? Ok() : Fail("Lab.Feedback.Missing", check.Object!),
                LabCheckType.ObjectAbsent => Find(context, check) == null ? Ok() : Fail("Lab.Feedback.StillPresent", check.Object!),
                LabCheckType.MemberOf => Membership(check, context, expected: true),
                LabCheckType.NotMemberOf => Membership(check, context, expected: false),
                LabCheckType.HasFlag => Flag(check, context, expected: true),
                LabCheckType.NotHasFlag => Flag(check, context, expected: false),
                LabCheckType.TierIs => Find(context, check) is not { } o ? Fail("Lab.Feedback.Missing", check.Object!)
                    : string.Equals(o.Tier, check.Tier, StringComparison.OrdinalIgnoreCase) ? Ok()
                    : Fail("Lab.Feedback.Tier", o.Name, o.Tier ?? "—", check.Tier!),
                LabCheckType.DelegationExists => DelegationExists(check, context),
                LabCheckType.DelegationOnly => DelegationOnly(check, context),
                LabCheckType.NotModified => NotModified(check, start, changes.Value),
                LabCheckType.NoAttackPath => NoAttackPath(check, context, attackPaths.Value),
                LabCheckType.InContainer => InContainer(check, context),
                LabCheckType.GroupScopeIs => FindOfType(context, check.Object, ADObjectType.Group) is not { } g ? Fail("Lab.Feedback.Missing", check.Object!)
                    : (g.GroupScope ?? ADGroupScope.Global) == check.Scope ? Ok()
                    : Fail("Lab.Feedback.GroupScope", g.Name, Loc[$"GroupScope.{g.GroupScope ?? ADGroupScope.Global}"], Loc[$"GroupScope.{check.Scope}"]),
                LabCheckType.GroupCategoryIs => FindOfType(context, check.Object, ADObjectType.Group) is not { } g ? Fail("Lab.Feedback.Missing", check.Object!)
                    : (g.GroupCategory ?? ADGroupCategory.Security) == check.Category ? Ok()
                    : Fail("Lab.Feedback.GroupCategory", g.Name, Loc[$"GroupCategory.{g.GroupCategory ?? ADGroupCategory.Security}"], Loc[$"GroupCategory.{check.Category}"]),
                LabCheckType.GpoLinked => GpoLinked(check, context),
                LabCheckType.PsoAppliesTo => PsoAppliesTo(check, context),
                LabCheckType.GpoApplies => GpoApplies(check, context, expected: true),
                LabCheckType.GpoNotApplies => GpoApplies(check, context, expected: false),
                LabCheckType.ResultantSetting => ResultantSetting(check, context),
                _ => Fail("Lab.Feedback.UnknownCheck", check.Type)
            };
        }

        private static (bool, string) Ok() => (true, Loc["Lab.Feedback.Ok"]);

        private static (bool, string) Fail(string key, params object[] args) => (false, string.Format(Loc[key], args));

        private static ADObject? Find(AuditContext context, LabCheck check, string? name = null) =>
            context.Objects.FirstOrDefault(o =>
                string.Equals(o.Name, name ?? check.Object, StringComparison.OrdinalIgnoreCase) &&
                (check.ObjectType is null || name != null || o.Type == check.ObjectType));

        /// <summary>Objet de ce nom et de ce type (une GPO, une PSO, un groupe), quel que soit le type précisé par la vérification.</summary>
        private static ADObject? FindOfType(AuditContext context, string? name, ADObjectType type) =>
            context.Objects.FirstOrDefault(o => o.Type == type && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Domaine, OU ou conteneur : ce qui peut contenir des objets et recevoir des GPO.</summary>
        public static bool IsContainer(ADObject o) => o.Type is ADObjectType.Domain or ADObjectType.OrganizationalUnit or ADObjectType.Container;

        /// <summary>
        /// Les conteneurs que désigne un nom : par leur nom distinctif (« OU=Paris,OU=Sites,DC=corp,DC=local »), ou par leur
        /// nom. Deux OU peuvent porter le même nom : toutes comptent alors (le validateur le signale au formateur).
        /// </summary>
        public static List<ADObject> FindContainers(IEnumerable<ADObject> objects, string? name) =>
            objects.Where(o => IsContainer(o) && name != null && (string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase)
                                                                   || string.Equals(o.DistinguishedName, name, StringComparison.OrdinalIgnoreCase)))
                   .ToList();

        private static (bool, string) InContainer(LabCheck check, AuditContext context)
        {
            if (Find(context, check) is not { } o) return Fail("Lab.Feedback.Missing", check.Object!);
            var containers = FindContainers(context.Objects, check.Container);
            if (containers.Count == 0) return Fail("Lab.Feedback.Missing", check.Container!);

            // Le parent de chaque objet, tiré de l'arbre : Parent n'est pas toujours rétabli sur un domaine en cours de correction
            var parents = context.Objects.SelectMany(p => p.Children.Select(c => (Child: c, Parent: p)))
                .GroupBy(x => x.Child).ToDictionary(g => g.Key, g => g.First().Parent);
            var parent = parents.GetValueOrDefault(o);
            if (parent != null && containers.Contains(parent)) return Ok();
            for (var above = parent; above != null; above = parents.GetValueOrDefault(above))
                if (containers.Contains(above))
                    return check.Effective ? Ok() : Fail("Lab.Feedback.NotDirectlyInContainer", o.Name, check.Container!, parent!.Name);
            return Fail("Lab.Feedback.NotInContainer", o.Name, check.Container!, parent?.Name ?? "—");
        }

        private static (bool, string) GpoLinked(LabCheck check, AuditContext context)
        {
            if (FindOfType(context, check.Object, ADObjectType.Policy) is not { } gpo) return Fail("Lab.Feedback.Missing", check.Object!);
            var containers = FindContainers(context.Objects, check.Container);
            if (containers.Count == 0) return Fail("Lab.Feedback.Missing", check.Container!);
            if (containers.Any(c => c.IsLinkActive(gpo.Name))) return Ok();
            return containers.Any(c => c.IsLinkDisabled(gpo.Name))
                ? Fail("Lab.Feedback.GpoLinkDisabled", gpo.Name, check.Container!)
                : Fail("Lab.Feedback.GpoNotLinked", gpo.Name, check.Container!);
        }

        private static (bool, string) PsoAppliesTo(LabCheck check, AuditContext context)
        {
            if (FindOfType(context, check.Object, ADObjectType.PasswordSettingsObject) is not { } pso) return Fail("Lab.Feedback.Missing", check.Object!);
            if (Find(context, check, check.Target) is not { } target) return Fail("Lab.Feedback.Missing", check.Target!);
            if (!pso.PSOAppliesTo.Contains(target.Name, StringComparer.OrdinalIgnoreCase)) return Fail("Lab.Feedback.PsoNotApplied", pso.Name, target.Name);
            return target.Type == ADObjectType.Group && !AuditContext.ReceivesPso(target) ? Fail("Lab.Feedback.PsoNoEffect", pso.Name, target.Name) : Ok();
        }

        /// <summary>
        /// La stratégie résultante que vise la vérification : celle d'un ordinateur, ou d'un utilisateur sur un ordinateur.
        /// Les liens de site n'y entrent pas (la correction ne lit que le domaine). Le nom introuvable, sinon.
        /// </summary>
        private static (ResultantPolicyReport? Report, string? Missing) Resultant(LabCheck check, AuditContext context)
        {
            var target = context.Objects.FirstOrDefault(o => o.Type is ADObjectType.User or ADObjectType.Computer && string.Equals(o.Name, check.Target, StringComparison.OrdinalIgnoreCase));
            if (target == null) return (null, check.Target ?? "?");
            if (target.Type == ADObjectType.Computer) return (context.Policies.Resultant(target, null), null);
            return FindOfType(context, check.Computer, ADObjectType.Computer) is { } computer
                ? (context.Policies.Resultant(computer, target), null)
                : (null, check.Computer ?? "?");
        }

        /// <summary>« PC-01 », ou « alice (PC-01) ».</summary>
        private static string Audience(ResultantPolicyReport report) =>
            report.User is { } user ? $"{user.Name} ({report.Computer.Name})" : report.Computer.Name;

        private static (bool, string) GpoApplies(LabCheck check, AuditContext context, bool expected)
        {
            // Une GPO supprimée ne s'applique plus à personne ; une garde la protège si elle doit rester
            var gpo = FindOfType(context, check.Object, ADObjectType.Policy);
            if (gpo == null && expected) return Fail("Lab.Feedback.Missing", check.Object!);
            var (report, missing) = Resultant(check, context);
            if (report == null) return Fail("Lab.Feedback.Missing", missing!);
            var links = (report.User != null ? report.UserLinks : report.ComputerLinks).Where(l => l.Gpo == gpo).ToList();
            var applies = links.Any(l => l.Applies);
            if (applies == expected) return Ok();
            return applies
                ? Fail("Lab.Feedback.GpoApplies", check.Object!, Audience(report))
                : Fail("Lab.Feedback.GpoNotApplies", check.Object!, Audience(report),
                       Loc[$"Gpo.Refusal.{(links.Count > 0 ? links[0].Refusal.ToString() : "NotLinked")}"]);
        }

        private static (bool, string) ResultantSetting(LabCheck check, AuditContext context)
        {
            var (report, missing) = Resultant(check, context);
            if (report == null) return Fail("Lab.Feedback.Missing", missing!);
            if (GpoSettings.Find(check.Setting ?? "") is not { } setting) return Fail("Lab.Feedback.UnknownCheck", check.Setting ?? "?");
            var found = report.Setting(setting.Id);
            if (string.Equals(found?.Value, check.Value, StringComparison.OrdinalIgnoreCase)) return Ok();
            var culture = Loc.CurrentCulture.Name;
            string Text(string? value) => value == null ? Loc["Gpo.NotConfigured"] : setting.Display(value, culture);
            return found == null
                ? Fail("Lab.Feedback.SettingMissing", setting.Name.Resolve(culture), Audience(report), Text(check.Value))
                : Fail("Lab.Feedback.Setting", setting.Name.Resolve(culture), Audience(report), Text(found.Value), found.Winner.Name, Text(check.Value));
        }

        private static (bool, string) RuleClear(LabCheck check, AuditReport audit)
        {
            var remaining = audit.Findings
                .Where(f => f.Rule.Id == check.RuleId && (check.Object is null || string.Equals(f.Object.Name, check.Object, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            return remaining.Count == 0
                ? Ok()
                : Fail("Lab.Feedback.RuleRemaining", check.RuleId!, string.Join(", ", remaining.Select(f => f.Object.Name).Distinct()));
        }

        private static (bool, string) NoFindingAtOrAbove(LabCheck check, AuditReport audit)
        {
            var threshold = check.Severity ?? AuditSeverity.Critical;
            var remaining = audit.Findings.Where(f => f.Severity <= threshold).ToList();
            return remaining.Count == 0
                ? Ok()
                : Fail("Lab.Feedback.FindingsRemaining", remaining.Count, string.Join(", ", remaining.Select(f => f.Rule.Id).Distinct()));
        }

        private static (bool, string) Membership(LabCheck check, AuditContext context, bool expected)
        {
            if (Find(context, check) is not { } member) return Fail("Lab.Feedback.Missing", check.Object!);
            var group = context.Group(check.Group!);
            var isMember = group != null && (check.Effective
                ? context.EffectiveGroups(member).Contains(group)
                : member.MemberOf.Contains(group.Name, StringComparer.OrdinalIgnoreCase));
            if (isMember == expected) return Ok();
            return expected
                ? Fail("Lab.Feedback.NotMember", member.Name, check.Group!)
                : Fail("Lab.Feedback.StillMember", member.Name, check.Group!);
        }

        private static (bool, string) Flag(LabCheck check, AuditContext context, bool expected)
        {
            if (Find(context, check) is not { } o) return Fail("Lab.Feedback.Missing", check.Object!);
            var flag = check.Flag ?? ADAccountFlags.None;
            return o.AccountFlags.HasFlag(flag) == expected
                ? Ok()
                : Fail(expected ? "Lab.Feedback.FlagMissing" : "Lab.Feedback.FlagPresent", o.Name, flag);
        }

        private static IEnumerable<(ADObject Target, ADDelegation Delegation)> DirectDelegations(AuditContext context, string trustee) =>
            context.Objects.SelectMany(o => o.Delegations
                .Where(d => !d.IsInherited && string.Equals(d.TrusteeName, trustee, StringComparison.OrdinalIgnoreCase))
                .Select(d => (o, d)));

        private static (bool, string) DelegationExists(LabCheck check, AuditContext context)
        {
            var found = DirectDelegations(context, check.Trustee!)
                .Any(x => string.Equals(x.Target.Name, check.Target, StringComparison.OrdinalIgnoreCase) && x.Delegation.RightCategory == check.RightCategory);
            return found ? Ok() : Fail("Lab.Feedback.DelegationMissing", check.Trustee!, check.RightCategory!, check.Target!);
        }

        private static (bool, string) DelegationOnly(LabCheck check, AuditContext context)
        {
            var delegations = DirectDelegations(context, check.Trustee!).ToList();
            if (delegations.Count == 0) return Fail("Lab.Feedback.NoDelegation", check.Trustee!);

            var allowed = check.AllowedCategories ?? new List<RightCategory>();
            var extra = delegations.Where(x => !allowed.Contains(x.Delegation.RightCategory)).ToList();
            return extra.Count == 0
                ? Ok()
                : Fail("Lab.Feedback.DelegationExtra", check.Trustee!,
                    string.Join(", ", extra.Select(x => $"{x.Delegation.RightCategory} ({x.Delegation.Right}) → {x.Target.Name}")));
        }

        private static (bool, string) NotModified(LabCheck check, ADObject start, List<ADChangeItem> changes)
        {
            var original = Flatten(start).FirstOrDefault(o => string.Equals(o.Name, check.Object, StringComparison.OrdinalIgnoreCase)
                                                              && (check.ObjectType is null || o.Type == check.ObjectType));
            if (original == null) return Fail("Lab.Feedback.Missing", check.Object!);

            var touched = changes.Where(c => string.Equals(c.DistinguishedName, original.DistinguishedName, StringComparison.OrdinalIgnoreCase)
                                             || string.Equals(c.PreviousDistinguishedName, original.DistinguishedName, StringComparison.OrdinalIgnoreCase)).ToList();
            return touched.Count == 0
                ? Ok()
                : Fail("Lab.Feedback.Modified", original.Name,
                    string.Join(", ", touched.Select(c => c.ChangeType == ChangeType.Removed ? Loc["Lab.Feedback.Removed"] : c.ChangedFieldsSummary)));
        }

        private static (bool, string) NoAttackPath(LabCheck check, AuditContext context, AttackPathService service)
        {
            AttackPath? remaining;
            if (check.Object is null)
                remaining = service.PathsOutsideTier0().FirstOrDefault();
            else if (string.Equals(check.Object, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase))
                remaining = service.PathsToDomainControl().FirstOrDefault(p => p.Start.IsAnyUser);
            else if (Find(context, check) is { } source)
                remaining = service.PathFrom(source);
            else
                return Fail("Lab.Feedback.Missing", check.Object);

            return remaining == null
                ? Ok()
                : Fail("Lab.Feedback.AttackPathRemaining", remaining.Start.Label,
                    string.Join(" → ", new[] { remaining.Start.Label }.Concat(remaining.Steps.Select(s => s.To.Label))));
        }

        private static IEnumerable<ADObject> Flatten(ADObject root) =>
            new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }
}
