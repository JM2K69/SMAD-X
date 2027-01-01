using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using SMADX.Services.Audit;

namespace SMADX.Models
{
    /// <summary>
    /// Exercice (« lab ») au format .smadx-lab.json : un énoncé, un domaine de départ et des objectifs
    /// vérifiés automatiquement par le moteur d'audit et la comparaison avec le domaine de départ.
    /// </summary>
    public sealed class LabDefinition
    {
        /// <summary>
        /// Version du format des exercices écrite par cette version de SMAD-X. v2 : gardes explicites
        /// (<see cref="LabObjective.Guard"/>), réglages d'examen et version du moteur. v3 : questions de
        /// compréhension (<see cref="Questions"/>) et crédit partiel (<see cref="LabObjective.Partial"/>). v4 : vérifications de
        /// découverte (<see cref="LabCheckType.InContainer"/> et suivantes). v5 : stratégie résultante des GPO
        /// (<see cref="LabCheckType.GpoApplies"/> et suivantes) et les outils d'analyse ajoutés avec elle.
        /// </summary>
        public const int CurrentFormatVersion = 5;

        /// <summary>
        /// Plus ancien format qui sait lire ces vérifications : v5 si l'une porte sur la stratégie résultante, v4 si l'une
        /// est une vérification de découverte, v3 sinon. Un exercice qui n'en emploie pas reste lisible par les versions précédentes de SMAD-X ; un exercice
        /// qui en emploie leur demande d'être mises à jour au lieu d'échouer sur un type inconnu.
        /// </summary>
        public static int RequiredFormatVersion(IEnumerable<LabCheck> checks) =>
            checks.Select(c => c.Type >= LabCheckType.GpoApplies ? 5 : c.Type >= LabCheckType.InContainer ? 4 : 3).Append(3).Max();

        /// <summary>
        /// Le même pour un exercice entier. Une version plus ancienne ne fermerait pas les outils qu'elle ne connaît pas, et
        /// perdrait l'héritage bloqué, le filtrage et les paramètres des GPO du domaine de départ : il lui faut v5.
        /// </summary>
        public static int RequiredFormatVersion(LabDefinition lab) =>
            lab.ExamClosedTools >= LabTools.ResultantPolicy || HasPolicyDetails(lab.Start?.Domain) ? 5
                : RequiredFormatVersion(lab.ChecksWithheld ? [] : lab.Objectives.Select(o => o.Check));

        private static bool HasPolicyDetails(ADObject? o) =>
            o != null && (o.BlockGpoInheritance || o.DisabledGPOs != null || o.GpoStatus != null || o.GpoAppliesTo != null || o.GpoReadableBy != null || o.GpoSettings != null || o.Children.Any(HasPolicyDetails));

        public string Format { get; set; } = "smadx-lab";
        public int FormatVersion { get; set; } = CurrentFormatVersion;

        /// <summary>Identifiant stable, ex. « kerberoasting » (sert aussi au nom du rapport).</summary>
        public string Id { get; set; } = string.Empty;

        public LocalizedText Title { get; set; } = new();

        /// <summary>
        /// Langue de l'exercice (« fr-FR », « en-US ») quand son domaine est écrit dans une seule langue ;
        /// null pour un exercice bilingue. Le menu ne propose que les exercices de la langue de l'interface.
        /// </summary>
        public string? Language { get; set; }

        /// <summary>Série de l'exercice dans le menu (ex. « attack-paths ») ; null pour les exercices généraux.</summary>
        public string? Category { get; set; }

        public LabLevel Level { get; set; } = LabLevel.Beginner;
        public int DurationMinutes { get; set; } = 20;

        /// <summary>
        /// Mode examen : ni indice, ni vérification, ni « Recommencer » ; l'apprenant enregistre sa copie et
        /// le formateur la corrige dans SMAD-X Studio. Écrit seulement s'il est activé.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Exam { get; set; }

        /// <summary>
        /// En examen, « Vérifier » reste disponible : l'apprenant voit quels objectifs sont atteints, sans
        /// score ni explication. Écrit seulement s'il est activé.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ExamCheck { get; set; }

        /// <summary>Outils d'analyse fermés pendant l'examen ; tous ouverts par défaut.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public LabTools ExamClosedTools { get; set; }

        /// <summary>Vérifications du QCM qu'un exercice d'entraînement permet quand il ne précise rien.</summary>
        public const int DefaultQuestionChecks = LabQuestionChecks.Default;

        /// <summary>Valeur de <see cref="QuestionChecks"/> qui lève la limite.</summary>
        public const int UnlimitedQuestionChecks = LabQuestionChecks.Unlimited;

        /// <summary>
        /// Vérifications des questions permises à l'apprenant en entraînement : absent = <see cref="DefaultQuestionChecks"/>,
        /// 0 = aucune (le formateur corrige les réponses), <see cref="UnlimitedQuestionChecks"/> = sans limite. Après la
        /// dernière, les réponses sont figées. Les objectifs, eux, se vérifient sans limite ; en examen, les questions ne se
        /// vérifient jamais. Écrit seulement s'il diffère du défaut.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? QuestionChecks { get; set; }

