using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Audit;
using SMADX.Services.Labs;
using SMADX.Services.RealAd;
using SMADX.Trial;

// Essai sur un vrai contrôleur de domaine. Le dossier écrit enchaîne sur une VM jetable : mise en place, correction, tâche
// de Windows qui protège les administrateurs, solution, nouvelle correction ; puis les exercices un par un (stratégies de groupe,
// découverte d'AD), chaque solution atteinte avec les commandes de « En PowerShell ». À chaque état, la correction doit donner les
// réponses de SMAD-X, et un export est gardé. Les fichiers contiennent les solutions : jamais pour des apprenants.
Console.OutputEncoding = Encoding.UTF8;
var domainName = args.Length > 0 ? args[0] : "atelier-boreal.local";
var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
var folder = RealAdPackage.FreeFolder(args.Length > 1 ? args[1] : Path.Combine(repo, "artifacts", $"essai-vrai-dc-{DateTime.Today:yyyy-MM-dd}"));
var builder = new TrialBuilder(domainName, folder);

// 1. Les chemins d'attaque et l'audit, réunis dans un domaine comme pour un examen
string[] merged = ["chemin-01-kerberoasting", "chemin-05-gpo", "chemin-06-unconstrained-delegation", "chemin-08-owner", "chemin-11-empty-password",
                   "chemin-13-dcsync", "chemin-14-shadow-credentials", "chemin-16-laps-gmsa"];
builder.Merged(merged);

// 2. Les exercices un par un, du départ à la solution, chacun sur le domaine rendu neuf
builder.Chain(["02-kerberoasting", "03-delegation-support", "05-hygiene-comptes", "gpo-01-ordre", "gpo-02-heritage", "gpo-03-filtrage", "gpo-04-boucle"]);
builder.Mixes();
builder.Chain(["decouverte-02-objets", "decouverte-03-etendues", "decouverte-04-uo", "decouverte-05-pso", "decouverte-06-bilan"]);
await builder.Finish();

namespace SMADX.Trial
{
    /// <summary>Un état du domaine : le script qui y mène, la correction à lancer, et les réponses attendues.</summary>
    public sealed record TrialStep(string Id, string Title, string? Setup, string? Commands, string? Tests, bool ProtectAdmins, bool Reset,
                                   SortedDictionary<string, string> Expected, List<TrialModel> Models);

    /// <summary>Un couple à donner à la modélisation de stratégie de groupe de Windows, et les GPO que SMAD-X y applique.</summary>
    public sealed record TrialModel(string Computer, string? User, string? Loopback, List<string> ComputerGpos, List<string> UserGpos);

    public sealed class TrialBuilder(string domainName, string folder)
    {
        private static readonly DateTime Now = DateTime.Today;
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        private readonly IReadOnlyList<LabDefinition> _labs = new LabService().BuiltInLabs();
        private readonly List<TrialStep> _steps = [];
        private ADObject? _current;
        private LabDefinition? _last;

        private LabDefinition Lab(string id) => _labs.Single(l => l.Id == id);

