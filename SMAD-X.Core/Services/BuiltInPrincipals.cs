using System;
using System.Collections.Generic;
using System.Linq;
using SMADX.Models;

namespace SMADX.Services
{
    /// <summary>
    /// Comptes et groupes qu'AD crée lui-même, désignés par leur SID : leurs noms sont traduits sur un contrôleur en
    /// français (« Admins du domaine »), et un administrateur peut les renommer. Le SID, lui, ne change jamais. SMAD-X
    /// garde le nom de l'annuaire et reconnaît l'objet par <see cref="ADObject.BuiltInSid"/>. Un domaine fait dans SMAD-X
    /// n'a pas de SID : ses objets intégrés portent leur nom anglais.
    /// </summary>
    public static class BuiltInPrincipals
    {
        /// <summary>
        /// SID d'un objet du domaine, sans l'identifiant du domaine, qui n'apprend rien : S-1-5-21-domain-512, comme dans
        /// la documentation de Microsoft.
        /// </summary>
        public const string DomainPrefix = "S-1-5-21-domain-";

        /// <summary>Nom anglais, SID et noms donnés par un Windows Server en français.</summary>
        private static readonly (string Name, string Sid, string French)[] Table =
        [
            ("Administrator", "D-500", "Administrateur"),
            ("Guest", "D-501", "Invité"),
            ("krbtgt", "D-502", "krbtgt"),
            ("Enterprise Read-only Domain Controllers", "D-498", "Contrôleurs de domaine d'entreprise en lecture seule"),
            ("Domain Admins", "D-512", "Admins du domaine"),
            ("Domain Users", "D-513", "Utilisateurs du domaine"),
            ("Domain Guests", "D-514", "Invités du domaine"),
            ("Domain Computers", "D-515", "Ordinateurs du domaine"),
            ("Domain Controllers", "D-516", "Contrôleurs de domaine"),
            ("Cert Publishers", "D-517", "Éditeurs de certificats"),
            ("Schema Admins", "D-518", "Administrateurs du schéma"),
            ("Enterprise Admins", "D-519", "Administrateurs de l'entreprise"),
            ("Group Policy Creator Owners", "D-520", "Propriétaires créateurs de la stratégie de groupe"),
            ("Read-only Domain Controllers", "D-521", "Contrôleurs de domaine en lecture seule"),
            ("Cloneable Domain Controllers", "D-522", "Contrôleurs de domaine clonables"),
            ("Protected Users", "D-525", "Utilisateurs protégés"),
            ("Key Admins", "D-526", "Administrateurs clés"),
            ("Enterprise Key Admins", "D-527", "Administrateurs clés Enterprise"),
            ("RAS and IAS Servers", "D-553", "Serveurs RAS et IAS"),
            ("Allowed RODC Password Replication Group", "D-571", "Groupe de réplication dont le mot de passe RODC est autorisé"),
            ("Denied RODC Password Replication Group", "D-572", "Groupe de réplication dont le mot de passe RODC est refusé"),
            ("Administrators", "S-1-5-32-544", "Administrateurs"),
            ("Users", "S-1-5-32-545", "Utilisateurs"),
            ("Guests", "S-1-5-32-546", "Invités"),
            ("Account Operators", "S-1-5-32-548", "Opérateurs de compte"),
            ("Server Operators", "S-1-5-32-549", "Opérateurs de serveur"),
            ("Print Operators", "S-1-5-32-550", "Opérateurs d'impression"),
            ("Backup Operators", "S-1-5-32-551", "Opérateurs de sauvegarde"),
            ("Replicator", "S-1-5-32-552", "Duplicateurs"),
            ("Pre-Windows 2000 Compatible Access", "S-1-5-32-554", "Accès compatible pré-Windows 2000"),
            ("Remote Desktop Users", "S-1-5-32-555", "Utilisateurs du Bureau à distance"),
            ("Network Configuration Operators", "S-1-5-32-556", "Opérateurs de configuration réseau"),
            ("Incoming Forest Trust Builders", "S-1-5-32-557", "Générateurs d'approbations de forêt entrante"),
            ("Performance Monitor Users", "S-1-5-32-558", "Utilisateurs de l'Analyseur de performances"),
            ("Performance Log Users", "S-1-5-32-559", "Utilisateurs du journal de performances"),
            ("Windows Authorization Access Group", "S-1-5-32-560", "Groupe d'accès d'autorisation Windows"),
            ("Terminal Server License Servers", "S-1-5-32-561", "Serveurs de licences des services Terminal Server"),
            ("Distributed COM Users", "S-1-5-32-562", "Utilisateurs du modèle COM distribué"),
            ("IIS_IUSRS", "S-1-5-32-568", "IIS_IUSRS"),
            ("Cryptographic Operators", "S-1-5-32-569", "Opérateurs de chiffrement"),
            ("Event Log Readers", "S-1-5-32-573", "Lecteurs des journaux d'événements"),
            ("Certificate Service DCOM Access", "S-1-5-32-574", "Accès DCOM service de certificats"),
            ("RDS Remote Access Servers", "S-1-5-32-575", "Serveurs d'accès à distance RDS"),
            ("RDS Endpoint Servers", "S-1-5-32-576", "Serveurs RDS Endpoint"),
            ("RDS Management Servers", "S-1-5-32-577", "Serveurs Gestion RDS"),
            ("Hyper-V Administrators", "S-1-5-32-578", "Administrateurs Hyper-V"),
            ("Access Control Assistance Operators", "S-1-5-32-579", "Opérateurs d'assistance de contrôle d'accès"),
            ("Remote Management Users", "S-1-5-32-580", "Utilisateurs de gestion à distance"),
            ("Storage Replica Administrators", "S-1-5-32-582", "Administrateurs du réplica de stockage")
        ];