        /// <summary>Nombre de vérifications du QCM permises ; null = sans limite.</summary>
        [JsonIgnore]
        public int? QuestionCheckLimit => LabQuestionChecks.Limit(QuestionChecks);

        /// <summary>Version de SMAD-X qui a écrit l'exercice (null avant la 0.9).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? EngineVersion { get; set; }

        /// <summary>Énoncé en Markdown.</summary>
        public LocalizedText Statement { get; set; } = new();

        /// <summary>
        /// Date à laquelle les dates du domaine de départ ont été figées. À l'ouverture, toutes les dates
        /// sont décalées de (maintenant − ReferenceDate) : un compte « actif » reste actif quelle que soit
        /// la date à laquelle l'exercice est fait.
        /// </summary>
        public DateTime ReferenceDate { get; set; } = DateTime.Today;

        /// <summary>Domaine de départ (document SMAD-X complet, migré à la lecture comme un fichier .smad-x.json).</summary>
        public ADRootDocument Start { get; set; } = null!;

        public List<LabObjective> Objectives { get; set; } = new();

        /// <summary>Questions de compréhension, notées avec les objectifs.</summary>
        public List<LabQuestion> Questions { get; set; } = new();

        /// <summary>Total des points, objectifs et questions ; une garde n'en rapporte pas.</summary>
        public int MaxPoints => ObjectivePoints + Questions.Sum(q => q.Points);

        /// <summary>Points des objectifs seuls : ceux que rapporte le domaine (le domaine corrigé les obtient tous).</summary>
        [JsonIgnore]
        public int ObjectivePoints => Objectives.Where(o => !o.Guard).Sum(o => o.Points);

        /// <summary>
        /// Exemplaire du formateur : un examen qui contient encore des indices ou le corrigé de ses questions.
        /// Il ne se distribue pas, et SMAD-X refuse de l'ouvrir : on distribue le sujet (voir
        /// <see cref="Services.Labs.LabService.SerializeSubject"/>).
        /// </summary>
        [JsonIgnore]
        public bool IsTrainerCopy => Exam && (Questions.Any(q => q.HasAnswerKey || HasText(q.Hint)) || Objectives.Any(o => HasText(o.Hint)));

        /// <summary>
        /// Sujet d'un examen sans « Vérifier » : les objectifs n'y gardent que leur titre et leurs points ; leurs
        /// vérifications restent dans l'exemplaire du formateur, avec lequel Studio corrige. Un apprenant ne peut donc
        /// pas corriger sa copie avant de la rendre. En entraînement, ou quand l'examen permet « Vérifier », les
        /// vérifications restent : le bouton en a besoin.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ChecksWithheld { get; set; }

        /// <summary>
        /// Un examen sans « Vérifier » qui contient encore ses vérifications : l'exemplaire du formateur, ou un sujet
        /// exporté par une version plus ancienne. Il ne se distribue pas : l'apprenant pourrait se corriger.
        /// </summary>
        [JsonIgnore]
        public bool ChecksExposed => Exam && !ExamCheck && !ChecksWithheld && Objectives.Count > 0;

        private static bool HasText(LocalizedText text) => text.Values.Any(t => !string.IsNullOrWhiteSpace(t));

        /// <summary>Vrai si l'outil est fermé : seulement en examen.</summary>
        public bool IsClosed(LabTools tool) => Exam && ExamClosedTools.HasFlag(tool);
    }

    /// <summary>Outils d'analyse de SMAD-X que le formateur peut fermer pendant un examen.</summary>
    [Flags]
    public enum LabTools
    {
        None = 0,
        /// <summary>Audit de sécurité (constats et score).</summary>
        Audit = 1,
        /// <summary>Chemins d'attaque, et le graphe qui les montre.</summary>
        AttackPaths = 2,
        /// <summary>Comparaison avant / après.</summary>
        Comparison = 4,
        /// <summary>Section « Comment corriger » des fiches de l'audit.</summary>
        FixGuidance = 8,
        /// <summary>Stratégie résultante : les GPO qui s'appliquent, et pourquoi.</summary>
        ResultantPolicy = 16,
        /// <summary>« En PowerShell » : les commandes de ce que l'apprenant a fait.</summary>
        PowerShell = 32
    }

    public sealed class LabObjective
    {
        public string Id { get; set; } = string.Empty;
        public LocalizedText Title { get; set; } = new();
        public LocalizedText Hint { get; set; } = new();
        public int Points { get; set; } = 1;

        /// <summary>
        /// Garde : déjà atteinte au départ, elle ne rapporte aucun point et protège un objet contre une
        /// correction brutale (supprimer le compte au lieu de le corriger). Violée, elle annule les objectifs
        /// qui concernaient cet objet au départ. Écrit seulement pour une garde.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Guard { get; set; }

