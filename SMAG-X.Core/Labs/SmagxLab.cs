using System.Text.Json.Serialization;
using SMADX.Models;

namespace SMAGX.Labs;

/// <summary>
/// Un scénario d'apprentissage SMAG-X (.smagx-lab.json) : un énoncé, un ou deux rôles (les postes), un départ (les
/// commandes jouées avant l'élève : projets sur la forge, commits d'un formateur, fichiers sur les postes) et des
/// objectifs vérifiés sur l'état réel des dépôts, des postes et de la forge, plus des questions de compréhension
/// communes avec SMAD-X. Un scénario à deux rôles se joue sur un seul SMAG-X (deux postes) ou sur deux SMAG-X en réseau.
/// </summary>
public sealed class SmagxLab
{
    public const string FileExtension = ".smagx-lab.json";

    /// <summary>
    /// v2 : questions, parcours, issues, pull requests et branches protégées. Un scénario qui n'en a pas s'écrit encore en
    /// v1, lisible par les SMAG-X plus anciens (<see cref="RequiredFormatVersion"/>).
    /// </summary>
    public const int CurrentFormatVersion = 2;

    public string Format { get; set; } = "smagx-lab";
    public int FormatVersion { get; set; } = CurrentFormatVersion;

    /// <summary>Identifiant stable, ex. « premiers-pas ».</summary>
    public string Id { get; set; } = string.Empty;

    public LocalizedText Title { get; set; } = new();
    public LabLevel Level { get; set; } = LabLevel.Beginner;
    public int DurationMinutes { get; set; } = 20;

    /// <summary>La place dans le parcours (1, 2, 3…) : les scénarios s'enchaînent par difficulté croissante.</summary>
    public int Step { get; set; }

    /// <summary>Le parcours du scénario (« github-foundations ») ; null pour les scénarios d'apprentissage de Git.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Track { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Exam { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ExamCheck { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EngineVersion { get; set; }

    /// <summary>Énoncé en Markdown.</summary>
    public LocalizedText Statement { get; set; } = new();

    /// <summary>Les rôles : un seul (l'élève, avec sa propre identité), ou deux élèves qui partagent la forge.</summary>
    public List<SmagxRole> Roles { get; set; } = [];

    /// <summary>
    /// Le départ, au format des scénarios de fidélité : « forge classe/projet » (projet vide sur gitlab.example,
    /// « forge github.example:moi/projet » sur GitHub), « @formateur » (un poste caché qui prépare la forge) ou « @rôle »,
    /// « $ commande », « write fichier contenu », « key » (la clé du poste enregistrée sur les forges), « trust hôte »
    /// (le serveur déjà accepté). Le travail en commun : « issue projet Titre\nTexte », « label projet nom »,
    /// « milestone projet nom », « pull projet source cible Titre\nTexte », « protect projet branche approbations » ;
    /// « @camille » est un second poste caché, celui d'une personne de l'équipe.
    /// </summary>
    public string Setup { get; set; } = string.Empty;

    public List<SmagxObjective> Objectives { get; set; } = [];
    public List<LabQuestion> Questions { get; set; } = [];

    /// <summary>
    /// Nombre de fois où l'élève peut vérifier ses réponses aux questions en entraînement ; null : la valeur par défaut
    /// (<see cref="LabQuestionChecks"/>). Après la dernière, elles sont figées.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? QuestionChecks { get; set; }

    [JsonIgnore]
    public int? QuestionCheckLimit => LabQuestionChecks.Limit(QuestionChecks);

    /// <summary>Le format qu'il faut savoir lire pour jouer ce scénario.</summary>
    [JsonIgnore]
    public int RequiredFormatVersion => Questions.Count > 0 || Track is not null || Objectives.Any(o => o.Check?.Type >= SmagxCheckType.ForgeIssue)
        || Setup.Split('\n').Any(l => l.Split(' ')[0].Trim() is "issue" or "label" or "milestone" or "pull" or "protect" or "@camille") ? 2 : 1;