        private static readonly Dictionary<string, string> NamesBySid =
            Table.ToDictionary(e => Full(e.Sid), e => e.Name, StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> SidsByName =
            Table.ToDictionary(e => e.Name, e => Full(e.Sid), StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> SidsByFrenchName =
            Table.ToDictionary(e => e.French, e => Full(e.Sid), StringComparer.OrdinalIgnoreCase);

        /// <summary>Nom anglais → SID court : « D-512 » pour un objet du domaine, SID complet pour un groupe de Builtin.</summary>
        public static IEnumerable<(string Name, string Sid)> ShortSids => Table.Select(e => (e.Name, e.Sid));

        private static string Full(string sid) => sid.StartsWith("D-", StringComparison.Ordinal) ? DomainPrefix + sid[2..] : sid;

        /// <summary>Nom anglais de l'objet intégré qui a ce SID ; null si SMAD-X ne le connaît pas.</summary>
        public static string? NameOf(string? sid) => sid != null ? NamesBySid.GetValueOrDefault(sid) : null;

        /// <summary>SID de l'objet intégré qui porte ce nom anglais ; null pour tout autre nom (DnsAdmins n'a pas de SID fixe).</summary>
        public static string? SidOf(string? name) => name != null ? SidsByName.GetValueOrDefault(name) : null;

        /// <summary>
        /// Donne leur SID aux objets intégrés d'un domaine qui n'en a encore aucun, d'après leur nom anglais. À faire avant
        /// de renommer l'un d'eux : dans AD, « Domain Admins » renommé reste le groupe des administrateurs du domaine.
        /// </summary>
        public static void Identify(ADObject domain)
        {
            var principals = Principals(domain).ToList();
            if (principals.Any(o => o.BuiltInSid != null)) return;
            foreach (var o in principals)
                o.BuiltInSid = SidOf(o.Name);
        }

        /// <summary>
        /// Export d'un AD en français fait avant la 0.25.2 : il ne porte pas de SID. Ses objets intégrés se reconnaissent une
        /// dernière fois à leur nom, à l'ouverture, si l'équivalent anglais n'est pas dans le domaine.
        /// </summary>
        public static void IdentifyFrenchExport(ADObject domain)
        {
            var principals = Principals(domain).ToList();
            if (principals.Any(o => o.BuiltInSid != null)) return;
            var names = principals.Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string? French(string? name) =>
                name != null && SidsByFrenchName.GetValueOrDefault(name.Trim().Replace('’', '\'')) is { } sid ? sid : null;
            // « Admins du domaine » suffit à le dire : aucun domaine de SMAD-X ne l'a, sauf si quelqu'un l'a créé à côté du vrai
            if (names.Contains("Domain Admins") || !principals.Any(o => o.Type == ADObjectType.Group && NameOf(French(o.Name)) == "Domain Admins")) return;

            foreach (var o in principals)
                o.BuiltInSid = SidOf(o.Name) ?? (French(o.Name) is { } sid && !names.Contains(NameOf(sid)!) ? sid : null);

            // Ce que l'ancien script écrivait en anglais (administrateurs locaux par défaut) ou dans la langue de Windows (SYSTEM)
            var builtIn = new BuiltInNames(principals);
            foreach (var o in Flatten(domain))
            {
                if (o.LocalAdmins is { } admins)
                    for (var i = 0; i < admins.Count; i++) admins[i] = builtIn.Local(admins[i]);
                if (string.Equals(o.Owner, "Système", StringComparison.OrdinalIgnoreCase)) o.Owner = "SYSTEM";
            }
        }

        /// <summary>Le nom que Windows Server donne à cet objet, en anglais ou en français : personne ne l'a renommé.</summary>
        public static bool IsWindowsName(string? sid, string name) =>
            sid != null && (SidOf(name) == sid || SidsByFrenchName.GetValueOrDefault(name.Trim().Replace('’', '\'')) == sid);

        /// <summary>
        /// Donne aux objets intégrés leur nom anglais, celui d'un domaine fait dans SMAD-X, partout où le domaine les cite.
        /// Un compte ordinaire qui porte déjà ce nom (un leurre appelé « Administrator ») en change. Rend les noms changés :
        /// ancien nom → nouveau nom.
        /// </summary>
        public static IReadOnlyDictionary<string, string> UseEnglishNames(ADObject domain)
        {
            IdentifyFrenchExport(domain);
            var all = Flatten(domain).ToList();
            var accounts = all.Where(o => o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA).ToList();
            var builtIn = new Dictionary<string, ADObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in accounts)
                if (NameOf(o.BuiltInSid) is { } english) builtIn.TryAdd(english, o);

            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var used = accounts.Select(o => o.Name).Concat(builtIn.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var changes = new List<(ADObject Object, string Name)>();
            foreach (var o in accounts)
            {
                if (NameOf(o.BuiltInSid) is { } own && builtIn[own] == o)
                {
                    if (!string.Equals(o.Name, own, StringComparison.OrdinalIgnoreCase)) changes.Add((o, own));
                }
                else if (builtIn.ContainsKey(o.Name))
                {
                    var i = 2;
                    while (!used.Add($"{o.Name}-{i}")) i++;
                    changes.Add((o, $"{o.Name}-{i}"));
                }
            }
            if (changes.Count == 0) return renamed;
            foreach (var (o, name) in changes) renamed.TryAdd(o.Name, name);
            foreach (var (o, name) in changes)
            {
                o.Name = name;
                o.UpdateDistinguishedNameTree();
            }

            string Map(string name) => renamed.GetValueOrDefault(name, name);
            void MapAll(IList<string>? names)
            {
                for (var i = 0; i < names?.Count; i++) names[i] = Map(names[i]);
            }
            foreach (var o in all)
            {
                if (o.Owner != null) o.Owner = Map(o.Owner);
                foreach (var d in o.Delegations) d.TrusteeName = Map(d.TrusteeName);
                foreach (var names in new IList<string>?[] { o.MemberOf, o.PSOAppliesTo, o.GpoAppliesTo, o.GpoReadableBy, o.GpoDenyInteractiveLogon,
                                                             o.GpoDenyRemoteInteractiveLogon, o.GpoLocalAdmins, o.LocalAdmins, o.Sessions })
                    MapAll(names);
                foreach (var silo in o.AuthenticationSilos ?? [])
                {
                    MapAll(silo.Members);
                    MapAll(silo.Computers);
                }
            }
            return renamed;
        }

        private static IEnumerable<ADObject> Principals(ADObject domain) =>
            Flatten(domain).Where(o => o.Type is ADObjectType.User or ADObjectType.Group);

        private static IEnumerable<ADObject> Flatten(ADObject root) => new[] { root }.Concat(root.Children.SelectMany(Flatten));
    }

    /// <summary>
    /// Les noms des objets intégrés dans un domaine : le nom de l'annuaire (« Admins du domaine »), qu'emploient les
    /// appartenances et les permissions, et le nom anglais, sous lequel les règles de SMAD-X désignent le SID. Dans un domaine
    /// sans SID, les deux sont le même.
    /// </summary>
    public sealed class BuiltInNames
    {
        private readonly bool _hasSids;
        /// <summary>Nom anglais → objet, d'après les SID.</summary>
        private readonly Dictionary<string, ADObject> _byEnglishName = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Nom de l'annuaire → nom anglais.</summary>
        private readonly Dictionary<string, string> _english = new(StringComparer.OrdinalIgnoreCase);

        public BuiltInNames(IEnumerable<ADObject> objects)
        {
            foreach (var o in objects)
            {
                if (o.BuiltInSid is not { } sid) continue;
                _hasSids = true;
                if (BuiltInPrincipals.NameOf(sid) is not { } name || !_byEnglishName.TryAdd(name, o)) continue;
                _english[o.Name] = name;
            }
        }

        /// <summary>
        /// Nom anglais de l'objet s'il est intégré, son nom sinon. Un compte ordinaire qui porte le nom d'un objet intégré (un
        /// leurre appelé « Administrator ») n'en est pas un : chaîne vide.
        /// </summary>
        public string Of(ADObject o) => English(o.Name);

        /// <inheritdoc cref="Of"/>
        /// <param name="name">Nom d'un compte ou d'un groupe, comme le citent les appartenances et les permissions.</param>
        public string English(string name) =>
            !_hasSids ? name
            : _english.TryGetValue(name, out var english) ? english
            : BuiltInPrincipals.SidOf(name) != null && _byEnglishName.ContainsKey(name) ? string.Empty
            : name;

        /// <summary>Nom, dans ce domaine, de l'objet intégré que SMAD-X désigne par son nom anglais ; tout autre nom est rendu tel quel.</summary>
        public string Local(string english) => _byEnglishName.TryGetValue(english, out var o) ? o.Name : english;
    }
}