        /// <summary>
        /// Crédit partiel : un objectif à moitié atteint (3 constats levés sur 4, score à mi-chemin) rapporte la part
        /// correspondante des points. Pour les vérifications qui se comptent (voir
        /// <see cref="Services.Labs.LabAuthoring.CanBePartial"/>). Écrit seulement s'il est activé.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Partial { get; set; }

        public LabCheck Check { get; set; } = new();
    }

    /// <summary>Ce que vérifie un objectif.</summary>
    public enum LabCheckType
    {
        /// <summary>Plus aucun constat de la règle RuleId (sur Object si précisé).</summary>
        RuleClear,
        /// <summary>Plus aucun constat de gravité Severity ou plus grave.</summary>
        NoFindingAtOrAbove,
        /// <summary>Score d'audit au moins égal à Score.</summary>
        ScoreAtLeast,
        ObjectExists,
        ObjectAbsent,
        /// <summary>Object est membre de Group (effectivement, par imbrication, si Effective).</summary>
        MemberOf,
        NotMemberOf,
        HasFlag,
        NotHasFlag,
        /// <summary>Object est classé dans le tier Tier.</summary>
        TierIs,
        /// <summary>Trustee a une délégation directe de catégorie RightCategory sur Target.</summary>
        DelegationExists,
        /// <summary>Trustee a au moins une délégation directe, et toutes sont de catégories AllowedCategories.</summary>
        DelegationOnly,
        /// <summary>Object n'a subi aucun changement par rapport au domaine de départ.</summary>
        NotModified,
        /// <summary>
        /// Plus aucun chemin d'attaque vers le contrôle du domaine depuis Object (« any-domain-user » :
        /// n'importe quel utilisateur), ou, sans Object, depuis aucune source hors Tier 0.
        /// </summary>
        NoAttackPath,
        /// <summary>
        /// Object se trouve dans l'OU, le conteneur ou le domaine Container : n'importe où dessous si Effective (une
        /// OU enfant compte), directement dedans sinon.
        /// </summary>
        InContainer,
        /// <summary>Le groupe Object a l'étendue Scope (domaine local, globale, universelle).</summary>
        GroupScopeIs,
        /// <summary>Le groupe Object est du type Category (sécurité ou distribution).</summary>
        GroupCategoryIs,
        /// <summary>La GPO Object est liée à l'OU ou au domaine Container.</summary>
        GpoLinked,
        /// <summary>La PSO Object s'applique directement à l'utilisateur ou au groupe Target.</summary>
        PsoAppliesTo,
        /// <summary>La GPO Object s'applique à Target : un ordinateur, ou un utilisateur sur l'ordinateur Computer.</summary>
        GpoApplies,
        /// <summary>La GPO Object ne s'applique pas à Target.</summary>
        GpoNotApplies,
        /// <summary>
        /// Le paramètre de GPO Setting vaut Value pour Target (un ordinateur, ou un utilisateur sur Computer), quelle que
        /// soit la GPO qui l'emporte ; sans Value, il n'est pas configuré.
        /// </summary>
        ResultantSetting
    }

    /// <summary>
    /// Vérification déclarative ; seuls les champs utiles au type sont renseignés. Les champs des vérifications de découverte ne
    /// s'écrivent que s'ils sont remplis : les exercices existants gardent le même fichier.
    /// </summary>
    public sealed class LabCheck
    {
        public LabCheckType Type { get; set; }
        public string? RuleId { get; set; }
        public AuditSeverity? Severity { get; set; }
        public int? Score { get; set; }

        /// <summary>Nom de l'objet visé (unique dans le domaine de l'exercice).</summary>
        public string? Object { get; set; }
        public ADObjectType? ObjectType { get; set; }
        public string? Group { get; set; }
        public bool Effective { get; set; } = true;
        public ADAccountFlags? Flag { get; set; }
        public string? Tier { get; set; }
        public string? Trustee { get; set; }
        public string? Target { get; set; }
        public RightCategory? RightCategory { get; set; }
        public List<RightCategory>? AllowedCategories { get; set; }

        /// <summary>L'OU, le conteneur ou le domaine visé (son nom) : InContainer, GpoLinked.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Container { get; set; }

        /// <summary>L'étendue attendue d'un groupe : GroupScopeIs.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ADGroupScope? Scope { get; set; }

        /// <summary>Le type attendu d'un groupe (sécurité ou distribution) : GroupCategoryIs.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ADGroupCategory? Category { get; set; }

        /// <summary>L'ordinateur où l'utilisateur Target ouvre sa session : GpoApplies, GpoNotApplies, ResultantSetting.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Computer { get; set; }

        /// <summary>Le paramètre de GPO (identifiant de <see cref="GpoSettings"/>) : ResultantSetting.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Setting { get; set; }

        /// <summary>La valeur attendue du paramètre ; null : non configuré.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Value { get; set; }
    }
}
