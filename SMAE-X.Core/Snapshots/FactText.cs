using System.Globalization;
using SMARX.Models;

namespace SMAEX.Snapshots;

/// <summary>
/// Les faits en mots, en français ou en anglais : le nom d'un sujet, d'une propriété et d'une valeur, et la phrase d'une
/// vérification (le titre du test Pester). Les identifiants des faits, eux, restent ceux du script de collecte.
/// </summary>
public static class FactText
{
    private static string T(bool french, string fr, string en) => french ? fr : en;

    public static string AreaName(string area, bool french) => area switch
    {
        Areas.Ad => "Active Directory",
        Areas.Gpo => T(french, "Stratégies de groupe (GPO)", "Group Policy (GPO)"),
        Areas.Share => T(french, "Partages", "Shares"),
        Areas.File => T(french, "Fichiers et dossiers", "Files and folders"),
        Areas.Ntfs => T(french, "Droits NTFS", "NTFS permissions"),
        _ => area
    };

    /// <summary>Le nom court d'un domaine, pour les pastilles et les résumés.</summary>
    public static string AreaShort(string area, bool french) => area switch
    {
        Areas.Ad => "AD",
        Areas.Gpo => "GPO",
        Areas.Share => T(french, "Partages", "Shares"),
        Areas.File => T(french, "Fichiers", "Files"),
        Areas.Ntfs => "NTFS",
        _ => area
    };

    // ─── Sujets ──────────────────────────────────────────────────────────

    public static string Subject(string area, string machine, string subject, bool french)
    {
        switch (area)
        {
            case Areas.Ad:
                return AdSubject(subject, french);
            case Areas.Gpo:
                return french ? $"GPO « {subject} »" : $"GPO “{subject}”";
            case Areas.Share:
                return T(french, $@"Partage \\{machine}\{subject}", $@"Share \\{machine}\{subject}");
            case Areas.File:
            case Areas.Ntfs:
                return string.IsNullOrEmpty(machine) ? subject : french ? $"{machine} : {subject}" : $"{machine}: {subject}";
            default:
                return subject;
        }
    }

    public static string AdSubject(string key, bool french)
    {
        if (key == "domain") return T(french, "Domaine", "Domain");
        var (kind, name) = Split(key);
        return kind switch
        {
            "ou" => $"OU {RdnValue(name)} ({name})",
            "user" => T(french, $"Utilisateur {name}", $"User {name}"),
            "group" => T(french, $"Groupe {name}", $"Group {name}"),
            "computer" => T(french, $"Ordinateur {name}", $"Computer {name}"),
            "gmsa" => T(french, $"Compte de service géré {name}", $"Managed service account {name}"),
            "pso" => T(french, $"Stratégie de mot de passe affinée {name}", $"Fine-grained password policy {name}"),
            "site" => $"Site {name}",
            "subnet" => T(french, $"Sous-réseau {name}", $"Subnet {name}"),
            "sitelink" => T(french, $"Lien de sites {name}", $"Site link {name}"),
            "dn" => name,
            _ => key
        };
    }

    /// <summary>Un compte cité par une propriété (membre, délégation) : un sujet de l'AD, ou un nom tel quel.</summary>
    public static string Principal(string key, bool french) =>
        key.Contains(':') && !key.Contains('\\') ? AdSubject(key, french) : key;

    private static (string Kind, string Name) Split(string key)
    {
        var i = key.IndexOf(':');
        return i < 0 ? ("", key) : (key[..i], key[(i + 1)..]);
    }

    private static string RdnValue(string dn)
    {
        var first = dn.Split(',')[0];
        var eq = first.IndexOf('=');
        return eq < 0 ? first : first[(eq + 1)..];
    }

    // ─── Propriétés ──────────────────────────────────────────────────────

