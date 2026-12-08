// Génère la série « Découverte d'AD », en français et en anglais : SMAD-X.Core/Labs/{decouverte,discovery}-*.smadx-lab.json
// (menu Exercices > Découverte d'AD). Elle suit le cours de première année (Bloc 2, Semestre 2) : le scénario Contoso, Ltd.,
// un domaine neuf promu par Windows Server 2022, puis les objets, les étendues de groupe (AGDLP), les UO, les PSO et un bilan.
// Chaque exercice part du domaine tel que le précédent l'a laissé : on peut les enchaîner, ou en faire un seul.
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;

var labDir = args.Length > 0 ? args[0] : throw new ArgumentException("Dossier de sortie attendu : SMAD-X.Core/Labs");
Directory.CreateDirectory(labDir);
var reference = new DateTime(2026, 10, 22);
const string DomainName = "contoso.local";
const string Category = "discovery";
var data = new ADDataService();
var fr = true; // langue des exercices en cours de construction
var n = new Names(fr);
var builder = new LabDomainBuilder("fr-FR", reference);

string T(string french, string english) => fr ? french : english;
string Culture() => fr ? "fr-FR" : "en-US";
// Fins de ligne LF partout : sinon les textes prendraient celles du fichier source (CRLF selon la configuration Git)
LocalizedText Text(string text) => new() { [Culture()] = text.ReplaceLineEndings("\n").Trim() };
IEnumerable<ADObject> Flatten(ADObject o) => LabDomainBuilder.Flatten(o);
ADObject Find(ADObject root, string name, ADObjectType? type = null) => LabDomainBuilder.Find(root, name, type);
ADObject Add(ADObject parent, ADObject child) => LabDomainBuilder.Add(parent, child);

// ─── Domaine ──────────────────────────────────────────────────────────────────

// Le domaine neuf que promeut Windows Server 2022, durci comme les autres exercices (sauf le tier de la racine) : l'audit n'y trouve rien, et
// l'apprenant découvre AD sans être distrait par les constats d'un domaine sortie d'installation (c'est l'exercice 01-premier-audit)
ADObject Fresh()
{
    LocalizationService.Instance.SetLanguage(Culture());
    TierConfigurationService.Instance.ResetToDefaults();
    var d = data.CreateFreshDomainStructure(DomainName, version: WindowsServerVersion.Server2022);
    foreach (var o in Flatten(d))
    {
        o.CreatedDate = reference.AddDays(-400);
        o.ModifiedDate = reference.AddDays(-400);
        if (o.PwdLastSet != null) o.PwdLastSet = reference.AddDays(o.Type == ADObjectType.Computer ? -20 : -30);
        if (o.LastLogonTimestamp != null) o.LastLogonTimestamp = reference.AddDays(-1);
    }
    var admin = Find(d, "Administrator", ADObjectType.User);
    admin.AccountFlags = ADAccountFlags.NotDelegated;
    admin.MemberOf.Remove("Enterprise Admins");
    admin.MemberOf.Remove("Schema Admins");
    // La racine reste sans tier, comme dans un domaine neuf : les OU que l'apprenant y crée n'en ont pas non plus, et le
    // cloisonnement (hors sujet en découverte) ne signale pas un compte de Tier 2 dans un groupe créé dans ces OU
    d.PSOMinPasswordLength = 12;
    d.PSOLockoutThreshold = 10;
    d.PSOLockoutDurationMinutes = 15;
    d.PSOLockoutObservationWindowMinutes = 15;
    d.MachineAccountQuota = 0;
    return d;
}

ADObject Person(ADObject parent, string name, string description) => builder.User(parent, name, "Tier 2", description);

ADObject Group(ADObject parent, string name, ADGroupScope scope, ADGroupCategory category, string description)
{
    var g = builder.Group(parent, name, "Tier 2", description);
    g.GroupScope = scope;
    g.GroupCategory = category;
    return g;
}

// Ce que l'apprenant crée dans SMAD-X prend le tier de son conteneur ; un objet déplacé garde le sien
ADObject Ou(ADObject parent, string name) => Add(parent, new ADObject(name, ADObjectType.OrganizationalUnit)
{ Tier = parent.Tier, Owner = "Domain Admins", CreatedDate = reference.AddDays(-20), ModifiedDate = reference.AddDays(-20) });

void Move(ADObject o, ADObject target)
{
    o.Parent!.Children.Remove(o);
    Add(target, o);
}

ADObject Users(ADObject d) => Find(d, "Users", ADObjectType.Container);
ADObject Computers(ADObject d) => Find(d, "Computers", ADObjectType.Container);
ADObject Named(ADObject d, string name) => Flatten(d).Single(o => o.Name == name);

// Le domaine au début de l'exercice « lab » : ce que les exercices précédents ont fait, puis ce qui a changé depuis
ADObject Start(int lab)
{
    var d = Fresh();
    // Deux postes et le serveur de fichiers ont rejoint le domaine : leurs comptes sont dans Computers
    builder.Computer(Computers(d), "SEA-CL1", "Tier 2", T("Poste de travail de la comptabilité, siège de Seattle.", "Accounting workstation, Seattle head office."));
    builder.Computer(Computers(d), "SEA-CL2", "Tier 2", T("Poste de travail de la direction, siège de Seattle.", "Management workstation, Seattle head office."));
    builder.Computer(Computers(d), "SEA-SVR1", "Tier 1", T(
        $"Serveur de fichiers du siège. Il héberge le dossier partagé {n.Share}.", $"Head office file server. It hosts the {n.Share} shared folder."));
    if (lab == 1) return d;

    // Exercice 1 : le premier compte
    Person(Users(d), n.Alice, T("Service Comptabilité. Comptable au siège de Seattle.", "Accounting department. Accountant at the Seattle head office."));
    if (lab == 2) return d;

    // Exercice 2 : utilisateurs, groupes, ordinateurs
    var lucas = Person(Users(d), n.Lucas, T("Service Comptabilité. Comptable, arrivé en novembre.", "Accounting department. Accountant, joined in November."));
    var compta = Group(Users(d), n.GAccounting, ADGroupScope.Global, ADGroupCategory.Security, T("Les comptables.", "The accountants."));
    Named(d, n.Alice).MemberOf.Add(compta.Name);
    lucas.MemberOf.Add(compta.Name);
    Group(Users(d), n.Announcements, ADGroupScope.Global, ADGroupCategory.Distribution, T(
        "Liste de diffusion de tout le personnel : elle ne sert qu'à envoyer des courriels.", "Mailing list for all staff: it is only used to send email."));
    var servers = Group(Users(d), n.GFileServers, ADGroupScope.Global, ADGroupCategory.Security, T("Les serveurs de fichiers du siège.", "The head office file servers."));
    Named(d, "SEA-SVR1").MemberOf.Add(servers.Name);
    Add(Find(d, "Managed Service Accounts", ADObjectType.Container), new ADObject("gmsa-sql", ADObjectType.GMSA)
    {
        Tier = "Tier 1", Owner = "Domain Admins", PwdLastSet = reference.AddDays(-10), CreatedDate = reference.AddDays(-60), ModifiedDate = reference.AddDays(-10),
        Description = T("Compte de service de la ferme SQL de l'application financière : AD change son mot de passe.",
                        "Service account of the finance application's SQL farm: AD changes its password.")
    });

    var hugo = Person(Users(d), n.Hugo, T("Service Direction. Directeur financier.", "Management department. Chief financial officer."));
    var emma = Person(Users(d), n.Emma, T("Service Direction. Assistante de direction.", "Management department. Executive assistant."));
    if (lab == 3)
    {
        // Le stagiaire a préparé les groupes du partage, avec des erreurs : le groupe des comptables en domaine local
        // « pour y mettre des droits », celui de la direction en distribution, et un compte directement dans un groupe DL_
        compta.GroupScope = ADGroupScope.DomainLocal;
        var direction = Group(Users(d), n.GManagement, ADGroupScope.Global, ADGroupCategory.Distribution, T("La direction.", "Management."));
        hugo.MemberOf.Add(direction.Name);
        emma.MemberOf.Add(direction.Name);
        Group(Users(d), n.DlRead, ADGroupScope.DomainLocal, ADGroupCategory.Security, T(
            $"Lecture sur le dossier partagé {n.Share} de SEA-SVR1.", $"Read access to the {n.Share} shared folder on SEA-SVR1."));
        lucas.MemberOf.Add(n.DlRead);
        return d;
    }

    // Exercice 3 : la méthode AGDLP
    var management = Group(Users(d), n.GManagement, ADGroupScope.Global, ADGroupCategory.Security, T("La direction.", "Management."));
    hugo.MemberOf.Add(management.Name);
    emma.MemberOf.Add(management.Name);
    var read = Group(Users(d), n.DlRead, ADGroupScope.DomainLocal, ADGroupCategory.Security, T(
        $"Lecture sur le dossier partagé {n.Share} de SEA-SVR1.", $"Read access to the {n.Share} shared folder on SEA-SVR1."));
    var modify = Group(Users(d), n.DlModify, ADGroupScope.DomainLocal, ADGroupCategory.Security, T(
        $"Lecture et modification sur le dossier partagé {n.Share} de SEA-SVR1.", $"Read and modify access to the {n.Share} shared folder on SEA-SVR1."));
    management.MemberOf.Add(read.Name);
    compta.MemberOf.Add(modify.Name);

    // Depuis : un technicien, et une GPO qui attend d'être liée aux postes
    var nathan = Person(Users(d), n.Nathan, T("Service Informatique. Technicien du support.", "IT department. Help desk technician."));
    Add(Find(d, "Policies", ADObjectType.Container), new ADObject(n.Gpo, ADObjectType.Policy)
    {
        Owner = "Domain Admins", CreatedDate = reference.AddDays(-30), ModifiedDate = reference.AddDays(-30),
        Description = T($"# {n.Gpo}\n\nVerrouille la session après 10 minutes d'inactivité. Elle concerne les postes de travail, pas les serveurs.",
                        $"# {n.Gpo}\n\nLocks the session after 10 minutes of inactivity. It is meant for workstations, not servers.")
    });
    if (lab == 4) return d;

    // Exercice 4 : l'arborescence des UO
    var people = Ou(d, n.OuUsers);
    var accounting = Ou(people, n.OuAccounting);
    var direction4 = Ou(people, n.OuManagement);
    var it = Ou(people, n.OuIt);
    var groups = Ou(d, n.OuGroups);
    var global = Ou(groups, n.OuGlobal);
    var domainLocal = Ou(groups, n.OuDomainLocal);
    var devices = Ou(d, n.OuComputers);
    var workstations = Ou(devices, n.OuWorkstations);
    var serversOu = Ou(devices, n.OuServers);
    Move(Named(d, n.Alice), accounting);
    Move(lucas, accounting);
    Move(hugo, direction4);
    Move(emma, direction4);
    Move(nathan, it);
    foreach (var name in new[] { n.GAccounting, n.GManagement, n.GFileServers, n.Announcements }) Move(Named(d, name), global);
    foreach (var name in new[] { n.DlRead, n.DlModify }) Move(Named(d, name), domainLocal);
    Move(Named(d, "SEA-CL1"), workstations);
    Move(Named(d, "SEA-CL2"), workstations);
    Move(Named(d, "SEA-SVR1"), serversOu);
    workstations.LinkedGPOs.Add(n.Gpo);

    // Depuis : un compte d'administration pour Nathan, et une PSO de confort pour le support
    var support = Group(global, "G_Support", ADGroupScope.Global, ADGroupCategory.Security, T("Les techniciens du support informatique.", "The IT help desk technicians."));
    nathan.MemberOf.Add(support.Name);
    var adm = builder.User(it, n.Admin, "Tier 0", T(
        $"Compte d'administration de {n.Nathan}, réservé à l'administration du domaine. Ajouté au groupe G_Support « pour qu'il garde les mêmes accès que son compte de tous les jours ».",
        $"{n.Nathan}'s administration account, kept for domain administration. Added to G_Support \"so that it keeps the same access as his everyday account\"."));
    adm.MemberOf.Add("Domain Admins");
    adm.MemberOf.Add(support.Name);
    adm.AdminCount = true;
    adm.AccountFlags = ADAccountFlags.NotDelegated;
    var psoContainer = Find(d, "Password Settings Container", ADObjectType.Container);
    var psoSupport = Add(psoContainer, new ADObject("PSO_Support", ADObjectType.PasswordSettingsObject)
    {
        Owner = "Domain Admins", CreatedDate = reference.AddDays(-90), ModifiedDate = reference.AddDays(-90),
        PSOPrecedence = 20, PSOMinPasswordLength = 6, PSOPasswordHistoryCount = 0, PSOComplexityEnabled = false,
        PSOMaxPasswordAgeDays = 0, PSOMinPasswordAgeDays = 0, PSOLockoutThreshold = 0,
        Description = T("# PSO_Support\n\nCréée pour que les techniciens du support ne soient plus bloqués par leur mot de passe : 6 caractères, sans expiration.",
                        "# PSO_Support\n\nCreated so that help desk technicians are no longer held up by their password: 6 characters, no expiry.")
    });
    psoSupport.PSOAppliesTo.Add(support.Name);
    if (lab == 5) return d;

    // Exercice 5 : la PSO des administrateurs, prioritaire
    var psoAdmins = Add(psoContainer, new ADObject("PSO_Admins", ADObjectType.PasswordSettingsObject)
    {
        Owner = "Domain Admins", CreatedDate = reference.AddDays(-10), ModifiedDate = reference.AddDays(-10),
        PSOPrecedence = 10, PSOMinPasswordLength = 15, PSOPasswordHistoryCount = 24, PSOComplexityEnabled = true,
        PSOMaxPasswordAgeDays = 180, PSOMinPasswordAgeDays = 1, PSOLockoutThreshold = 5, PSOLockoutDurationMinutes = 30, PSOLockoutObservationWindowMinutes = 30
    });
    psoAdmins.PSOAppliesTo.Add("Domain Admins");

    // Depuis : l'agence de Londres
    Person(Users(d), n.Chloe, T("Agence de Londres. Chargée de clientèle.", "London office. Account manager."));
    Person(Users(d), n.Paul, T("Agence de Londres. Conseiller financier.", "London office. Financial advisor."));
    builder.Computer(Computers(d), "LON-CL1", "Tier 2", T("Poste de travail de l'agence de Londres.", "London office workstation."));
    return d;
}

