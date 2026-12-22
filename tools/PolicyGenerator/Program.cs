// Génère la série « Stratégies de groupe », en français et en anglais : SMAD-X.Core/Labs/{gpo,policy}-*.smadx-lab.json
// (menu Exercices > Stratégies de groupe). Elle reprend le domaine de la série « Découverte d'AD », contoso.local, une fois
// rangé en OU, et suit l'ordre d'un cours sur les GPO : ordre d'application, héritage bloqué et lien appliqué, filtrage de
// sécurité, traitement en boucle. Chaque exercice est indépendant ; tous se contrôlent dans « Stratégie résultante des GPO ».
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;

var labDir = args.Length > 0 ? args[0] : throw new ArgumentException("Dossier de sortie attendu : SMAD-X.Core/Labs");
Directory.CreateDirectory(labDir);
var reference = new DateTime(2026, 12, 14);
const string DomainName = "contoso.local";
var data = new ADDataService();
var fr = true;
var builder = new LabDomainBuilder("fr-FR", reference);

string T(string french, string english) => fr ? french : english;
string Culture() => fr ? "fr-FR" : "en-US";
LocalizedText Text(string text) => new() { [Culture()] = text.ReplaceLineEndings("\n").Trim() };

// ─── Noms, dans chaque langue ─────────────────────────────────────────────────
string Alice() => T("Alice Martin", "Olivia Smith");
string Hugo() => T("Hugo Leroy", "Henry King");
string Nathan() => T("Nathan Petit", "Noah Brown");
string GAccounting() => T("G_Comptabilite", "G_Accounting");
string GSupport() => "G_Support";
string OuStaff() => T("Utilisateurs", "Staff");
string OuAccounting() => T("Comptabilite", "Accounting");
string OuManagement() => T("Direction", "Management");
string OuIt() => T("Informatique", "IT");
string OuDevices() => T("Ordinateurs", "Devices");
string OuWorkstations() => T("Postes", "Workstations");
string OuKiosks() => T("Bornes", "Kiosks");
string Wallpaper(string name) => $@"\\SEA-SVR1\{T("Fonds", "Wallpapers")}\{name}.jpg";

// ─── Domaine ──────────────────────────────────────────────────────────────────
// Le domaine de la série « Découverte d'AD », durci (l'audit n'y trouve rien) et rangé en OU
ADObject Domain()
{
    LocalizationService.Instance.SetLanguage(Culture());
    TierConfigurationService.Instance.ResetToDefaults();
    var d = data.CreateFreshDomainStructure(DomainName, version: WindowsServerVersion.Server2022);
    foreach (var o in LabDomainBuilder.Flatten(d))
    {
        o.CreatedDate = o.ModifiedDate = reference.AddDays(-400);
        if (o.PwdLastSet != null) o.PwdLastSet = reference.AddDays(o.Type == ADObjectType.Computer ? -20 : -30);
        if (o.LastLogonTimestamp != null) o.LastLogonTimestamp = reference.AddDays(-1);
    }
    var admin = Named(d, "Administrator");
    admin.AccountFlags = ADAccountFlags.NotDelegated;
    admin.MemberOf.Remove("Enterprise Admins");
    admin.MemberOf.Remove("Schema Admins");
    d.PSOMinPasswordLength = 12;
    d.PSOLockoutThreshold = 10;
    d.PSOLockoutDurationMinutes = d.PSOLockoutObservationWindowMinutes = 15;
    d.MachineAccountQuota = 0;

    var staff = Ou(d, OuStaff());
    var accounting = Ou(staff, OuAccounting());
    var management = Ou(staff, OuManagement());
    var it = Ou(staff, OuIt());
    var devices = Ou(d, OuDevices());
    var workstations = Ou(devices, OuWorkstations());
    var groups = Ou(d, T("Groupes", "Groups"));
    Group(groups, GAccounting(), T("Les comptables.", "The accountants."));
    Group(groups, GSupport(), T("Les techniciens du support informatique.", "The IT help desk technicians."));
    builder.User(accounting, Alice(), "Tier 2", T("Service Comptabilité. Comptable.", "Accounting department. Accountant.")).MemberOf.Add(GAccounting());
    builder.User(management, Hugo(), "Tier 2", T("Service Direction. Directeur financier.", "Management department. Chief financial officer."));
    builder.User(it, Nathan(), "Tier 2", T("Service Informatique. Technicien du support.", "IT department. Help desk technician.")).MemberOf.Add(GSupport());
    builder.Computer(workstations, "SEA-CL1", "Tier 2", T("Poste de travail, siège de Seattle.", "Workstation, Seattle head office."));
    builder.Computer(workstations, "SEA-CL2", "Tier 2", T("Poste de travail, siège de Seattle.", "Workstation, Seattle head office."));
    return d;
}

