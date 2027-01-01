using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SMADX.Models
{
    /// <summary>
    /// Représente un objet Active Directory (Domain, OU, User, Group, Computer, etc.)
    /// </summary>
    public partial class ADObject : ObservableObject, IGpoLinkHolder
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        [ObservableProperty]
        private string _name = string.Empty;

        public ADObjectType Type { get; set; }

        [ObservableProperty]
        private string _description = string.Empty;

        [ObservableProperty]
        private string _distinguishedName = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(TierColor))]
        private string? _tier = null; // For tiering model (Tier 0, Tier 1, Tier 2)

        [JsonIgnore]
        public string TierColor
        {
            get
            {
                if (string.IsNullOrEmpty(Tier))
                    return "#808080"; // Gris par défaut

                return TierConfigurationService.Instance.GetTierColor(Tier);
            }
        }

        public ObservableCollection<ADObject> Children { get; set; } = new ObservableCollection<ADObject>();

        [JsonIgnore]
        public ADObject? Parent { get; set; }

        // --- Relations inter-objets ---

        /// <summary>
        /// Pour User/Group : liste des SAMAccountNames des groupes dont cet objet est membre
        /// </summary>
        public ObservableCollection<string> MemberOf { get; set; } = new();

        /// <summary>
        /// Pour OU : liste des noms de GPO liées à cette OU, de la plus prioritaire (ordre de lien 1) à la moins prioritaire
        /// </summary>
        public ObservableCollection<string> LinkedGPOs { get; set; } = new();

        private ObservableCollection<string>? _enforcedGPOs;

        /// <inheritdoc cref="IGpoLinkHolder.EnforcedGPOs"/>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? EnforcedGPOs
        {
            get => _enforcedGPOs;
            set => SetProperty(ref _enforcedGPOs, value);
        }

        private ObservableCollection<string>? _disabledGPOs;

        /// <inheritdoc cref="IGpoLinkHolder.DisabledGPOs"/>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? DisabledGPOs
        {
            get => _disabledGPOs;
            set => SetProperty(ref _disabledGPOs, value);
        }

        /// <summary>
        /// Pour les contrôleurs de domaine (Computer) : nom du site AD auquel l'objet appartient.
        /// </summary>
        public string? SiteName { get; set; }

        /// <summary>
        /// Pour PSO : liste des SAMAccountNames (users/groupes) auxquels ce PSO s'applique
        /// </summary>
        public ObservableCollection<string> PSOAppliesTo { get; set; } = new();

        /// <summary>
        /// ACL-based delegations found on this OU/Container.
        /// </summary>
        public ObservableCollection<ADDelegation> Delegations { get; set; } = new();

        /// <summary>Number of direct (non-inherited) delegations on this object.</summary>
        [JsonIgnore]
        public int DirectDelegationCount => Delegations.Count(d => !d.IsInherited);

        /// <summary>True if this object carries at least one direct delegation.</summary>
        [JsonIgnore]
        public bool HasDelegations => DirectDelegationCount > 0;

        /// <summary>Emoji icon matching the object type (same as main TreeView).</summary>
        [JsonIgnore]
        public string Icon => Type switch
        {
            ADObjectType.Domain               => "🌐",
            ADObjectType.OrganizationalUnit   => "📁",
            ADObjectType.Container            => "📦",
            ADObjectType.User                 => "👤",
            ADObjectType.Group                => "👥",
            ADObjectType.Computer             => "💻",
            ADObjectType.GMSA                 => "🔐",
            ADObjectType.Policy               => "📋",
            ADObjectType.PasswordSettingsObject => "🔑",
            _                                 => "❓"
        };

        // --- Attributs de sécurité (comptes et groupes) ---

        /// <summary>
        /// Pour un compte ou un groupe intégré à AD, importé d'un vrai domaine : son SID (S-1-5-32-548, ou S-1-5-21-domain-512
        /// sans l'identifiant du domaine). SMAD-X le reconnaît ainsi quel que soit son nom : traduit par Windows ou renommé
        /// (voir <see cref="Services.BuiltInPrincipals"/>). Null pour tout autre objet, et dans un domaine fait dans SMAD-X.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BuiltInSid { get; set; }

        /// <summary>Pour User / Computer / GMSA : bits de userAccountControl liés à la sécurité.</summary>
        public ADAccountFlags AccountFlags { get; set; }

        /// <summary>Pour User / Computer / GMSA : SPN (servicePrincipalName), ex. MSSQLSvc/sql01.contoso.com:1433.</summary>
        public ObservableCollection<string> ServicePrincipalNames { get; set; } = new();

        /// <summary>Pour User / Computer / GMSA : services cibles de la délégation contrainte (msDS-AllowedToDelegateTo).</summary>
        public ObservableCollection<string> AllowedToDelegateTo { get; set; } = new();

        /// <summary>
        /// adminCount = 1 : l'objet est (ou a été) membre d'un groupe protégé. SDProp lui applique
        /// alors toutes les heures les ACL d'AdminSDHolder, et ne remet pas l'attribut à 0 s'il en sort.
        /// </summary>
        public bool AdminCount { get; set; }

        /// <summary>Pour Group : portée (null pour les autres types).</summary>
        public ADGroupScope? GroupScope { get; set; }

        /// <summary>Pour Group : sécurité ou distribution (null pour les autres types).</summary>
        public ADGroupCategory? GroupCategory { get; set; }

        /// <summary>Propriétaire de l'objet (SAMAccountName). Il peut modifier les ACL de l'objet.</summary>
        public string? Owner { get; set; }

        /// <summary>
        /// Pour User / Computer / GMSA : dernière ouverture de session (lastLogonTimestamp, répliqué
        /// avec un retard de 9 à 14 jours). Null = jamais connecté ou inconnu.
        /// </summary>
        public DateTime? LastLogonTimestamp { get; set; }

        /// <summary>Pour User / Computer / GMSA : dernier changement de mot de passe (pwdLastSet). Null = inconnu.</summary>
        public DateTime? PwdLastSet { get; set; }

        /// <summary>Vrai si le type porte des attributs de compte (userAccountControl, SPN, délégation).</summary>
        [JsonIgnore]
        public bool IsAccount => Type is ADObjectType.User or ADObjectType.Computer or ADObjectType.GMSA;

        // --- Propriétés spécifiques PSO (Fine-Grained Password Policy) ---

        public int? PSOPrecedence { get; set; }
        public int? PSOMinPasswordLength { get; set; }
        public int? PSOPasswordHistoryCount { get; set; }
        public bool? PSOComplexityEnabled { get; set; }
        public int? PSOMaxPasswordAgeDays { get; set; }
        public int? PSOMinPasswordAgeDays { get; set; }
        public int? PSOLockoutThreshold { get; set; }
        public int? PSOLockoutDurationMinutes { get; set; }
        public int? PSOLockoutObservationWindowMinutes { get; set; }

        /// <summary>
        /// Pour le domaine : ms-DS-MachineAccountQuota, nombre d'ordinateurs que tout utilisateur authentifié peut
        /// joindre au domaine (10 par défaut). Null = inconnu (document d'avant la 0.9.1).
        /// </summary>
        public int? MachineAccountQuota { get; set; }

        /// <summary>
        /// Pour le domaine : version de Windows Server qui a promu son premier contrôleur, dont il garde les objets et les
        /// permissions par défaut. Null = inconnue (domaine importé d'un AD qui ne la dit pas, document d'avant la 0.12).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public WindowsServerVersion? ServerVersion { get; set; }

        /// <summary>
        /// Pour le domaine : date de l'export d'un vrai AD par le script d'import. Null = domaine créé dans SMAD-X, ou
        /// export d'avant la 0.20 (voir <see cref="Services.DomainPseudonymizer.IsRealExport"/>).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? ExportedAt { get; set; }

        /// <summary>
        /// Pour OU et domaine : héritage des GPO bloqué (« Bloquer l'héritage », gPOptions = 1). Les GPO liées plus haut ne
        /// s'appliquent plus aux objets qu'elle contient, sauf celles dont le lien est appliqué (« Enforced »).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool BlockGpoInheritance
        {
            get => _blockGpoInheritance;
            set => SetProperty(ref _blockGpoInheritance, value);
        }

        private bool _blockGpoInheritance;

        /// <summary>
        /// Pour le domaine importé d'un vrai AD : les GPO liées sont rangées par priorité. gPLink les écrit dans l'ordre
        /// inverse, que les exports d'avant la 0.24.1 gardaient tel quel ; SMAD-X les remet dans l'ordre à l'ouverture
        /// (voir <see cref="Services.ADDataService.OrderImportedGpoLinks"/>).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool GpoLinksByPrecedence { get; set; }

        /// <summary>
        /// Pour le domaine : noms, descriptions et DN remplacés par des pseudonymes (Fichier > Pseudonymiser le domaine,
        /// voir <see cref="Services.DomainPseudonymizer"/>). Studio ne prévient plus avant d'en faire un exercice.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Pseudonymized { get; set; }

        /// <summary>
        /// Pour le domaine : modèle de cloisonnement en tiers appliqué (identifiant d'un <see cref="TierModelDefinition"/> :
        /// microsoft, hardenad), et sa version. Null = aucun modèle appliqué.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TierModel { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? TierModelVersion { get; set; }

        /// <summary>
        /// Pour le domaine : silos de stratégies d'authentification (rangés par AD dans la configuration de la forêt).
        /// Null = aucun silo.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<ADAuthenticationSilo>? AuthenticationSilos { get; set; }

        // --- GPO : paramètres qui changent les chemins d'attaque des ordinateurs où elle s'applique ---

        /// <summary>
        /// Pour Policy : « Interdire l'ouverture d'une session locale » (SeDenyInteractiveLogonRight), comptes et groupes
        /// refusés. Null = paramètre non défini.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? GpoDenyInteractiveLogon { get; set; }

        /// <summary>
        /// Pour Policy : « Interdire l'ouverture de session par les services Bureau à distance »
        /// (SeDenyRemoteInteractiveLogonRight). Null = paramètre non défini.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? GpoDenyRemoteInteractiveLogon { get; set; }

        /// <summary>Pour Policy : membres que la GPO met dans le groupe local Administrateurs. Null = paramètre non défini.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? GpoLocalAdmins { get; set; }

        /// <summary>
        /// Pour Policy : <see cref="GpoLocalAdmins"/> remplace les membres du groupe (groupes restreints) au lieu de s'y
        /// ajouter (préférences).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool GpoReplaceLocalAdmins { get; set; }

        /// <summary>Pour Policy : moitiés désactivées (« État GPO » dans la console). Null = tous les paramètres sont activés.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public GpoStatus? GpoStatus { get; set; }

        /// <summary>Pour Policy : filtre WMI, ordinateurs auxquels la GPO s'applique. Null = tous.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public GpoComputerFilter? GpoComputerFilter { get; set; }

        /// <summary>
        /// Pour Policy : filtrage de sécurité, comptes et groupes qui ont les droits Lire et Appliquer la stratégie de groupe.
        /// Null = Authenticated Users, comme une GPO neuve.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? GpoAppliesTo { get; set; }

        /// <summary>
        /// Pour Policy : comptes et groupes qui ont le droit Lire sans celui de l'appliquer. Depuis MS16-072, c'est
        /// l'ordinateur qui lit les GPO de l'utilisateur : une GPO filtrée sur un groupe d'utilisateurs doit rester lisible
        /// par les ordinateurs. Null = aucun.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? GpoReadableBy { get; set; }

        /// <summary>
        /// Pour Policy : paramètres définis (<see cref="Models.GpoSettings"/>) et leur valeur. Null = aucun ; un paramètre
        /// absent n'est pas configuré.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.SortedDictionary<string, string>? GpoSettings { get; set; }

        /// <summary>
        /// Pour Policy importée : valeurs de Registry.pol relevées par le script (« HKLM\clé|valeur|donnée »). SMAD-X en tire
        /// <see cref="GpoSettings"/> à l'ouverture, puis les oublie.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.List<string>? GpoRegistry { get; set; }

        /// <summary>
        /// Pour Policy : requêtes du filtre WMI d'une GPO importée (msWMI-Parm2). SMAD-X en tire
        /// <see cref="GpoComputerFilter"/> à l'ouverture du document (voir <see cref="Services.WmiQueryFilter"/>).
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? GpoWmiQuery { get; set; }

        // --- Ordinateurs : LAPS, administrateurs locaux, sessions ---

        /// <summary>
        /// Pour Computer : expiration du mot de passe de l'administrateur local géré par LAPS (Windows LAPS
        /// msLAPS-PasswordExpirationTime, ou LAPS historique ms-Mcs-AdmPwdExpirationTime). Null = pas de LAPS.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? LapsPasswordExpiration { get; set; }

        /// <summary>Pour Computer : comptes et groupes du groupe local Administrateurs de la machine.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? LocalAdmins { get; set; }

        /// <summary>
        /// Pour Computer : comptes qui ont ouvert une session sur la machine. Leurs identifiants restent en mémoire,
        /// et tout administrateur de la machine peut les y voler.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ObservableCollection<string>? Sessions { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.Now;

        public DateTime ModifiedDate { get; set; } = DateTime.Now;

        public ADObject()
        {
        }

        public ADObject(string name, ADObjectType type)
        {
            Name = name;
            Type = type;
        }

        /// <summary>
        /// Calcule le Distinguished Name basé sur la hiérarchie
        /// </summary>
        public void UpdateDistinguishedName()
        {
            var parts = new System.Collections.Generic.List<string>();
            var current = this;

            while (current != null)
            {
                if (current.Type == ADObjectType.Domain)
                {
                    // Pour les domaines, séparer par les points : contoso.com → DC=contoso,DC=com
                    var domainParts = current.Name.Split('.');
                    foreach (var domainPart in domainParts)
                    {
                        parts.Add("DC=" + domainPart);
                    }
                }
                else
                {
                    var prefix = current.Type switch
                    {
                        ADObjectType.OrganizationalUnit => "OU=",
                        ADObjectType.Container => "CN=",
                        ADObjectType.User => "CN=",
                        ADObjectType.Group => "CN=",
                        ADObjectType.Computer => "CN=",
                        ADObjectType.GMSA => "CN=",
                        ADObjectType.Policy => "CN=",
                        ADObjectType.PasswordSettingsObject => "CN=",
                        _ => "CN="
                    };
                    parts.Add(prefix + current.Name);
                }
                current = current.Parent;
            }

            // Ne pas inverser - le DN va de l'objet (CN) vers le domaine (DC)
            DistinguishedName = string.Join(",", parts);
        }

        /// <summary>
        /// Recalcule le DN de l'objet et de tous ses descendants (après renommage, collage ou
        /// création). Les délégations posées sur un objet suivent son nouveau DN.
        /// </summary>
        public void UpdateDistinguishedNameTree()
        {
            var oldDn = DistinguishedName;
            UpdateDistinguishedName();

            foreach (var d in Delegations.Where(d => string.Equals(d.TargetDN, oldDn, StringComparison.OrdinalIgnoreCase)))
                d.TargetDN = DistinguishedName;

            foreach (var child in Children)
                child.UpdateDistinguishedNameTree();
        }

        /// <summary>
        /// Clone l'objet et tous ses enfants
        /// </summary>
        public ADObject Clone()
        {
            var clone = new ADObject
            {
                Id = Guid.NewGuid(),
                Name = Name + " (Copy)",
                Type = Type,
                Description = Description,
                // Conservé pour que le recalcul du DN après collage puisse recibler les délégations
                DistinguishedName = DistinguishedName,
                Tier = Tier,
                SiteName = SiteName,
                MemberOf = new ObservableCollection<string>(MemberOf),
                LinkedGPOs = new ObservableCollection<string>(LinkedGPOs),
                EnforcedGPOs = EnforcedGPOs is { } enforced ? new ObservableCollection<string>(enforced) : null,
                DisabledGPOs = DisabledGPOs is { } disabled ? new ObservableCollection<string>(disabled) : null,
                BlockGpoInheritance = BlockGpoInheritance,
                PSOAppliesTo = new ObservableCollection<string>(PSOAppliesTo),
                Delegations = new ObservableCollection<ADDelegation>(Delegations.Select(d => new ADDelegation
                {
                    TrusteeName = d.TrusteeName,
                    TrusteeType = d.TrusteeType,
                    TargetDN = d.TargetDN,
                    Right = d.Right,
                    RightCategory = d.RightCategory,
                    IsInherited = d.IsInherited,
                    Tier = d.Tier
                })),
                // Comme la copie dans « Utilisateurs et ordinateurs AD » : les options du compte et la
                // délégation sont reprises, mais pas les SPN (ils doivent rester uniques dans la forêt),
                // ni adminCount (posé par SDProp), ni le propriétaire (le créateur de la copie)
                AccountFlags = AccountFlags,
                AllowedToDelegateTo = new ObservableCollection<string>(AllowedToDelegateTo),
                // Les administrateurs locaux suivent la copie ; ni les sessions ni le mot de passe LAPS
                LocalAdmins = LocalAdmins is { } admins ? new ObservableCollection<string>(admins) : null,
                GroupScope = GroupScope,
                GroupCategory = GroupCategory,
                PSOPrecedence = PSOPrecedence,
                PSOMinPasswordLength = PSOMinPasswordLength,
                PSOPasswordHistoryCount = PSOPasswordHistoryCount,
                PSOComplexityEnabled = PSOComplexityEnabled,
                PSOMaxPasswordAgeDays = PSOMaxPasswordAgeDays,
                PSOMinPasswordAgeDays = PSOMinPasswordAgeDays,
                PSOLockoutThreshold = PSOLockoutThreshold,
                PSOLockoutDurationMinutes = PSOLockoutDurationMinutes,
                PSOLockoutObservationWindowMinutes = PSOLockoutObservationWindowMinutes,
                GpoDenyInteractiveLogon = GpoDenyInteractiveLogon is { } denyLocal ? new ObservableCollection<string>(denyLocal) : null,
                GpoDenyRemoteInteractiveLogon = GpoDenyRemoteInteractiveLogon is { } denyRemote ? new ObservableCollection<string>(denyRemote) : null,
                GpoLocalAdmins = GpoLocalAdmins is { } gpoAdmins ? new ObservableCollection<string>(gpoAdmins) : null,
                GpoReplaceLocalAdmins = GpoReplaceLocalAdmins,
                GpoStatus = GpoStatus,
                GpoComputerFilter = GpoComputerFilter,
                GpoWmiQuery = GpoWmiQuery,
                GpoAppliesTo = GpoAppliesTo is { } appliesTo ? new ObservableCollection<string>(appliesTo) : null,
                GpoReadableBy = GpoReadableBy is { } readableBy ? new ObservableCollection<string>(readableBy) : null,
                GpoSettings = GpoSettings is { } settings ? new System.Collections.Generic.SortedDictionary<string, string>(settings, StringComparer.Ordinal) : null,
                AuthenticationSilos = AuthenticationSilos is { } silos ? new ObservableCollection<ADAuthenticationSilo>(silos.Select(s => s.Copy())) : null,
                CreatedDate = DateTime.Now,
                ModifiedDate = DateTime.Now
            };

            foreach (var child in Children)
            {
                var childClone = child.Clone();
                childClone.Parent = clone;
                clone.Children.Add(childClone);
            }

            return clone;
        }

        /// <summary>
        /// Compte récursivement les objets par type
        /// </summary>
        public System.Collections.Generic.Dictionary<ADObjectType, int> CountObjectsByType()
        {
            var counts = new System.Collections.Generic.Dictionary<ADObjectType, int>();
            CountRecursive(this, counts);
            return counts;
        }

        private static void CountRecursive(ADObject obj, System.Collections.Generic.Dictionary<ADObjectType, int> counts)
        {
            if (!counts.ContainsKey(obj.Type))
                counts[obj.Type] = 0;
            counts[obj.Type]++;

            foreach (var child in obj.Children)
            {
                CountRecursive(child, counts);
            }
        }
    }
}