    [JsonIgnore]
    public int MaxPoints => Objectives.Where(o => !o.Guard).Sum(o => o.Points) + Questions.Sum(q => q.Points);

    /// <summary>Deux rôles : à deux sur un SMAG-X, ou sur deux SMAG-X en réseau.</summary>
    [JsonIgnore]
    public bool IsPair => Roles.Count > 1;

    /// <summary>Exemplaire du formateur : un examen qui contient encore des indices ou le corrigé de ses questions.</summary>
    [JsonIgnore]
    public bool IsTrainerCopy => Exam && (Questions.Any(q => q.HasAnswerKey || HasText(q.Hint)) || Objectives.Any(o => HasText(o.Hint)));

    /// <summary>
    /// Sujet d'un examen sans « Vérifier » : les objectifs n'y gardent que leur titre et leurs points ; leurs vérifications
    /// restent dans l'exemplaire du formateur, avec lequel Studio corrige. En entraînement, ou quand l'examen permet
    /// « Vérifier », elles restent : le bouton en a besoin.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ChecksWithheld { get; set; }

    /// <summary>Un examen sans « Vérifier » qui a encore ses vérifications : il ne se distribue pas, l'élève pourrait se corriger.</summary>
    [JsonIgnore]
    public bool ChecksExposed => Exam && !ExamCheck && !ChecksWithheld && Objectives.Count > 0;

    private static bool HasText(LocalizedText text) => text.Values.Any(t => !string.IsNullOrWhiteSpace(t));
}