ADObject Named(ADObject d, string name) => LabDomainBuilder.Flatten(d).Single(o => o.Name == name);
ADObject Ou(ADObject parent, string name) => LabDomainBuilder.Add(parent, new ADObject(name, ADObjectType.OrganizationalUnit)
{ Tier = parent.Tier, Owner = "Domain Admins", CreatedDate = reference.AddDays(-200), ModifiedDate = reference.AddDays(-200) });
void Group(ADObject parent, string name, string description)
{
    var g = builder.Group(parent, name, "Tier 2", description);
    g.GroupScope = ADGroupScope.Global;
    g.GroupCategory = ADGroupCategory.Security;
}
ADObject Gpo(ADObject d, string name, string description, params (string Id, string Value)[] settings) =>
    LabDomainBuilder.Add(LabDomainBuilder.Find(d, "Policies", ADObjectType.Container), new ADObject(name, ADObjectType.Policy)
    {
        Owner = "Domain Admins", CreatedDate = reference.AddDays(-60), ModifiedDate = reference.AddDays(-60), Description = description,
        GpoSettings = new(settings.ToDictionary(s => s.Id, s => s.Value), StringComparer.Ordinal)
    });

// ─── Objectifs et questions ───────────────────────────────────────────────────
LabObjective Obj(string id, int points, string title, string hint, LabCheck check) => new() { Id = id, Points = points, Title = Text(title), Hint = Text(hint), Check = check };
LabCheck Applies(string gpo, string user, string computer) => new() { Type = LabCheckType.GpoApplies, Object = gpo, Target = user, Computer = computer };
LabCheck NotApplies(string gpo, string user, string computer) => new() { Type = LabCheckType.GpoNotApplies, Object = gpo, Target = user, Computer = computer };
LabCheck Setting(string id, string? value, string user, string? computer) => new() { Type = LabCheckType.ResultantSetting, Setting = id, Value = value, Target = user, Computer = computer };
LabChoice Choice(string id, string text, bool correct = false) => new() { Id = id, Text = Text(text), Correct = correct };
LabQuestion Single(string id, string title, string hint, params LabChoice[] choices) =>
    new() { Id = id, Kind = LabQuestionKind.SingleChoice, Points = 1, Title = Text(title), Hint = Text(hint), Choices = [.. choices] };
LabQuestion Several(string id, string title, string hint, params LabChoice[] choices) =>
    new() { Id = id, Kind = LabQuestionKind.MultipleChoice, Points = 2, Partial = true, Title = Text(title), Hint = Text(hint), Choices = [.. choices] };
LabQuestion YesNo(string id, string title, string hint, bool yes) => new()
{
    Id = id, Kind = LabQuestionKind.TrueFalse, Points = 1, Title = Text(title), Hint = Text(hint),
    Choices = [Choice("yes", T("Oui", "Yes"), yes), Choice("no", T("Non", "No"), !yes)]
};