// ─── Exercices ────────────────────────────────────────────────────────────────

LabObjective Obj(string id, int points, string title, string hint, LabCheck check) =>
    new() { Id = id, Points = points, Title = Text(title), Hint = Text(hint), Check = check };

LabCheck In(string name, ADObjectType type, string container) =>
    new() { Type = LabCheckType.InContainer, Object = name, ObjectType = type, Container = container, Effective = false };
LabCheck Member(string name, ADObjectType type, string group, bool effective = false) =>
    new() { Type = LabCheckType.MemberOf, Object = name, ObjectType = type, Group = group, Effective = effective };
LabCheck NotMember(string name, ADObjectType type, string group) =>
    new() { Type = LabCheckType.NotMemberOf, Object = name, ObjectType = type, Group = group, Effective = false };
LabCheck Scope(string group, ADGroupScope scope) => new() { Type = LabCheckType.GroupScopeIs, Object = group, Scope = scope };
LabCheck Kind(string group, ADGroupCategory category) => new() { Type = LabCheckType.GroupCategoryIs, Object = group, Category = category };
LabCheck Linked(string gpo, string container) => new() { Type = LabCheckType.GpoLinked, Object = gpo, Container = container };
LabCheck AppliesTo(string pso, string target) => new() { Type = LabCheckType.PsoAppliesTo, Object = pso, Target = target };

LabObjective DcStays(string id) => Obj(id, 0, T("DC01 reste dans l'OU Domain Controllers", "DC01 stays in the Domain Controllers OU"),
    T("La GPO Default Domain Controllers Policy est liée à cette OU : elle configure tous les contrôleurs de domaine.",
      "The Default Domain Controllers Policy GPO is linked to this OU: it configures every domain controller."),
    In("DC01", ADObjectType.Computer, "Domain Controllers"));

LabChoice Choice(string id, string text, bool correct = false) => new() { Id = id, Text = Text(text), Correct = correct };
LabQuestion Single(string id, int points, string title, string hint, params LabChoice[] choices) =>
    new() { Id = id, Kind = LabQuestionKind.SingleChoice, Points = points, Title = Text(title), Hint = Text(hint), Choices = [.. choices] };
LabQuestion Several(string id, int points, string title, string hint, params LabChoice[] choices) =>
    new() { Id = id, Kind = LabQuestionKind.MultipleChoice, Points = points, Partial = true, Title = Text(title), Hint = Text(hint), Choices = [.. choices] };
LabQuestion YesNo(string id, int points, string title, string hint, bool yes) => new()
{
    Id = id, Kind = LabQuestionKind.TrueFalse, Points = points, Title = Text(title), Hint = Text(hint),
    Choices = [Choice("yes", T("Oui", "Yes"), yes), Choice("no", T("Non", "No"), !yes)]
};
LabQuestion Match(string id, int points, string title, string hint, (string Prompt, string Match)[] prompts, params LabChoice[] choices) => new()
{
    Id = id, Kind = LabQuestionKind.Matching, Points = points, Partial = true, Title = Text(title), Hint = Text(hint),
    Prompts = prompts.Select((p, i) => new LabPrompt { Id = $"p{i + 1}", Text = Text(p.Prompt), Match = p.Match }).ToList(),
    Choices = [.. choices]
};
LabQuestion Written(string id, int points, string title, string hint, params string[] accepted) =>
    new() { Id = id, Kind = LabQuestionKind.Text, Points = points, Title = Text(title), Hint = Text(hint), AcceptedAnswers = [.. accepted] };

string Context() => T(
    "**Contoso, Ltd.** est une société de services financiers basée à Seattle. Son équipe informatique migre les serveurs vers **Windows Server 2022** et repart d'un domaine neuf, **contoso.local**. Vous êtes administrateur Windows Server : vous gérez les objets du domaine (utilisateurs, groupes, ordinateurs, unités d'organisation).",
    "**Contoso, Ltd.** is a financial services company based in Seattle. Its IT team is migrating the servers to **Windows Server 2022** and starts again from a brand-new domain, **contoso.local**. As a Windows Server administrator, you manage the domain objects (users, groups, computers, organizational units).");

string Create() => T(
    "- **Créer un objet** : sélectionnez le conteneur ou l'OU où il doit aller, puis cliquez sur **Utilisateur**, **Groupe**, **OU**… dans la barre d'outils, et tapez son nom aussitôt (ou **Édition > Renommer**).",
    "- **Create an object**: select the container or OU it belongs in, then click **User**, **Group**, **OU**… on the toolbar, and type its name straight away (or **Edit > Rename**).");
string Relations(string tabs) => T(
    $"- **Membres, liens et sujets** : **Affichage > Gérer les relations...** (ou **Relations** dans la barre d'outils), {tabs}.",
    $"- **Members, links and subjects**: **View > Manage Relations...** (or **Relations** on the toolbar), {tabs}.");
string GroupSettings() => T(
    "- **Étendue et type d'un groupe** : sélectionnez le groupe ; panneau de détails, section **Sécurité** : « Étendue du groupe » et « Type de groupe ».",
    "- **Scope and type of a group**: select the group; details panel, **Security** section: \"Group scope\" and \"Group type\".");

