using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.ScriptLabs;
using SMADX.Studio;
using SMADX.Studio.ViewModels;
using Xunit;

namespace SMADX.Tests;

/// <summary>
/// L'assistant « Exercice de script PowerShell » : le domaine caché, l'essai du corrigé dans un vrai PowerShell, le dossier
/// écrit puis relu, et la correction d'une classe avec le script livré.
/// </summary>
[Collection(StudioTextCollection.Name)]
public sealed class ScriptLabTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("smadx-script-tests-").FullName;
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static ADObject[] All(ADRootDocument d) => HiddenDomain.Flatten(d.Domain).ToArray();

    private static ScriptLab Lab(string solution, bool french = true, string statement = "x", int seed = 7)
    {
        var domain = ScriptLabModels.SampleDomain(french);
        return new ScriptLab("Essai", statement, solution, domain, HiddenDomain.Build(domain, statement, french, seed), french);
    }

    /// <summary>Un corrigé ordinaire : les modèles, eux, sont hors du dépôt public.</summary>
    private const string Solution = "New-ADGroup -Name GG_Essai -GroupScope Global\nGet-ADUser -Filter 'Enabled -eq $true' | Select-Object Name";

#if SMAX_PRIVATE
    public static TheoryData<bool, string> Models()
    {
        var data = new TheoryData<bool, string>();
        foreach (var french in new[] { true, false })
            foreach (var model in ScriptLabModels.All(french)) data.Add(french, model.Id);
        return data;
    }