void Save(int number, string slugFr, string slugEn, LabLevel level, int minutes, string title, string context, string mission, ADObject domain,
          LabObjective[] objectives, params LabQuestion[] questions)
{
    var id = $"{T("gpo", "policy")}-{number:00}-{T(slugFr, slugEn)}";
    title = T($"GPO{number} : {title}", $"GPO{number}: {title}");
    domain.Description = T("# Contoso, Ltd.\n\nSociété de services financiers, siège à Seattle.\n", "# Contoso, Ltd.\n\nFinancial services company, head office in Seattle.\n");
    var statement = T(
        $"""
        # {title}

        ## Contexte
        {context.Trim()}

        ## Votre mission
        {mission.Trim()}

        ## Où agir
        - **Analyse > Stratégie résultante des GPO...** : choisissez un utilisateur et un ordinateur. Chaque GPO y est appliquée ou refusée, avec la raison, et chaque paramètre y nomme la GPO qui l'emporte. Cliquez sur **Actualiser** après une modification.
        - **Une GPO** (conteneur **System > Policies**) : son panneau de détails montre le filtrage de sécurité et ses paramètres.
        - **Une OU ou le domaine** : son panneau de détails montre ses GPO liées, dans l'ordre des liens, et la case **Bloquer l'héritage des GPO**.
        - **Affichage > Gérer les relations...**, onglet des GPO : lier, délier, appliquer un lien (**Enforced**), **Monter** ou **Descendre** un lien.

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
        - **Analysis > Resultant policy of the GPOs...**: choose a user and a computer. Each GPO is applied or denied there, with the reason, and each setting names the GPO that wins. Click **Refresh** after a change.
        - **A GPO** (**System > Policies** container): its details panel shows the security filtering and its settings.
        - **An OU or the domain**: its details panel shows its linked GPOs, in link order, and the **Block GPO inheritance** box.
        - **View > Manage Relations...**, GPO tab: link, unlink, enforce a link (**Enforced**), **Move up** or **Move down** a link.

        ## Questions
        The lab's questions also count towards the grade: answer them before clicking **Check**.
        """);
    var lab = new LabDefinition
    {
        Id = id, Language = Culture(), Category = "group-policy", Level = level, DurationMinutes = minutes, ReferenceDate = reference,
        Title = Text(title), Statement = Text(statement), Start = builder.Document(domain),
        Objectives = objectives.ToList(), Questions = questions.ToList()
    };
    LabService.MarkGuards(lab);

    var found = new ADSecurityAuditService().Run(lab.Start.Domain, reference).Findings.Select(f => f.Rule.Id).Distinct().ToArray();
    if (found.Length > 0) throw new Exception($"{id} : constats au départ {string.Join(", ", found)}");

    var proposed = LabSolver.Propose(lab);
    var result = new LabGrader().Grade(lab, lab.Start.Domain, proposed.Solution.Domain, reference);
    if (!result.ObjectivesCompleted)
        throw new Exception($"{id} : la solution proposée échoue : " + string.Join(" | ", result.Objectives.Where(o => !o.Passed).Select(o => $"{o.Objective.Id} {o.Feedback}")));

    var report = LabValidator.Validate(lab, Culture(), reference, proposed.Solution.Domain);
    foreach (var issue in report.Issues.Where(i => i.Level != LabIssueLevel.Ok))
        Console.WriteLine($"  {issue.Level} {issue.ObjectiveId} : {issue.Message}");
    if (report.HasErrors) throw new Exception($"{id} : l'exercice ne passe pas la validation.");

    new LabService().SaveFile(lab, Path.Combine(labDir, id + LabService.FileExtension));
    Console.WriteLine($"{id} : {objectives.Length} objectifs ({lab.Objectives.Count(o => o.Guard)} gardes), {questions.Length} questions, {lab.MaxPoints} points");
}