void Save(int number, string slugFr, string slugEn, LabLevel level, int minutes, string title, string context, string mission, string where,
          ADObject domain, LabObjective[] objectives, LabQuestion[] questions, params string[] expectedRules)
{
    var id = $"{T("decouverte", "discovery")}-{number:00}-{T(slugFr, slugEn)}";
    // « AD1 » à « AD6 » : le menu trie par niveau puis par titre, la série garde ainsi son ordre
    title = T($"AD{number} : {title}", $"AD{number}: {title}");
    domain.Description = $"# Contoso, Ltd.\n\n{Context()}\n".ReplaceLineEndings("\n");
    var statement = T(
        $"""
        # {title}

        ## Contexte
        {context.Trim()}

        ## Votre mission
        {mission.Trim()}

        ## Où agir
        {where.Trim()}

        ## Questions
        Les questions de l'exercice comptent aussi dans la note : répondez-y avant de cliquer sur **Vérifier**.
        """,
        $"""
        # {title}

        ## Context
        {context.Trim()}

        ## Your mission
        {mission.Trim()}

        ## Where to act
        {where.Trim()}

        ## Questions
        The lab's questions also count towards the grade: answer them before clicking **Check**.
        """);
    var lab = new LabDefinition
    {
        Id = id, Language = Culture(), Category = Category, Level = level, DurationMinutes = minutes, ReferenceDate = reference,
        Title = Text(title), Statement = Text(statement), Start = builder.Document(domain),
        Objectives = objectives.ToList(), Questions = questions.ToList()
    };
    // Les objectifs déjà atteints au départ (DC01 reste à sa place…) sont des gardes : sans point, ils annulent ce qu'ils protègent
    LabService.MarkGuards(lab);

    // Le départ ne remonte que les constats voulus
    var found = new ADSecurityAuditService().Run(lab.Start.Domain, reference).Findings.Select(f => f.Rule.Id).Distinct().Order().ToArray();
    if (!found.SequenceEqual(expectedRules.Order()))
        throw new Exception($"{id} : constats au départ {string.Join(", ", found)}, attendus {string.Join(", ", expectedRules)}");

    // La solution que propose Studio atteint tous les objectifs, sans faire baisser le score
    var proposed = LabSolver.Propose(lab);
    var result = new LabGrader().Grade(lab, lab.Start.Domain, proposed.Solution.Domain, reference);
    if (!result.ObjectivesCompleted)
        throw new Exception($"{id} : la solution proposée échoue : " + string.Join(" | ", result.Objectives.Where(o => !o.Passed).Select(o => $"{o.Objective.Id} {o.Feedback}")));
    var startScore = new ADSecurityAuditService().Run(lab.Start.Domain, reference).Score;
    var solvedScore = new ADSecurityAuditService().Run(proposed.Solution.Domain, reference).Score;
    if (solvedScore < startScore)
        throw new Exception($"{id} : la solution fait baisser le score ({startScore} → {solvedScore}) : " + string.Join(", ",
            new ADSecurityAuditService().Run(proposed.Solution.Domain, reference).Findings.Select(f => $"{f.Rule.Id} {f.Object.Name} {f.Detail}")));

    var report = LabValidator.Validate(lab, Culture(), reference, proposed.Solution.Domain);
    foreach (var issue in report.Issues.Where(i => i.Level != LabIssueLevel.Ok))
        Console.WriteLine($"  {issue.Level} {issue.ObjectiveId} : {issue.Message}");
    if (report.HasErrors) throw new Exception($"{id} : l'exercice ne passe pas la validation.");

    new LabService().SaveFile(lab, Path.Combine(labDir, id + LabService.FileExtension));
    Console.WriteLine($"{id} : {objectives.Length} objectifs, {questions.Length} questions, {lab.MaxPoints} points, score {startScore} → {solvedScore}, {report.Warnings} avertissements");
}