    public static string Property(string area, string property, bool french)
    {
        if (property == Properties.Exists) return T(french, "Existe", "Exists");
        if (property == Properties.Location) return T(french, "Emplacement", "Location");
        var (kind, name) = Split(property);
        switch (area)
        {
            case Areas.Ad:
                return kind switch
                {
                    "attr" => AttributeName(name, french),
                    "flag" => FlagName(name, french),
                    "spn" => $"SPN {name}",
                    "delegateTo" => T(french, $"Délégation contrainte vers {name}", $"Constrained delegation to {name}"),
                    "member" => T(french, $"Membre : {Principal(name, french)}", $"Member: {Principal(name, french)}"),
                    "gpoLink" => T(french, $"GPO liée : {name}", $"Linked GPO: {name}"),
                    "ace" => T(french, $"Délégation à {Principal(name, french)}", $"Delegation to {Principal(name, french)}"),
                    "policy" => PolicyName(name, french),
                    "appliesTo" => T(french, $"S'applique à {Principal(name, french)}", $"Applies to {Principal(name, french)}"),
                    "linkedSite" => T(french, $"Site relié : {name}", $"Linked site: {name}"),
                    _ => property switch
                    {
                        "cn" => T(french, "Nom (CN)", "Name (CN)"),
                        "scope" => T(french, "Étendue du groupe", "Group scope"),
                        "category" => T(french, "Type de groupe", "Group type"),
                        "blockInheritance" => T(french, "Héritage des GPO bloqué", "GPO inheritance blocked"),
                        "protected" => T(french, "Protégé contre la suppression accidentelle", "Protected from accidental deletion"),
                        "description" => "Description",
                        "site" => "Site",
                        "cost" => T(french, "Coût", "Cost"),
                        "replInterval" => T(french, "Intervalle de réplication (min)", "Replication interval (min)"),
                        _ => property
                    }
                };
            case Areas.Gpo:
                return kind switch
                {
                    "apply" => T(french, $"Filtrage de sécurité : {name}", $"Security filtering: {name}"),
                    "setting" => T(french, "Paramètre : ", "Setting: ") + name.Replace("/", " › "),
                    _ => property switch
                    {
                        "status" => T(french, "État de la GPO", "GPO status"),
                        "wmiFilter" => T(french, "Filtre WMI", "WMI filter"),
                        _ => property
                    }
                };
            case Areas.Share:
                return kind switch
                {
                    "access" => T(french, $"Autorisation de partage de {name}", $"Share permission of {name}"),
                    _ => property switch
                    {
                        "path" => T(french, "Dossier partagé", "Shared folder"),
                        "description" => "Description",
                        "abe" => T(french, "Énumération basée sur l'accès", "Access-based enumeration"),
                        _ => property
                    }
                };
            case Areas.File:
                return property switch
                {
                    "type" => "Type",
                    "size" => T(french, "Taille", "Size"),
                    "sha256" => T(french, "Contenu (SHA-256)", "Content (SHA-256)"),
                    _ => property
                };
            case Areas.Ntfs:
                return kind switch
                {
                    "ace" => T(french, $"Droits NTFS de {name}", $"NTFS permissions of {name}"),
                    _ => property switch
                    {
                        "owner" => T(french, "Propriétaire", "Owner"),
                        "protected" => T(french, "Héritage désactivé", "Inheritance disabled"),
                        _ => property
                    }
                };
            default:
                return property;
        }
    }

