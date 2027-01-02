using System.Text.Json;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;
using SMADX.Studio;
using SMADX.Studio.ViewModels;

namespace SMADX.Tests;

/// <summary>
/// Exercices sur un vrai domaine AD : la fusion de plusieurs exercices dans un seul domaine, le script de mise en place,
/// la correction Pester et le blueprint HV-LAB que Studio en tire, et ce que la notice dit ne pas pouvoir reproduire.
/// Les scripts eux-mêmes ont été passés au parseur de Windows PowerShell 5.1 et de PowerShell 7 pour les 26 exercices.
/// </summary>
[Collection(StudioTextCollection.Name)]
public class RealAdTests
{
    private static readonly DateTime Now = new(2026, 12, 16);
    private static readonly IReadOnlyList<LabDefinition> BuiltIn = new LabService().BuiltInLabs();

    private static LabDefinition Lab(string id) => BuiltIn.Single(l => l.Id == id);

    private static RealAdScenario Scenario(params string[] ids) => RealAdScenario.Build(ids.Select(Lab).ToList(), Now, french: true);

    [Fact]
    public void Every_built_in_lab_gives_a_script_a_test_per_objective_and_a_blueprint()
    {
        foreach (var lab in BuiltIn)
        {
            var scenario = RealAdScenario.Build([lab], Now, lab.Language?.StartsWith("en") != true);
            var setup = RealAdSetupScript.Generate(scenario);
            foreach (var o in scenario.Objects.Where(o => o.IsNew && o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer))
                Assert.Contains(RealAdSetupScript.Q(o.Name), setup);
            var tests = RealAdPester.Tests(scenario);
            Assert.Equal(lab.Objectives.Count, tests.Split('\n').Count(l => l.TrimStart().StartsWith("It '")));
            using var blueprint = JsonDocument.Parse(RealAdPackage.Blueprint(scenario));
            Assert.Equal(lab.Start.Domain.Name, blueprint.RootElement.GetProperty("domain").GetProperty("name").GetString());
            // HV-LAB nomme le labo, le groupe des VM et le NAT d'après le nom du blueprint : celui du domaine
            Assert.Equal(lab.Start.Domain.Name, blueprint.RootElement.GetProperty("name").GetString());
            Assert.Equal(scenario.BasePattern, blueprint.RootElement.GetProperty("vms")[0].GetProperty("base").GetString());
            Assert.Matches(@"^WindowsServer20(19|22|25)\*$", scenario.BasePattern);
        }
    }

    [Fact]
    public void Merging_the_attack_path_labs_creates_each_name_once_and_says_so_in_one_line()
    {
        var ids = BuiltIn.Where(l => l.Id.StartsWith("chemin-")).Select(l => l.Id).ToArray();
        var scenario = Scenario(ids);

        var principals = scenario.Objects.Where(o => o.IsNew && o.Type is ADObjectType.User or ADObjectType.Group or ADObjectType.Computer or ADObjectType.GMSA);
        Assert.All(principals.GroupBy(o => o.Name, StringComparer.OrdinalIgnoreCase), g => Assert.Single(g));
        // Les comptes propres aux exercices sont tous là
        foreach (var name in new[] { "svc-erp", "scan-copieur", "svc-sync", "stagiaire-compta", "adm-sauvegarde" })
            Assert.Contains(scenario.Objects, o => o.Name == name);
        // Les homonymes sont des employés de remplissage : une seule ligne, pas un avertissement par compte
        Assert.Single(scenario.Warnings);
        Assert.Contains("sans rôle", scenario.Warnings[0]);
    }