foreach (var french in new[] { true, false })
{
    fr = french;
    n = new Names(fr);
    builder = new LabDomainBuilder(Culture(), reference);

    // ─── 01. Visite d'un domaine neuf (cours, chapitres 1, 2 et 5 ; vidéos d'introduction) ───
    Save(1, "visite", "tour", LabLevel.Beginner, 25,
        T("Visite d'un domaine tout neuf", "Touring a brand-new domain"),
        T($"""
        {Context()}

        Le premier contrôleur de domaine, **DC01**, vient d'être promu. Deux postes de travail et le serveur de fichiers ont déjà rejoint le domaine. Avant de créer quoi que ce soit, faites le tour du propriétaire.
        """, $"""
        {Context()}

        The first domain controller, **DC01**, has just been promoted. Two workstations and the file server have already joined the domain. Before creating anything, take a tour of the place.
        """),
        T($"""
        1. Parcourez l'arborescence du domaine : les conteneurs, l'OU, les comptes et les groupes créés à l'installation. Sélectionnez chaque objet et lisez son panneau de détails.
        2. Répondez aux questions.
        3. Créez le compte de **{n.Alice}**, la nouvelle comptable, dans le conteneur **Users**, l'emplacement par défaut des nouveaux comptes.
        4. Ne déplacez pas le contrôleur de domaine et ne modifiez pas le groupe Domain Admins.
        """, $"""
        1. Browse the domain tree: the containers, the OU, the accounts and the groups created at installation. Select each object and read its details panel.
        2. Answer the questions.
        3. Create the account of **{n.Alice}**, the new accountant, in the **Users** container, the default location of new accounts.
        4. Do not move the domain controller and do not change the Domain Admins group.
        """),
        T("""
        - **La racine du domaine** : son panneau de détails indique la version de Windows Server qui l'a promu.
        - **Users** : le compte Administrator et les groupes du domaine (Domain Admins, Domain Users…). **Builtin** : les groupes locaux intégrés (Administrators, Users…).
        - **Domain Controllers** : le compte d'ordinateur du contrôleur de domaine. **Computers** : les ordinateurs qui ont rejoint le domaine.
        - **Sites AD > Voir les sites...** : le site créé à l'installation.
        - **Créer un compte** : sélectionnez **Users**, cliquez sur **Utilisateur** dans la barre d'outils, et tapez le nom aussitôt (ou **Édition > Renommer**).
        """, """
        - **The domain root**: its details panel shows the Windows Server version that promoted it.
        - **Users**: the Administrator account and the domain groups (Domain Admins, Domain Users…). **Builtin**: the built-in local groups (Administrators, Users…).
        - **Domain Controllers**: the domain controller's computer account. **Computers**: the computers that joined the domain.
        - **AD Sites > View sites...**: the site created at installation.
        - **Create an account**: select **Users**, click **User** on the toolbar, and type the name straight away (or **Edit > Rename**).
        """),
        Start(1),
        [
            Obj("o1", 2, T($"Le compte « {n.Alice} » est dans le conteneur Users", $"The \"{n.Alice}\" account is in the Users container"),
                T("Un objet se crée dans le conteneur sélectionné : sélectionnez Users avant de cliquer sur Utilisateur.",
                  "An object is created in the selected container: select Users before clicking User."),
                In(n.Alice, ADObjectType.User, "Users")),
            DcStays("o2"),
            Obj("o3", 0, T("Administrator reste membre de Domain Admins", "Administrator stays a member of Domain Admins"),
                T("Ce groupe donne le contrôle total du domaine : on ne le modifie pas en visitant.", "This group grants full control of the domain: a tour does not change it."),
                Member("Administrator", ADObjectType.User, "Domain Admins", effective: true))
        ],
        [
            Single("q1", 1, T("Quel est le nom DNS complet (FQDN) du domaine ?", "What is the domain's fully qualified DNS name (FQDN)?"),
                T("Regardez la racine de l'arborescence.", "Look at the root of the tree."),
                Choice("a", "contoso.local", true), Choice("b", "CONTOSO"), Choice("c", "DC01.contoso.local"), Choice("d", "Contoso, Ltd.")),
            Single("q2", 1, T("Quelle version de Windows Server a promu ce domaine ?", "Which Windows Server version promoted this domain?"),
                T("Sélectionnez la racine du domaine : panneau de détails.", "Select the domain root: details panel."),
                Choice("a", "Windows Server 2016"), Choice("b", "Windows Server 2019"), Choice("c", "Windows Server 2022", true), Choice("d", "Windows Server 2025")),
            Single("q3", 1, T("Où se trouve le compte d'ordinateur du contrôleur de domaine DC01 ?", "Where is the computer account of the DC01 domain controller?"),
                T("Dépliez chaque conteneur.", "Expand each container."),
                Choice("a", T("Dans l'OU Domain Controllers", "In the Domain Controllers OU"), true), Choice("b", T("Dans le conteneur Computers", "In the Computers container")),
                Choice("c", T("Dans le conteneur Users", "In the Users container")), Choice("d", T("Dans le conteneur Builtin", "In the Builtin container"))),
            Single("q4", 1, T("Où arrive le compte d'un ordinateur qui rejoint le domaine ?", "Where does the account of a computer that joins the domain go?"),
                T("Regardez où se trouvent SEA-CL1 et SEA-SVR1.", "Look at where SEA-CL1 and SEA-SVR1 are."),
                Choice("a", T("Dans le conteneur Computers", "In the Computers container"), true), Choice("b", T("Dans l'OU Domain Controllers", "In the Domain Controllers OU")),
                Choice("c", T("Dans le conteneur Users", "In the Users container")), Choice("d", T("Dans le conteneur Builtin", "In the Builtin container"))),
            Several("q5", 2, T("Lesquels sont des conteneurs, et non des unités d'organisation ?", "Which ones are containers, not organizational units?"),
                T("Le panneau de détails affiche le type de l'objet sélectionné.", "The details panel shows the type of the selected object."),
                Choice("a", "Users", true), Choice("b", "Computers", true), Choice("c", "Builtin", true), Choice("d", "Domain Controllers")),
            YesNo("q6", 1, T("On peut lier une stratégie de groupe (GPO) au conteneur Computers.", "A Group Policy Object (GPO) can be linked to the Computers container."),
                T("Une GPO se lie à un site, au domaine ou à une OU.", "A GPO is linked to a site, the domain or an OU."), yes: false),
            Match("q7", 3, T("Associez chaque rôle de serveur à ce qui le caractérise.", "Match each server role with what characterizes it."),
                T("Pensez à la sécurité locale et à la sécurité de l'annuaire.", "Think about local security and directory security."),
                [(T("Serveur autonome", "Standalone server"), "a"), (T("Serveur membre", "Member server"), "b"), (T("Contrôleur de domaine", "Domain controller"), "c")],
                Choice("a", T("En groupe de travail : seuls ses comptes locaux s'y connectent", "In a workgroup: only its local accounts sign in"), false),
                Choice("b", T("Joint au domaine : comptes du domaine et comptes locaux", "Joined to the domain: domain accounts and local accounts")),
                Choice("c", T("Héberge une copie de l'annuaire et authentifie les comptes du domaine", "Holds a copy of the directory and authenticates domain accounts")),
                Choice("d", T("Joint à plusieurs domaines à la fois", "Joined to several domains at once"))),
            Written("q8", 1, T("Comment s'appelle le fichier de la base de données de l'annuaire, sur un contrôleur de domaine ?", "What is the name of the directory database file on a domain controller?"),
                T(@"Il se trouve dans le dossier C:\Windows\NTDS.", @"It is in the C:\Windows\NTDS folder."), "NTDS.dit"),
            Single("q9", 1, T("Sous quelle forme NetBIOS ouvre-t-on une session avec le compte Administrator du domaine ?", "In NetBIOS form, how do you sign in with the domain's Administrator account?"),
                T("Le nom NetBIOS du domaine est son nom court.", "The domain's NetBIOS name is its short name."),
                Choice("a", @"CONTOSO\Administrator", true), Choice("b", @"SEA-CL1\Administrator"), Choice("c", @".\Administrator"), Choice("d", "Administrator@SEA-CL1")),
            Written("q10", 1, T("Quel est le nom du site AD créé à l'installation ?", "What is the name of the AD site created at installation?"),
                T("Sites AD > Voir les sites...", "AD Sites > View sites..."), "Default-First-Site-Name"),
            Match("q11", 2, T("Composant logique ou composant physique d'AD DS ?", "Logical or physical AD DS component?"),
                T("Les composants physiques décrivent des éléments tangibles du réseau.", "Physical components describe tangible parts of the network."),
                [(T("Forêt", "Forest"), "a"), (T("Unité d'organisation", "Organizational unit"), "a"), (T("Contrôleur de domaine", "Domain controller"), "b"), ("Site", "b")],
                Choice("a", T("Composant logique", "Logical component")), Choice("b", T("Composant physique", "Physical component")))
        ]);

    // ─── 02. Utilisateurs, groupes et ordinateurs (cours, chapitre 3 ; vidéo « Les objets Active Directory ») ───
    Save(2, "objets", "objects", LabLevel.Beginner, 30,
        T("Utilisateurs, groupes et ordinateurs", "Users, groups and computers"),
        T($"""
        {Context()}

        {n.Alice} est arrivée à la comptabilité ; {n.Lucas} la rejoint lundi. Le serveur de fichiers **SEA-SVR1** héberge le dossier partagé de la comptabilité, et l'application financière tourne sur une ferme SQL.
        """, $"""
        {Context()}

        {n.Alice} has joined the accounting team; {n.Lucas} joins her on Monday. The **SEA-SVR1** file server hosts the accounting shared folder, and the finance application runs on a SQL farm.
        """),
        T($"""
        1. Créez le compte de **{n.Lucas}** dans le conteneur **Users**.
        2. Créez le groupe **{n.GAccounting}** : un groupe **global** de **sécurité** qui rassemble {n.Alice} et {n.Lucas}.
        3. Créez le groupe **{n.Announcements}**, qui ne servira qu'à envoyer des courriels à tout le personnel : un groupe de **distribution**.
        4. Créez le groupe global de sécurité **{n.GFileServers}** et mettez-y le compte d'ordinateur **SEA-SVR1**.
        5. Créez le compte de service géré de groupe (gMSA) **gmsa-sql** dans le conteneur **Managed Service Accounts** : la ferme SQL l'utilisera à la place d'un compte d'utilisateur.
        6. Répondez aux questions.
        """, $"""
        1. Create the account of **{n.Lucas}** in the **Users** container.
        2. Create the **{n.GAccounting}** group: a **global security** group that gathers {n.Alice} and {n.Lucas}.
        3. Create the **{n.Announcements}** group, only used to send email to all staff: a **distribution** group.
        4. Create the **{n.GFileServers}** global security group and put the **SEA-SVR1** computer account in it.
        5. Create the **gmsa-sql** group Managed Service Account (gMSA) in the **Managed Service Accounts** container: the SQL farm will use it instead of a user account.
        6. Answer the questions.
        """),
        Create() + "\n" + GroupSettings() + "\n" + Relations(T("onglet « Objets → Groupe »", "\"Objects → Group\" tab")) + "\n" + T(
            "- **gMSA** : sélectionnez le conteneur Managed Service Accounts, puis **GMSA** dans la barre d'outils.",
            "- **gMSA**: select the Managed Service Accounts container, then **GMSA** on the toolbar."),
        Start(2),
        [
            Obj("o1", 2, T($"Le compte « {n.Lucas} » est dans le conteneur Users", $"The \"{n.Lucas}\" account is in the Users container"),
                T("Sélectionnez Users avant de cliquer sur Utilisateur.", "Select Users before clicking User."),
                In(n.Lucas, ADObjectType.User, "Users")),
            Obj("o2", 2, T($"{n.GAccounting} est un groupe global", $"{n.GAccounting} is a global group"),
                T("Panneau de détails du groupe, section Sécurité : « Étendue du groupe ».", "Group details panel, Security section: \"Group scope\"."),
                Scope(n.GAccounting, ADGroupScope.Global)),
            Obj("o3", 1, T($"{n.GAccounting} est un groupe de sécurité", $"{n.GAccounting} is a security group"),
                T("Section Sécurité : « Type de groupe ».", "Security section: \"Group type\"."),
                Kind(n.GAccounting, ADGroupCategory.Security)),
            Obj("o4", 1, T($"{n.Alice} est membre de {n.GAccounting}", $"{n.Alice} is a member of {n.GAccounting}"),
                T("Gérer les relations, onglet « Objets → Groupe ».", "Manage Relations, \"Objects → Group\" tab."),
                Member(n.Alice, ADObjectType.User, n.GAccounting)),
            Obj("o5", 1, T($"{n.Lucas} est membre de {n.GAccounting}", $"{n.Lucas} is a member of {n.GAccounting}"),
                T("Même onglet, pour le nouveau compte.", "Same tab, for the new account."),
                Member(n.Lucas, ADObjectType.User, n.GAccounting)),
            Obj("o6", 2, T($"{n.Announcements} est un groupe de distribution", $"{n.Announcements} is a distribution group"),
                T("Un groupe se crée en sécurité : changez son type.", "A group is created as a security group: change its type."),
                Kind(n.Announcements, ADGroupCategory.Distribution)),
            Obj("o7", 2, T($"SEA-SVR1 est membre de {n.GFileServers}", $"SEA-SVR1 is a member of {n.GFileServers}"),
                T("Un compte d'ordinateur se met dans un groupe comme un compte d'utilisateur.", "A computer account goes into a group just like a user account."),
                Member("SEA-SVR1", ADObjectType.Computer, n.GFileServers)),
            Obj("o8", 2, T("Le gMSA « gmsa-sql » est dans le conteneur Managed Service Accounts", "The \"gmsa-sql\" gMSA is in the Managed Service Accounts container"),
                T("Bouton GMSA de la barre d'outils, le conteneur sélectionné.", "GMSA button on the toolbar, with the container selected."),
                In("gmsa-sql", ADObjectType.GMSA, "Managed Service Accounts")),
            Obj("o9", 0, T($"Le compte « {n.Alice} » reste dans le conteneur Users", $"The \"{n.Alice}\" account stays in the Users container"),
                T("Les UO viendront plus tard : rien ne bouge pour l'instant.", "OUs will come later: nothing moves for now."),
                In(n.Alice, ADObjectType.User, "Users")),
            DcStays("o10")
        ],
        [
            YesNo("q1", 1, T("Un ordinateur est un principal de sécurité, comme un utilisateur : on peut le mettre dans un groupe et lui donner des autorisations.",
                             "A computer is a security principal, like a user: it can be put in a group and given permissions."),
                T("Vous venez de le faire avec SEA-SVR1.", "You have just done it with SEA-SVR1."), yes: true),
            Single("q2", 1, T("Que peut faire un groupe de sécurité qu'un groupe de distribution ne peut pas ?", "What can a security group do that a distribution group cannot?"),
                T("Pensez aux listes de contrôle d'accès (ACL).", "Think about access control lists (ACLs)."),
                Choice("a", T("Recevoir des autorisations sur une ressource", "Receive permissions on a resource"), true),
                Choice("b", T("Recevoir des courriels", "Receive email")), Choice("c", T("Contenir des utilisateurs", "Contain users")), Choice("d", T("Être renommé", "Be renamed"))),
            Single("q3", 1, T("Qu'apporte un compte de service géré de groupe (gMSA) ?", "What does a group Managed Service Account (gMSA) bring?"),
                T("Qui choisit et change son mot de passe ?", "Who chooses and changes its password?"),
                Choice("a", T("AD choisit et change lui-même son mot de passe, long et complexe, et plusieurs serveurs peuvent l'utiliser", "AD itself chooses and changes its long, complex password, and several servers can use it"), true),
                Choice("b", T("Il n'a pas de mot de passe", "It has no password")),
                Choice("c", T("Il ne sert que sur un contrôleur de domaine", "It only works on a domain controller")),
                Choice("d", T("Son mot de passe ne change jamais", "Its password never changes"))),
            Written("q4", 1, T("Quel groupe du domaine contient d'office tous les comptes d'utilisateur ?", "Which domain group automatically contains every user account?"),
                T("Il se trouve dans le conteneur Users.", "It is in the Users container."), "Domain Users", "Utilisateurs du domaine"),
            YesNo("q5", 1, T($"Le compte de {n.Lucas} est stocké dans l'annuaire et répliqué sur tous les contrôleurs du domaine.",
                             $"{n.Lucas}'s account is stored in the directory and replicated to every domain controller."),
                T("Chaque contrôleur de domaine a une copie de la base de l'annuaire.", "Each domain controller holds a copy of the directory database."), yes: true)
        ]);

    // ─── 03. Étendues de groupe, méthode AGDLP (cours, chapitre 3 ; vidéos « Autorisations et partages ») ───
    Save(3, "etendues", "scopes", LabLevel.Beginner, 35,
        T("Les étendues de groupe et la méthode AGDLP", "Group scopes and the AGDLP method"),
        T($"""
        {Context()}

        SEA-SVR1 héberge le dossier partagé **{n.Share}**. La comptabilité doit pouvoir le **lire et le modifier**, la direction seulement le **lire**.

        Contoso applique la méthode **AGDLP** : les comptes (**A**) vont dans des groupes **globaux** (**G**, préfixe `G_`) qui rassemblent les personnes ; ces groupes vont dans des groupes de **domaine local** (**DL**, préfixe `DL_`) qui reçoivent les autorisations (**P**) sur la ressource. Le nom d'un groupe `DL_` finit par le droit qu'il porte : `_L` lecture, `_LM` lecture et modification, `_CT` contrôle total.

        En votre absence, un stagiaire a préparé les groupes du partage. Il a fait plusieurs erreurs.
        """, $"""
        {Context()}

        SEA-SVR1 hosts the **{n.Share}** shared folder. The accounting team must be able to **read and modify** it, management only to **read** it.

        Contoso applies the **AGDLP** method: accounts (**A**) go into **global** groups (**G**, `G_` prefix) that gather people; these groups go into **domain local** groups (**DL**, `DL_` prefix) that receive the permissions (**P**) on the resource. A `DL_` group's name ends with the right it carries: `_R` read, `_RW` read and modify, `_FC` full control.

        While you were away, an intern prepared the share's groups. He made several mistakes.
        """),
        T($"""
        Corrigez son travail pour que :
        - **{n.GAccounting}** et **{n.GManagement}** soient des groupes **globaux** de **sécurité** ;
        - **{n.DlRead}** (lecture) et **{n.DlModify}** (lecture et modification) soient des groupes de **domaine local** : créez celui qui manque ;
        - chaque groupe global soit membre du groupe de domaine local qui donne à ses membres le bon accès ;
        - aucun compte d'utilisateur ne soit membre direct d'un groupe `DL_` ;
        - chaque personne reste dans son groupe global.

        > Dans un vrai AD, un groupe de domaine local ne devient pas global d'un coup : on le convertit d'abord en universel, puis en global.
        """, $"""
        Fix his work so that:
        - **{n.GAccounting}** and **{n.GManagement}** are **global security** groups;
        - **{n.DlRead}** (read) and **{n.DlModify}** (read and modify) are **domain local** groups: create the missing one;
        - each global group is a member of the domain local group that gives its members the right access;
        - no user account is a direct member of a `DL_` group;
        - everyone stays in their global group.

        > In a real AD, a domain local group does not become global in one step: it is first converted to universal, then to global.
        """),
        Create() + "\n" + GroupSettings() + "\n" + Relations(T(
            "onglet « Objets → Groupe » pour les comptes, « Groupe → Groupe » pour l'imbrication des groupes",
            "\"Objects → Group\" tab for accounts, \"Group → Group\" for nesting groups")),
        Start(3),
        [
            Obj("o1", 2, T($"{n.GAccounting} est un groupe global", $"{n.GAccounting} is a global group"),
                T("Un groupe global rassemble les personnes ; le stagiaire l'a mis en domaine local.", "A global group gathers people; the intern made it domain local."),
                Scope(n.GAccounting, ADGroupScope.Global)),
            Obj("o2", 2, T($"{n.GManagement} est un groupe de sécurité", $"{n.GManagement} is a security group"),
                T("Un groupe de distribution ne peut pas recevoir d'autorisations, même par imbrication.", "A distribution group cannot receive permissions, even through nesting."),
                Kind(n.GManagement, ADGroupCategory.Security)),
            Obj("o3", 2, T($"{n.DlModify} est un groupe de domaine local", $"{n.DlModify} is a domain local group"),
                T("Créez-le, puis changez son étendue : un groupe se crée global.", "Create it, then change its scope: a group is created global."),
                Scope(n.DlModify, ADGroupScope.DomainLocal)),
            Obj("o4", 2, T($"{n.GAccounting} est membre de {n.DlModify}", $"{n.GAccounting} is a member of {n.DlModify}"),
                T("Gérer les relations, onglet « Groupe → Groupe ».", "Manage Relations, \"Group → Group\" tab."),
                Member(n.GAccounting, ADObjectType.Group, n.DlModify)),
            Obj("o5", 2, T($"{n.GManagement} est membre de {n.DlRead}", $"{n.GManagement} is a member of {n.DlRead}"),
                T("La direction lit seulement.", "Management only reads."),
                Member(n.GManagement, ADObjectType.Group, n.DlRead)),
            Obj("o6", 2, T($"{n.Lucas} n'est plus membre direct de {n.DlRead}", $"{n.Lucas} is no longer a direct member of {n.DlRead}"),
                T("Un compte passe par son groupe global, jamais directement dans un groupe DL_.", "An account goes through its global group, never directly into a DL_ group."),
                NotMember(n.Lucas, ADObjectType.User, n.DlRead)),
            Obj("o7", 0, T($"{n.Alice} reste membre de {n.GAccounting}", $"{n.Alice} stays a member of {n.GAccounting}"),
                T("Les personnes restent dans leur groupe global.", "People stay in their global group."), Member(n.Alice, ADObjectType.User, n.GAccounting)),
            Obj("o8", 0, T($"{n.Lucas} reste membre de {n.GAccounting}", $"{n.Lucas} stays a member of {n.GAccounting}"),
                T("Les personnes restent dans leur groupe global.", "People stay in their global group."), Member(n.Lucas, ADObjectType.User, n.GAccounting)),
            Obj("o9", 0, T($"{n.Hugo} reste membre de {n.GManagement}", $"{n.Hugo} stays a member of {n.GManagement}"),
                T("Les personnes restent dans leur groupe global.", "People stay in their global group."), Member(n.Hugo, ADObjectType.User, n.GManagement)),
            Obj("o10", 0, T($"{n.Emma} reste membre de {n.GManagement}", $"{n.Emma} stays a member of {n.GManagement}"),
                T("Les personnes restent dans leur groupe global.", "People stay in their global group."), Member(n.Emma, ADObjectType.User, n.GManagement))
        ],
        [
            Match("q1", 4, T("Associez chaque étendue de groupe à son usage.", "Match each group scope with its use."),
                T("Une proposition est de trop.", "One option is extra."),
                [(T("Globale", "Global"), "a"), (T("Domaine local", "Domain local"), "b"), (T("Universelle", "Universal"), "c"), (T("Locale (sur un ordinateur)", "Local (on a computer)"), "d")],
                Choice("a", T("Rassembler les comptes du domaine qui se ressemblent (un service, un site)", "Gather similar accounts of the domain (a department, a site)")),
                Choice("b", T("Recevoir les autorisations sur une ressource du domaine", "Receive permissions on a resource of the domain")),
                Choice("c", T("Rassembler des membres de plusieurs domaines de la forêt", "Gather members from several domains of the forest")),
                Choice("d", T("Donner des droits sur un seul ordinateur", "Grant rights on a single computer")),
                Choice("e", T("Ouvrir une session sur le domaine", "Sign in to the domain"))),
            Single("q2", 1, T($"Sur le dossier partagé {n.Share}, à quel groupe donne-t-on l'autorisation « Modifier » ?", $"On the {n.Share} shared folder, which group gets the \"Modify\" permission?"),
                T("P comme permissions : la dernière lettre d'AGDLP.", "P for permissions: the last letter of AGDLP."),
                Choice("a", n.DlModify, true), Choice("b", n.GAccounting), Choice("c", n.Lucas), Choice("d", "Domain Users")),
            YesNo("q3", 1, T("Un groupe global peut contenir des utilisateurs d'un autre domaine de la forêt.", "A global group can contain users from another domain of the forest."),
                T("D'où viennent les membres d'un groupe global ?", "Where do a global group's members come from?"), yes: false),
            YesNo("q4", 1, T($"Une fois le travail corrigé, {n.Lucas} est membre de {n.DlModify}, par imbrication.",
                             $"Once the work is fixed, {n.Lucas} is a member of {n.DlModify}, through nesting."),
                T("Gérer les relations, onglet « Appartenances aux groupes ».", "Manage Relations, \"Group Memberships\" tab."), yes: true),
            YesNo("q5", 1, T("Un groupe de distribution peut recevoir des autorisations NTFS sur un dossier.", "A distribution group can receive NTFS permissions on a folder."),
                T("Voir l'exercice précédent.", "See the previous lab."), yes: false)
        ]);

    // ─── 04. Concevoir les UO (cours, chapitre 5 ; vidéos « Autorisations et partages ») ───
    var ouObjectives = new List<LabObjective>();
    void Place(string name, ADObjectType type, string container, string hint) => ouObjectives.Add(Obj($"o{ouObjectives.Count + 1}", 1,
        type == ADObjectType.OrganizationalUnit
            ? T($"L'OU {name} est dans l'OU {container}", $"The {name} OU is in the {container} OU")
            : T($"{name} est dans l'OU {container}", $"{name} is in the {container} OU"),
        hint, In(name, type, container)));
    var subOu = T("Sélectionnez l'OU parente avant de cliquer sur OU.", "Select the parent OU before clicking OU.");
    Place(n.OuAccounting, ADObjectType.OrganizationalUnit, n.OuUsers, subOu);
    Place(n.OuManagement, ADObjectType.OrganizationalUnit, n.OuUsers, subOu);
    Place(n.OuIt, ADObjectType.OrganizationalUnit, n.OuUsers, subOu);
    Place(n.OuGlobal, ADObjectType.OrganizationalUnit, n.OuGroups, subOu);
    Place(n.OuDomainLocal, ADObjectType.OrganizationalUnit, n.OuGroups, subOu);
    Place(n.OuWorkstations, ADObjectType.OrganizationalUnit, n.OuComputers, subOu);
    Place(n.OuServers, ADObjectType.OrganizationalUnit, n.OuComputers, subOu);
    var service = T("La description du compte indique son service.", "The account's description gives its department.");
    Place(n.Alice, ADObjectType.User, n.OuAccounting, service);
    Place(n.Lucas, ADObjectType.User, n.OuAccounting, service);
    Place(n.Hugo, ADObjectType.User, n.OuManagement, service);
    Place(n.Emma, ADObjectType.User, n.OuManagement, service);
    Place(n.Nathan, ADObjectType.User, n.OuIt, service);
    var scopeHint = T("Panneau de détails du groupe : « Étendue du groupe ».", "Group details panel: \"Group scope\".");
    Place(n.GAccounting, ADObjectType.Group, n.OuGlobal, scopeHint);
    Place(n.GManagement, ADObjectType.Group, n.OuGlobal, scopeHint);
    Place(n.GFileServers, ADObjectType.Group, n.OuGlobal, scopeHint);
    Place(n.Announcements, ADObjectType.Group, n.OuGlobal, scopeHint);
    Place(n.DlRead, ADObjectType.Group, n.OuDomainLocal, scopeHint);
    Place(n.DlModify, ADObjectType.Group, n.OuDomainLocal, scopeHint);
    var cutPaste = T("Édition > Couper, puis Édition > Coller dans l'OU de destination.", "Edit > Cut, then Edit > Paste in the target OU.");
    Place("SEA-CL1", ADObjectType.Computer, n.OuWorkstations, cutPaste);
    Place("SEA-CL2", ADObjectType.Computer, n.OuWorkstations, cutPaste);
    Place("SEA-SVR1", ADObjectType.Computer, n.OuServers, cutPaste);
    ouObjectives.Add(Obj($"o{ouObjectives.Count + 1}", 2, T($"La GPO {n.Gpo} est liée à l'OU {n.OuWorkstations}", $"The {n.Gpo} GPO is linked to the {n.OuWorkstations} OU"),
        T("Gérer les relations, onglet « Liens GPO → OU ».", "Manage Relations, \"GPO Links → OU\" tab."), Linked(n.Gpo, n.OuWorkstations)));
    ouObjectives.Add(DcStays($"o{ouObjectives.Count + 1}"));
    ouObjectives.Add(Obj($"o{ouObjectives.Count + 1}", 0, T("Administrator reste dans le conteneur Users", "Administrator stays in the Users container"),
        T("Les comptes intégrés restent à leur place.", "Built-in accounts stay where they are."), In("Administrator", ADObjectType.User, "Users")));
    ouObjectives.Add(Obj($"o{ouObjectives.Count + 1}", 0, T("gmsa-sql reste dans le conteneur Managed Service Accounts", "gmsa-sql stays in the Managed Service Accounts container"),
        T("Les comptes de service gérés ont leur conteneur.", "Managed service accounts have their own container."), In("gmsa-sql", ADObjectType.GMSA, "Managed Service Accounts")));

    Save(4, "uo", "ous", LabLevel.Beginner, 40,
        T("Concevoir les unités d'organisation", "Designing organizational units"),
        T($"""
        {Context()}

        Le domaine grandit : tous les comptes et les groupes sont dans le conteneur **Users**, les ordinateurs dans **Computers**. Or on ne peut ni lier une GPO à un conteneur, ni y créer d'OU. Il est temps de concevoir l'arborescence des unités d'organisation de Contoso. La GPO **{n.Gpo}** attend d'être liée aux postes de travail.
        """, $"""
        {Context()}

        The domain is growing: every account and group is in the **Users** container, the computers in **Computers**. But a GPO cannot be linked to a container, and no OU can be created in one. It is time to design Contoso's organizational unit tree. The **{n.Gpo}** GPO is waiting to be linked to the workstations.
        """),
        T($"""
        1. À la racine du domaine, créez trois OU : **{n.OuUsers}**, **{n.OuGroups}** et **{n.OuComputers}**.
        2. Dans **{n.OuUsers}**, créez une OU par service : **{n.OuAccounting}**, **{n.OuManagement}** et **{n.OuIt}**. Dans **{n.OuGroups}** : **{n.OuGlobal}** et **{n.OuDomainLocal}**. Dans **{n.OuComputers}** : **{n.OuWorkstations}** et **{n.OuServers}**.
        3. Rangez chaque objet à sa place : chaque personne dans l'OU de son service, chaque groupe global dans **{n.OuGlobal}**, chaque groupe de domaine local dans **{n.OuDomainLocal}**, les postes dans **{n.OuWorkstations}** et le serveur dans **{n.OuServers}**.
        4. Liez la GPO **{n.Gpo}** à l'OU **{n.OuWorkstations}**.
        5. Laissez à leur place le contrôleur de domaine, le compte Administrator, les groupes intégrés et le gMSA.
        """, $"""
        1. At the domain root, create three OUs: **{n.OuUsers}**, **{n.OuGroups}** and **{n.OuComputers}**.
        2. In **{n.OuUsers}**, create one OU per department: **{n.OuAccounting}**, **{n.OuManagement}** and **{n.OuIt}**. In **{n.OuGroups}**: **{n.OuGlobal}** and **{n.OuDomainLocal}**. In **{n.OuComputers}**: **{n.OuWorkstations}** and **{n.OuServers}**.
        3. Put each object in its place: each person in their department's OU, each global group in **{n.OuGlobal}**, each domain local group in **{n.OuDomainLocal}**, the workstations in **{n.OuWorkstations}** and the server in **{n.OuServers}**.
        4. Link the **{n.Gpo}** GPO to the **{n.OuWorkstations}** OU.
        5. Leave the domain controller, the Administrator account, the built-in groups and the gMSA where they are.
        """),
        T("""
        - **Créer une OU** : sélectionnez son parent (la racine du domaine, ou une OU), puis **OU** dans la barre d'outils.
        - **Déplacer un objet** : sélectionnez-le, **Édition > Couper** (`Ctrl+X`), sélectionnez l'OU de destination, **Édition > Coller** (`Ctrl+V`).
        - **Lier une GPO** : **Affichage > Gérer les relations...** (ou **Relations** dans la barre d'outils), onglet « Liens GPO → OU ».
        """, """
        - **Create an OU**: select its parent (the domain root, or an OU), then **OU** on the toolbar.
        - **Move an object**: select it, **Edit > Cut** (`Ctrl+X`), select the target OU, **Edit > Paste** (`Ctrl+V`).
        - **Link a GPO**: **View > Manage Relations...** (or **Relations** on the toolbar), "GPO Links → OU" tab.
        """),
        Start(4),
        [.. ouObjectives],
        [
            Several("q1", 3, T("Pourquoi créer des unités d'organisation ?", "Why create organizational units?"),
                T("Deux propositions sont le rôle d'un autre objet.", "Two options are another object's job."),
                Choice("a", T("Déléguer l'administration d'une partie de l'annuaire", "Delegate the administration of part of the directory"), true),
                Choice("b", T("Lier des GPO à un ensemble d'objets", "Link GPOs to a set of objects"), true),
                Choice("c", T("Ranger les objets pour les retrouver et les gérer", "Organize objects to find and manage them"), true),
                Choice("d", T("Donner des autorisations sur un dossier partagé", "Grant permissions on a shared folder")),
                Choice("e", T("Limiter la réplication entre contrôleurs de domaine", "Limit replication between domain controllers"))),
            YesNo("q2", 1, T("On peut créer une OU dans le conteneur Computers.", "An OU can be created inside the Computers container."),
                T("Essayez : sélectionnez Computers, puis OU.", "Try it: select Computers, then OU."), yes: false),
            Single("q3", 1, T("Pourquoi laisser DC01 dans l'OU Domain Controllers ?", "Why leave DC01 in the Domain Controllers OU?"),
                T("Regardez les GPO liées à cette OU.", "Look at the GPOs linked to this OU."),
                Choice("a", T("La GPO Default Domain Controllers Policy, qui configure les contrôleurs de domaine, est liée à cette OU", "The Default Domain Controllers Policy GPO, which configures domain controllers, is linked to this OU"), true),
                Choice("b", T("AD supprime un contrôleur de domaine déplacé", "AD deletes a domain controller that is moved")),
                Choice("c", T("Seule cette OU peut contenir des ordinateurs", "Only this OU can hold computers")),
                Choice("d", T("Le nom du contrôleur de domaine changerait", "The domain controller's name would change"))),
            Single("q4", 1, T("Microsoft conseille de limiter l'arborescence à combien de niveaux d'OU ? (La plupart des organisations en ont 5 ou moins.)",
                              "Microsoft advises limiting the tree to how many OU levels? (Most organizations have 5 or fewer.)"),
                T("Cours, « Utiliser une conception hiérarchique ».", "Course, \"Use a hierarchical design\"."),
                Choice("a", "3"), Choice("b", "10", true), Choice("c", "50"), Choice("d", T("Aucune limite conseillée", "No advised limit"))),
            YesNo("q5", 1, T($"Une GPO liée à l'OU {n.OuComputers} s'appliquerait aussi aux ordinateurs des OU {n.OuWorkstations} et {n.OuServers}.",
                             $"A GPO linked to the {n.OuComputers} OU would also apply to the computers in the {n.OuWorkstations} and {n.OuServers} OUs."),
                T("Une GPO s'applique à l'OU où elle est liée et à tout ce qu'elle contient.", "A GPO applies to the OU it is linked to and to everything it contains."), yes: true)
        ]);

    // ─── 05. Les mots de passe des administrateurs (vidéo « MEAP PSO ») ───
    Save(5, "pso", "pso", LabLevel.Intermediate, 30,
        T("Les mots de passe des administrateurs (PSO)", "Administrator passwords (PSO)"),
        T($"""
        {Context()}

        La politique de mot de passe du domaine impose 12 caractères à tous les comptes. Pour éviter les appels au support, l'équipe informatique a créé la PSO **PSO_Support** (6 caractères, sans expiration) pour les comptes du groupe **G_Support**.

        {n.Nathan}, technicien, a aussi un compte d'administration, **{n.Admin}**, membre de Domain Admins… et de G_Support. L'audit le signale : un administrateur du domaine protégé par un mot de passe de 6 caractères.
        """, $"""
        {Context()}

        The domain password policy requires 12 characters for every account. To avoid help desk calls, the IT team created the **PSO_Support** PSO (6 characters, no expiry) for the accounts in the **G_Support** group.

        {n.Nathan}, a technician, also has an administration account, **{n.Admin}**, a member of Domain Admins… and of G_Support. The audit reports it: a domain administrator protected by a 6-character password.
        """),
        T($"""
        Les comptes d'administration doivent avoir une politique plus forte que les autres : au moins **15 caractères**, avec une expiration.
        - Créez la PSO **PSO_Admins** et appliquez-la au groupe **Domain Admins**.
        - Réglez-la pour qu'elle l'emporte sur PSO_Support quand un compte reçoit les deux.
        - Ne modifiez pas PSO_Support et ne changez pas les groupes de {n.Admin} : le support garde ses réglages, et {n.Nathan} a besoin de ses accès.
        - Relancez l'audit, puis répondez aux questions.
        """, $"""
        Administration accounts must have a stronger policy than the others: at least **15 characters**, with an expiry.
        - Create the **PSO_Admins** PSO and apply it to the **Domain Admins** group.
        - Set it so that it wins over PSO_Support when an account receives both.
        - Do not modify PSO_Support and do not change {n.Admin}'s groups: the help desk keeps its settings, and {n.Nathan} needs his access.
        - Run the audit again, then answer the questions.
        """),
        T("""
        - **Créer une PSO** : **PSO** dans la barre d'outils (ou **Édition > Ajouter PSO**) : elle se crée dans System > Password Settings Container. Sélectionnez-la pour régler sa priorité et ses exigences dans le panneau de détails.
        - **Appliquer une PSO** : **Affichage > Gérer les relations...** (ou **Relations** dans la barre d'outils), onglet « Sujets PSO ».
        - **Audit** : **Analyse > Audit de sécurité** (`Ctrl+Shift+A`).
        """, """
        - **Create a PSO**: **PSO** on the toolbar (or **Edit > Add PSO**): it is created in System > Password Settings Container. Select it to set its precedence and requirements in the details panel.
        - **Apply a PSO**: **View > Manage Relations...** (or **Relations** on the toolbar), "PSO Subjects" tab.
        - **Audit**: **Analysis > Security audit** (`Ctrl+Shift+A`).
        """),
        Start(5),
        [
            Obj("o1", 3, T("PSO_Admins s'applique au groupe Domain Admins", "PSO_Admins applies to the Domain Admins group"),
                T("Gérer les relations, onglet « Sujets PSO ».", "Manage Relations, \"PSO Subjects\" tab."), AppliesTo("PSO_Admins", "Domain Admins")),
            Obj("o2", 3, T("Plus aucun compte privilégié n'a une politique de mot de passe faible", "No privileged account has a weak password policy any more"),
                T("Deux PSO s'appliquent au compte : regardez leur priorité.", "Two PSOs apply to the account: look at their precedence."),
                new LabCheck { Type = LabCheckType.RuleClear, RuleId = "PWD-09" }),
            Obj("o3", 0, T($"{n.Admin} reste membre de Domain Admins", $"{n.Admin} stays a member of Domain Admins"),
                T("Le retirer des administrateurs ne règle pas la politique des administrateurs.", "Removing him from the administrators does not fix the administrators' policy."),
                Member(n.Admin, ADObjectType.User, "Domain Admins")),
            Obj("o4", 0, T($"{n.Admin} reste membre de G_Support", $"{n.Admin} stays a member of G_Support"),
                T("La PSO doit l'emporter sans changer ses groupes.", "The PSO must win without changing his groups."), Member(n.Admin, ADObjectType.User, "G_Support")),
            Obj("o5", 0, T("PSO_Support s'applique toujours à G_Support", "PSO_Support still applies to G_Support"),
                T("Le support garde ses réglages.", "The help desk keeps its settings."), AppliesTo("PSO_Support", "G_Support")),
            Obj("o6", 0, T("PSO_Support n'est pas modifiée", "PSO_Support is not modified"),
                T("C'est la priorité de la nouvelle PSO qui règle le problème.", "The new PSO's precedence is what fixes the problem."),
                new LabCheck { Type = LabCheckType.NotModified, Object = "PSO_Support", ObjectType = ADObjectType.PasswordSettingsObject })
        ],
        [
            Single("q1", 1, T($"Deux PSO s'appliquent à {n.Admin}. Laquelle l'emporte ?", $"Two PSOs apply to {n.Admin}. Which one wins?"),
                T("Regardez le libellé du réglage de priorité.", "Look at the precedence setting's label."),
                Choice("a", T("Celle dont la priorité est la plus petite", "The one with the lowest precedence"), true),
                Choice("b", T("Celle dont la priorité est la plus grande", "The one with the highest precedence")),
                Choice("c", T("Celle qui impose les mots de passe les plus longs", "The one that requires the longest passwords")),
                Choice("d", T("La plus récente", "The most recent one"))),
            Single("q2", 1, T("Où AD range-t-il les PSO ?", "Where does AD store PSOs?"),
                T("Regardez où PSO_Support se trouve.", "Look at where PSO_Support is."),
                Choice("a", "System > Password Settings Container", true), Choice("b", T("Le conteneur Users", "The Users container")),
                Choice("c", T("L'OU Domain Controllers", "The Domain Controllers OU")), Choice("d", T("La GPO Default Domain Policy", "The Default Domain Policy GPO"))),
            Several("q3", 2, T("À quoi peut-on appliquer une PSO ?", "What can a PSO be applied to?"),
                T("Pas à un conteneur ni à une OU.", "Neither to a container nor to an OU."),
                Choice("a", T("Un compte d'utilisateur", "A user account"), true), Choice("b", T("Un groupe global de sécurité", "A global security group"), true),
                Choice("c", T("Une unité d'organisation", "An organizational unit")), Choice("d", T("Un ordinateur", "A computer"))),
            Written("q4", 1, T("Quel attribut d'un compte indique la PSO qui s'applique à lui ?", "Which account attribute shows the PSO that applies to it?"),
                T("Sur un vrai serveur : Utilisateurs et ordinateurs Active Directory, onglet Éditeur d'attributs, filtre « Construit ». Son nom commence par msDS-.",
                  "On a real server: Active Directory Users and Computers, Attribute Editor tab, \"Constructed\" filter. Its name starts with msDS-."),
                "msDS-ResultantPSO"),
            Single("q5", 1, T("Un compte ne reçoit aucune PSO. Quelle politique de mot de passe s'applique ?", "An account receives no PSO. Which password policy applies?"),
                T("Sélectionnez la racine du domaine.", "Select the domain root."),
                Choice("a", T("Celle du domaine (Default Domain Policy)", "The domain's (Default Domain Policy)"), true),
                Choice("b", T("Aucune", "None")), Choice("c", T("Celle de l'OU où il se trouve", "The one of the OU it is in")),
                Choice("d", T("Celle de l'ordinateur où il ouvre sa session", "The one of the computer it signs in to")))
        ],
        "PWD-09");

    // ─── 06. Bilan : l'agence de Londres (cours, chapitres 1 à 5) ───
    Save(6, "bilan", "review", LabLevel.Intermediate, 50,
        T("Bilan : l'agence de Londres", "Review: the London office"),
        T($"""
        {Context()}

        Contoso ouvre une agence à Londres. Le service du personnel a créé les comptes des deux premiers salariés, **{n.Chloe}** et **{n.Paul}**, dans le conteneur **Users**, et leur poste **LON-CL1** vient de rejoindre le domaine. L'agence doit s'administrer comme un ensemble, et ses salariés doivent pouvoir lire et modifier un dossier partagé **Londres** sur SEA-SVR1.
        """, $"""
        {Context()}

        Contoso is opening an office in London. HR created the accounts of the first two employees, **{n.Chloe}** and **{n.Paul}**, in the **Users** container, and their workstation **LON-CL1** has just joined the domain. The office must be managed as a whole, and its staff must be able to read and modify a **London** shared folder on SEA-SVR1.
        """),
        T($"""
        1. À la racine du domaine, créez l'OU **{n.OuLondon}**, et dedans les OU **{n.OuLondonUsers}** et **{n.OuLondonComputers}**.
        2. Rangez {n.Chloe} et {n.Paul} dans **{n.OuLondonUsers}**, et LON-CL1 dans **{n.OuLondonComputers}**.
        3. En suivant la méthode AGDLP, créez :
           - le groupe **{n.GLondon}**, rangé dans l'OU **{n.OuGlobal}**, qui rassemble les salariés de l'agence ;
           - le groupe **{n.DlLondon}**, rangé dans l'OU **{n.OuDomainLocal}**, qui recevra l'autorisation de lire et modifier le partage ;
           - les appartenances qui les relient.
        4. Liez la GPO **{n.Gpo}** à **{n.OuLondonComputers}**, sans la retirer de **{n.OuWorkstations}**.
        5. Ne touchez pas aux objets du siège.
        6. Répondez aux questions.
        """, $"""
        1. At the domain root, create the **{n.OuLondon}** OU, and inside it the **{n.OuLondonUsers}** and **{n.OuLondonComputers}** OUs.
        2. Put {n.Chloe} and {n.Paul} in **{n.OuLondonUsers}**, and LON-CL1 in **{n.OuLondonComputers}**.
        3. Following the AGDLP method, create:
           - the **{n.GLondon}** group, in the **{n.OuGlobal}** OU, which gathers the office's staff;
           - the **{n.DlLondon}** group, in the **{n.OuDomainLocal}** OU, which will receive the permission to read and modify the share;
           - the memberships that connect them.
        4. Link the **{n.Gpo}** GPO to **{n.OuLondonComputers}**, without removing it from **{n.OuWorkstations}**.
        5. Do not touch the head office objects.
        6. Answer the questions.
        """),
        Create() + "\n" + T(
            "- **Déplacer un objet** : **Édition > Couper** (`Ctrl+X`), puis **Édition > Coller** (`Ctrl+V`) dans l'OU de destination.",
            "- **Move an object**: **Edit > Cut** (`Ctrl+X`), then **Edit > Paste** (`Ctrl+V`) in the target OU.") + "\n" + GroupSettings() + "\n" +
        Relations(T("onglets « Objets → Groupe », « Groupe → Groupe » et « Liens GPO → OU »", "\"Objects → Group\", \"Group → Group\" and \"GPO Links → OU\" tabs")),
        Start(6),
        [
            Obj("o1", 1, T($"L'OU {n.OuLondon} est à la racine du domaine", $"The {n.OuLondon} OU is at the domain root"),
                T("Sélectionnez contoso.local avant de cliquer sur OU.", "Select contoso.local before clicking OU."), In(n.OuLondon, ADObjectType.OrganizationalUnit, DomainName)),
            Obj("o2", 1, T($"L'OU {n.OuLondonUsers} est dans l'OU {n.OuLondon}", $"The {n.OuLondonUsers} OU is in the {n.OuLondon} OU"),
                T("Sélectionnez l'OU parente avant de cliquer sur OU.", "Select the parent OU before clicking OU."), In(n.OuLondonUsers, ADObjectType.OrganizationalUnit, n.OuLondon)),
            Obj("o3", 1, T($"L'OU {n.OuLondonComputers} est dans l'OU {n.OuLondon}", $"The {n.OuLondonComputers} OU is in the {n.OuLondon} OU"),
                T("Sélectionnez l'OU parente avant de cliquer sur OU.", "Select the parent OU before clicking OU."), In(n.OuLondonComputers, ADObjectType.OrganizationalUnit, n.OuLondon)),
            Obj("o4", 1, T($"{n.Chloe} est dans l'OU {n.OuLondonUsers}", $"{n.Chloe} is in the {n.OuLondonUsers} OU"),
                T("Édition > Couper, puis Coller.", "Edit > Cut, then Paste."), In(n.Chloe, ADObjectType.User, n.OuLondonUsers)),
            Obj("o5", 1, T($"{n.Paul} est dans l'OU {n.OuLondonUsers}", $"{n.Paul} is in the {n.OuLondonUsers} OU"),
                T("Édition > Couper, puis Coller.", "Edit > Cut, then Paste."), In(n.Paul, ADObjectType.User, n.OuLondonUsers)),
            Obj("o6", 1, T($"LON-CL1 est dans l'OU {n.OuLondonComputers}", $"LON-CL1 is in the {n.OuLondonComputers} OU"),
                T("Un compte d'ordinateur se déplace comme un compte d'utilisateur.", "A computer account moves just like a user account."), In("LON-CL1", ADObjectType.Computer, n.OuLondonComputers)),
            Obj("o7", 2, T($"{n.GLondon} est un groupe global", $"{n.GLondon} is a global group"),
                T("Le G d'AGDLP.", "The G in AGDLP."), Scope(n.GLondon, ADGroupScope.Global)),
            Obj("o8", 1, T($"{n.GLondon} est dans l'OU {n.OuGlobal}", $"{n.GLondon} is in the {n.OuGlobal} OU"),
                T("Créez-le dans l'OU, ou déplacez-le.", "Create it in the OU, or move it."), In(n.GLondon, ADObjectType.Group, n.OuGlobal)),
            Obj("o9", 1, T($"{n.Chloe} est membre de {n.GLondon}", $"{n.Chloe} is a member of {n.GLondon}"),
                T("Le A d'AGDLP.", "The A in AGDLP."), Member(n.Chloe, ADObjectType.User, n.GLondon)),
            Obj("o10", 1, T($"{n.Paul} est membre de {n.GLondon}", $"{n.Paul} is a member of {n.GLondon}"),
                T("Le A d'AGDLP.", "The A in AGDLP."), Member(n.Paul, ADObjectType.User, n.GLondon)),
            Obj("o11", 2, T($"{n.DlLondon} est un groupe de domaine local", $"{n.DlLondon} is a domain local group"),
                T("Le DL d'AGDLP.", "The DL in AGDLP."), Scope(n.DlLondon, ADGroupScope.DomainLocal)),
            Obj("o12", 1, T($"{n.DlLondon} est dans l'OU {n.OuDomainLocal}", $"{n.DlLondon} is in the {n.OuDomainLocal} OU"),
                T("Créez-le dans l'OU, ou déplacez-le.", "Create it in the OU, or move it."), In(n.DlLondon, ADObjectType.Group, n.OuDomainLocal)),
            Obj("o13", 2, T($"{n.GLondon} est membre de {n.DlLondon}", $"{n.GLondon} is a member of {n.DlLondon}"),
                T("Le groupe global entre dans le groupe de domaine local.", "The global group goes into the domain local group."), Member(n.GLondon, ADObjectType.Group, n.DlLondon)),
            Obj("o14", 2, T($"La GPO {n.Gpo} est liée à l'OU {n.OuLondonComputers}", $"The {n.Gpo} GPO is linked to the {n.OuLondonComputers} OU"),
                T("Une GPO peut être liée à plusieurs OU.", "A GPO can be linked to several OUs."), Linked(n.Gpo, n.OuLondonComputers)),
            Obj("o15", 0, T($"La GPO {n.Gpo} reste liée à l'OU {n.OuWorkstations}", $"The {n.Gpo} GPO stays linked to the {n.OuWorkstations} OU"),
                T("Les postes du siège en ont toujours besoin.", "The head office workstations still need it."), Linked(n.Gpo, n.OuWorkstations)),
            Obj("o16", 0, T($"{n.Alice} reste dans l'OU {n.OuAccounting}", $"{n.Alice} stays in the {n.OuAccounting} OU"),
                T("Les objets du siège ne bougent pas.", "Head office objects do not move."), In(n.Alice, ADObjectType.User, n.OuAccounting)),
            DcStays("o17")
        ],
        [
            Single("q1", 1, T("Quelle étendue donne-t-on au groupe qui rassemble les salariés de l'agence ?", "Which scope does the group that gathers the office's staff get?"),
                T("Il rassemble des personnes.", "It gathers people."),
                Choice("a", T("Globale", "Global"), true), Choice("b", T("Domaine local", "Domain local")), Choice("c", T("Universelle", "Universal")), Choice("d", T("Locale", "Local"))),
            YesNo("q2", 1, T("On aurait pu lier la GPO au conteneur Computers, où se trouvait LON-CL1.", "The GPO could have been linked to the Computers container, where LON-CL1 was."),
                T("À quoi se lie une GPO ?", "What can a GPO be linked to?"), yes: false),
            Single("q3", 1, T("Un domaine AD DS est souvent décrit comme une limite de…", "An AD DS domain is often described as a boundary of…"),
                T("Cours, « Qu'est-ce qu'un domaine AD DS ? ».", "Course, \"What is an AD DS domain?\"."),
                Choice("a", T("réplication : chaque contrôleur du domaine a une copie de tous ses objets", "replication: every domain controller holds a copy of all its objects"), true),
                Choice("b", T("site physique : un domaine par bâtiment", "physical site: one domain per building")),
                Choice("c", T("sous-réseau IP", "IP subnet")),
                Choice("d", T("schéma : chaque domaine a le sien", "schema: each domain has its own"))),
            Single("q4", 1, T("Qu'est-ce qu'une forêt AD DS ?", "What is an AD DS forest?"),
                T("Cours, « Qu'est-ce qu'une forêt AD DS ? ».", "Course, \"What is an AD DS forest?\"."),
                Choice("a", T("Un ou plusieurs domaines qui partagent le même schéma et le même catalogue global", "One or more domains that share the same schema and the same global catalog"), true),
                Choice("b", T("L'ensemble des OU d'un domaine", "All the OUs of a domain")),
                Choice("c", T("L'ensemble des sites d'un domaine", "All the sites of a domain")),
                Choice("d", T("Un groupe de contrôleurs de domaine", "A group of domain controllers"))),
            YesNo("q5", 1, T("Dans une même forêt, les domaines s'approuvent automatiquement : les approbations sont transitives et bidirectionnelles.",
                             "Within a forest, domains trust each other automatically: the trusts are transitive and two-way."),
                T("Cours, « Que sont les relations d'approbation ? ».", "Course, \"What are trust relationships?\"."), yes: true),
            Written("q6", 1, T("Comment s'appelle le fichier de la base de l'annuaire, sur un contrôleur de domaine ?", "What is the name of the directory database file on a domain controller?"),
                T(@"Dossier C:\Windows\NTDS.", @"C:\Windows\NTDS folder."), "NTDS.dit"),
            Single("q7", 1, T("Deux PSO s'appliquent au même compte. Laquelle l'emporte ?", "Two PSOs apply to the same account. Which one wins?"),
                T("Voir l'exercice sur les PSO.", "See the PSO lab."),
                Choice("a", T("Celle dont la priorité est la plus petite", "The one with the lowest precedence"), true),
                Choice("b", T("Celle dont la priorité est la plus grande", "The one with the highest precedence")),
                Choice("c", T("La plus récente", "The most recent one")), Choice("d", T("Celle de l'OU du compte", "The one of the account's OU"))),
            Match("q8", 4, T("Associez chaque besoin à l'objet AD qui y répond.", "Match each need with the AD object that meets it."),
                T("Une proposition est de trop.", "One option is extra."),
                [(T("Appliquer des paramètres à tous les postes de l'agence", "Apply settings to every workstation of the office"), "a"),
                 (T("Donner l'accès au partage à toute l'agence", "Give the whole office access to the share"), "b"),
                 (T("Imposer 15 caractères aux administrateurs", "Require 15 characters for administrators"), "c"),
                 (T("Faire tourner un service SQL sans gérer son mot de passe", "Run a SQL service without managing its password"), "d")],
                Choice("a", T("Une GPO liée à une OU", "A GPO linked to an OU")), Choice("b", T("Un groupe", "A group")),
                Choice("c", T("Une PSO", "A PSO")), Choice("d", T("Un gMSA", "A gMSA")), Choice("e", T("Le conteneur Builtin", "The Builtin container")))
        ]);
}