    private static readonly Dictionary<string, (string Fr, string En)> Attributes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["givenName"] = ("Prénom", "First name"),
        ["sn"] = ("Nom", "Last name"),
        ["initials"] = ("Initiales", "Initials"),
        ["displayName"] = ("Nom complet", "Display name"),
        ["description"] = ("Description", "Description"),
        ["userPrincipalName"] = ("Nom d'ouverture de session (UPN)", "User logon name (UPN)"),
        ["mail"] = ("Adresse de messagerie", "E-mail"),
        ["physicalDeliveryOfficeName"] = ("Bureau", "Office"),
        ["telephoneNumber"] = ("Téléphone", "Telephone number"),
        ["title"] = ("Fonction", "Job title"),
        ["department"] = ("Service", "Department"),
        ["company"] = ("Société", "Company"),
        ["manager"] = ("Responsable", "Manager"),
        ["managedBy"] = ("Géré par", "Managed by"),
        ["homeDirectory"] = ("Dossier de base", "Home folder"),
        ["homeDrive"] = ("Lecteur du dossier de base", "Home folder drive"),
        ["scriptPath"] = ("Script d'ouverture de session", "Logon script"),
        ["profilePath"] = ("Chemin du profil", "Profile path"),
        ["accountExpires"] = ("Expiration du compte", "Account expires"),
        ["userWorkstations"] = ("Ordinateurs autorisés", "Log on to"),
        ["info"] = ("Remarques", "Notes"),
        ["logonHours"] = ("Horaires d'accès", "Logon hours"),
    };

    private static string AttributeName(string name, bool french) =>
        Attributes.TryGetValue(name, out var t) ? T(french, t.Fr, t.En) : name;

    private static readonly Dictionary<string, (string Fr, string En)> Flags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACCOUNTDISABLE"] = ("Compte désactivé", "Account disabled"),
        ["PASSWD_NOTREQD"] = ("Mot de passe non requis", "Password not required"),
        ["ENCRYPTED_TEXT_PWD_ALLOWED"] = ("Mot de passe avec chiffrement réversible", "Password stored with reversible encryption"),
        ["DONT_EXPIRE_PASSWORD"] = ("Le mot de passe n'expire jamais", "Password never expires"),
        ["SMARTCARD_REQUIRED"] = ("Carte à puce requise", "Smart card required"),
        ["TRUSTED_FOR_DELEGATION"] = ("Approuvé pour la délégation (non contrainte)", "Trusted for (unconstrained) delegation"),
        ["NOT_DELEGATED"] = ("Le compte est sensible et ne peut pas être délégué", "Account is sensitive and cannot be delegated"),
        ["USE_DES_KEY_ONLY"] = ("Chiffrement DES seulement", "Use DES encryption only"),
        ["DONT_REQ_PREAUTH"] = ("Pré-authentification Kerberos désactivée", "Kerberos pre-authentication not required"),
        ["TRUSTED_TO_AUTH_FOR_DELEGATION"] = ("Délégation contrainte avec transition de protocole", "Constrained delegation with protocol transition"),
        ["MUST_CHANGE_PASSWORD"] = ("Doit changer le mot de passe à la prochaine ouverture de session", "Must change password at next logon"),
        ["CANNOT_CHANGE_PASSWORD"] = ("Ne peut pas changer le mot de passe", "Cannot change password"),
    };

    private static string FlagName(string name, bool french) =>
        Flags.TryGetValue(name, out var t) ? T(french, t.Fr, t.En) : name;

    private static readonly Dictionary<string, (string Fr, string En)> Policies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["minPwdLength"] = ("Longueur minimale du mot de passe", "Minimum password length"),
        ["pwdHistoryLength"] = ("Historique des mots de passe", "Password history"),
        ["maxPwdAge"] = ("Durée de vie maximale du mot de passe (jours)", "Maximum password age (days)"),
        ["minPwdAge"] = ("Durée de vie minimale du mot de passe (jours)", "Minimum password age (days)"),
        ["complexity"] = ("Complexité exigée", "Complexity required"),
        ["reversible"] = ("Chiffrement réversible", "Reversible encryption"),
        ["lockoutThreshold"] = ("Seuil de verrouillage", "Lockout threshold"),
        ["lockoutDuration"] = ("Durée de verrouillage (min)", "Lockout duration (min)"),
        ["lockoutWindow"] = ("Réinitialisation du compteur de verrouillage (min)", "Reset lockout counter after (min)"),
        ["machineAccountQuota"] = ("Quota d'ordinateurs joints par utilisateur", "Machine account quota"),
        ["precedence"] = ("Priorité", "Precedence"),
    };

    private static string PolicyName(string name, bool french) =>
        Policies.TryGetValue(name, out var t) ? T(french, t.Fr, t.En) : name;

    // ─── Valeurs ─────────────────────────────────────────────────────────

    /// <summary>Une propriété qui vaut « true » ou rien : sa valeur absente se dit « non ».</summary>
    public static bool IsBoolean(string property) =>
        property is "exists" or "protected" or "blockInheritance" or "abe"
        || property.StartsWith("flag:", StringComparison.Ordinal) || property.StartsWith("member:", StringComparison.Ordinal)
        || property.StartsWith("spn:", StringComparison.Ordinal) || property.StartsWith("delegateTo:", StringComparison.Ordinal)
        || property.StartsWith("appliesTo:", StringComparison.Ordinal) || property.StartsWith("apply:", StringComparison.Ordinal)
        || property.StartsWith("linkedSite:", StringComparison.Ordinal);

    public static string Value(string area, string property, string? value, bool french)
    {
        if (value is null)
            return IsBoolean(property) ? T(french, "non", "no") : T(french, "aucun", "none");
        if (value == Fact.True && (IsBoolean(property) || property is "complexity" or "reversible"))
            return T(french, "oui", "yes");
        if (value == "false") return T(french, "non", "no");
        var (kind, _) = Split(property);
        switch (area)
        {
            case Areas.Ad when property == Properties.Location:
                return value == "." ? T(french, "racine du domaine", "domain root") : value;
            case Areas.Ad when property == "scope":
                return value switch
                {
                    "Global" => T(french, "Globale", "Global"),
                    "DomainLocal" => T(french, "Domaine local", "Domain local"),
                    "Universal" => T(french, "Universelle", "Universal"),
                    _ => value
                };
            case Areas.Ad when property == "category":
                return value switch
                {
                    "Security" => T(french, "Sécurité", "Security"),
                    "Distribution" => "Distribution",
                    _ => value
                };
            case Areas.Ad when kind == "gpoLink":
                return string.Join(", ", value.Split(',').Select(v => v switch
                {
                    "enabled" => T(french, "activé", "enabled"),
                    "disabled" => T(french, "désactivé", "disabled"),
                    "enforced" => T(french, "appliqué (enforced)", "enforced"),
                    _ => v
                }));
            case Areas.Ad when kind == "ace":
                return string.Join(" + ", value.Split(" | ").Select(e => AdAce(e, french)));
            case Areas.Ad when kind == "attr" && value.Contains(':') && !value.Contains('\\') && property is "attr:manager" or "attr:managedBy":
                return Principal(value, french);
            case Areas.Gpo when property == "status":
                return value switch
                {
                    "AllSettingsDisabled" => T(french, "désactivée", "disabled"),
                    "UserSettingsDisabled" => T(french, "paramètres utilisateur désactivés", "user settings disabled"),
                    "ComputerSettingsDisabled" => T(french, "paramètres ordinateur désactivés", "computer settings disabled"),
                    "AllSettingsEnabled" => T(french, "activée", "enabled"),
                    _ => value
                };
            case Areas.Share when kind == "access":
                return string.Join(" + ", value.Split(" | ").Select(e => ShareAccess(e, french)));
            case Areas.File when property == "type":
                return value == "directory" ? T(french, "dossier", "folder") : value == "file" ? T(french, "fichier", "file") : value;
            case Areas.File when property == "size":
                return long.TryParse(value, out var bytes)
                    ? T(french, $"{bytes.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} octets", $"{bytes:N0} bytes")
                    : value;
            case Areas.File when property == "sha256":
                return value.Length > 16 ? value[..16] + "…" : value;
            case Areas.Ntfs when kind == "ace":
                return string.Join(" + ", value.Split('|').Select(e => NtfsAce(e, french)));
            default:
                return value;
        }
    }

    /// <summary>« Allow;CreateChild, DeleteChild;user;*;Descendents » en mots.</summary>
    internal static string AdAce(string entry, bool french)
    {
        var p = entry.Split(';');
        if (p.Length < 5) return entry;
        var allow = p[0] == "Allow" ? T(french, "Autoriser", "Allow") : T(french, "Refuser", "Deny");
        var on = p[2] == "*" ? "" : $" ({p[2]})";
        var objects = p[3] == "*" ? "" : T(french, $", objets {p[3]}", $", {p[3]} objects");
        var scope = p[4] switch
        {
            "None" => T(french, "cet objet", "this object"),
            "All" => T(french, "cet objet et ses descendants", "this object and descendants"),
            "Descendents" => T(french, "les descendants", "descendants"),
            "SelfAndChildren" => T(french, "cet objet et ses enfants", "this object and children"),
            "Children" => T(french, "les enfants", "children"),
            _ => p[4]
        };
        return $"{allow} {p[1]}{on} — {scope}{objects}";
    }

    /// <summary>« Allow:Full » en mots.</summary>
    internal static string ShareAccess(string entry, bool french)
    {
        var p = entry.Split(':');
        if (p.Length < 2) return entry;
        var allow = p[0] == "Allow" ? T(french, "Autoriser", "Allow") : T(french, "Refuser", "Deny");
        var right = p[1] switch
        {
            "Full" => T(french, "Contrôle total", "Full control"),
            "Change" => T(french, "Modifier", "Change"),
            "Read" => T(french, "Lecture", "Read"),
            _ => p[1]
        };
        return french ? $"{allow} : {right}" : $"{allow}: {right}";
    }

    /// <summary>« A;0x1301BF;3 » (type, masque, héritage numéroté comme SMAR-X) comme l'écrit icacls : « (OI)(CI)(M) ».</summary>
    internal static string NtfsAce(string entry, bool french)
    {
        var p = entry.Split(';');
        if (p.Length < 3) return entry;
        try
        {
            var mask = Convert.ToInt32(p[1].Replace("0x", "", StringComparison.OrdinalIgnoreCase), 16);
            var inheritance = (AceInheritance)int.Parse(p[2], CultureInfo.InvariantCulture);
            var type = p[0] == "D" ? AceType.Deny : AceType.Allow;
            return Ntfs.DisplayAce(false, inheritance, type, (NtfsRights)mask);
        }
        catch (FormatException)
        {
            return entry;
        }
        catch (OverflowException)
        {
            return entry;
        }
    }

    // ─── Avertissements du relevé ────────────────────────────────────────

    /// <summary>Un avertissement du script de collecte (« truncated|DC01|C:\Partages|5000 ») en mots.</summary>
    public static string Warning(string code, bool french)
    {
        var p = code.Split('|');
        string Rest(int from) => string.Join("|", p.Skip(from));
        return p[0] switch
        {
            "truncated" when p.Length >= 4 => T(french, $"{p[1]} : {p[2]} n'a été relevé qu'en partie ({p[3]} éléments au plus).",
                $"{p[1]}: {p[2]} was only partly read ({p[3]} items at most)."),
            "unreachable" when p.Length >= 3 => T(french, $"{p[1]} n'a pas pu être relevé : {Rest(2)}", $"{p[1]} could not be read: {Rest(2)}"),
            "ad" => T(french, $"Active Directory n'a pas pu être relevé : {Rest(1)}", $"Active Directory could not be read: {Rest(1)}"),
            "gpo" when p.Length >= 3 => p[1].Length > 0
                ? T(french, $"GPO « {p[1]} » : {Rest(2)}", $"GPO “{p[1]}”: {Rest(2)}")
                : T(french, $"Les GPO n'ont pas pu être relevées : {Rest(2)}", $"GPOs could not be read: {Rest(2)}"),
            "sites" => T(french, $"Les sites n'ont pas pu être relevés : {Rest(1)}", $"Sites could not be read: {Rest(1)}"),
            "list" when p.Length >= 3 => T(french, $"{p[1]} : contenu du dossier interdit, donc pas relevé : {Rest(2)}", $"{p[1]}: folder content denied, so not read: {Rest(2)}"),
            "acl" when p.Length >= 3 => T(french, $"{p[1]} : droits NTFS illisibles pour {Rest(2)}", $"{p[1]}: NTFS permissions unreadable for {Rest(2)}"),
            "hash" when p.Length >= 3 => T(french, $"{p[1]} : contenu illisible (fichier ouvert ?) pour {Rest(2)}", $"{p[1]}: content unreadable (file in use?) for {Rest(2)}"),
            _ => code
        };
    }

    // ─── Vérifications ───────────────────────────────────────────────────

    /// <summary>La phrase d'une vérification : « Utilisateur jdupont existe », « Partage \\SRV\RH : Dossier partagé = D:\RH ».</summary>
    public static string Check(string area, string machine, string subject, string property, string? expected, bool french)
    {
        var who = Subject(area, machine, subject, french);
        if (property == Properties.Exists)
            return expected is null ? T(french, $"{who} n'existe plus", $"{who} no longer exists") : T(french, $"{who} existe", $"{who} exists");
        var what = Property(area, property, french);
        var sep = T(french, " : ", ": ");
        if (IsBoolean(property))
            return expected is null ? $"{who}{sep}{what}{sep}{T(french, "non", "no")}" : $"{who}{sep}{what}";
        return $"{who}{sep}{what} = {Value(area, property, expected, french)}";
    }
}