    [Fact]
    public void Two_names_that_differ_only_by_case_in_one_lab_become_one_group_as_in_SMAD_X()
    {
        // Un fichier d'avant la 0.27 pouvait avoir ces deux groupes ; SMAD-X ne laisse plus en créer
        var lab = Lab("03-delegation-support");
        LabDomainBuilder.Add(RealAdScenario.Flatten(lab.Start.Domain).First(o => o.Name == "Users"), new ADObject("GG-HelpDesk", ADObjectType.Group));
        var scenario = RealAdScenario.Build([lab], Now, french: true);

        Assert.Contains(scenario.Warnings, w => w.Contains("ne diffèrent que par la casse"));
        Assert.Single(scenario.Objects, o => o.IsNew && o.Type == ADObjectType.Group && o.Name.Equals("GG-Helpdesk", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_notice_lists_what_a_real_domain_cannot_reproduce()
    {
        var hygiene = Scenario("05-hygiene-comptes").Labs.Single();
        Assert.Contains(hygiene.Gaps, g => g.Contains("KRB-05") && g.Contains("krbtgt"));
        Assert.Contains(hygiene.Gaps, g => g.Contains("déjà atteint"));

        var rbcd = Scenario("chemin-15-rbcd").Labs.Single();
        Assert.Contains(rbcd.Gaps, g => g.Contains("sessions"));

        Assert.Empty(Scenario("chemin-13-dcsync").Labs.Single().Gaps);
    }

    /// <summary>
    /// Ce que la correction sur vrai AD laisse de côté : les tiers, le score, les dates, et un chemin qui passe par une
    /// session. Toute autre ligne ici serait un objectif que la traduction en Pester a perdu.
    /// </summary>
    [Fact]
    public void Only_tiers_score_dates_and_sessions_are_left_out_of_the_real_grading()
    {
        var partial = BuiltIn.Select(l => RealAdPester.Coverage(RealAdScenario.Build([l], Now, l.Language?.StartsWith("en") != true))[0])
            .Where(c => c.Skipped.Count > 0).OrderBy(c => c.Lab.Lab.Id, StringComparer.Ordinal).Select(c => $"{c.Lab.Lab.Id} {c.CheckedPoints}/{c.Points}");
        Assert.Equal(["01-premier-audit 10/12", "02-kerberoasting 7/9", "03-delegation-support 6/8", "04-cloisonnement 2/8", "05-hygiene-comptes 4/9",
            "chemin-15-rbcd 0/8", "chemin-16-laps-gmsa 8/10", "path-15-rbcd 0/8", "path-16-laps-gmsa 8/10"], partial);
    }

    [Fact]
    public void The_notice_and_the_picker_say_what_is_not_graded()
    {
        var notice = RealAdPackage.Notice(Scenario("chemin-15-rbcd", "gpo-01-ordre", "02-kerberoasting"), null);
        Assert.Contains("8 pts, **sans note**", notice);
        Assert.Contains("9 pts, dont 7 vérifiés ici", notice);
        Assert.Contains("- Non vérifié ici : ", notice);
        Assert.Contains("### gpo-01-ordre", notice);

        var culture = StudioText.Instance.Culture;
        try
        {
            StudioText.Instance.Culture = "fr-FR";
            // L'exercice ouvert est coché d'office, sauf s'il n'a rien à noter
            var picker = new RealAdPickerViewModel(Lab("chemin-15-rbcd"), BuiltIn);
            var rbcd = picker.Labs[0];
            Assert.False(rbcd.CanSelect);
            Assert.False(rbcd.IsSelected);
            Assert.Equal("sans note", rbcd.Points);
            Assert.NotNull(rbcd.Why);
            Assert.False(picker.HasSelection);

            picker.Labs.Single(l => l.Lab.Id == "gpo-01-ordre").IsSelected = true;
            Assert.DoesNotContain("dont", picker.Summary);
            Assert.Null(picker.Labs.Single(l => l.Lab.Id == "gpo-01-ordre").Why);
            picker.Labs.Single(l => l.Lab.Id == "02-kerberoasting").IsSelected = true;
            Assert.Equal("7 / 9 pts", picker.Labs.Single(l => l.Lab.Id == "02-kerberoasting").Points);
            Assert.Contains("14 points, dont 12 vérifiés", picker.Summary);
            Assert.True(new RealAdPickerViewModel(Lab("gpo-01-ordre"), BuiltIn).HasSelection);
        }
        finally { StudioText.Instance.Culture = culture; }
    }

    [Fact]
    public void The_start_changes_of_a_new_domain_become_script_steps()
    {
        var scenario = Scenario("chemin-13-dcsync");
        var setup = RealAdSetupScript.Generate(scenario);

        // DCSync : les deux droits de réplication sur la racine du domaine
        Assert.Contains("'svc-sync' 'ExtendedRight' 'DS-Replication-Get-Changes-All' 'None'", setup);
        // Le domaine de départ des exercices : 12 caractères, verrouillage, aucun ordinateur joint par un utilisateur
        Assert.Contains("-MinPasswordLength 12", setup);
        Assert.Contains("'ms-DS-MachineAccountQuota' = 0", setup);
        // Schema Admins et Enterprise Admins vides, comme au départ de l'exercice
        Assert.Contains("Remove-SmadxMember 'Schema Admins' 'Administrator'", setup);
        // Les droits que Windows pose déjà sur toute GPO ne sont pas ajoutés
        Assert.DoesNotContain("'Domain Admins' 'WriteDacl'", setup);
        // Confirmation et -WhatIf
        Assert.Contains("SupportsShouldProcess", setup);
        Assert.Contains("[string]$Domaine", setup);
    }

    /// <summary>Filtrage, paramètres, ordre des liens et héritage bloqué se refont sur le vrai domaine, et la stratégie résultante y est la même.</summary>
    [Fact]
    public void Group_policy_details_are_rebuilt()
    {
        var lab = Lab("gpo-01-ordre");
        var domain = lab.Start.Domain;
        ADObject Named(string name) => RealAdScenario.Flatten(domain).First(o => o.Name == name);
        var policies = Named("Policies");
        LabDomainBuilder.Add(policies, new ADObject("G-Neuve", ADObjectType.Policy)
        {
            GpoAppliesTo = ["Domain Users"], GpoReadableBy = ["Domain Computers"],
            GpoSettings = new() { ["NoMulticastNames"] = GpoSetting.Enabled, ["ScreenSaverTimeout"] = "600" }
        });
        domain.LinkedGPOs.Insert(0, "G-Neuve");
        Named("Domain Controllers").BlockGpoInheritance = true;
        LabDomainBuilder.Add(policies, new ADObject("G-Coupee", ADObjectType.Policy) { GpoStatus = GpoStatus.UserSettingsDisabled });
        domain.LinkedGPOs.Add("G-Coupee");
        domain.SetLinkDisabled("G-Coupee", true);

        var scenario = RealAdScenario.Build([lab], Now, french: true);
        var setup = RealAdSetupScript.Generate(scenario);

        Assert.Contains(@"Set-GPRegistryValue -Name 'G-Neuve' -Key 'HKLM\Software\Policies\Microsoft\Windows NT\DNSClient' -ValueName 'EnableMulticast' -Type DWord -Value 0", setup);
        Assert.Contains("-ValueName 'ScreenSaveTimeOut' -Type String -Value '600'", setup);
        Assert.Contains("Set-SmadxGpoPermission 'G-Neuve' 'Domain Users' 'GpoApply'", setup);
        Assert.Contains("Set-SmadxGpoPermission 'G-Neuve' 'Domain Computers' 'GpoRead'", setup);
        Assert.Contains("Set-SmadxGpoPermission 'G-Neuve' 'Authenticated Users' 'None'", setup);
        Assert.Contains("Set-GPLink -Name 'G-Neuve' -Target (Get-SmadxDn '' 'contoso.local' 'Domain' -Builtin) -Order 1", setup);
        Assert.Contains("-IsBlocked Yes", setup);
        Assert.Contains("(Get-GPO -Name 'G-Coupee').GpoStatus = 'UserSettingsDisabled'", setup);
        Assert.Contains("Set-GPLink -Name 'G-Coupee' -Target (Get-SmadxDn '' 'contoso.local' 'Domain' -Builtin) -LinkEnabled No", setup);
        var real = RealAdScenario.Flatten(scenario.Labs.Single().RealLike).ToList();
        Assert.True(real.First(o => o.Type == ADObjectType.Domain).IsLinkDisabled("G-Coupee"));
        Assert.Equal(GpoStatus.UserSettingsDisabled, real.First(o => o.Name == "G-Coupee").GpoStatus);
    }

    [Theory]
    [InlineData("ResetPassword", RightCategory.PasswordReset, ADObjectType.OrganizationalUnit, "ExtendedRight", "User-Force-Change-Password", "Descendents", "user")]
    [InlineData("UnlockAccount", RightCategory.AccountUnlock, ADObjectType.Container, "WriteProperty", "lockoutTime", "Descendents", "user")]
    [InlineData("WriteAttribute", RightCategory.AttributeWrite, ADObjectType.OrganizationalUnit, "WriteProperty", "description", "Descendents", null)]
    [InlineData("CreateChild:computer", RightCategory.ComputerManagement, ADObjectType.Container, "CreateChild, DeleteChild", "computer", "All", null)]
    [InlineData("GenericAll", RightCategory.FullControl, ADObjectType.Domain, "GenericAll", null, "All", null)]
    [InlineData("WriteProperty:msDS-AllowedToActOnBehalfOfOtherIdentity", RightCategory.WriteAllowedToAct, ADObjectType.Computer, "WriteProperty", "msDS-AllowedToActOnBehalfOfOtherIdentity", "None", null)]
    [InlineData("ReadProperty:msLAPS-Password", RightCategory.ReadLapsPassword, ADObjectType.OrganizationalUnit, "ReadProperty, ExtendedRight", "msLAPS-Password", "Descendents", "computer")]
    [InlineData("WriteDacl", RightCategory.WriteDacl, ADObjectType.Policy, "WriteDacl", null, "None", null)]
    public void A_delegation_becomes_the_ace_the_import_reads_back(string right, RightCategory category, ADObjectType holder,
                                                                 string rights, string? objectType, string inheritance, string? inheritedType)
    {
        var ace = RealAdSetupScript.Ace(new ADDelegation { TrusteeName = "G", Right = right, RightCategory = category }, holder);

        Assert.Equal(new RealAdAce(rights, objectType, inheritance, inheritedType), ace);
    }

    [Fact]
    public void Every_delegation_of_the_built_in_labs_has_an_ace()
    {
        var missing = BuiltIn.SelectMany(l => RealAdScenario.Flatten(l.Start.Domain).SelectMany(o => o.Delegations.Where(d => !d.IsInherited).Select(d => (o, d))))
            .Where(x => x.d.Effective != RightCategory.ReadGmsaPassword && RealAdSetupScript.Ace(x.d, x.o.Type) is null)
            .Select(x => $"{x.o.Name}: {x.d.Right}")
            .Distinct()
            .ToList();

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("MSSQLSvc/srv-sql01.atelier-boreal.local:1433", "MSSQLSvc/srv-sql01.{FQDN}:1433")]
    [InlineData("cifs/DC01.atelier-boreal.local", "cifs/{DC}.{FQDN}")]
    [InlineData("cifs/DC01", "cifs/{DC}")]
    [InlineData("ldap/DC01.atelier-boreal.local/atelier-boreal.local", "ldap/{DC}.{FQDN}/{FQDN}")]
    [InlineData("HOST/PC-001", "HOST/PC-001")]
    public void An_spn_loses_the_names_of_the_lab_domain(string spn, string expected) =>
        Assert.Equal(expected, RealAdScenario.Tokenize(spn, "atelier-boreal.local"));

    [Fact]
    public void A_description_keeps_the_first_line_without_markdown() =>
        Assert.Equal("📋 GPO-Baseline-DC", RealAdScenario.ShortDescription("# 📋 GPO-Baseline-DC\n\n> 🔒 GPO de **sécurité**\n| a | b |"));

    [Fact]
    public void A_powershell_string_doubles_straight_and_curly_apostrophes() =>
        Assert.Equal("'l''équipe d’’accueil'", RealAdSetupScript.Q("l'équipe d’accueil"));

    /// <summary>Essai sur un vrai contrôleur du 2027-01-02 : le compte Invité était jugé sur le quota d'ordinateurs, et inversement.</summary>
    [Fact]
    public void The_guest_account_and_the_computer_quota_are_each_graded_on_their_own_attribute()
    {
        var hygiene = RealAdPester.Tests(Scenario("05-hygiene-comptes"));
        Assert.Contains("if ((Test-SmadxEnabled (Get-SmadxCurrentDn 'Guest' 'User' 'CN=Guest,CN=Users'))) { $remaining += 'ACC-01 : Guest' }", hygiene);
        Assert.DoesNotContain("'ms-DS-MachineAccountQuota' -gt 0", hygiene);

        var lab = new LabDefinition
        {
            Id = "quota", Title = LocalizedText.Of("Quota", "Quota"), ReferenceDate = Now,
            Start = new ADRootDocument { Domain = new ADDataService().CreateFreshDomainStructure("corp.local", enableTiering: false) },
            Objectives = [new() { Id = "o1", Title = LocalizedText.Of("Quota", "Quota"), Points = 1, Check = new() { Type = LabCheckType.RuleClear, RuleId = "ACC-03" } }]
        };
        Assert.Contains("'ms-DS-MachineAccountQuota' -gt 0) { $remaining += 'ACC-03", RealAdPester.Tests(RealAdScenario.Build([lab], Now, french: true)));
    }

    /// <summary>Lire le mot de passe d'un gMSA se donne par msDS-GroupMSAMembership : aucune ACE de l'objet ne le montre.</summary>
    [Fact]
    public void A_guard_on_who_reads_a_gmsa_password_looks_at_the_gmsa_readers()
    {
        var tests = RealAdPester.Tests(Scenario("chemin-16-laps-gmsa"));
        Assert.Contains("(Test-SmadxGmsaReader (Get-SmadxCurrentDn 'gmsa-portail' 'GMSA' 'CN=gmsa-portail,OU=Comptes de service') 'SRV-PORTAIL') | Should -BeTrue", tests);
        Assert.DoesNotContain("@('ReadGmsaPassword')", tests);
    }

    [Fact]
    public void The_pester_grading_walks_the_attack_graph_and_cancels_objectives_of_a_broken_guard()
    {
        var tests = RealAdPester.Tests(Scenario("chemin-13-dcsync"));

        Assert.Contains("Find-SmadxOpenPath", tests);
        Assert.Contains("'svc-sync' @('Replication', 'AllExtendedRights')", tests);
        Assert.Contains("'guard', 'cancels:o1,o2'", tests);
        // Un examen réunit les exercices : un bloc Describe par exercice
        var exam = RealAdPester.Tests(Scenario("chemin-13-dcsync", "chemin-01-kerberoasting"));
        Assert.Equal(2, exam.Split('\n').Count(l => l.StartsWith("Describe ")));
    }

    [Fact]
    public void The_grading_names_any_domain_user_in_the_language_of_the_lab_whatever_the_SMAD_X_language()
    {
        var localization = LocalizationService.Instance;
        var previous = localization.CurrentCulture.Name;
        try
        {
            // Studio ne règle pas la langue de SMAD-X : un labo français écrit depuis sa fenêtre la trouvait en anglais
            localization.SetLanguage("en-US");
            var tests = RealAdPester.Tests(Scenario("chemin-13-dcsync"));
            Assert.Contains("'any-domain-user' = 'N''importe quel utilisateur du domaine'", tests);
            Assert.DoesNotContain("Any domain user", tests);
        }
        finally { localization.SetLanguage(previous); }
    }

    [Theory]
    [InlineData(true, "InstallerPester", "Corriger.ps1")]
    [InlineData(false, "InstallPester", "Grade.ps1")]
    public void Without_Pester_5_the_grading_script_says_what_to_do_and_installs_it_on_request(bool french, string install, string runner)
    {
        var script = RealAdPester.Runner(RealAdScenario.Build([Lab("chemin-13-dcsync")], Now, french));

        // Windows n'a que Pester 3.4 : un message et un code de sortie, pas une exception
        Assert.DoesNotContain("throw", script);
        Assert.Contains($"[switch]${install}", script);
        Assert.Contains($".\\{runner} -{install}", script);
        Assert.Contains("exit 1", script);
        Assert.Contains("Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force", script);
        Assert.Contains("Install-Module Pester -MinimumVersion 5.0.0 -Force -SkipPublisherCheck", script);
        Assert.Contains("Save-Module Pester", script);
    }

    [Fact]
    public void An_enforced_gpo_link_is_enforced_by_the_script_and_in_the_domain_handed_out()
    {
        var lab = new LabService().BuiltInLabs().Single(l => l.Id == "chemin-13-dcsync");
        lab.Start.Domain.SetEnforced("Default Domain Policy", true);
        var scenario = RealAdScenario.Build([lab], Now, french: true);

        // Le lien existe déjà dans un domaine neuf : seul son état change
        var setup = RealAdSetupScript.Generate(scenario);
        Assert.Contains("Import-Module GroupPolicy", setup);
        Assert.Contains("Set-GPLink -Name 'Default Domain Policy' -Target", setup);
        Assert.Contains("-Enforced Yes", setup);
        Assert.DoesNotContain("New-GPLink -Name 'Default Domain Policy'", setup);
        Assert.Equal(["Default Domain Policy"], RealAdDomain.Build(scenario).Domain.Enforced());
    }

    [Fact]
    public void The_domain_handed_out_is_what_the_setup_script_leaves_without_tiers()
    {
        // Tous les exercices fournis : mêmes constats d'audit et mêmes chemins d'attaque que le départ ramené au vrai AD,
        // une fois retirés les tiers, une notion de SMAD-X qu'un export du vrai domaine n'a pas non plus
        foreach (var lab in BuiltIn)
        {
            var scenario = RealAdScenario.Build([lab], Now, lab.Language?.StartsWith("en") != true);
            var real = scenario.Labs[0].RealLike;
            foreach (var o in RealAdScenario.Flatten(real)) o.Tier = null;
            real.TierModel = null;
            real.TierModelVersion = null;
            var built = RealAdDomain.Build(scenario).Domain;

            static string[] Findings(ADObject d) => new SMADX.Services.Audit.ADSecurityAuditService().Run(d, Now).Findings
                .Select(f => $"{f.Rule.Id}:{f.Object?.Name}").Distinct().Order(StringComparer.Ordinal).ToArray();
            static string[] Paths(ADObject d) => new SMADX.Services.AttackPaths.AttackPathService(d, Now).PathsToDomainControl()
                .Select(p => p.Start.Id == SMADX.Services.AttackPaths.AttackPathService.AnyUserId ? "*" : p.Start.Label).Distinct().Order(StringComparer.Ordinal).ToArray();
            Assert.True(Findings(real).SequenceEqual(Findings(built)), $"{lab.Id} : constats différents");
            Assert.True(Paths(real).SequenceEqual(Paths(built)), $"{lab.Id} : chemins d'attaque différents");
            Assert.Null(built.TierModel);
        }
    }

    [Fact]
    public async Task The_domain_handed_out_opens_in_SMAD_X_with_every_lab_merged()
    {
        var scenario = Scenario("chemin-01-kerberoasting", "chemin-13-dcsync");
        var path = Path.Combine(Path.GetTempPath(), "smadx-realad-" + Guid.NewGuid().ToString("N") + ".smad-x.json");
        try
        {
            RealAdDomain.Save(scenario, path);
            var loaded = await new ADDataService().LoadDocumentAsync(path);

            Assert.Equal(DocumentLoadStatus.Loaded, loaded.Status);
            var names = RealAdScenario.Flatten(loaded.Document!.Domain).Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Contains("svc-erp", names);
            Assert.Contains("svc-sync", names);
            Assert.Equal("atelier-boreal.local", loaded.Document.Domain.Name);
            // Les SPN de l'exercice sont réécrits pour le domaine réuni
            var spns = RealAdScenario.Flatten(loaded.Document.Domain).SelectMany(o => o.ServicePrincipalNames).ToList();
            Assert.NotEmpty(spns);
            Assert.DoesNotContain(spns, s => s.Contains('{'));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_worksheet_gives_the_tasks_without_hints_nor_the_simulator_s_tools()
    {
        foreach (var lab in BuiltIn)
        {
            var french = lab.Language?.StartsWith("en") != true;
            var culture = french ? "fr-FR" : "en-US";
            var markdown = RealAdWorksheet.Markdown(RealAdScenario.Build([lab], Now, french), "0.0.0");

            foreach (var objective in lab.Objectives)
            {
                Assert.Contains(objective.Title.Resolve(culture)!.Replace("|", "\\|"), markdown);
                if (objective.Hint.Resolve(culture) is { Length: > 12 } hint) Assert.DoesNotContain(hint, markdown);
            }
            Assert.DoesNotContain("### Vos outils", markdown);
            Assert.DoesNotContain("### Your tools", markdown);
            Assert.DoesNotContain("### Où agir", markdown);
            Assert.Contains(LabService.SubjectFileName(lab.Id, culture), markdown);
        }
    }

    [Fact]
    public void The_worksheet_keeps_a_statement_title_that_differs_as_its_tagline()
    {
        var (subtitle, text) = RealAdWorksheet.Statement(Lab("05-hygiene-comptes"), "fr-FR");
        Assert.Equal("Ménage de printemps", subtitle);
        Assert.DoesNotContain("# Ménage de printemps", text);

        var (none, kerberoast) = RealAdWorksheet.Statement(Lab("chemin-01-kerberoasting"), "fr-FR");
        Assert.Null(none);
        Assert.StartsWith("### Contexte", kerberoast);
    }

    [Fact]
    public void A_second_scenario_prepared_in_the_same_minute_gets_its_own_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "smadx-realad-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.Equal(folder, RealAdPackage.FreeFolder(folder));
            Directory.CreateDirectory(folder);
            Assert.Equal(folder + "-2", RealAdPackage.FreeFolder(folder));
            Directory.CreateDirectory(folder + "-2");
            Assert.Equal(folder + "-3", RealAdPackage.FreeFolder(folder));
        }
        finally
        {
            foreach (var d in new[] { folder, folder + "-2" }) if (Directory.Exists(d)) Directory.Delete(d);
        }
    }

    [Fact]
    public void The_package_writes_utf8_scripts_with_a_bom_for_Windows_PowerShell()
    {
        var folder = Path.Combine(Path.GetTempPath(), "smadx-realad-" + Guid.NewGuid().ToString("N"));
        try
        {
            var files = RealAdPackage.Write(Scenario("chemin-13-dcsync"), folder);
            // Cinq fichiers pour l'enseignant ; la fiche, le domaine et le sujet dans le dossier à distribuer
            Assert.Equal(8, files.Count);
            var handOut = Path.Combine(folder, "a-distribuer");
            Assert.Equal(["Fiche-de-travail.pdf", "cabinet-delorme.local.smad-x.json", "chemin-13-dcsync.sujet.smadx-lab.json"],
                Directory.GetFiles(handOut).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray());
            Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(Path.Combine(handOut, "Fiche-de-travail.pdf"))[..4]);
            Assert.DoesNotContain(Directory.GetFiles(handOut), f => f.EndsWith(".ps1") || f.EndsWith(".md"));
            foreach (var script in files.Where(f => f.EndsWith(".ps1")))
                Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(script)[..3]);
            // La notice dit quelle base Windows choisir dans HV-LAB, dont la liste ne donne que les noms complets
            var notice = File.ReadAllText(files.Single(f => f.EndsWith("LISEZMOI.md")));
            Assert.Contains("## Windows à utiliser", notice);
            Assert.Contains("**Windows Server 2022**", notice);
            Assert.Contains("`WindowsServer2022*`", notice);
            Assert.Contains("WindowsServer2022Standard(DesktopExperience)*", notice);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }
}
