using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services
{
    /// <summary>Une commande PowerShell et ce qu'elle fait, en une phrase.</summary>
    public sealed record PowerShellCommand(string Explanation, string Command);

    /// <summary>
    /// Les commandes d'une série de changements, dans un ordre où elles s'enchaînent, et les changements qui n'ont pas de
    /// commande simple, avec l'endroit où ils se font.
    /// </summary>
    public sealed record PowerShellTranslation(IReadOnlyList<PowerShellCommand> Commands, IReadOnlyList<string> WithoutCommand)
    {
        public string Script => string.Join("\r\n", Commands.Select(c => $"# {c.Explanation}\r\n{c.Command}"));
    }

    /// <summary>
    /// « En PowerShell » : les commandes des modules ActiveDirectory et GroupPolicy qui, sur un vrai domaine, feraient ce que
    /// l'utilisateur a fait entre deux états. Du texte à lire et à copier : SMAD-X n'exécute rien. Tout vient de la
    /// comparaison des deux états : on y lit ce qui a été fait, jamais ce qu'il aurait fallu faire.
    /// </summary>
    public static class PowerShellCommands
    {
        public static PowerShellTranslation Translate(ADObject before, ADObject after, string culture)
        {
            var writer = new Writer(before, after, !culture.StartsWith("en", StringComparison.OrdinalIgnoreCase));
            writer.Run();
            return new(writer.Commands, writer.Without.Distinct().ToList());
        }

        /// <summary>Un objet pendant le déroulé des commandes : son nom et sa place du moment donnent son DN du moment.</summary>
        private sealed class Node(string rdn, Node? parent)
        {
            public string Rdn = rdn;
            public Node? Parent = parent;
            public string Dn => Parent is null ? Rdn : $"{Rdn},{Parent.Dn}";
        }

        private sealed class Writer
        {
            public readonly List<PowerShellCommand> Commands = [];
            public readonly List<string> Without = [];

            private readonly bool _french;
            private readonly ADObject _after;
            private readonly BuiltInNames _builtIn;
            private readonly List<(ADObject? Before, ADObject After)> _objects;
            private readonly List<ADObject> _removed;
            private readonly Dictionary<ADObject, Node> _nodes = [];
            private readonly Dictionary<ADObject, ADObject> _beforeOf;
            /// <summary>Un compte renommé ou supprimé est suivi par son SID : rien à taper pour ce qui le cite.</summary>
            private readonly FollowedNames _names;

            public Writer(ADObject before, ADObject after, bool french)
            {
                _french = french;
                _after = after;
                _builtIn = new BuiltInNames(ADDiffService.Flatten(after));
                var (pairs, removed, _) = ADDiffService.Pair(ADDiffService.Flatten(before).ToList(), ADDiffService.Flatten(after).ToList());
                _beforeOf = pairs.ToDictionary(p => p.After, p => p.Before);
                _removed = removed;
                _names = new FollowedNames(pairs, removed, after);
                Place(before, null);
                // Le parcours de l'état final passe par un parent avant ses enfants : une OU existe quand on y crée un compte
                _objects = ADDiffService.Flatten(after).Select(o => (_beforeOf.GetValueOrDefault(o), o)).ToList();
                foreach (var (was, now) in _objects)
                    if (was != null) _nodes[now] = _nodes[was];
            }

            private void Place(ADObject o, Node? parent)
            {
                // Le DN d'un domaine importé fait foi : le nom de SMAD-X y est le nom d'ouverture de session, pas le CN
                var node = _nodes[o] = new Node(parent is null ? DomainDn(o) : FirstRdn(o.DistinguishedName) ?? Rdn(o), parent);
                foreach (var child in o.Children) Place(child, node);
            }

            private static string DomainDn(ADObject domain) => string.Join(",", domain.Name.Split('.').Select(p => "DC=" + p));

            private static string Rdn(ADObject o) =>
                (o.Type == ADObjectType.OrganizationalUnit ? "OU=" : "CN=") + Escape(o.Name);

            private static string Escape(string name)
            {
                var text = string.Concat(name.Select(c => c is ',' or '+' or '"' or '\\' or '<' or '>' or ';' or '=' ? "\\" + c : c.ToString()));
                return text.StartsWith('#') ? "\\" + text : text;
            }

            private static string? FirstRdn(string dn)
            {
                for (var i = 0; i < dn.Length; i++)
                {
                    if (dn[i] == '\\') i++;
                    else if (dn[i] == ',') return dn[..i];
                }
                return null;
            }

            private string T(string fr, string en) => _french ? fr : en;
            private static string Q(string? text) => PowerShellText.Quote(text);
            private void Add(string fr, string en, string command) => Commands.Add(new(T(fr, en).ReplaceLineEndings(" "), command));

            private static bool IsAccount(ADObjectType t) => t is ADObjectType.User or ADObjectType.Computer or ADObjectType.GMSA;

            /// <summary>Le nom d'ouverture de session : ce que -Identity accepte, avec le DN. « $ » finit celui d'une machine.</summary>
            private static string Sam(ADObject o) => o.Type is ADObjectType.Computer or ADObjectType.GMSA ? o.Name + "$" : o.Name;

            private string Identity(ADObject o) =>
                Q(o.Type is ADObjectType.Group || IsAccount(o.Type) ? Sam(o) : o.Type is ADObjectType.PasswordSettingsObject ? o.Name : _nodes[o].Dn);

            private static string Noun(ADObjectType type) => type switch
            {
                ADObjectType.User => "ADUser",
                ADObjectType.Group => "ADGroup",
                ADObjectType.Computer => "ADComputer",
                ADObjectType.GMSA => "ADServiceAccount",
                ADObjectType.OrganizationalUnit => "ADOrganizationalUnit",
                ADObjectType.PasswordSettingsObject => "ADFineGrainedPasswordPolicy",
                _ => "ADObject"
            };

            public void Run()
            {
                foreach (var (was, now) in _objects)
                {
                    if (was == null) Create(now);
                    else Relocate(was, now);
                }
                foreach (var (was, now) in _objects) Account(was, now);
                Memberships();
                foreach (var (was, now) in _objects) Policy(was, now);
                foreach (var (was, now) in _objects) Links(was, now);
                foreach (var (was, now) in _objects) Subjects(was, now);
                Domain();
                Remove();
                foreach (var (was, now) in _objects) NoCommand(was, now);
            }

            // ── Créer, renommer, déplacer, supprimer ──────────────────────────

            private void Create(ADObject o)
            {
                var parent = o.Parent != null && _nodes.TryGetValue(o.Parent, out var found) ? found : _nodes[_after];
                _nodes[o] = new Node(Rdn(o), parent);
                var path = $"-Path {Q(parent.Dn)}";
                var description = Plain(o.Description) is { Length: > 0 } text ? $" -Description {Q(text)}" : "";
                switch (o.Type)
                {
                    case ADObjectType.OrganizationalUnit:
                        Add($"Créer l'OU {o.Name}", $"Create the OU {o.Name}", $"New-ADOrganizationalUnit -Name {Q(o.Name)} {path}{description}");
                        break;
                    case ADObjectType.Container:
                        Add($"Créer le conteneur {o.Name}", $"Create the container {o.Name}", $"New-ADObject -Type container -Name {Q(o.Name)} {path}{description}");
                        break;
                    case ADObjectType.Group:
                        Add($"Créer le groupe {o.Name}", $"Create the group {o.Name}",
                            $"New-ADGroup -Name {Q(o.Name)} -SamAccountName {Q(o.Name)} -GroupScope {o.GroupScope ?? ADGroupScope.Global} -GroupCategory {o.GroupCategory ?? ADGroupCategory.Security} {path}{description}");
                        break;
                    case ADObjectType.User:
                        // Sans mot de passe, New-ADUser crée un compte désactivé : l'activer d'un coup demande les deux
                        var enabled = !o.AccountFlags.HasFlag(ADAccountFlags.AccountDisabled);
                        var password = enabled ? $" -AccountPassword (Read-Host -AsSecureString {Q(T("Mot de passe de ", "Password of ") + o.Name)}) -Enabled $true" : "";
                        Add(enabled ? $"Créer l'utilisateur {o.Name} et l'activer, avec le mot de passe tapé" : $"Créer l'utilisateur {o.Name}, désactivé",
                            enabled ? $"Create the user {o.Name} and enable it, with the password you type" : $"Create the user {o.Name}, disabled",
                            $"New-ADUser -Name {Q(o.Name)} -SamAccountName {Q(o.Name)} -UserPrincipalName {Q($"{o.Name.Replace(' ', '.')}@{_after.Name}")} {path}{description}{password}");
                        break;
                    case ADObjectType.Computer:
                        Add($"Créer le compte d'ordinateur {o.Name}", $"Create the computer account {o.Name}",
                            $"New-ADComputer -Name {Q(o.Name)} -SamAccountName {Q(Sam(o))} {path}{description}");
                        break;
                    case ADObjectType.GMSA:
                        Add($"Créer le compte de service géré {o.Name}", $"Create the managed service account {o.Name}",
                            $"New-ADServiceAccount -Name {Q(o.Name)} -DNSHostName {Q($"{o.Name}.{_after.Name}")} {path}{description}");
                        break;
                    case ADObjectType.Policy:
                        Add($"Créer la GPO {o.Name}", $"Create the GPO {o.Name}",
                            $"New-GPO -Name {Q(o.Name)}{(Plain(o.Description) is { Length: > 0 } comment ? $" -Comment {Q(comment)}" : "")}");
                        break;
                    case ADObjectType.PasswordSettingsObject:
                        Add($"Créer la stratégie de mot de passe affinée {o.Name}", $"Create the fine-grained password policy {o.Name}",
                            $"New-ADFineGrainedPasswordPolicy -Name {Q(o.Name)} -Precedence {o.PSOPrecedence ?? 10}{PasswordArguments(null, o)}{description}");
                        break;
                    default:
                        Without.Add(T($"{o.Name} : ajouté ({o.Type}).", $"{o.Name}: added ({o.Type})."));
                        break;
                }
            }

            private void Relocate(ADObject was, ADObject now)
            {
                var node = _nodes[now];
                if (node.Parent == null) return; // le domaine ne se renomme pas d'une commande

                var target = now.Parent != null ? _nodes[now.Parent] : node.Parent;
                if (target != node.Parent)
                {
                    if (now.Type is ADObjectType.Policy or ADObjectType.PasswordSettingsObject) node.Parent = target; // leur place est fixe dans un vrai AD
                    else
                    {
                        var isOu = now.Type == ADObjectType.OrganizationalUnit;
                        if (isOu) Protect(now, false);
                        Add($"Déplacer {was.Name}", $"Move {was.Name}", $"Move-ADObject -Identity {Q(node.Dn)} -TargetPath {Q(target.Dn)}");
                        node.Parent = target;
                        if (isOu) Protect(now, true);
                    }
                }

                if (!string.Equals(was.Name, now.Name, StringComparison.Ordinal))
                {
                    var (fr, en) = ($"Renommer {was.Name} en {now.Name}", $"Rename {was.Name} to {now.Name}");
                    if (now.Type == ADObjectType.Policy) Add(fr, en, $"Rename-GPO -Name {Q(was.Name)} -TargetName {Q(now.Name)}");
                    else if (now.Type == ADObjectType.Computer)
                        Add($"{fr} : la machine elle-même, qui redémarre", $"{en}: the machine itself, which restarts",
                            $"Rename-Computer -ComputerName {Q(was.Name)} -NewName {Q(now.Name)} -Restart");
                    else
                    {
                        Add(fr, en, $"Rename-ADObject -Identity {Q(node.Dn)} -NewName {Q(now.Name)}");
                        if (now.Type is ADObjectType.User or ADObjectType.Group)
                            Add("Son nom d'ouverture de session ne suit pas tout seul", "Its logon name does not follow by itself",
                                $"Set-{Noun(now.Type)} -Identity {Q(was.Name)} -SamAccountName {Q(now.Name)}");
                    }
                    node.Rdn = Rdn(now);
                }

                var description = Plain(now.Description);
                if (Plain(was.Description) != description)
                {
                    var (fr, en) = ($"Description de {now.Name}", $"Description of {now.Name}");
                    if (now.Type == ADObjectType.Policy) Add(fr, en, $"(Get-GPO -Name {Q(now.Name)}).Description = {Q(description)}");
                    else Add(fr, en, $"Set-{Noun(now.Type)} -Identity {Identity(now)} {(description.Length == 0 ? "-Clear description" : $"-Description {Q(description)}")}");
                }
            }

            /// <summary>Une description de SMAD-X peut être une fiche entière en Markdown : un vrai AD n'en garde qu'une ligne.</summary>
            private static string Plain(string? description)
            {
                var line = (description ?? "").Split('\n').Select(l => l.Trim().TrimStart('#').Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
                return line.Length > 200 ? line[..200].TrimEnd() : line;
            }

            private void Protect(ADObject ou, bool on) =>
                Add(on ? $"Protéger de nouveau {ou.Name} contre la suppression accidentelle" : $"Lever la protection de {ou.Name} contre la suppression accidentelle, qui bloque aussi le déplacement",
                    on ? $"Protect {ou.Name} from accidental deletion again" : $"Lift the protection of {ou.Name} from accidental deletion, which also blocks moving it",
                    $"Set-ADOrganizationalUnit -Identity {Q(_nodes[ou].Dn)} -ProtectedFromAccidentalDeletion ${(on ? "true" : "false")}");

            private void Remove()
            {
                // Le haut de chaque branche supprimée : ce qui en a été sorti l'a déjà quittée
                var removed = _removed.ToHashSet();
                foreach (var o in _removed.Where(o => o.Parent is null || !removed.Contains(o.Parent)))
                {
                    var (fr, en) = ($"Supprimer {o.Name}", $"Delete {o.Name}");
                    var dn = Q(_nodes[o].Dn);
                    var branch = ADDiffService.Flatten(o).Skip(1).Any(removed.Contains);
                    switch (o.Type)
                    {
                        case ADObjectType.Policy:
                            Add($"{fr} et ses liens", $"{en} and its links", $"Remove-GPO -Name {Q(o.Name)}");
                            break;
                        case ADObjectType.OrganizationalUnit:
                            Add($"Lever la protection de {o.Name} contre la suppression accidentelle{(branch ? ", et celle des OU qu'elle contient" : "")}",
                                $"Lift the protection of {o.Name} from accidental deletion{(branch ? ", and of the OUs it holds" : "")}",
                                branch ? $"Get-ADOrganizationalUnit -Filter * -SearchBase {dn} | Set-ADOrganizationalUnit -ProtectedFromAccidentalDeletion $false"
                                       : $"Set-ADOrganizationalUnit -Identity {dn} -ProtectedFromAccidentalDeletion $false");
                            Add(branch ? $"{fr} et tout son contenu" : fr, branch ? $"{en} and everything in it" : en,
                                $"Remove-ADOrganizationalUnit -Identity {dn}{(branch ? " -Recursive" : "")}");
                            break;
                        case ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA or ADObjectType.PasswordSettingsObject when !branch:
                            Add(fr, en, $"Remove-{Noun(o.Type)} -Identity {Identity(o)}");
                            break;
                        default:
                            Add(fr, en, $"Remove-ADObject -Identity {dn}{(branch ? " -Recursive" : "")}");
                            break;
                    }
                }
            }

            // ── Comptes et groupes ────────────────────────────────────────────

            private void Account(ADObject? was, ADObject now)
            {
                var old = was?.AccountFlags ?? ADAccountFlags.None;
                if (now.Type == ADObjectType.Group) Scope(was, now);
                if (!IsAccount(now.Type)) return;

                bool Changed(ADAccountFlags flag) => old.HasFlag(flag) != now.AccountFlags.HasFlag(flag);
                if (Changed(ADAccountFlags.AccountDisabled) && !(was == null && now.Type == ADObjectType.User))
                {
                    var disable = now.AccountFlags.HasFlag(ADAccountFlags.AccountDisabled);
                    Add(disable ? $"Désactiver {now.Name}" : $"Activer {now.Name}", disable ? $"Disable {now.Name}" : $"Enable {now.Name}",
                        $"{(disable ? "Disable" : "Enable")}-ADAccount -Identity {Identity(now)}");
                }

                // Windows n'enlève PASSWD_NOTREQD qu'à un compte dont le mot de passe suit la politique du domaine : il passe
                // avant l'option, sinon la commande échoue (essai sur un vrai domaine du 2027-01-02)
                var emptyRefused = was != null && Changed(ADAccountFlags.PasswordNotRequired) && !now.AccountFlags.HasFlag(ADAccountFlags.PasswordNotRequired);
                if (was != null && now.Type == ADObjectType.User && (emptyRefused || now.PwdLastSet is { } set && !(was.PwdLastSet is { } last && set <= last)))
                    Add(emptyRefused ? $"Donner un mot de passe à {now.Name}, sinon Windows refuse de l'exiger" : $"Changer le mot de passe de {now.Name}",
                        emptyRefused ? $"Give {now.Name} a password, otherwise Windows refuses to require one" : $"Change the password of {now.Name}",
                        $"Set-ADAccountPassword -Identity {Identity(now)} -Reset -NewPassword (Read-Host -AsSecureString {Q(T("Nouveau mot de passe", "New password"))})");

                (ADAccountFlags Flag, string Parameter, string Fr, string En)[] options =
                [
                    (ADAccountFlags.PasswordNotRequired, "PasswordNotRequired", "mot de passe vide accepté", "empty password accepted"),
                    (ADAccountFlags.PasswordNeverExpires, "PasswordNeverExpires", "le mot de passe n'expire jamais", "the password never expires"),
                    (ADAccountFlags.TrustedForDelegation, "TrustedForDelegation", "délégation Kerberos non contrainte", "unconstrained Kerberos delegation"),
                    (ADAccountFlags.NotDelegated, "AccountNotDelegated", "compte sensible, ne peut pas être délégué", "sensitive account, cannot be delegated"),
                    (ADAccountFlags.DontRequirePreauth, "DoesNotRequirePreAuth", "sans pré-authentification Kerberos", "no Kerberos preauthentication"),
                    (ADAccountFlags.TrustedToAuthForDelegation, "TrustedToAuthForDelegation", "délégation avec transition de protocole", "delegation with protocol transition")
                ];
                foreach (var o in options.Where(o => Changed(o.Flag)))
                {
                    var on = now.AccountFlags.HasFlag(o.Flag);
                    Add($"{now.Name} : {o.Fr}, {(on ? "oui" : "non")}", $"{now.Name}: {o.En}, {(on ? "yes" : "no")}",
                        $"Set-ADAccountControl -Identity {Identity(now)} -{o.Parameter} ${(on ? "true" : "false")}");
                }

                foreach (var (sign, values) in Delta(was?.ServicePrincipalNames, now.ServicePrincipalNames))
                    Add($"SPN de {now.Name} : {(sign == "Add" ? "ajouter" : "retirer")}", $"SPNs of {now.Name}: {(sign == "Add" ? "add" : "remove")}",
                        $"Set-{Noun(now.Type)} -Identity {Identity(now)} -ServicePrincipalNames @{{{sign} = {List(values)}}}");
                foreach (var (sign, values) in Delta(was?.AllowedToDelegateTo, now.AllowedToDelegateTo))
                    Add($"Services vers lesquels {now.Name} peut déléguer : {(sign == "Add" ? "ajouter" : "retirer")}", $"Services {now.Name} may delegate to: {(sign == "Add" ? "add" : "remove")}",
                        $"Set-{Noun(now.Type)} -Identity {Identity(now)} -{sign} @{{'msDS-AllowedToDelegateTo' = {List(values)}}}");
                if ((was?.AdminCount ?? false) != now.AdminCount)
                    Add($"adminCount de {now.Name}", $"adminCount of {now.Name}",
                        $"Set-{Noun(now.Type)} -Identity {Identity(now)} {(now.AdminCount ? "-Replace @{adminCount = 1}" : "-Clear adminCount")}");
            }

            private void Scope(ADObject? was, ADObject now)
            {
                if (was == null) return;
                if (now.GroupCategory is { } category && (was.GroupCategory ?? ADGroupCategory.Security) != category)
                    Add($"Type du groupe {now.Name}", $"Type of the group {now.Name}", $"Set-ADGroup -Identity {Identity(now)} -GroupCategory {category}");
                if (now.GroupScope is not { } scope || (was.GroupScope ?? ADGroupScope.Global) == scope) return;
                // Global et Domaine local ne se convertissent pas l'un en l'autre : il faut passer par Universel
                if (scope != ADGroupScope.Universal && (was.GroupScope ?? ADGroupScope.Global) != ADGroupScope.Universal)
                    Add($"Étendue de {now.Name} : d'abord Universel, le passage est obligé", $"Scope of {now.Name}: Universal first, there is no other way",
                        $"Set-ADGroup -Identity {Identity(now)} -GroupScope Universal");
                Add($"Étendue de {now.Name}", $"Scope of {now.Name}", $"Set-ADGroup -Identity {Identity(now)} -GroupScope {scope}");
            }

            private void Memberships()
            {
                var added = new List<(string Group, ADObject Member)>();
                var removed = new List<(string Group, ADObject Member)>();
                var renamed = _beforeOf.Where(p => p.Key.Type == ADObjectType.Group && p.Key.Name != p.Value.Name)
                    .GroupBy(p => p.Value.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Key.Name, StringComparer.OrdinalIgnoreCase);
                var gone = _removed.Where(o => o.Type == ADObjectType.Group).Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var (was, now) in _objects)
                {
                    // Un groupe renommé garde ses membres, un groupe supprimé les perd : rien à taper
                    var old = (was?.MemberOf ?? []).Select(g => renamed.GetValueOrDefault(g, g)).ToList();
                    added.AddRange(now.MemberOf.Except(old, StringComparer.OrdinalIgnoreCase)
                        // Tout nouveau compte a déjà son groupe principal
                        .Where(g => !(was == null && IsPrimary(g, now.Type))).Select(g => (g, now)));
                    removed.AddRange(old.Except(now.MemberOf, StringComparer.OrdinalIgnoreCase).Where(g => !gone.Contains(g)).Select(g => (g, now)));
                }
                foreach (var group in added.GroupBy(m => m.Group, StringComparer.OrdinalIgnoreCase))
                    Add($"Ajouter à {group.Key} : {Names(group)}", $"Add to {group.Key}: {Names(group)}",
                        $"Add-ADGroupMember -Identity {Q(group.Key)} -Members {List(group.Select(m => Sam(m.Member)))}");
                foreach (var group in removed.GroupBy(m => m.Group, StringComparer.OrdinalIgnoreCase))
                    Add($"Retirer de {group.Key} : {Names(group)}", $"Remove from {group.Key}: {Names(group)}",
                        $"Remove-ADGroupMember -Identity {Q(group.Key)} -Members {List(group.Select(m => Sam(m.Member)))}");

                static string Names(IEnumerable<(string, ADObject Member)> members) => string.Join(", ", members.Select(m => m.Member.Name));
            }

            private bool IsPrimary(string group, ADObjectType type) => type switch
            {
                ADObjectType.User => _builtIn.English(group).Equals("Domain Users", StringComparison.OrdinalIgnoreCase),
                ADObjectType.Computer or ADObjectType.GMSA => _builtIn.English(group).Equals("Domain Computers", StringComparison.OrdinalIgnoreCase),
                _ => false
            };

            // ── Stratégies ────────────────────────────────────────────────────

            private void Policy(ADObject? was, ADObject now)
            {
                if (now.Type == ADObjectType.PasswordSettingsObject && was != null)
                {
                    var arguments = (was.PSOPrecedence != now.PSOPrecedence && now.PSOPrecedence is { } precedence ? $" -Precedence {precedence}" : "") + PasswordArguments(was, now);
                    if (arguments.Length > 0)
                        Add($"Réglages de {now.Name}", $"Settings of {now.Name}", $"Set-ADFineGrainedPasswordPolicy -Identity {Q(now.Name)}{arguments}");
                }
                if (now.Type != ADObjectType.Policy) return;

                if (was?.GpoStatus != now.GpoStatus)
                {
                    var status = now.GpoStatus?.ToString() ?? "AllSettingsEnabled";
                    Add($"État de {now.Name} : {LocalizationService.Instance[$"GpoStatus.{status}"]}", $"Status of {now.Name}: {LocalizationService.Instance[$"GpoStatus.{status}"]}",
                        $"(Get-GPO -Name {Q(now.Name)}).GpoStatus = '{status}'");
                }

                foreach (var id in (was?.GpoSettings?.Keys ?? Enumerable.Empty<string>()).Union(now.GpoSettings?.Keys ?? Enumerable.Empty<string>()).Order(StringComparer.Ordinal))
                {
                    var value = now.GpoSettings?.GetValueOrDefault(id);
                    if (value == was?.GpoSettings?.GetValueOrDefault(id) || GpoSettings.Find(id) is not { } setting) continue;
                    var name = setting.Name.Resolve(_french ? "fr-FR" : "en-US");
                    var where = $"-Name {Q(now.Name)} -Key {Q($@"{setting.Hive}\{setting.Key}")} -ValueName {Q(setting.ValueName)}";
                    if (value == null) Add($"{now.Name} : {name}, non configuré", $"{now.Name}: {name}, not configured", $"Remove-GPRegistryValue {where}");
                    else
                    {
                        var data = setting.ToRegistry(value);
                        Add($"{now.Name} : {name}, {setting.Display(value, "fr")}", $"{now.Name}: {name}, {setting.Display(value, "en")}",
                            $"Set-GPRegistryValue {where} -Type {setting.RegistryType} -Value {(setting.RegistryType == "DWord" ? data : Q(data))}");
                    }
                }

                // Filtrage de sécurité : une GPO neuve s'applique à « Utilisateurs authentifiés », lecture comprise
                const string everyone = "Authenticated Users";
                Dictionary<string, string> Levels(ADObject? gpo, Func<string, string?> follow)
                {
                    var levels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var name in FollowedNames.Names(gpo?.GpoReadableBy, follow) ?? []) levels[name] = "GpoRead";
                    foreach (var name in FollowedNames.Names(gpo?.GpoAppliesTo, follow) ?? [everyone]) levels[name] = "GpoApply";
                    return levels;
                }
                var old = Levels(was, _names.Before);
                var levels = Levels(now, n => n);
                foreach (var (name, level) in levels.Where(l => old.GetValueOrDefault(l.Key) != l.Value))
                    Permission(now.Name, name, level, level == "GpoApply" ? T("s'applique à", "applies to") : T("lisible par", "readable by"));
                foreach (var name in old.Keys.Where(n => !levels.ContainsKey(n)))
                    Permission(now.Name, name, "None", T("ne vise plus", "no longer targets"));
            }

            private void Permission(string gpo, string trustee, string level, string verb)
            {
                var type = _objects.Select(o => o.After).FirstOrDefault(o => IsAccount(o.Type) && o.Name.Equals(trustee, StringComparison.OrdinalIgnoreCase))?.Type;
                Add($"{gpo} {verb} {trustee}", $"{gpo} {verb} {trustee}",
                    $"Set-GPPermission -Name {Q(gpo)} -TargetName {Q(trustee)} -TargetType {(type == ADObjectType.User ? "User" : type is null ? "Group" : "Computer")} -PermissionLevel {level} -Replace");
            }

            private void Links(ADObject? was, ADObject now)
            {
                if (now.Type is not (ADObjectType.Domain or ADObjectType.OrganizationalUnit)) return;
                var target = $"-Target {Q(_nodes[now].Dn)}";
                var renamed = _beforeOf.Where(p => p.Key.Type == ADObjectType.Policy && p.Key.Name != p.Value.Name)
                    .GroupBy(p => p.Value.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Key.Name, StringComparer.OrdinalIgnoreCase);
                var gone = _removed.Where(o => o.Type == ADObjectType.Policy).Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                string Now(string gpo) => renamed.GetValueOrDefault(gpo, gpo);

                var links = (was?.LinkedGPOs ?? []).Select(Now).ToList();
                foreach (var gpo in links.Except(now.LinkedGPOs, StringComparer.OrdinalIgnoreCase).ToList())
                {
                    links.Remove(gpo);
                    // Supprimer une GPO retire ses liens
                    if (!gone.Contains(gpo)) Add($"Retirer le lien de {gpo} sur {now.Name}", $"Remove the link of {gpo} on {now.Name}", $"Remove-GPLink -Name {Q(gpo)} {target}");
                }
                foreach (var gpo in now.LinkedGPOs.Except(links, StringComparer.OrdinalIgnoreCase).ToList())
                {
                    links.Add(gpo);
                    var enforced = now.IsEnforced(gpo) ? " -Enforced Yes" : "";
                    var disabled = now.IsLinkDisabled(gpo) ? " -LinkEnabled No" : "";
                    Add($"Lier {gpo} à {now.Name}{(enforced.Length > 0 ? ", lien appliqué" : "")}{(disabled.Length > 0 ? ", lien désactivé" : "")}",
                        $"Link {gpo} to {now.Name}{(enforced.Length > 0 ? ", enforced" : "")}{(disabled.Length > 0 ? ", link disabled" : "")}",
                        $"New-GPLink -Name {Q(gpo)} {target}{enforced}{disabled}");
                }
                // L'ordre 1 est la GPO la plus prioritaire ; un lien neuf arrive en dernier
                for (var i = 0; i < now.LinkedGPOs.Count && i < links.Count; i++)
                {
                    var gpo = now.LinkedGPOs[i];
                    if (string.Equals(links[i], gpo, StringComparison.OrdinalIgnoreCase)) continue;
                    links.RemoveAll(l => string.Equals(l, gpo, StringComparison.OrdinalIgnoreCase));
                    links.Insert(i, gpo);
                    Add($"{gpo} : ordre de lien {i + 1} sur {now.Name}", $"{gpo}: link order {i + 1} on {now.Name}", $"Set-GPLink -Name {Q(gpo)} {target} -Order {i + 1}");
                }
                var kept = (was?.LinkedGPOs ?? []).Where(g => now.LinkedGPOs.Contains(Now(g), StringComparer.OrdinalIgnoreCase)).ToList();
                foreach (var gpo in kept.Where(g => was!.IsEnforced(g) != now.IsEnforced(Now(g))).Select(Now))
                {
                    var on = now.IsEnforced(gpo);
                    Add($"Lien de {gpo} sur {now.Name} : {(on ? "appliqué" : "ordinaire")}", $"Link of {gpo} on {now.Name}: {(on ? "enforced" : "ordinary")}",
                        $"Set-GPLink -Name {Q(gpo)} {target} -Enforced {(on ? "Yes" : "No")}");
                }
                foreach (var gpo in kept.Where(g => was!.IsLinkDisabled(g) != now.IsLinkDisabled(Now(g))).Select(Now))
                {
                    var on = !now.IsLinkDisabled(gpo);
                    Add($"Lien de {gpo} sur {now.Name} : {(on ? "activé" : "désactivé")}", $"Link of {gpo} on {now.Name}: {(on ? "enabled" : "disabled")}",
                        $"Set-GPLink -Name {Q(gpo)} {target} -LinkEnabled {(on ? "Yes" : "No")}");
                }
                if ((was?.BlockGpoInheritance ?? false) != now.BlockGpoInheritance)
                    Add(now.BlockGpoInheritance ? $"Bloquer l'héritage des GPO sur {now.Name}" : $"Rétablir l'héritage des GPO sur {now.Name}",
                        now.BlockGpoInheritance ? $"Block GPO inheritance on {now.Name}" : $"Restore GPO inheritance on {now.Name}",
                        $"Set-GPInheritance {target} -IsBlocked {(now.BlockGpoInheritance ? "Yes" : "No")}");
            }

            private void Subjects(ADObject? was, ADObject now)
            {
                if (now.Type != ADObjectType.PasswordSettingsObject) return;
                foreach (var (sign, values) in Delta(Old(was?.PSOAppliesTo), now.PSOAppliesTo))
                    Add($"{now.Name} {(sign == "Add" ? "s'applique à" : "ne s'applique plus à")} {string.Join(", ", values)}",
                        $"{now.Name} {(sign == "Add" ? "applies to" : "no longer applies to")} {string.Join(", ", values)}",
                        $"{sign}-ADFineGrainedPasswordPolicySubject -Identity {Q(now.Name)} -Subjects {List(values)}");
            }

            private void Domain()
            {
                if (!_beforeOf.TryGetValue(_after, out var was)) return;
                var arguments = PasswordArguments(was, _after);
                if (arguments.Length > 0)
                    Add("Stratégie de mot de passe du domaine", "Password policy of the domain", $"Set-ADDefaultDomainPasswordPolicy -Identity {Q(_after.Name)}{arguments}");
                if (_after.MachineAccountQuota is { } quota && was.MachineAccountQuota != quota)
                    Add("Nombre de machines qu'un utilisateur ordinaire peut joindre au domaine", "Number of machines an ordinary user may join to the domain",
                        $"Set-ADDomain -Identity {Q(_after.Name)} -Replace @{{'ms-DS-MachineAccountQuota' = {quota}}}");
            }

            private static string PasswordArguments(ADObject? was, ADObject now)
            {
                var text = "";
                void Set<TValue>(TValue? old, TValue? value, string parameter, Func<TValue, string> format) where TValue : struct
                {
                    if (value is { } v && !Equals(old, value)) text += $" -{parameter} {format(v)}";
                }
                // « Jamais » se dit 0 : le mot de passe n'expire pas, le verrouillage dure jusqu'au déverrouillage
                static string Days(int days) => days == 0 ? "'0'" : $"(New-TimeSpan -Days {days})";
                static string Minutes(int minutes) => minutes == 0 ? "'0'" : $"(New-TimeSpan -Minutes {minutes})";
                Set(was?.PSOMinPasswordLength, now.PSOMinPasswordLength, "MinPasswordLength", v => $"{v}");
                Set(was?.PSOPasswordHistoryCount, now.PSOPasswordHistoryCount, "PasswordHistoryCount", v => $"{v}");
                Set(was?.PSOComplexityEnabled, now.PSOComplexityEnabled, "ComplexityEnabled", v => v ? "$true" : "$false");
                Set(was?.PSOMaxPasswordAgeDays, now.PSOMaxPasswordAgeDays, "MaxPasswordAge", Days);
                Set(was?.PSOMinPasswordAgeDays, now.PSOMinPasswordAgeDays, "MinPasswordAge", Days);
                Set(was?.PSOLockoutThreshold, now.PSOLockoutThreshold, "LockoutThreshold", v => $"{v}");
                Set(was?.PSOLockoutDurationMinutes, now.PSOLockoutDurationMinutes, "LockoutDuration", Minutes);
                Set(was?.PSOLockoutObservationWindowMinutes, now.PSOLockoutObservationWindowMinutes, "LockoutObservationWindow", Minutes);
                return text;
            }

            // ── Sans commande simple ──────────────────────────────────────────

            private void NoCommand(ADObject? was, ADObject now)
            {
                static string Aces(ADObject? o, Func<string, string?> follow) => string.Join("|", (o?.Delegations ?? []).Where(d => !d.IsInherited && follow(d.TrusteeName) != null)
                    .Select(d => $"{follow(d.TrusteeName)};{d.Right};{d.RightCategory}".ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal));
                static string Join(IEnumerable<string>? names) => names == null ? "" : "{" + string.Join("|", names.Select(n => n.ToLowerInvariant()).Order(StringComparer.Ordinal)) + "}";
                void Note(bool changed, string fr, string en)
                {
                    if (changed) Without.Add(T($"{now.Name} : {fr}", $"{now.Name}: {en}"));
                }
                Note(Aces(was, _names.Before) != Aces(now, _names.After), "délégations. Assistant Délégation de contrôle, ou Get-Acl et Set-Acl sur le lecteur AD:.",
                    "delegations. Delegation of Control wizard, or Get-Acl and Set-Acl on the AD: drive.");
                Note(was != null && !string.Equals(was.Owner is { } owner ? _names.Before(owner) : null, now.Owner, StringComparison.OrdinalIgnoreCase), "propriétaire. Onglet Sécurité, Avancé, ou Get-Acl et Set-Acl.", "owner. Security tab, Advanced, or Get-Acl and Set-Acl.");
                Note(Join(Old(was?.GpoDenyInteractiveLogon)) != Join(now.GpoDenyInteractiveLogon) || Join(Old(was?.GpoDenyRemoteInteractiveLogon)) != Join(now.GpoDenyRemoteInteractiveLogon),
                    "refus d'ouverture de session. Éditeur de gestion des stratégies de groupe, Attribution des droits utilisateur.",
                    "deny logon rights. Group Policy Management Editor, User Rights Assignment.");
                Note(Join(Old(was?.GpoLocalAdmins)) != Join(now.GpoLocalAdmins) || (was?.GpoReplaceLocalAdmins ?? false) != now.GpoReplaceLocalAdmins,
                    "administrateurs locaux posés par la GPO. Éditeur de gestion des stratégies de groupe, Groupes restreints ou Préférences.",
                    "local administrators set by the GPO. Group Policy Management Editor, Restricted Groups or Preferences.");
                Note((was?.GpoWmiQuery ?? "") != (now.GpoWmiQuery ?? "") || was?.GpoComputerFilter != now.GpoComputerFilter,
                    "filtre WMI. Console de gestion des stratégies de groupe, Filtres WMI.", "WMI filter. Group Policy Management Console, WMI Filters.");
                Note(Join(Old(was?.LocalAdmins) ?? []) != Join(now.LocalAdmins ?? []), "administrateurs locaux. Sur la machine : Add-LocalGroupMember et Remove-LocalGroupMember.",
                    "local administrators. On the machine: Add-LocalGroupMember and Remove-LocalGroupMember.");
                Note((was?.LapsPasswordExpiration != null) != (now.LapsPasswordExpiration != null), "LAPS. Se met en place par GPO, pas machine par machine.",
                    "LAPS. Deployed by GPO, not one machine at a time.");
                Note(Silos(was, _names.Before) != Silos(now, n => n), "silos d'authentification. Centre d'administration Active Directory, ou New-ADAuthenticationPolicySilo.",
                    "authentication silos. Active Directory Administrative Center, or New-ADAuthenticationPolicySilo.");

                static string Silos(ADObject? o, Func<string, string?> follow) => string.Join("|", (o?.AuthenticationSilos ?? [])
                    .Select(s => $"{s.Name};{s.Enforced};{s.Description};{Join(FollowedNames.Names(s.Members, follow))};{Join(FollowedNames.Names(s.Computers, follow))}").Order(StringComparer.Ordinal));
            }

            // ── Petits outils ─────────────────────────────────────────────────

            private List<string>? Old(IEnumerable<string>? names) => FollowedNames.Names(names, _names.Before);

            private static IEnumerable<(string Sign, List<string> Values)> Delta(IEnumerable<string>? before, IEnumerable<string> after)
            {
                var old = (before ?? []).ToList();
                var now = after.ToList();
                var added = now.Except(old, StringComparer.OrdinalIgnoreCase).ToList();
                var removed = old.Except(now, StringComparer.OrdinalIgnoreCase).ToList();
                if (removed.Count > 0) yield return ("Remove", removed);
                if (added.Count > 0) yield return ("Add", added);
            }

            private static string List(IEnumerable<string> values) => string.Join(", ", values.Select(Q));
        }
    }
}
