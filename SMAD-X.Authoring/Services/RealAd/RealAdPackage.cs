using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SMADX.Models;

namespace SMADX.Services.RealAd
{
    /// <summary>
    /// Le dossier de l'enseignant pour un scénario sur vrai AD : le script de mise en place, la correction Pester et son
    /// script de note, un blueprint HV-LAB pour la machine virtuelle, et une notice. Les apprenants reçoivent le domaine
    /// abîmé (la machine virtuelle) et le sous-dossier à distribuer : la fiche de travail, le domaine en fichier SMAD-X et
    /// le sujet de chaque exercice ; jamais les scripts.
    /// </summary>
    public static class RealAdPackage
    {
        public static string SetupFileName(bool french) => french ? "Mise-en-place.ps1" : "Setup.ps1";
        public const string BlueprintFileName = "blueprint-hvlab.json";
        public static string NoticeFileName(bool french) => french ? "LISEZMOI.md" : "README.md";
        /// <summary>Le sous-dossier des apprenants : fiche de travail, domaine SMAD-X et sujets.</summary>
        public static string HandOutFolderName(bool french) => french ? "a-distribuer" : "hand-out";
        /// <summary>L'adresse du contrôleur de domaine sur le NAT du blueprint.</summary>
        public const string DcAddress = "192.168.60.10";

        /// <summary>
        /// Un dossier qui n'existe pas encore : <paramref name="path"/>, sinon « -2 », « -3 »… Deux scénarios préparés dans
        /// la même minute, ou le même exercice préparé deux fois, ne s'écrasent pas.
        /// </summary>
        public static string FreeFolder(string path)
        {
            var free = path;
            for (var i = 2; Directory.Exists(free) || File.Exists(free); i++) free = $"{path}-{i}";
            return free;
        }

        /// <summary>Écrit les fichiers dans le dossier et rend leurs chemins. Les scripts sont en UTF-8 avec BOM : Windows PowerShell 5.1 lit alors bien les accents.</summary>
        public static IReadOnlyList<string> Write(RealAdScenario scenario, string folder, string? version = null)
        {
            Directory.CreateDirectory(folder);
            var bom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            var plain = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var files = new List<(string Name, string Content, Encoding Encoding)>
            {
                (SetupFileName(scenario.French), RealAdSetupScript.Generate(scenario, version), bom),
                (RealAdPester.TestsFileName(scenario.French), RealAdPester.Tests(scenario, version), bom),
                (RealAdPester.RunnerFileName(scenario.French), RealAdPester.Runner(scenario), bom),
                (BlueprintFileName, Blueprint(scenario), plain),
                (NoticeFileName(scenario.French), Notice(scenario, version), plain)
            };
            var paths = new List<string>();
            foreach (var (name, content, encoding) in files)
            {
                var path = Path.Combine(folder, name);
                File.WriteAllText(path, content.Replace("\r\n", "\n").Replace("\n", "\r\n"), encoding);
                paths.Add(path);
            }

            // Pour les apprenants : la fiche de travail, le domaine tel que le script le laisse et le sujet de chaque exercice
            var handOut = Path.Combine(folder, HandOutFolderName(scenario.French));
            Directory.CreateDirectory(handOut);
            var worksheet = Path.Combine(handOut, RealAdWorksheet.FileName(scenario.French));
            RealAdWorksheet.Save(scenario, worksheet, version);
            paths.Add(worksheet);
            var domain = Path.Combine(handOut, RealAdDomain.FileName(scenario));
            RealAdDomain.Save(scenario, domain);
            paths.Add(domain);
            var labs = new Labs.LabService();
            foreach (var lab in scenario.Labs)
            {
                var subject = Path.Combine(handOut, RealAdWorksheet.SubjectFileName(scenario, lab.Original));
                labs.SaveSubject(lab.Original, subject);
                paths.Add(subject);
            }
            return paths;
        }