        private void Write(string name, string text, bool bom = true)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.ReplaceLineEndings("\r\n"), new UTF8Encoding(bom));
        }

        private static ADRootDocument Copy(ADRootDocument source)
        {
            var copy = JsonSerializer.Deserialize<ADRootDocument>(JsonSerializer.Serialize(source, ADDataService.SerializerOptions), ADDataService.SerializerOptions)!;
            ADDataService.RestoreParentReferences(copy.Domain, null);
            return copy;
        }

        /// <summary>Ce que la correction doit répondre : ignoré, ou la réponse de SMAD-X à chaque objectif, garde ou non.</summary>
        private static SortedDictionary<string, string> Expected(RealAdScenario sc, Func<RealAdLab, ADObject> state)
        {
            var expected = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var coverage in RealAdPester.Coverage(sc))
            {
                var service = new LabService();
                var lab = service.Parse(service.Serialize(coverage.Lab.Lab));
                foreach (var o in lab.Objectives) o.Guard = false;
                foreach (var o in new LabGrader().Grade(lab, coverage.Lab.RealLike, state(coverage.Lab), Now).Objectives)
                    expected[$"{lab.Id}/{o.Objective.Id}"] = coverage.Skipped.Any(s => s.Objective.Id == o.Objective.Id) ? "Skipped" : o.Passed ? "Passed" : "Failed";
            }
            return expected;
        }

        private static ADRootDocument Solve(RealAdLab lab) => LabSolver.Propose(Alone(lab.Lab, lab.RealLike)).Solution;

        private static LabDefinition Alone(LabDefinition lab, ADObject start) =>
            new() { Id = lab.Id, Title = lab.Title, ReferenceDate = Now, Start = new ADRootDocument { Domain = start, SitesTopology = lab.Start.SitesTopology }, Objectives = lab.Objectives };

        // ─── Les exercices réunis ────────────────────────────────────────────

        public void Merged(string[] ids)
        {
            var sc = RealAdScenario.Build(ids.Select(Lab).ToList(), Now, french: true);
            if (sc.DomainName != domainName) Console.WriteLine($"Le domaine proposé est {sc.DomainName} : les scripts s'adaptent à {domainName}.");
            foreach (var warning in sc.Warnings) Console.WriteLine("  choix : " + warning);
            RealAdPackage.Write(sc, Path.Combine(folder, "1-chemins"));
            const string tests = "1-chemins/Correction.Tests.ps1";
            _steps.Add(new("01-depart", "Exercices réunis : mise en place", "1-chemins/Mise-en-place.ps1", null, tests, false, false, Expected(sc, l => l.RealLike), []));
            _steps.Add(new("02-sdprop", "Après la tâche de Windows qui protège les administrateurs (SDProp) et gpupdate", null, null, tests, true, false, Expected(sc, l => l.RealLike), []));

            var commands = new StringBuilder();
            foreach (var lab in sc.Labs)
            {
                var solution = Solve(lab).Domain;
                commands.Append($"\n# {lab.Lab.Id}\n").Append(Commands(lab.RealLike, solution));
            }
            Write("etapes/03-solution.ps1", commands.ToString());
            _steps.Add(new("03-solution", "Exercices réunis : solution", null, "etapes/03-solution.ps1", tests, false, false, Expected(sc, l => Solve(l).Domain), []));
        }

        // ─── Une suite d'états ───────────────────────────────────────────────

        public void Chain(string[] ids)
        {
            foreach (var id in ids)
            {
                var sc = RealAdScenario.Build([Lab(id)], Now, french: true);
                var lab = sc.Labs[0];
                var solution = Solve(lab);
                _current = null;
                State(id + "-depart", $"{id} : départ", sc, lab.RealLike, lab.Lab);
                State(id + "-solution", $"{id} : solution", sc, solution.Domain, lab.Lab);
                _last = Alone(lab.Lab, solution.Domain);
            }
        }

        private void State(string name, string title, RealAdScenario sc, ADObject state, LabDefinition lab)
        {
            var id = $"{_steps.Count + 1:00}-{name}";
            Write($"etapes/{id}.Tests.ps1", RealAdPester.Tests(sc));
            var fresh = _current is null;
            string? setup = null, commands = null;
            if (fresh) Write(setup = $"etapes/{id}.Mise-en-place.ps1", RealAdSetupScript.Generate(sc));
            else Write(commands = $"etapes/{id}.ps1", Commands(_current!, state));
            _current = state;
            var pairs = lab.Objectives.Select(o => o.Check).Where(c => c.Type is LabCheckType.GpoApplies or LabCheckType.GpoNotApplies or LabCheckType.ResultantSetting)
                .Select(c => c.Computer is null ? (Computer: c.Target!, User: null) : (Computer: c.Computer, User: c.Target)).Distinct().ToList();
            _steps.Add(new(id, title, setup, commands, $"etapes/{id}.Tests.ps1", false, fresh, Expected(sc, _ => state), pairs.Select(p => Model(state, p.Computer, p.User)).ToList()));
        }

        private static TrialModel Model(ADObject domain, string computer, string? user)
        {
            var all = RealAdScenario.Flatten(domain).ToList();
            var effects = new GroupPolicyEffects(new AuditContext(domain, Now));
            var report = effects.Resultant(all.Single(o => o.Name == computer && o.Type == ADObjectType.Computer), user is null ? null : all.Single(o => o.Name == user && o.Type == ADObjectType.User), null);
            static List<string> Applied(IReadOnlyList<GpoLinkResult> links) => links.Where(l => l.Applies).Select(l => l.Gpo.Name).ToList();
            return new(computer, user, report.Loopback, Applied(report.ComputerLinks), Applied(report.UserLinks));
        }

        /// <summary>
        /// Trois états de stratégies de groupe qu'aucun exercice ne couvre, chacun jugé GPO par GPO pour chaque utilisateur
        /// sur chaque poste : héritage bloqué et lien appliqué, traitement en boucle en fusion, GPO et liens désactivés,
        /// filtrage sans droit de lecture pour l'ordinateur, GPO liée deux fois.
        /// </summary>
        public void Mixes()
        {
            var lab = _last!;
            var document = Copy(lab.Start);
            var objects = RealAdScenario.Flatten(document.Domain).ToList();
            ADObject Ou(string name) => objects.First(o => o.Type == ADObjectType.OrganizationalUnit && o.Name == name);
            var gpos = objects.Where(o => o.Type == ADObjectType.Policy && !o.Name.StartsWith("Default ")).ToList();
            var loopback = gpos.First(g => g.GpoSettings?.ContainsKey(GpoSettings.LoopbackId) == true);
            var others = gpos.Where(g => g != loopback).ToList();

            loopback.GpoSettings![GpoSettings.LoopbackId] = GpoSetting.Merge;
            Ou("Ordinateurs").BlockGpoInheritance = true;
            document.Domain.LinkedGPOs.Add(others[0].Name);
            document.Domain.SetEnforced(others[0].Name, true);
            Mix("mix-1", "Héritage bloqué, lien appliqué au domaine, boucle en fusion", document);

            document = Copy(document);
            objects = RealAdScenario.Flatten(document.Domain).ToList();
            gpos = objects.Where(o => o.Type == ADObjectType.Policy && !o.Name.StartsWith("Default ")).ToList();
            loopback = gpos.First(g => g.GpoSettings?.ContainsKey(GpoSettings.LoopbackId) == true);
            others = gpos.Where(g => g != loopback).ToList();
            loopback.GpoStatus = GpoStatus.UserSettingsDisabled;
            others[0].GpoAppliesTo = ["G_Comptabilite"];
            others[0].GpoReadableBy = null;
            Ou("Utilisateurs").LinkedGPOs.Add(loopback.Name);
            Ou("Utilisateurs").SetLinkDisabled(Ou("Utilisateurs").LinkedGPOs[0], true);
            Mix("mix-2", "GPO à moitié désactivée, lien désactivé, filtrage sans lecture pour l'ordinateur", document);

            document = Copy(document);
            objects = RealAdScenario.Flatten(document.Domain).ToList();
            gpos = objects.Where(o => o.Type == ADObjectType.Policy && !o.Name.StartsWith("Default ")).ToList();
            others = gpos.Where(g => g.GpoSettings?.ContainsKey(GpoSettings.LoopbackId) != true).ToList();
            others[0].GpoReadableBy = ["Domain Computers"];
            Ou("Ordinateurs").BlockGpoInheritance = false;
            var users = Ou("Utilisateurs");
            users.SetLinkDisabled(users.LinkedGPOs[0], false);
            if (!users.LinkedGPOs.Contains(others[0].Name)) users.LinkedGPOs.Insert(0, others[0].Name);
            Mix("mix-3", "GPO liée deux fois, lecture rendue aux ordinateurs, héritage rétabli", document);
        }

        private void Mix(string id, string title, ADRootDocument document)
        {
            document = Copy(document);
            var objects = RealAdScenario.Flatten(document.Domain).ToList();
            var people = objects.Where(o => o.Type == ADObjectType.User && o.Name is not ("Administrator" or "Guest" or "krbtgt")).Select(o => o.Name).ToList();
            var computers = objects.Where(o => o.Type == ADObjectType.Computer && !AuditContext.IsDomainController(o)).Select(o => o.Name).ToList();
            var gpos = objects.Where(o => o.Type == ADObjectType.Policy && !o.Name.StartsWith("Default ")).Select(o => o.Name).ToList();
            var checks = new List<LabCheck>();
            foreach (var computer in computers)
                foreach (var gpo in gpos)
                {
                    checks.Add(new() { Type = LabCheckType.GpoApplies, Object = gpo, Target = computer });
                    checks.AddRange(people.Select(user => new LabCheck { Type = LabCheckType.GpoApplies, Object = gpo, Target = user, Computer = computer }));
                }
            var lab = new LabDefinition
            {
                Id = id, Title = LocalizedText.Of(title, title), ReferenceDate = Now, Start = document,
                Objectives = checks.Select((c, i) => new LabObjective { Id = $"o{i + 1}", Title = LocalizedText.Of($"{c.Object} : {c.Target} {c.Computer}", ""), Points = 1, Check = c }).ToList()
            };
            var sc = RealAdScenario.Build([lab], Now, french: true);
            State(id, title, sc, document.Domain, lab);
        }

        // ─── D'un état au suivant ────────────────────────────────────────────

        /// <summary>Les commandes de « En PowerShell », et ce qu'elles laissent à la souris : droits, propriétaires, LAPS.</summary>
        private string Commands(ADObject before, ADObject after)
        {
            var sb = new StringBuilder();
            void Play(string what, string command) => sb.Append($"Jouer {PowerShellText.Quote(what)} {{ {command} }}\n");
            foreach (var c in PowerShellCommands.Translate(before, after, "fr-FR").Commands)
            {
                // Une date de mot de passe qui change n'est pas un geste de l'exercice ; et le compte de l'essai garde le sien
                if (c.Explanation.StartsWith("Changer le mot de passe")) continue;
                Play(c.Explanation, Adapt(c.Command, before));
            }
            string Target(ADObject o) => o.Type == ADObjectType.Policy ? $"(Get-GPO -Name {PowerShellText.Quote(o.Name)}).Path" : Adapt(PowerShellText.Quote(o.DistinguishedName), before);
            var old = RealAdScenario.Flatten(before).GroupBy(o => o.DistinguishedName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            foreach (var now in RealAdScenario.Flatten(after))
            {
                if (!old.TryGetValue(now.DistinguishedName, out var was)) continue;
                static string Key(ADDelegation d) => $"{d.TrusteeName}|{d.Right}|{d.Effective}".ToLowerInvariant();
                var kept = now.Delegations.Where(d => !d.IsInherited).ToList();
                foreach (var trustee in was.Delegations.Where(d => !d.IsInherited && kept.All(k => Key(k) != Key(d))).Select(d => d.TrusteeName).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    Play($"Droits de {trustee} sur {now.Name} : retirés", $"Retirer-Droits {Target(now)} {PowerShellText.Quote(trustee)}");
                    foreach (var d in kept.Where(d => d.TrusteeName.Equals(trustee, StringComparison.OrdinalIgnoreCase)).DistinctBy(Key))
                        if (RealAdSetupScript.Ace(d, now.Type) is { } ace)
                            Play($"{trustee} garde {d.Right} sur {now.Name}", $"Ajouter-Droit {Target(now)} {PowerShellText.Quote(trustee)} {PowerShellText.Quote(ace.Rights)} {PowerShellText.Quote(ace.ObjectType)} {PowerShellText.Quote(ace.Inheritance)} {PowerShellText.Quote(ace.InheritedObjectType)}");
                }
                if (was.Owner != null && now.Owner != null && !was.Owner.Equals(now.Owner, StringComparison.OrdinalIgnoreCase))
                    Play($"Propriétaire de {now.Name} : {now.Owner}", $"Poser-Proprietaire {Target(now)} {PowerShellText.Quote(now.Owner)}");
                if (was.LapsPasswordExpiration is null && now.LapsPasswordExpiration != null)
                    Play($"LAPS sur {now.Name}", $"Set-ADObject -Identity {Target(now)} -Replace @{{ 'msLAPS-PasswordExpirationTime' = [string](Get-Date).AddDays(30).ToFileTimeUtc() }}");
            }
            return sb.ToString();
        }

        /// <summary>Le nom du domaine, le mot de passe demandé, et les comptes intégrés dans la langue de Windows.</summary>
        private string Adapt(string command, ADObject domain)
        {
            command = command.Replace(domain.DistinguishedName, string.Join(",", domainName.Split('.').Select(p => "DC=" + p)), StringComparison.OrdinalIgnoreCase)
                .Replace(domain.Name, domainName, StringComparison.OrdinalIgnoreCase);
            command = Regex.Replace(command, @"\(Read-Host -AsSecureString '(?:[^']|'')*'\)", "$MotDePasse");
            foreach (var name in RealAdSetupScript.WellKnownSids.Keys)
                command = command.Replace($"'{name}'", $"(Nom '{name}')");
            return command;
        }

        // ─── Le dossier ──────────────────────────────────────────────────────

        public async Task Finish()
        {
            await new ADImportPowerShellService().GenerateImportScriptAsync(Path.Combine(folder, "Importer-AD.ps1"));
            Write("Collecter.ps1", SMAEX.PowerShell.SmaexScripts.Collector(french: true));
            var sids = string.Join("\n", RealAdSetupScript.WellKnownSids.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"    {PowerShellText.Quote(s.Key)} = {PowerShellText.Quote(s.Value)}"));
            Write("Outils.ps1", TrialScripts.Tools.Replace("##SIDS##", sids));
            Write("Essai.ps1", TrialScripts.Main.Replace("##DOMAINE##", domainName));
            Write("etapes.json", JsonSerializer.Serialize(_steps, Json));
            Write("LISEZMOI.md", TrialScripts.Notice.Replace("##DOMAINE##", domainName).Replace("##ETATS##", _steps.Count.ToString()), bom: false);
            Console.WriteLine($"{_steps.Count} états, {_steps.Sum(s => s.Expected.Count)} réponses attendues, {_steps.Sum(s => s.Models.Count)} modélisations : {folder}");
            foreach (var s in _steps)
                Console.WriteLine($"  {s.Id,-34} {s.Expected.Count(e => e.Value == "Passed"),3} réussis {s.Expected.Count(e => e.Value == "Failed"),3} refusés {s.Expected.Count(e => e.Value == "Skipped"),2} ignorés {s.Models.Count,3} modèles");
        }
    }
}