/// <summary>
/// Un rôle du scénario, joué sur un poste : son identifiant (« moi », « alice », « bob »), son identité (vide pour
/// « moi » : celle de l'élève) et ce qu'il a à faire.
/// </summary>
public sealed class SmagxRole
{
    public string Id { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Name { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Email { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Login { get; set; }

    /// <summary>Sur deux SMAG-X, le rôle dont le SMAG-X sert la forge (l'autre la rejoint).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Serves { get; set; }

    /// <summary>Ce que fait ce rôle, rappelé à celui qui le joue.</summary>
    public LocalizedText Brief { get; set; } = new();
}

public sealed class SmagxObjective
{
    public string Id { get; set; } = string.Empty;
    public LocalizedText Title { get; set; } = new();
    public LocalizedText Hint { get; set; } = new();
    public int Points { get; set; } = 1;

    /// <summary>Garde : vraie au départ, elle ne rapporte rien ; violée, elle annule les objectifs du même rôle.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Guard { get; set; }

    public SmagxCheck Check { get; set; } = new();
}

/// <summary>Ce que vérifie un objectif, sur le poste d'un rôle ou sur la forge.</summary>
public enum SmagxCheckType
{
    /// <summary>La configuration Key du poste vaut Value (« {name} », « {email} » : l'identité du rôle) ; sans Value, elle est renseignée.</summary>
    Config,
    /// <summary>Un dépôt existe dans le dossier Repo (relatif au dossier personnel : « projet »).</summary>
    Repository,
    /// <summary>La branche Branch (sinon HEAD) compte au moins Count commits.</summary>
    CommitCount,
    /// <summary>Le dernier commit de Branch (sinon HEAD) contient le fichier File (contenant Text, s'il est donné).</summary>
    FileInCommit,
    /// <summary>Le fichier File du répertoire de travail contient Text (sans Text : il existe).</summary>
    WorkFile,
    /// <summary>Rien à valider : index et répertoire de travail identiques au dernier commit, pas de fusion en cours.</summary>
    Clean,
    /// <summary>Le fichier File est dans le répertoire de travail, non suivi et ignoré par .gitignore.</summary>
    Ignored,
    /// <summary>La branche Branch existe.</summary>
    BranchExists,
    /// <summary>HEAD est sur la branche Branch.</summary>
    OnBranch,
    /// <summary>L'historique de Branch (sinon HEAD) contient un commit de fusion (deux parents).</summary>
    MergeCommit,
    /// <summary>Le dernier commit de Branch (sinon HEAD) a pour message Text.</summary>
    CommitMessage,
    /// <summary>L'historique de Branch (sinon HEAD) contient un commit de message Text.</summary>
    HistoryContains,
    /// <summary>Le dépôt distant Remote (« origin ») désigne le projet Project de la forge Host.</summary>
    Remote,
    /// <summary>La branche Branch suit une branche distante (git push -u, ou clone).</summary>
    Tracks,
    /// <summary>Le compte du rôle a au moins une clé SSH sur la forge Host.</summary>
    KeyOnForge,
    /// <summary>Le poste du rôle a accepté la clé du serveur Host (~/.ssh/known_hosts).</summary>
    KnownHost,
    /// <summary>Le projet Project de la forge a la branche Branch.</summary>
    ForgeBranch,
    /// <summary>Sur la forge, le dernier commit de Branch contient File (contenant Text, s'il est donné).</summary>
    ForgeFile,
    /// <summary>Sur la forge, l'historique de Branch contient un commit du rôle (son nom d'auteur).</summary>
    ForgeAuthor,
    /// <summary>Sur la forge, l'historique de Branch contient un commit de fusion.</summary>
    ForgeMergeCommit,
    /// <summary>La branche Branch du poste et celle de la forge pointent sur le même commit.</summary>
    Synced,
    /// <summary>L'étiquette Text existe (sur le dernier commit de Branch, si Branch est donnée ; annotée, de message Value, si Value est donné).</summary>
    TagExists,
    /// <summary>Sur la forge, le projet Project a l'étiquette Text (mêmes conditions que TagExists).</summary>
    ForgeTag,
    /// <summary>Aucune modification n'attend dans le stash (avec Not : au moins une).</summary>
    StashEmpty,
    /// <summary>L'historique de Branch (sinon HEAD) contient le revert du commit de message Text.</summary>
    CommitReverted,
    /// <summary>
    /// Sur la forge, une issue dont le titre contient Text, dans l'état State, avec l'étiquette Label, le jalon Milestone
    /// et la personne Assignee s'ils sont donnés ; avec Branch, fermée par la fusion de la pull request de cette branche.
    /// </summary>
    ForgeIssue,
    /// <summary>Sur la forge, une pull request de la branche Branch, dans l'état State, ouverte par le rôle s'il est donné, dont le titre contient Text.</summary>
    ForgePullRequest,
    /// <summary>Sur la forge, le rôle a relu la pull request de la branche Branch et donné l'avis State.</summary>
    ForgeReview,
    /// <summary>Sur la forge, la branche Branch est protégée et demande au moins Count approbations (0 : une pull request suffit).</summary>
    ForgeProtected
}

/// <summary>L'état attendu d'une issue (Open, Closed), d'une pull request (Open, Merged, Closed) ou d'une relecture (Approved, ChangesRequested, Commented).</summary>
public enum SmagxForgeState { Open, Closed, Merged, Approved, ChangesRequested, Commented }

/// <summary>Vérification déclarative ; seuls les champs utiles au type sont renseignés.</summary>
public sealed class SmagxCheck
{
    public SmagxCheckType Type { get; set; }

    /// <summary>Le rôle dont le poste est vérifié (null : la forge seule).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Role { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Repo { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Branch { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? File { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Text { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Key { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Value { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Count { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Remote { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Project { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SmagxForgeState? State { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Label { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Milestone { get; set; }

    /// <summary>La personne assignée (« {login} » : le compte du rôle).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Assignee { get; set; }

    /// <summary>La forge : « gitlab.example » (par défaut) ou « github.example ».</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Host { get; set; }

    /// <summary>Inverse la vérification (« le fichier ne contient pas de marqueur de conflit »).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Not { get; set; }
}