        /// <summary>
        /// Le blueprint HV-LAB : un switch avec NAT, le contrôleur de domaine DC01 promu sous le nom du domaine de
        /// l'exercice, sur l'image de la version de Windows Server des exercices. Sans mot de passe : HV-LAB le demande au
        /// déploiement. Les ordinateurs des exercices restent de simples comptes dans l'AD.
        /// </summary>
        public static string Blueprint(RealAdScenario scenario)
        {
            // Le labo porte le nom du domaine : HV-LAB en nomme aussi le groupe des VM, le NAT et le fichier enregistré
            var name = scenario.DomainName;
            var tags = new JsonArray { "smad-x" };
            foreach (var lab in scenario.Labs) tags.Add(lab.Lab.Id);
            var blueprint = new JsonObject
            {
                ["name"] = name,
                ["switch"] = "SMADX-NAT",
                ["nat"] = new JsonObject { ["gateway"] = "192.168.60.1", ["prefixLength"] = 24 },
                ["language"] = scenario.French ? "fr-FR" : "en-US",
                ["timeZone"] = "Romance Standard Time",
                ["domain"] = new JsonObject { ["name"] = scenario.DomainName },
                ["vms"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["name"] = RealAdScenario.LabDcName,
                        ["base"] = scenario.BasePattern,
                        ["memoryMB"] = 4096,
                        ["cpu"] = 2,
                        ["ip"] = DcAddress,
                        ["dns"] = "127.0.0.1",
                        ["domainController"] = true,
                        ["tags"] = tags
                    }
                }
            };
            return blueprint.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n";
        }

        /// <summary>
        /// La base Windows du contrôleur : la version des exercices, le motif du blueprint et ce qu'HV-LAB en fait (sa
        /// page Labs ne liste que les noms complets des bases : WindowsServer2022Standard(DesktopExperience)*…).
        /// </summary>
        private static void WindowsBase(RealAdScenario sc, Action<string> line)
        {
            void L(string text = "") => line(text);
            string T(string fr, string en) => sc.T(fr, en);
            var year = sc.VersionYear;
            L(T("## Windows à utiliser", "## Windows to use"));
            L();
            L(T($"- **Windows Server {year}**, la version du domaine de départ des exercices. Standard ou Datacenter, de préférence avec l'expérience de bureau (*Desktop Experience*) : les consoles (Utilisateurs et ordinateurs Active Directory, Gestion des stratégies de groupe) sont alors sur le contrôleur.",
                $"- **Windows Server {year}**, the version of the labs' start domain. Standard or Datacenter, preferably with the *Desktop Experience*: the consoles (Active Directory Users and Computers, Group Policy Management) are then on the controller."));
            L(T($"- Dans HV-LAB, le blueprint demande la base `{sc.BasePattern}` : la plus récente de vos bases Windows Server {year}, quelle que soit l'édition. La liste **Base** de la page Labs ne propose que les noms complets de vos bases : si vous préférez, choisissez-y celle de DC01, par exemple `WindowsServer{year}Standard(DesktopExperience)*`.",
                $"- In HV-LAB, the blueprint asks for the base `{sc.BasePattern}`: the newest of your Windows Server {year} bases, whatever the edition. The **Base** list of the Labs page only offers the full names of your bases: if you prefer, pick DC01's there, for instance `WindowsServer{year}Standard(DesktopExperience)*`."));
            L(T($"- Sans base Windows Server {year}, créez-en une dans HV-LAB à partir de son ISO, ou choisissez une autre base Windows Server 2019 ou plus récente : le script et la correction fonctionnent de même.",
                $"- Without a Windows Server {year} base, create one in HV-LAB from its ISO, or pick another Windows Server 2019 or newer base: the script and the grading work the same."));
            if (sc.NeedsLaps)
                L(T($"- Windows LAPS, que le script ajoute au schéma, demande Windows Server 2025, ou Windows Server 2019 ou 2022 avec la mise à jour cumulative d'avril 2023 ou une plus récente. Sur une base plus ancienne, lancez le script avec `-SansLaps`.",
                    $"- Windows LAPS, which the script adds to the schema, needs Windows Server 2025, or Windows Server 2019 or 2022 with the April 2023 cumulative update or a newer one. On an older base, run the script with `-NoLaps`."));
            L();
        }