/// <summary>Noms des objets de la série, dans la langue des exercices.</summary>
sealed class Names(bool fr)
{
    private string T(string french, string english) => fr ? french : english;

    public string Alice => T("Alice Martin", "Olivia Smith");
    public string Lucas => T("Lucas Moreau", "Liam Walker");
    public string Hugo => T("Hugo Leroy", "Henry King");
    public string Emma => T("Emma Roux", "Emma Hall");
    public string Nathan => T("Nathan Petit", "Noah Brown");
    public string Admin => T("adm-npetit", "adm-nbrown");
    public string Chloe => T("Chloe Durand", "Grace Young");
    public string Paul => T("Paul Girard", "Oscar Lewis");

    public string Share => T("Compta", "Accounting");
    public string GAccounting => T("G_Comptabilite", "G_Accounting");
    public string GManagement => T("G_Direction", "G_Management");
    public string GFileServers => T("G_Serveurs_Fichiers", "G_File_Servers");
    public string Announcements => T("Annonces", "Announcements");
    public string DlRead => T("DL_Compta_L", "DL_Accounting_R");
    public string DlModify => T("DL_Compta_LM", "DL_Accounting_RW");
    public string GLondon => T("G_Londres", "G_London");
    public string DlLondon => T("DL_Londres_LM", "DL_London_RW");
    public string Gpo => T("Verrouillage des postes", "Workstation Lock");

    public string OuUsers => T("Utilisateurs", "Staff");
    public string OuAccounting => T("Comptabilite", "Accounting");
    public string OuManagement => T("Direction", "Management");
    public string OuIt => T("Informatique", "IT");
    public string OuGroups => T("Groupes", "Groups");
    public string OuGlobal => T("Globaux", "Global");
    public string OuDomainLocal => T("Domaines locaux", "Domain Local");
    public string OuComputers => T("Ordinateurs", "Devices");
    public string OuWorkstations => T("Postes", "Workstations");
    public string OuServers => T("Serveurs", "Servers");
    public string OuLondon => T("Londres", "London");
    public string OuLondonUsers => T("LON-Utilisateurs", "LON-Users");
    public string OuLondonComputers => T("LON-Ordinateurs", "LON-Computers");
}