#endif

    [Fact]
    public void HiddenDomain_ChangesNamesAndNumbers_KeepsWhatTheStatementCites()
    {
        var domain = ScriptLabModels.SampleDomain(french: true);
        var statement = "Désactivez les comptes de l'OU `Ventes`. GG_ProjetsX n'existe pas.";
        var hidden = HiddenDomain.Build(domain, statement, french: true, seed: 3);

        Assert.Equal(["Ventes"], HiddenDomain.CitedNames(domain, statement));
        Assert.NotEqual(domain.Domain.Name, hidden.Domain.Name);
        var before = All(domain).Where(o => o.Type == ADObjectType.User && !DomainPseudonymizer.IsBuiltInName(o.Name)).ToList();
        var after = All(hidden).Where(o => o.Type == ADObjectType.User && !DomainPseudonymizer.IsBuiltInName(o.Name)).ToList();
        Assert.True(after.Count > before.Count);
        Assert.Empty(after.Select(o => o.Name).Intersect(before.Select(o => o.Name), StringComparer.OrdinalIgnoreCase));
        Assert.Contains(All(hidden), o => o.Name == "Ventes");
        Assert.DoesNotContain(All(hidden), o => o.Name is "Comptabilite" or "GG_Projets");
        // Les descriptions restent : un exercice peut porter dessus
        Assert.Contains(after, o => o.Description == "Secteur nord");
        Assert.Contains(after, o => o.Description == "");
        // Les noms et les DN vont ensemble, sans doublon ; les appartenances suivent leur groupe
        Assert.Equal(All(hidden).Length, All(hidden).Select(o => o.DistinguishedName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(after, o => Assert.StartsWith($"CN={o.Name},", o.DistinguishedName));
        var groups = All(hidden).Where(o => o.Type == ADObjectType.Group).Select(o => o.Name).ToHashSet();
        Assert.All(after.SelectMany(o => o.MemberOf), g => Assert.Contains(g, groups));
        // Le domaine de l'énoncé n'a pas bougé
        Assert.Equal(before.Count, All(domain).Count(o => o.Type == ADObjectType.User && !DomainPseudonymizer.IsBuiltInName(o.Name)));
    }

#if SMAX_PRIVATE
    [Theory]
    [MemberData(nameof(Models))]
    public async Task EveryModel_WorksOnBothDomains(bool french, string id)
    {
        var model = ScriptLabModels.All(french).Single(m => m.Id == id);
        var result = await ScriptLabTrial.RunAsync(Lab(model.Solution, french, model.Statement));
        Assert.Null(result.Failure);
        Assert.Null(result.Statement!.Error);
        Assert.Null(result.Hidden!.Error);
        Assert.True(result.Passed, string.Join("\n", result.Hidden.Output.Concat(result.Hidden.Changes)));
        // Rien n'est resté des noms du domaine de l'énoncé, et les nombres diffèrent
        Assert.NotEqual(result.Statement.Changes.Count + result.Statement.Output.Count, result.Hidden.Changes.Count + result.Hidden.Output.Count);
    }

    /// <summary>Un modèle remplace l'énoncé et le corrigé, jamais le domaine ; on demande d'abord s'ils sont modifiés.</summary>
    [Fact]
    public async Task Window_UsesAModel()
    {
        StudioText.Instance.Culture = "fr-FR";
        var dialogs = new Dialogs();
        var vm = new ScriptLabViewModel(dialogs, seed: 5) { DomainName = "lycee-demo.local" };
        Assert.True(vm.HasModels);
        vm.SelectedModel = vm.Models[0];
        await vm.UseModelCommand.ExecuteAsync(null);
        Assert.Equal((0, vm.Models[0].Title, "lycee-demo.local"), (dialogs.Questions, vm.Title, vm.DomainName));
        vm.Statement += "\nAutre chose.";
        vm.SelectedModel = vm.Models[2];
        dialogs.Answer = false;
        await vm.UseModelCommand.ExecuteAsync(null);
        Assert.Equal((1, vm.Models[0].Title), (dialogs.Questions, vm.Title));
    }
#endif

    [Fact]
    public async Task Trial_ShowsAnHardCodedName_AnUnstableScript_AndOneThatDoesNothing()
    {
        var hard = await ScriptLabTrial.RunAsync(Lab("Disable-ADAccount alix.bernard"));
        Assert.Equal(["~ User CN=alix.bernard,OU=Comptabilite,DC=tp-scripts,DC=local"], hard.Statement!.Changes);
        Assert.Contains("alix.bernard", hard.Hidden!.Error);
        Assert.False(hard.Passed);

        var random = await ScriptLabTrial.RunAsync(Lab("[guid]::NewGuid()"));
        Assert.False(random.Statement!.Stable);
        Assert.False(random.Passed);

        var nothing = await ScriptLabTrial.RunAsync(Lab("$x = Get-ADUser -Filter *"));
        Assert.True(nothing.Hidden!.DoesNothing);
        Assert.False(nothing.Passed);

        var constant = await ScriptLabTrial.RunAsync(Lab("'42'"));
        Assert.True(constant.SameAnswer);
        Assert.False(constant.Passed);
    }

    [Fact]
    public async Task Trial_StopsAScriptThatNeverEnds()
    {
        var result = await ScriptLabTrial.RunAsync(Lab("while ($true) { Start-Sleep -Milliseconds 100 }"), timeout: TimeSpan.FromSeconds(8));
        Assert.Contains("8 secondes", result.Failure);
        Assert.False(result.Passed);
    }

    [Fact]
    public void Changes_TellAddedRemovedAndModifiedApart() =>
        Assert.Equal(["+ Group CN=b", "- User CN=c", "~ User CN=a", "~ CN=a | title = x"],
            ScriptLabTrial.Changes(["User | CN=a | a | nouveau", "Group | CN=b | b | ", "CN=a | title = x"], ["User | CN=a | a | ", "User | CN=c | c | ", "CN=a | title = x"]));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Package_IsReadBack_AndGradesAClass(bool french)
    {
        var lab = Lab(Solution, french, "Créez GG_Essai, puis renvoyez les comptes activés.") with { Title = "L'été à l'école !" };
        Assert.Equal("l-ete-a-l-ecole", ScriptLabPackage.FolderName(lab.Title, french));
        await ScriptLabPackage.WriteAsync(lab, _folder);

        var learners = Path.Combine(_folder, ScriptLabPackage.LearnersFolder(french));
        var teacher = Path.Combine(_folder, ScriptLabPackage.TeacherFolder(french));
        // Ce que l'on distribue ne dit rien du corrigé ni du domaine caché
        Assert.Equal(4, Directory.GetFiles(learners).Length);
        Assert.DoesNotContain("-Name GG_Essai", string.Concat(Directory.GetFiles(learners).Where(f => !f.EndsWith(".psm1")).Select(File.ReadAllText)));

        // Relu depuis le dossier, ou depuis l'un des deux sous-dossiers
        foreach (var from in new[] { _folder, learners, teacher })
        {
            var read = await ScriptLabPackage.ReadAsync(from);
            Assert.Equal((lab.Title, lab.Statement.Replace("\r\n", "\n"), lab.Solution.Replace("\r\n", "\n"), french), (read!.Title, read.Statement, read.Solution, read.French));
            Assert.Equal((lab.Domain.Domain.Name, lab.Hidden.Domain.Name), (read.Domain.Domain.Name, read.Hidden.Domain.Name));
            Assert.Equal(_folder, ScriptLabPackage.RootOf(from));
        }
        Assert.Null(await ScriptLabPackage.ReadAsync(Path.GetTempPath()));

        // Deux élèves, dont un comme dans le ZIP décompressé de Moodle
        var handedIn = Path.Combine(teacher, ScriptLabPackage.HandedInFolder(french));
        ScriptLabPackage.WriteText(Path.Combine(handedIn, "Alix Bernard.ps1"), Solution);
        var moodle = Directory.CreateDirectory(Path.Combine(handedIn, "Camille Roy_48212_assignsubmission_file_")).FullName;
        ScriptLabPackage.WriteText(Path.Combine(moodle, "reponse.ps1"), "Get-ADUsr");
        // Une ligne par élève avec les deux moteurs : PowerShell 7 écrit ses erreurs sur deux lignes
        string[] shells = OperatingSystem.IsWindows() ? ["powershell", "pwsh"] : ["pwsh"];
        foreach (var shell in shells)
        {
            var policy = OperatingSystem.IsWindows() ? "Set-ExecutionPolicy -Scope Process Bypass -ErrorAction SilentlyContinue; " : "";
            await PowerShellRunner.RunAsync(shell, "-Command", $"{policy}Set-Location '{teacher}'; . './{ScriptLabPackage.GraderFile(french)}'");
            var rows = File.ReadAllLines(Path.Combine(teacher, ScriptLabPackage.ResultsFile(french)));
            Assert.Equal(3, rows.Length);
            Assert.StartsWith("\"Alix Bernard\";\"True\";\"0\"", rows[1]);
            Assert.StartsWith("\"Camille Roy\";\"False\"", rows[2]);
            Assert.Contains("Get-ADUsr", rows[2]);
        }

        // Réécrire met l'exercice à jour, sans toucher aux scripts rendus ni aux fichiers de l'enseignant
        await ScriptLabPackage.SaveDomainAsync(lab.Hidden, Path.Combine(learners, "a-moi.smad-x.json"));
        var renamed = HiddenDomain.Build(lab.Domain, "", french, 9);
        await ScriptLabPackage.WriteAsync(lab with { Domain = renamed }, _folder);
        Assert.Equal(2, Directory.GetFiles(handedIn, "*", SearchOption.AllDirectories).Length);
        Assert.Equal(["a-moi.smad-x.json", renamed.Domain.Name.Split('.')[0] + ".smad-x.json"],
            Directory.GetFiles(learners, "*.smad-x.json").Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(renamed.Domain.Name, (await ScriptLabPackage.ReadAsync(_folder))!.Domain.Domain.Name);
    }

    /// <summary>La documentation donne le même script de correction que celui que Studio écrit.</summary>
    [Theory]
    [InlineData(true, "docs/fr/en-powershell.md")]
    [InlineData(false, "docs/en/in-powershell.md")]
    public void Grader_IsTheOneOfTheDocumentation(bool french, string page) =>
        Assert.Contains(ScriptLabPackage.Grader(french).Replace("\r\n", "\n").Trim(), File.ReadAllText(Path.Combine(RepoRoot(), page)).Replace("\r\n", "\n"));

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Directory.Build.props"))) folder = folder.Parent;
        return folder.FullName;
    }

    // ─── La fenêtre ──────────────────────────────────────────────────────────

    private sealed class Dialogs : IStudioDialogs
    {
        public string? Path { get; set; }
        public bool Answer { get; set; } = true;
        public int Questions { get; private set; }
        public string? Shown { get; private set; }
        public Task<string?> OpenFileAsync(string title, string filterName, string pattern) => Task.FromResult(Path);
        public Task<System.Collections.Generic.IReadOnlyList<string>> OpenFilesAsync(string title, string filterName, string pattern) => throw new NotSupportedException();
        public Task<string?> PickFolderAsync(string title, string? startFolder = null) => Task.FromResult(Path);
        public Task<string?> SaveFileAsync(string title, string suggestedName, string filterName, string pattern) => throw new NotSupportedException();
        public Task<RecipeRequest?> ChooseRecipeAsync() => throw new NotSupportedException();
        public Task<SmarxRecipeRequest?> ChooseSmarxRecipeAsync() => throw new NotSupportedException();
        public Task<SMAGX.Labs.SmagxLab?> ChooseSmagxScenarioAsync() => throw new NotSupportedException();
        public Task<UnsavedChoice> AskUnsavedAsync() => throw new NotSupportedException();
        public Task ShowFolderAsync(string folder) { Shown = folder; return Task.CompletedTask; }
        public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel) { Questions++; return Task.FromResult(Answer); }
    }

    [Fact]
    public async Task Window_TriesWritesAndReopens()
    {
        StudioText.Instance.Culture = "fr-FR";
        var dialogs = new Dialogs();
        var vm = new ScriptLabViewModel(dialogs, seed: 5);
        Assert.False(vm.HasChanges);
        Assert.True(await vm.ConfirmCloseAsync());
        // Rien d'écrit d'avance : l'énoncé et le corrigé sont à l'enseignant
        Assert.Equal("", vm.Statement + vm.Solution);
        Assert.False(vm.TryCommand.CanExecute(null));
        (vm.Title, vm.Statement, vm.Solution) = ("Essai", "Créez GG_Essai.", Solution);

        await vm.TryCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Trial.Count);
        Assert.All(vm.Trial, t => Assert.True(t.Ok, t.Summary));
        Assert.Contains("+ Group CN=GG_Essai,CN=Users,DC=tp-scripts,DC=local", vm.Trial[0].Details);

        // Modifier efface le résultat de l'essai ; fermer demande d'abord
        vm.Statement += "\nNe touchez pas à l'OU Ventes.";
        Assert.Empty(vm.Trial);
        Assert.Contains("Ventes", vm.HiddenLabel);
        dialogs.Answer = false;
        Assert.False(await vm.ConfirmCloseAsync());

        // Sans titre ou sans corrigé, rien à écrire
        vm.Title = " ";
        Assert.False(vm.WriteCommand.CanExecute(null));
        vm.Title = "Groupe d'accueil";
        dialogs.Path = _folder;
        await vm.WriteCommand.ExecuteAsync(null);
        var written = Path.Combine(_folder, "groupe-d-accueil");
        Assert.Equal(written, dialogs.Shown);
        Assert.False(vm.HasChanges);
        Assert.Contains("eleves", vm.Status);

        // Rouvert dans une autre fenêtre, même avec Studio en anglais, il se met à jour à sa place et dans sa langue
        StudioText.Instance.Culture = "en-US";
        try
        {
            dialogs.Path = written;
            var again = new ScriptLabViewModel(dialogs, seed: 6);
            await again.ReopenCommand.ExecuteAsync(null);
            Assert.Equal("Groupe d'accueil", again.Title);
            Assert.False(again.HasChanges);
            again.Solution += "\n# relu";
            dialogs.Path = null;
            await again.WriteCommand.ExecuteAsync(null);
            Assert.EndsWith("# relu", (await ScriptLabPackage.ReadAsync(written))!.Solution);
            Assert.Single(Directory.GetDirectories(_folder));

            dialogs.Path = _folder;
            await again.ReopenCommand.ExecuteAsync(null);
            Assert.Equal(StudioText.Instance["Script.NotALab"], again.Status);
            Assert.Equal("Groupe d'accueil", again.Title);
        }
        finally { StudioText.Instance.Culture = "fr-FR"; }
    }

    /// <summary>Le domaine s'ouvre peuplé ; l'enseignant le nomme, ajoute et retouche ses objets, et les élèves reçoivent cela.</summary>
    [Fact]
    public async Task Window_ComposesTheDomain()
    {
        StudioText.Instance.Culture = "fr-FR";
        var dialogs = new Dialogs();
        var vm = new ScriptLabViewModel(dialogs, seed: 5);
        foreach (var type in DomainComposer.Types) Assert.Contains(vm.Objects, o => o.Target.Type == type);

        vm.DomainName = "Lycée";
        Assert.Contains("lab.local", vm.Status);
        Assert.Equal("tp-scripts.local", vm.DomainName);
        vm.DomainName = "lycee-demo.local";
        Assert.Equal("", vm.Status);

        void Add(ADObjectType type, string name, string? place = null)
        {
            vm.NewType = vm.ObjectTypes.Single(t => t.Type == type);
            vm.NewName = name;
            if (place != null) vm.NewPlace = vm.Places.Single(p => p.Label == place);
            vm.AddObjectCommand.Execute(null);
        }
        ScriptObjectRow Row(string name) => vm.Objects.Single(o => o.Name == name);

        Add(ADObjectType.OrganizationalUnit, "Classes");
        Add(ADObjectType.OrganizationalUnit, "SIO2", "Classes");
        Add(ADObjectType.Group, "GG_Eleves");
        Add(ADObjectType.User, "ines.test", "Classes / SIO2");
        Assert.Equal("", vm.Status);
        Row("ines.test").Groups = "gg_eleves, GG_Projets";
        Row("ines.test").Description = "Déléguée";
        Row("ines.test").IsActive = false;
        Row("GG_Eleves").Name = "GG_SIO";
        Assert.Equal("GG_SIO, GG_Projets", Row("ines.test").Groups);
        Row("Classes").Name = "Promotions";
        Assert.Equal("Promotions / SIO2", Row("ines.test").Place!.Label);

        // Refusés, et rien ne change : nom pris, groupe inconnu, nom de Windows, OU dans elle-même
        Add(ADObjectType.User, "INES.test");
        Assert.Contains("existe déjà", vm.Status);
        Row("ines.test").Groups = "GG_Absent";
        Assert.Contains("GG_Absent", vm.Status);
        Assert.Equal("GG_SIO, GG_Projets", Row("ines.test").Groups);
        Row("GG_SIO").Name = "Domain Admins";
        Assert.NotEqual("", vm.Status);
        Row("Promotions").Place = vm.Places.Single(p => p.Label == "Promotions / SIO2");
        Assert.NotEqual("", vm.Status);

        (vm.AccountCount, vm.DisabledCount, vm.UndescribedCount) = (6, 2, 1);
        vm.AccountPlace = vm.Places.Single(p => p.Label == "Promotions / SIO2");
        vm.AddAccountsCommand.Execute(null);
        var invented = vm.Objects.TakeLast(6).ToList();
        Assert.Equal((2, 1), (invented.Count(o => !o.IsActive), invented.Count(o => o.Description == "")));

        // Le nom change partout, et le domaine écrit est celui de l'écran
        vm.DomainName = "autre.local";
        (vm.Title, vm.Statement, vm.Solution) = ("Désactivés", "Renvoyez les comptes désactivés.", "Get-ADUser -Filter 'Enabled -eq $false' | Select-Object Name");
        await vm.TryCommand.ExecuteAsync(null);
        Assert.All(vm.Trial, t => Assert.True(t.Ok, t.Summary));
        Assert.Contains("ines.test", vm.Trial[0].Details);
        dialogs.Path = _folder;
        await vm.WriteCommand.ExecuteAsync(null);
        var written = (await ScriptLabPackage.ReadAsync(Path.Combine(_folder, "desactives")))!.Domain;
        Assert.All(All(written), o => Assert.EndsWith("DC=autre,DC=local", o.DistinguishedName));
        Assert.DoesNotContain("tp-scripts", File.ReadAllText(Path.Combine(_folder, "desactives", "eleves", "autre.smad-x.json")));
        var ines = All(written).Single(o => o.Name == "ines.test");
        Assert.Equal("CN=ines.test,OU=SIO2,OU=Promotions,DC=autre,DC=local", ines.DistinguishedName);
        Assert.Equal(["Domain Users", "GG_SIO", "GG_Projets"], ines.MemberOf);

        // Supprimer une OU emporte ce qu'elle contient, après confirmation ; un groupe supprimé quitte ses membres
        await vm.RemoveObjectCommand.ExecuteAsync(Row("GG_Projets"));
        Assert.Equal(0, dialogs.Questions);
        Assert.Equal("GG_SIO", Row("ines.test").Groups);
        await vm.RemoveObjectCommand.ExecuteAsync(Row("Promotions"));
        Assert.Equal(1, dialogs.Questions);
        Assert.DoesNotContain(vm.Objects, o => o.Name is "ines.test" or "SIO2");
        Assert.DoesNotContain(vm.Places, p => p.Label.StartsWith("Promotions"));

        await vm.ClearObjectsCommand.ExecuteAsync(null);
        Assert.True(vm.HasNoObjects);
        Assert.Equal("autre.local", vm.DomainName);
        await vm.UseSampleCommand.ExecuteAsync(null);
        Assert.Equal(2, dialogs.Questions);
        Assert.Equal("autre.local", vm.DomainName);
        Assert.False(vm.HasNoObjects);
    }

    [Fact]
    public async Task Window_SaysWhyADomainCannotBeRead()
    {
        var path = Path.Combine(_folder, "casse.smad-x.json");
        File.WriteAllText(path, "pas du json");
        var vm = new ScriptLabViewModel(new Dialogs { Path = path }, seed: 5);
        var count = vm.Objects.Count;
        await vm.PickDomainCommand.ExecuteAsync(null);
        Assert.Contains("casse.smad-x.json", vm.Status);
        Assert.Equal("tp-scripts.local", vm.DomainName);
        Assert.Equal(count, vm.Objects.Count);
        Assert.True(vm.IsReady);
    }
}