        internal static string Notice(RealAdScenario sc, string? version)
        {
            string T(string fr, string en) => sc.T(fr, en);
            var setup = SetupFileName(sc.French);
            var runner = RealAdPester.RunnerFileName(sc.French);
            var sb = new StringBuilder();
            void L(string line = "") => sb.AppendLine(line);
            L(T("# Exercices SMAD-X sur un vrai domaine Active Directory", "# SMAD-X labs on a real Active Directory domain"));
            L();
            L(T($"Écrit par SMAD-X Studio{(version is null ? "" : " " + version)} le {sc.Now:yyyy-MM-dd}. **Réservé à l'enseignant** : ces fichiers décrivent les failles et leur correction. Les apprenants reçoivent le domaine abîmé (la machine virtuelle), jamais ces fichiers.",
                $"Written by SMAD-X Studio{(version is null ? "" : " " + version)} on {sc.Now:yyyy-MM-dd}. **For the teacher only**: these files describe the weaknesses and their fix. Learners get the damaged domain (the virtual machine), never these files."));
            L();
            L(T("## Exercices réunis dans ce domaine", "## Labs merged into this domain"));
            L();
            var coverage = RealAdPester.Coverage(sc);
            foreach (var c in coverage)
                L($"- **{c.Lab.Lab.Id}** : {c.Lab.Lab.Title.Resolve(sc.Culture)} (" + (c.CheckedPoints == c.Points
                    ? $"{c.Points} pts)"
                    : c.CheckedPoints == 0
                        ? T($"{c.Points} pts, **sans note** : aucun objectif ne se vérifie sur un vrai domaine)", $"{c.Points} pts, **no grade**: no objective can be checked on a real domain)")
                        : T($"{c.Points} pts, dont {c.CheckedPoints} vérifiés ici)", $"{c.Points} pts, {c.CheckedPoints} of them checked here)")));
            L();
            L(T($"Domaine proposé : `{sc.DomainName}`, Windows Server {sc.VersionYear}. Le script s'adapte à tout autre nom.",
                $"Suggested domain: `{sc.DomainName}`, Windows Server {sc.VersionYear}. The script adapts to any other name."));
            L();
            WindowsBase(sc, L);
            L(T("## Fichiers", "## Files"));
            L();
            L(T($"- `{BlueprintFileName}` : le blueprint HV-LAB `{sc.DomainName}` (switch, NAT, contrôleur de domaine DC01 promu). Sans mot de passe : HV-LAB le demande au déploiement.",
                $"- `{BlueprintFileName}`: the HV-LAB blueprint `{sc.DomainName}` (switch, NAT, promoted domain controller DC01). No password: HV-LAB asks for it when deploying."));
            L(T($"- `{setup}` : met le domaine dans l'état de départ. `-WhatIf` montre ce qu'il ferait sans rien changer.",
                $"- `{setup}`: puts the domain in the start state. `-WhatIf` shows what it would do without changing anything."));
            L(T($"- `{RealAdPester.TestsFileName(true)}` : la correction, un test Pester 5 par objectif.",
                $"- `{RealAdPester.TestsFileName(false)}`: the grading, one Pester 5 test per objective."));
            L(T($"- `{runner}` : lance les tests et calcule la note (`-Sur 20`, `-Rapport notes.csv`).",
                $"- `{runner}`: runs the tests and computes the grade (`-Scale 20`, `-Report grades.csv`)."));
            L();
            var handOut = HandOutFolderName(sc.French);
            L(T($"## À distribuer aux apprenants : `{handOut}`", $"## To hand out to learners: `{handOut}`"));
            L();
            L(T("Ce sous-dossier, et lui seul, va aux apprenants, avec la machine virtuelle. Il ne contient ni solution ni correction.",
                "This subfolder, and only this one, goes to the learners, with the virtual machine. It holds neither solution nor grading."));
            L();
            L(T($"- `{RealAdWorksheet.FileName(true)}` : la fiche de travail. Le domaine et son contrôleur, un compte à remplir à la main, comment préparer le travail dans SMAD-X, puis une page par exercice : énoncé, tâches, ce qu'il faut garder et un plan à remplir.",
                $"- `{RealAdWorksheet.FileName(false)}`: the worksheet. The domain and its controller, an account to fill in by hand, how to prepare the work in SMAD-X, then one page per lab: statement, tasks, what must stay and a plan to fill in."));
            L(T($"- `{RealAdDomain.FileName(sc)}` : le domaine tel que le script le laisse, tous les exercices réunis, à ouvrir dans SMAD-X (audit, chemins d'attaque). Comme un export du vrai domaine : sans tiers, sans objectifs.",
                $"- `{RealAdDomain.FileName(sc)}`: the domain as the script leaves it, with every lab, to open in SMAD-X (audit, attack paths). Like an export of the real domain: no tiers, no objectives."));
            foreach (var lab in sc.Labs)
                L(T($"- `{RealAdWorksheet.SubjectFileName(sc, lab.Lab)}` : le sujet de {lab.Lab.Id}, comme Studio l'exporte (énoncé, objectifs, questions), pour s'entraîner dans SMAD-X.",
                    $"- `{RealAdWorksheet.SubjectFileName(sc, lab.Lab)}`: the subject of {lab.Lab.Id}, as Studio exports it (statement, objectives, questions), to practise in SMAD-X."));
            L();
            L(T("La fiche laisse le compte et le mot de passe en blanc : donnez-les aux apprenants (`-MotDePasse` du script de mise en place).",
                "The worksheet leaves the account and password blank: give them to the learners (`-Password` of the setup script)."));
            L();
            L(T("## Préparer le domaine", "## Prepare the domain"));
            L();
            L(T($"1. Déployez le blueprint dans HV-LAB (page Labs), sur une base Windows Server {sc.VersionYear} (voir plus haut) : DC01 est créé et promu.",
                $"1. Deploy the blueprint in HV-LAB (Labs page), on a Windows Server {sc.VersionYear} base (see above): DC01 is created and promoted."));
            L(T($"2. Copiez `{setup}` sur DC01 (HV-LAB copie un fichier dans la VM), puis lancez-le en administrateur du domaine :",
                $"2. Copy `{setup}` to DC01 (HV-LAB copies a file into the VM), then run it as a domain administrator:"));
            L();
            L("   ```powershell");
            L($"   .\\{setup} -WhatIf");
            L($"   .\\{setup} -{T("Domaine", "Domain")} {(sc.DomainName.All(c => char.IsLetterOrDigit(c) || c is '.' or '-') ? sc.DomainName : PowerShellText.Quote(sc.DomainName))}");
            L("   ```");
            L();
            L(T($"   `-{T("Domaine", "Domain")}` évite la question de confirmation (PowerShell Direct). `-{T("MotDePasse", "Password")}` donne un même mot de passe aux comptes créés, pour que les apprenants puissent s'y connecter ; sans lui, chacun reçoit un mot de passe aléatoire.",
                $"   `-{T("Domaine", "Domain")}` skips the confirmation question (PowerShell Direct). `-{T("MotDePasse", "Password")}` gives the accounts created one password, so that learners can log on with them; without it, each gets a random password."));
            L(T($"   Le script refuse une machine qui n'est pas un contrôleur de domaine, une machine physique, et un domaine qui a plus de {RealAdSetupScript.MaxUsers} comptes utilisateurs en plus de ceux des exercices. Pour un domaine de TP déjà bien rempli, ajoutez `-{T("DomaineDejaPeuple", "PopulatedDomain")}` : seul ce dernier refus est levé.",
                $"   The script refuses a computer that is not a domain controller, a physical computer, and a domain with more than {RealAdSetupScript.MaxUsers} user accounts besides the labs'. For a training domain that is already well filled, add `-{T("DomaineDejaPeuple", "PopulatedDomain")}`: only this last refusal is lifted."));
            if (sc.NeedsLaps)
                L(T("   Le script étend le schéma pour Windows LAPS (`Update-LapsADSchema`) si besoin ; `-SansLaps` l'en empêche.",
                    "   The script extends the schema for Windows LAPS (`Update-LapsADSchema`) when needed; `-NoLaps` prevents it."));
            L(T($"3. **Supprimez `{setup}` de la VM**, corbeille comprise : il décrit toutes les failles, et l'apprenant est administrateur de cette machine. Les journaux de PowerShell peuvent en garder des traces.",
                $"3. **Delete `{setup}` from the VM**, recycle bin included: it describes every weakness, and the learner is an administrator of this machine. The PowerShell logs may keep traces of it."));
            L(T("4. Prenez ensuite un point de contrôle de la VM : c'est l'état de départ à distribuer (ou à rétablir entre deux groupes).",
                "4. Then take a checkpoint of the VM: it is the start state to hand out (or to restore between two groups)."));
            L();
            L(T("## Corriger", "## Grade"));
            L();
            L(T($"Sur la VM de l'apprenant, en administrateur du domaine : `.\\{runner}`.",
                $"On the learner's VM, as a domain administrator: `.\\{runner}`."));
            L();
            var install = RealAdPester.InstallSwitch(sc.French);
            L(T($"Pester 5 est nécessaire, et Windows n'est livré qu'avec Pester 3.4. La première fois, avec un accès à Internet, lancez `.\\{runner} -{install}` : il installe Pester 5 depuis PowerShell Gallery, puis corrige. Sans Internet, sur un poste connecté, `Save-Module Pester -Path C:\\Temp`, puis copiez le dossier `C:\\Temp\\Pester` dans `C:\\Program Files\\WindowsPowerShell\\Modules` de la VM. Installé avant le point de contrôle, Pester 5 est déjà là sur chaque copie de la VM.",
                $"Pester 5 is required, and Windows only ships Pester 3.4. The first time, with Internet access, run `.\\{runner} -{install}`: it installs Pester 5 from the PowerShell Gallery, then grades. Without Internet, on a connected computer, `Save-Module Pester -Path C:\\Temp`, then copy the folder `C:\\Temp\\Pester` into `C:\\Program Files\\WindowsPowerShell\\Modules` on the VM. Installed before the checkpoint, Pester 5 is already there on every copy of the VM."));
            L();
            L(T("- Ce qui se lit dans l'AD (membres, options, emplacement, délégations, GPO, PSO) est vérifié tel quel.",
                "- What AD holds (members, options, location, delegations, GPOs, PSOs) is checked as it is."));
            L(T("- La GPO appliquée à un poste ou à un utilisateur, et la valeur d'un paramètre, sont recalculées avec les liens, leur ordre, l'héritage bloqué, le filtrage de sécurité et le traitement en boucle du vrai domaine. Une GPO liée à un site n'est pas comptée ; un filtre WMI écarte la GPO, car les ordinateurs des exercices ne sont que des comptes.",
                "- The GPO applied to a computer or a user, and the value of a setting, are worked out again from the real domain's links, their order, blocked inheritance, security filtering and loopback processing. A GPO linked to a site is not counted; a WMI filter rules the GPO out, as the labs' computers are accounts only."));
            L(T("- Un constat d'audit du départ doit avoir disparu : chacun est traduit en sa condition sur le vrai AD.",
                "- A finding of the start must be gone: each one is translated into its condition on the real AD."));
            L(T("- Un chemin d'attaque est refait avec les arêtes qu'il avait au départ. Un chemin neuf, ouvert par l'apprenant, n'est pas vu : exportez le domaine (SMAD-X, Fichier > Générer le script d'import depuis AD) et ouvrez-le dans SMAD-X pour le voir.",
                "- An attack path is walked again with the edges it had at the start. A new path, opened by the learner, is not seen: export the domain (SMAD-X, File > Generate the import script from AD) and open it in SMAD-X to see it."));
            L(T("- Score, tiers et règles fondées sur les tiers ou les dates sont « ignorés » : ils se jugent dans SMAD-X et ne comptent pas dans la note. Sans aucun point vérifiable, le script ne donne pas de note.",
                "- Score, tiers and rules based on tiers or dates are « skipped »: they are judged in SMAD-X and do not count in the grade. Without any point to check, the script gives no grade."));
            L(T("- Une garde enfreinte annule les objectifs qui concernaient l'objet, comme dans SMAD-X.",
                "- A broken guard cancels the objectives about the object, as in SMAD-X."));
            L();
            L(T("## Ce qu'un vrai domaine ne reproduit pas", "## What a real domain does not reproduce"));
            L();
            L(T("Un script ne recule pas une date (mot de passe ancien, compte dormant), et sessions, administrateurs locaux, ouvertures de session refusées par GPO et silos ne sont pas reproduits. Les autres paramètres de GPO, le filtrage de sécurité et l'héritage bloqué le sont. Les ordinateurs des exercices ne sont que des comptes.",
                "A script cannot move a date back (old password, dormant account), and sessions, local administrators, logons denied by GPO and silos are not reproduced. The other GPO settings, the security filtering and blocked inheritance are. The labs' computers are accounts only."));
            L();
            foreach (var c in coverage)
            {
                L($"### {c.Lab.Lab.Id}");
                L();
                if (c.Lab.Gaps.Count == 0 && c.Skipped.Count == 0) L(T("Tout est reproduit et vérifié.", "Everything is reproduced and checked."));
                foreach (var gap in c.Lab.Gaps) L($"- {gap}");
                foreach (var (objective, reason) in c.Skipped)
                    L(T("- Non vérifié ici : ", "- Not checked here: ") + $"{objective.Id}, « {objective.Title.Resolve(sc.Culture)} »"
                      + (objective.Guard ? T(" (garde)", " (guard)") : $" ({objective.Points} pt)") + T(" : ", ": ") + reason);
                L();
            }
            if (sc.Warnings.Count > 0)
            {
                L(T("## Choix faits en réunissant les exercices", "## Choices made when merging the labs"));
                L();
                foreach (var w in sc.Warnings) L($"- {w}");
                L();
            }
            return sb.ToString();
        }
    }
}