foreach (var french in new[] { true, false })
{
    fr = french;
    builder = new LabDomainBuilder(Culture(), reference);

    // ─── GPO1. Ordre d'application et ordre des liens ───
    {
        var d = Domain();
        var baseline = T("Base Contoso", "Contoso Baseline");
        var former = T("Comptabilite 2024", "Accounting 2024");
        var current = T("Comptabilite 2026", "Accounting 2026");
        var tools = T("Outils interdits", "Forbidden Tools");
        Gpo(d, baseline, T("# Base Contoso\n\nLes réglages communs à tout le personnel.", "# Contoso Baseline\n\nThe settings shared by all staff."),
            ("ScreenSaverPassword", GpoSetting.Enabled), ("ScreenSaverTimeout", "3600"), ("Wallpaper", Wallpaper("contoso")));
        Gpo(d, former, T("# Comptabilite 2024\n\nLes réglages de la comptabilité, l'an dernier.", "# Accounting 2024\n\nLast year's accounting settings."),
            ("ScreenSaverTimeout", "1800"), ("Wallpaper", Wallpaper("compta-2024")));
        Gpo(d, current, T("# Comptabilite 2026\n\nLes réglages de la comptabilité, validés ce mois-ci.", "# Accounting 2026\n\nThe accounting settings, approved this month."),
            ("ScreenSaverTimeout", "600"));
        Gpo(d, tools, T("# Outils interdits\n\nÉcrite pour la comptabilité, jamais mise en service.", "# Forbidden Tools\n\nWritten for accounting, never put into service."),
            ("NoRegistryTools", GpoSetting.Enabled), ("NoCommandPrompt", GpoSetting.Enabled));
        d.LinkedGPOs.Add(baseline);
        Named(d, OuAccounting()).LinkedGPOs.Add(former);
        Named(d, OuAccounting()).LinkedGPOs.Add(current);
        Save(1, "ordre", "order", LabLevel.Beginner, 25,
            T("Quelle GPO l'emporte ?", "Which GPO wins?"),
            T($"La direction a décidé que les postes de la comptabilité se verrouillent après **10 minutes** (600 secondes) d'inactivité. La GPO **{current}** le dit, elle est liée à la bonne OU, et pourtant l'écran d'**{Alice()}** ne se verrouille toujours pas à temps.",
              $"Management decided that accounting workstations lock after **10 minutes** (600 seconds) of inactivity. The **{current}** GPO says so, it is linked to the right OU, and yet **{Alice()}**'s screen still does not lock in time."),
            T($"""
            1. Trouvez pourquoi {Alice()}, sur **SEA-CL1**, n'a pas le bon délai, et corrigez-le **sans modifier les paramètres des GPO**.
            2. Mettez en service la GPO **{tools}** pour les utilisateurs de la comptabilité, et pour eux seuls : le support a besoin de ses outils.
            3. Le reste du personnel garde les réglages de la GPO **{baseline}**.
            """, $"""
            1. Find out why {Alice()}, on **SEA-CL1**, does not get the right timeout, and fix it **without changing the settings of the GPOs**.
            2. Put the **{tools}** GPO into service for accounting users, and for them only: the help desk needs its tools.
            3. The rest of the staff keeps the settings of the **{baseline}** GPO.
            """),
            d,
            [
                Obj("o1", 3, T($"L'écran d'{Alice()} se verrouille après 600 secondes", $"{Alice()}'s screen locks after 600 seconds"),
                    T("Deux GPO liées à la même OU règlent ce délai : laquelle a l'ordre de lien 1 ?", "Two GPOs linked to the same OU set this timeout: which one has link order 1?"),
                    Setting("ScreenSaverTimeout", "600", Alice(), "SEA-CL1")),
                Obj("o2", 2, T($"La GPO « {tools} » s'applique à {Alice()}", $"The \"{tools}\" GPO applies to {Alice()}"),
                    T("Une GPO qui n'est liée nulle part ne s'applique à personne.", "A GPO that is linked nowhere applies to nobody."), Applies(tools, Alice(), "SEA-CL1")),
                Obj("o3", 0, T($"{Nathan()}, du support, garde ses outils", $"{Nathan()}, from the help desk, keeps the tools"),
                    T("Liez la GPO au plus près des utilisateurs visés.", "Link the GPO as close as possible to its users."), NotApplies(tools, Nathan(), "SEA-CL1")),
                Obj("o4", 0, T($"{Hugo()} garde le délai commun (3600 secondes)", $"{Hugo()} keeps the shared timeout (3600 seconds)"),
                    T("La correction ne concerne que la comptabilité.", "The fix is for accounting only."), Setting("ScreenSaverTimeout", "3600", Hugo(), "SEA-CL2"))
            ],
            Single("q1", T("Dans quel ordre les GPO sont-elles traitées ?", "In what order are GPOs processed?"),
                T("La dernière traitée l'emporte : c'est la plus proche de l'objet.", "The last one processed wins: it is the closest to the object."),
                Choice("a", T("Locale, site, domaine, OU", "Local, site, domain, OU"), true), Choice("b", T("OU, domaine, site, locale", "OU, domain, site, local")),
                Choice("c", T("Domaine, site, OU, locale", "Domain, site, OU, local")), Choice("d", T("Par ordre alphabétique", "In alphabetical order"))),
            YesNo("q2", T($"Après votre correction, {Alice()} doit toujours saisir son mot de passe pour quitter l'écran de veille.", $"After your fix, {Alice()} still has to type a password to leave the screen saver."),
                T($"Un paramètre que les GPO de l'OU ne définissent pas reste celui du domaine.", "A setting that the OU's GPOs do not define stays the domain's."), yes: true),
            Single("q3", T("Deux GPO sont liées à la même OU. Laquelle l'emporte ?", "Two GPOs are linked to the same OU. Which one wins?"),
                T("Regardez les numéros dans le panneau de détails de l'OU.", "Look at the numbers in the OU's details panel."),
                Choice("a", T("Celle de l'ordre de lien 1", "The one with link order 1"), true), Choice("b", T("Celle de l'ordre de lien le plus élevé", "The one with the highest link order")),
                Choice("c", T("La plus récente", "The most recent one")), Choice("d", T("Aucune : le paramètre est ignoré", "Neither: the setting is ignored"))));
    }

    // ─── GPO2. Héritage bloqué et lien appliqué ───
    {
        var d = Domain();
        var security = T("Securite Contoso", "Contoso Security");
        var comfort = T("Bureau standard", "Standard Desktop");
        var devs = T("Postes de travail", "Workstations Policy");
        Gpo(d, security, T("# Securite Contoso\n\nExigée par l'assureur : elle vaut pour tout le monde, sans exception.", "# Contoso Security\n\nRequired by the insurer: it holds for everyone, without exception."),
            ("ScreenSaverPassword", GpoSetting.Enabled), ("ScreenSaverTimeout", "900"), ("ScriptBlockLogging", GpoSetting.Enabled), ("NoMulticastNames", GpoSetting.Enabled));
        Gpo(d, comfort, T("# Bureau standard\n\nLe bureau du personnel : fond d'écran et Panneau de configuration fermé.", "# Standard Desktop\n\nThe staff desktop: wallpaper and Control Panel closed."),
            ("NoControlPanel", GpoSetting.Enabled), ("Wallpaper", Wallpaper("contoso")));
        Gpo(d, devs, T("# Postes de travail\n\nRéglages des postes du siège.", "# Workstations Policy\n\nSettings of the head office workstations."),
            ("ScriptBlockLogging", GpoSetting.Disabled), ("Firewall", GpoSetting.Enabled));
        d.LinkedGPOs.Add(security);
        d.LinkedGPOs.Add(comfort);
        Named(d, OuWorkstations()).LinkedGPOs.Add(devs);
        Named(d, OuManagement()).BlockGpoInheritance = true;
        Save(2, "heritage", "inheritance", LabLevel.Beginner, 25,
            T("Héritage bloqué et lien appliqué", "Blocked inheritance and enforced link"),
            T($"La direction ne voulait ni du fond d'écran de l'entreprise, ni du Panneau de configuration fermé : un collègue a **bloqué l'héritage** sur l'OU **{OuManagement()}**. L'assureur de Contoso vient de contrôler deux postes : la GPO **{security}** n'arrive pas partout.",
              $"Management wanted neither the company wallpaper nor the closed Control Panel: a colleague **blocked inheritance** on the **{OuManagement()}** OU. Contoso's insurer has just checked two workstations: the **{security}** GPO does not reach everyone."),
            T($"""
            1. Faites en sorte que **{security}** s'applique à tout le personnel, **{Hugo()}** compris, et que personne ne puisse s'y soustraire depuis une OU.
            2. Sur **SEA-CL1**, la journalisation des blocs de scripts PowerShell doit être activée, quoi qu'en dise la GPO **{devs}**.
            3. La direction garde son bureau : **{comfort}** ne doit pas s'appliquer à {Hugo()}.
            4. Ne modifiez pas les paramètres des GPO.
            """, $"""
            1. Make **{security}** apply to all staff, **{Hugo()}** included, so that nobody can opt out of it from an OU.
            2. On **SEA-CL1**, PowerShell script block logging must be enabled, whatever the **{devs}** GPO says.
            3. Management keeps its desktop: **{comfort}** must not apply to {Hugo()}.
            4. Do not change the settings of the GPOs.
            """),
            d,
            [
                Obj("o1", 3, T($"« {security} » s'applique à {Hugo()}", $"\"{security}\" applies to {Hugo()}"),
                    T("Une OU qui bloque l'héritage reçoit quand même les GPO dont le lien est appliqué (Enforced).", "An OU that blocks inheritance still receives the GPOs with an enforced link."),
                    Applies(security, Hugo(), "SEA-CL2")),
                Obj("o2", 2, T("La journalisation PowerShell est activée sur SEA-CL1", "PowerShell logging is enabled on SEA-CL1"),
                    T("D'habitude, l'OU l'emporte sur le domaine. Qu'est-ce qui renverse cette règle ?", "Usually the OU wins over the domain. What reverses this rule?"),
                    Setting("ScriptBlockLogging", GpoSetting.Enabled, "SEA-CL1", null)),
                Obj("o3", 0, T($"« {comfort} » ne s'applique pas à {Hugo()}", $"\"{comfort}\" does not apply to {Hugo()}"),
                    T("Le blocage de l'héritage a une raison d'être : ne le retirez pas sans rien mettre à la place.", "Blocking inheritance has a purpose here: do not remove it without a replacement."),
                    NotApplies(comfort, Hugo(), "SEA-CL2")),
                Obj("o4", 0, T($"« {comfort} » s'applique toujours à {Alice()}", $"\"{comfort}\" still applies to {Alice()}"),
                    T("Le reste du personnel garde le bureau standard.", "The rest of the staff keeps the standard desktop."), Applies(comfort, Alice(), "SEA-CL1"))
            ],
            Single("q1", T("Que fait « Bloquer l'héritage » sur une OU ?", "What does \"Block inheritance\" do on an OU?"),
                T("Regardez la raison du refus dans la stratégie résultante.", "Look at the reason of the denial in the resultant policy."),
                Choice("a", T("Les GPO liées plus haut ne s'appliquent plus, sauf celles dont le lien est appliqué", "GPOs linked higher up no longer apply, except those with an enforced link"), true),
                Choice("b", T("Les GPO liées à l'OU elle-même ne s'appliquent plus", "GPOs linked to the OU itself no longer apply")),
                Choice("c", T("Les OU filles ne reçoivent plus les GPO de l'OU", "Child OUs no longer receive the OU's GPOs")),
                Choice("d", T("Aucune GPO ne s'applique plus, sans exception", "No GPO applies any more, without exception"))),
            YesNo("q2", T("On peut bloquer l'héritage pour une seule GPO.", "Inheritance can be blocked for a single GPO."),
                T("La case est sur l'OU, pas sur le lien.", "The box is on the OU, not on the link."), yes: false),
            Single("q3", T("Un lien appliqué sur le domaine et un lien appliqué sur une OU règlent le même paramètre. Lequel l'emporte ?", "An enforced link on the domain and an enforced link on an OU set the same setting. Which one wins?"),
                T("Un lien appliqué ne peut pas être contredit plus bas.", "An enforced link cannot be overridden further down."),
                Choice("a", T("Celui du domaine", "The domain's"), true), Choice("b", T("Celui de l'OU", "The OU's")), Choice("c", T("Le plus récent", "The most recent one")), Choice("d", T("Aucun des deux", "Neither"))));
    }

    // ─── GPO3. Filtrage de sécurité ───
    {
        var d = Domain();
        var accounting = T("Restrictions comptables", "Accountant Restrictions");
        var support = T("Outils du support", "Help Desk Tools");
        var g = Gpo(d, accounting, T("# Restrictions comptables\n\nPas de menu Exécuter pour les comptables.", "# Accountant Restrictions\n\nNo Run menu for accountants."), ("NoRun", GpoSetting.Enabled));
        g.GpoAppliesTo = [GAccounting()];
        Gpo(d, support, T("# Outils du support\n\nRouvre l'éditeur du Registre et le Gestionnaire des tâches aux techniciens du support.", "# Help Desk Tools\n\nReopens the registry editor and Task Manager for help desk technicians."),
            ("NoRegistryTools", GpoSetting.Disabled), ("NoTaskManager", GpoSetting.Disabled));
        Gpo(d, T("Personnel", "Staff Policy"), T("# Personnel\n\nLes outils d'administration sont fermés à tout le personnel.", "# Staff Policy\n\nAdministration tools are closed to all staff."),
            ("NoRegistryTools", GpoSetting.Enabled), ("NoTaskManager", GpoSetting.Enabled));
        foreach (var name in new[] { support, accounting, T("Personnel", "Staff Policy") }) Named(d, OuStaff()).LinkedGPOs.Add(name);
        Save(3, "filtrage", "filtering", LabLevel.Intermediate, 30,
            T("À qui s'applique une GPO ?", "Whom does a GPO apply to?"),
            T($"Toutes les GPO du personnel sont liées à l'OU **{OuStaff()}** : c'est le **filtrage de sécurité** qui choisit les utilisateurs. Deux réclamations sont arrivées ce matin : les comptables ont toujours le menu Exécuter, et tout le personnel peut ouvrir l'éditeur du Registre.",
              $"All staff GPOs are linked to the **{OuStaff()}** OU: **security filtering** chooses the users. Two complaints came in this morning: accountants still have the Run menu, and all staff can open the registry editor."),
            T($"""
            1. Faites en sorte que **{accounting}** s'applique vraiment aux comptables : son filtrage nomme déjà le bon groupe.
            2. Réservez **{support}** au groupe **{GSupport()}**.
            3. Laissez toutes les GPO liées à l'OU {OuStaff()}, sans bloquer l'héritage.
            """, $"""
            1. Make **{accounting}** really apply to accountants: its filtering already names the right group.
            2. Keep **{support}** for the **{GSupport()}** group.
            3. Leave every GPO linked to the {OuStaff()} OU, without blocking inheritance.
            """),
            d,
            [
                Obj("o1", 3, T($"« {accounting} » s'applique à {Alice()}", $"\"{accounting}\" applies to {Alice()}"),
                    T("La stratégie résultante donne la raison du refus. Qui lit les GPO de l'utilisateur ?", "The resultant policy gives the reason of the denial. Who reads the user's GPOs?"),
                    Applies(accounting, Alice(), "SEA-CL1")),
                Obj("o2", 2, T($"« {support} » ne s'applique pas à {Alice()}", $"\"{support}\" does not apply to {Alice()}"),
                    T("Un filtrage vide veut dire « Authenticated Users » : tout le monde.", "Empty filtering means \"Authenticated Users\": everyone."), NotApplies(support, Alice(), "SEA-CL1")),
                Obj("o3", 0, T($"« {support} » s'applique toujours à {Nathan()}", $"\"{support}\" still applies to {Nathan()}"),
                    T("Le support garde ses outils.", "The help desk keeps its tools."), Applies(support, Nathan(), "SEA-CL2")),
                Obj("o4", 0, T($"« {accounting} » ne s'applique pas à {Hugo()}", $"\"{accounting}\" does not apply to {Hugo()}"),
                    T("Le filtrage reste limité aux comptables.", "The filtering stays limited to accountants."), NotApplies(accounting, Hugo(), "SEA-CL2")),
                Obj("o5", 0, T($"« {support} » reste liée à l'OU {OuStaff()}", $"\"{support}\" stays linked to the {OuStaff()} OU"),
                    T("Le filtrage choisit les utilisateurs, pas le lien.", "The filtering chooses the users, not the link."), new() { Type = LabCheckType.GpoLinked, Object = support, Container = OuStaff() })
            ],
            Several("q1", T("De quels droits un utilisateur a-t-il besoin pour qu'une GPO s'applique à lui ?", "Which permissions does a user need for a GPO to apply?"),
                T("Le filtrage de sécurité de la console les donne ensemble.", "The console's security filtering grants them together."),
                Choice("a", T("Lire", "Read"), true), Choice("b", T("Appliquer la stratégie de groupe", "Apply Group Policy"), true), Choice("c", T("Modifier les paramètres", "Edit settings")), Choice("d", T("Contrôle total", "Full control"))),
            YesNo("q2", T("Depuis 2016 (MS16-072), c'est le compte de l'ordinateur qui lit les GPO de l'utilisateur.", "Since 2016 (MS16-072), the computer account reads the user's GPOs."),
                T("C'est pourquoi une GPO filtrée sur un groupe d'utilisateurs peut ne plus s'appliquer.", "This is why a GPO filtered on a group of users may stop applying."), yes: true),
            Single("q3", T("Une GPO ne règle que la partie ordinateur. Que mettre dans son filtrage ?", "A GPO only sets the computer half. What goes in its filtering?"),
                T("Qui reçoit ces paramètres ?", "Who receives these settings?"),
                Choice("a", T("Un groupe d'ordinateurs", "A group of computers"), true), Choice("b", T("Le groupe des utilisateurs de ces ordinateurs", "The group of these computers' users")),
                Choice("c", T("L'OU des ordinateurs", "The computers' OU")), Choice("d", "Domain Users")));
    }

    // ─── GPO4. Traitement en boucle ───
    {
        var d = Domain();
        var kiosks = Ou(Named(d, OuDevices()), OuKiosks());
        builder.Computer(kiosks, "SEA-KIOSK1", "Tier 2", T("Borne en libre-service du hall d'accueil.", "Self-service kiosk in the lobby."));
        var kiosk = T("Borne du hall", "Lobby Kiosk");
        var desk = T("Bureau comptable", "Accounting Desktop");
        Gpo(d, kiosk, T("# Borne du hall\n\nFerme tout ce dont un visiteur n'a pas besoin.", "# Lobby Kiosk\n\nCloses everything a visitor does not need."),
            ("NoControlPanel", GpoSetting.Enabled), ("NoRun", GpoSetting.Enabled), ("NoTaskManager", GpoSetting.Enabled), ("Wallpaper", Wallpaper(T("accueil", "lobby"))), ("RemovableStorageDenied", GpoSetting.Enabled));
        Gpo(d, desk, T("# Bureau comptable\n\nLe bureau des comptables, sur leur poste.", "# Accounting Desktop\n\nThe accountants' desktop, on their workstation."),
            ("NoControlPanel", GpoSetting.Disabled), ("Wallpaper", Wallpaper("compta")));
        kiosks.LinkedGPOs.Add(kiosk);
        Named(d, OuAccounting()).LinkedGPOs.Add(desk);
        Save(4, "boucle", "loopback", LabLevel.Advanced, 35,
            T("La borne du hall", "The lobby kiosk"),
            T($"La borne **SEA-KIOSK1**, dans le hall, doit se comporter de la même façon pour quiconque y ouvre une session. La GPO **{kiosk}** ferme le Panneau de configuration, le menu Exécuter et le Gestionnaire des tâches ; elle est liée à l'OU **{OuKiosks()}**. Quand **{Alice()}** ouvre sa session sur la borne, c'est pourtant le bureau des comptables qui s'affiche.",
              $"The **SEA-KIOSK1** kiosk, in the lobby, must behave the same way for whoever signs in on it. The **{kiosk}** GPO closes the Control Panel, the Run menu and Task Manager; it is linked to the **{OuKiosks()}** OU. Yet when **{Alice()}** signs in on the kiosk, the accountant desktop appears."),
            T($"""
            1. Faites en sorte que les paramètres utilisateur de **{kiosk}** s'appliquent à toute personne qui ouvre une session sur la borne.
            2. Sur la borne, la GPO **{desk}** ne doit plus s'appliquer du tout.
            3. Sur son poste **SEA-CL1**, {Alice()} garde son bureau habituel, sans les restrictions de la borne.
            4. Laissez les GPO liées où elles sont.
            """, $"""
            1. Make the user settings of **{kiosk}** apply to anyone who signs in on the kiosk.
            2. On the kiosk, the **{desk}** GPO must no longer apply at all.
            3. On the **SEA-CL1** workstation, {Alice()} keeps the usual desktop, without the kiosk's restrictions.
            4. Leave the GPOs linked where they are.
            """),
            d,
            [
                Obj("o1", 2, T("Le traitement en boucle est activé sur SEA-KIOSK1, en mode Remplacer", "Loopback processing is enabled on SEA-KIOSK1, in Replace mode"),
                    T("Ce paramètre est dans la configuration ordinateur. Des deux modes, un seul ignore les GPO de l'utilisateur.", "This setting is in the computer configuration. Of the two modes, only one ignores the user's GPOs."),
                    Setting(GpoSettings.LoopbackId, GpoSetting.Replace, "SEA-KIOSK1", null)),
                Obj("o2", 2, T($"Sur la borne, {Alice()} n'a pas de Panneau de configuration", $"On the kiosk, {Alice()} has no Control Panel"),
                    T("Les paramètres utilisateur d'une GPO liée à l'OU d'un ordinateur ne servent à rien sans traitement en boucle.", "The user settings of a GPO linked to a computer's OU do nothing without loopback processing."),
                    Setting("NoControlPanel", GpoSetting.Enabled, Alice(), "SEA-KIOSK1")),
                Obj("o3", 1, T($"Sur la borne, « {desk} » ne s'applique pas", $"On the kiosk, \"{desk}\" does not apply"),
                    T("Le mode Fusionner garderait cette GPO.", "Merge mode would keep this GPO."), NotApplies(desk, Alice(), "SEA-KIOSK1")),
                Obj("o4", 0, T($"Sur SEA-CL1, « {desk} » s'applique toujours à {Alice()}", $"On SEA-CL1, \"{desk}\" still applies to {Alice()}"),
                    T("Ne déliez pas la GPO de la comptabilité.", "Do not unlink the accounting GPO."), Applies(desk, Alice(), "SEA-CL1")),
                Obj("o5", 0, T($"Sur SEA-CL1, « {kiosk} » ne s'applique pas à {Alice()}", $"On SEA-CL1, \"{kiosk}\" does not apply to {Alice()}"),
                    T("Les restrictions suivent la borne, pas la personne.", "The restrictions follow the kiosk, not the person."), NotApplies(kiosk, Alice(), "SEA-CL1"))
            ],
            Single("q1", T("Sans traitement en boucle, d'où viennent les paramètres utilisateur ?", "Without loopback processing, where do user settings come from?"),
                T("Regardez les deux listes de la stratégie résultante.", "Look at the two lists of the resultant policy."),
                Choice("a", T("Des GPO liées au-dessus du compte de l'utilisateur", "From the GPOs linked above the user account"), true), Choice("b", T("Des GPO liées au-dessus de l'ordinateur", "From the GPOs linked above the computer")),
                Choice("c", T("Des deux, à parts égales", "From both, equally")), Choice("d", T("De la stratégie locale seulement", "From the local policy only"))),
            Single("q2", T("En mode Fusionner, un même paramètre est réglé des deux côtés. Qui l'emporte ?", "In Merge mode, the same setting is set on both sides. Which one wins?"),
                T("Les GPO de l'ordinateur sont traitées après celles de l'utilisateur.", "The computer's GPOs are processed after the user's."),
                Choice("a", T("Les GPO de l'ordinateur", "The computer's GPOs"), true), Choice("b", T("Les GPO de l'utilisateur", "The user's GPOs")), Choice("c", T("La plus récente", "The most recent one"))),
            YesNo("q3", T("Le traitement en boucle est un paramètre de la configuration utilisateur.", "Loopback processing is a user configuration setting."),
                T("C'est l'ordinateur qui décide.", "The computer decides."), yes: false));
    }
}
