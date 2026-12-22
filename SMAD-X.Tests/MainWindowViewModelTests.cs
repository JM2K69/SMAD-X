using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Tiering;
using SMADX.ViewModels;
using static SMADX.Tests.TestHelpers;

namespace SMADX.Tests;

/// <summary>Service de dialogues de test : répond avec des valeurs préparées et note ce qui a été ouvert.</summary>
internal sealed class FakeDialogService : IDialogService
{
    public NewDomainRequest? NewDomain { get; set; }
    public string? SavePath { get; set; }
    public string? OpenPath { get; set; }
    public List<string> Opened { get; } = new();
    public RelationsViewModel? LastRelations { get; private set; }

    public Task<string?> PickSaveFileAsync(string title, string suggestedFileName, string defaultExtension, params FileFilter[] filters)
    {
        Opened.Add($"Save:{suggestedFileName}");
        return Task.FromResult(SavePath);
    }

    public Task<string?> PickOpenFileAsync(string title, params FileFilter[] filters)
    {
        Opened.Add("Open");
        return Task.FromResult(OpenPath);
    }

    public Task<NewDomainRequest?> ShowNewDomainAsync() => Task.FromResult(NewDomain);
    public string? TierModel { get; set; }
    public Task<string?> ShowTierModelAsync(string? current) => Task.FromResult(TierModel);

    public Task ShowRelationsAsync(RelationsViewModel viewModel)
    {
        LastRelations = viewModel;
        Opened.Add("Relations");
        return Task.CompletedTask;
    }

    public UnsavedChoice UnsavedAnswer { get; set; } = UnsavedChoice.Cancel;
    public int UnsavedAsked { get; private set; }
    public Task<UnsavedChoice> AskUnsavedAsync(bool submission) { UnsavedAsked++; return Task.FromResult(UnsavedAnswer); }
    public bool ConfirmAnswer { get; set; }
    public List<string> Confirmations { get; } = new();
    public Task<bool> ConfirmAsync(string title, string message, string yes, string no) { Confirmations.Add(message); return Task.FromResult(ConfirmAnswer); }
    public List<string> Messages { get; } = new();
    public Task ShowMessageAsync(string title, string message) { Messages.Add(message); return Task.CompletedTask; }

    public GraphViewModel? LastGraph { get; private set; }
    public void ShowGraph(GraphViewModel viewModel) { LastGraph = viewModel; Opened.Add("Graph"); }
    public AttackPathsViewModel? LastAttackPaths { get; private set; }
    public void ShowAttackPaths(AttackPathsViewModel viewModel) { LastAttackPaths = viewModel; Opened.Add("AttackPaths"); }
    public AuditViewModel? LastAudit { get; private set; }
    public void ShowAudit(AuditViewModel viewModel) { LastAudit = viewModel; Opened.Add("Audit"); }
    public LabViewModel? LastLab { get; private set; }
    public void ShowLab(LabViewModel viewModel) { LastLab = viewModel; Opened.Add("Lab"); }
    public ComparisonViewModel? LastComparison { get; private set; }
    public PowerShellViewModel? LastPowerShell { get; private set; }
    public void ShowPowerShell(PowerShellViewModel viewModel) { LastPowerShell = viewModel; Opened.Add("PowerShell"); }
    public ResultantPolicyViewModel? LastResultantPolicy;
    public void ShowResultantPolicy(ResultantPolicyViewModel viewModel) { LastResultantPolicy = viewModel; Opened.Add("ResultantPolicy"); }
    public void ShowComparison(ComparisonViewModel viewModel) { LastComparison = viewModel; Opened.Add("Comparison"); }
    public TierImpactViewModel? LastTierImpact { get; private set; }
    public void ShowTierImpact(TierImpactViewModel viewModel) { LastTierImpact = viewModel; Opened.Add("TierImpact"); }
    /// <summary>Ce que fait l'utilisateur dans la fenêtre des silos ; null = il annule.</summary>
    public Action<AuthenticationSilosViewModel>? EditSilos { get; set; }
    public Task<bool> ShowAuthenticationSilosAsync(AuthenticationSilosViewModel viewModel)
    {
        Opened.Add("Silos");
        EditSilos?.Invoke(viewModel);
        return Task.FromResult(EditSilos != null);
    }
    public Task ShowTierConfigurationAsync() { Opened.Add("Tiers"); return Task.CompletedTask; }
    public Task ShowTimelineAsync() { Opened.Add("Timeline"); return Task.CompletedTask; }
    /// <summary>La fenêtre des délégations ouverte : le domaine qu'elle suit et ce qu'elle appelle à chaque changement.</summary>
    public (Func<ADObject?> GetRoot, Action Changed)? Delegations { get; private set; }
    public void ShowDelegations(Func<ADObject?> getRoot, Action changed) { Delegations = (getRoot, changed); Opened.Add($"Delegations:{getRoot()?.Name}"); }
    public Task ShowSitesAsync(ADSitesTopology? topology) { Opened.Add($"Sites:{topology?.Sites.Count}"); return Task.CompletedTask; }
    public Task<string?> ShowExportReportAsync(ADRootDocument document) { Opened.Add($"Report:{document.Domain.Name}"); return Task.FromResult<string?>(null); }
    public Task ShowAboutAsync() { Opened.Add("About"); return Task.CompletedTask; }
    public Task ShowShortcutsAsync() { Opened.Add("Shortcuts"); return Task.CompletedTask; }
}

public class MainWindowViewModelTests
{
    private readonly FakeDialogService _dialogs = new();
    private readonly MainWindowViewModel _vm;

    public MainWindowViewModelTests() => _vm = new MainWindowViewModel(_dialogs);

    private ADTreeNode Node(string name) => FindNode(_vm.RootNodes[0], name)!;

    /// <summary>Le conteneur Users, et non le groupe Users de Builtin.</summary>
    private ADTreeNode UsersContainer() => _vm.RootNodes[0].Children.First(c => c.Data is { Name: "Users", Type: ADObjectType.Container });

    private static ADTreeNode? FindNode(ADTreeNode node, string name) =>
        node.Data.Name == name ? node : node.Children.Select(c => FindNode(c, name)).FirstOrDefault(n => n != null);

    [Fact]
    public void Startup_LoadsSampleDomainWithSites()
    {
        Assert.Equal("contoso.com", _vm.RootObject!.Name);
        Assert.NotEmpty(_vm.SiteRootNodes);
        Assert.Contains("Sites", _vm.ObjectCountsSummary);
    }

    [Fact]
    public async Task CreateNewDomain_ReplacesTreeAndSites()
    {
        _vm.SelectedNode = _vm.RootNodes[0];
        _dialogs.NewDomain = new NewDomainRequest("corp.local", EnableTiering: true);

        await _vm.CreateNewDomainCommand.ExecuteAsync(null);

        Assert.Equal("corp.local", _vm.RootObject!.Name);
        Assert.Null(_vm.SelectedNode); // l'ancienne sélection appartenait au domaine précédent
        var site = Assert.Single(_vm.SitesTopology!.Sites);
        Assert.Equal(["DC01.corp.local"], site.DomainControllers);
    }

    [Theory]
    [InlineData(WindowsServerVersion.Server2019, false)]
    [InlineData(WindowsServerVersion.Server2025, true)]
    public async Task CreateNewDomain_IsTheFreshDomainOfTheChosenVersion(WindowsServerVersion version, bool hasOpenSsh)
    {
        _dialogs.NewDomain = new NewDomainRequest("corp.local", EnableTiering: true, version);

        await _vm.CreateNewDomainCommand.ExecuteAsync(null);

        Assert.Equal(version, _vm.RootObject!.ServerVersion);
        Assert.Equal(hasOpenSsh, TestHelpers.Flatten(_vm.RootObject).Any(o => o.Name == "OpenSSH Users"));
        Assert.Contains(WindowsServerProfile.For(version).Name, _vm.StatusMessage);
        Assert.Equal(WindowsServerProfile.For(version).Name, new PasswordPolicyViewModel(_vm.RootObject).ServerVersionName);
    }

    [Fact]
    public async Task CreateNewDomain_WithATierModel_AppliesIt()
    {
        _dialogs.NewDomain = new NewDomainRequest("corp.local", EnableTiering: true, TierModel: "hardenad");

        await _vm.CreateNewDomainCommand.ExecuteAsync(null);

        Assert.Equal("hardenad", _vm.RootObject!.TierModel);
        Assert.Contains(_vm.RootObject.Children, o => o.Name == "Harden_T0");
        Assert.Contains("HardenAD", _vm.StatusMessage);
        Assert.StartsWith("HardenAD (", new PasswordPolicyViewModel(_vm.RootObject).TierModelName);
    }

    [Fact]
    public async Task ApplyTierModel_AddsTheModelToTheDomain_InOneUndoableStep()
    {
        _dialogs.NewDomain = new NewDomainRequest("corp.local", EnableTiering: true);
        await _vm.CreateNewDomainCommand.ExecuteAsync(null);
        _dialogs.TierModel = "microsoft";

        await _vm.ApplyTierModelCommand.ExecuteAsync(null);

        Assert.Equal("microsoft", _vm.RootObject!.TierModel);
        Assert.Contains(_vm.RootNodes[0].Children, n => n.Data.Name == "Tier Model Administration");
        Assert.Contains("Microsoft", _vm.StatusMessage);

        await _vm.ApplyTierModelCommand.ExecuteAsync(null);
        Assert.Contains("Microsoft", _vm.StatusMessage); // déjà en place : rien à ajouter

        _vm.UndoCommand.Execute(null);
        Assert.Null(_vm.RootObject!.TierModel);
        Assert.DoesNotContain(_vm.RootObject.Children, o => o.Name == "Tier Model Administration");
    }

    [Fact]
    public void CutPaste_MovesTheObject_KeepingItsIdentity_InOneUndoableStep()
    {
        _vm.InitializeSampleDataCommand.Execute(null);
        var server = Flatten(_vm.RootObject!).First(o => o.Name == "SRV-FILE-01");
        var id = server.Id;
        _vm.SelectObject(server);
        _vm.CutObjectCommand.Execute(null);
        _vm.SelectObject(Flatten(_vm.RootObject!).First(o => o.Name == "Workstations"));

        _vm.PasteObjectCommand.Execute(null);

        var moved = Flatten(_vm.RootObject!).Single(o => o.Name == "SRV-FILE-01");
        Assert.Equal(id, moved.Id);
        Assert.Equal("Workstations", moved.Parent!.Name);
        Assert.StartsWith("CN=SRV-FILE-01,OU=Workstations,", moved.DistinguishedName);
        Assert.Equal("Tier 1", moved.Tier); // le tier de l'objet reste le sien
        Assert.Same(moved, _vm.SelectedNode!.Data);

        _vm.PasteObjectCommand.Execute(null); // le presse-papiers est vidé : rien ne se passe
        Assert.Single(Flatten(_vm.RootObject!), o => o.Name == "SRV-FILE-01");

        _vm.UndoCommand.Execute(null);
        Assert.Equal("Servers", Flatten(_vm.RootObject!).Single(o => o.Name == "SRV-FILE-01").Parent!.Name);
    }

    [Fact]
    public async Task ShowAuthenticationSilos_SavesTheSilos_InOneUndoableStep()
    {
        _vm.InitializeSampleDataCommand.Execute(null);
        await _vm.ShowAuthenticationSilosCommand.ExecuteAsync(null); // annulé : rien ne change
        Assert.Null(_vm.RootObject!.AuthenticationSilos);

        _dialogs.EditSilos = editor =>
        {
            editor.AddCommand.Execute(null);
            editor.AddMembers(["adm-lmartin"]);
            editor.AddComputers(["Domain Controllers"]);
            editor.Selected!.Enforced = true;
        };
        await _vm.ShowAuthenticationSilosCommand.ExecuteAsync(null);

        var silo = Assert.Single(_vm.RootObject!.AuthenticationSilos!);
        Assert.Equal(("Tier0", true), (silo.Name, silo.Enforced));
        Assert.Contains("1", _vm.StatusMessage);

        _vm.UndoCommand.Execute(null);
        Assert.Null(_vm.RootObject!.AuthenticationSilos);
    }

    [Fact]
    public void Cut_RefusesDomainControllers_AndAMoveIntoItself()
    {
        _vm.InitializeSampleDataCommand.Execute(null);
        _vm.SelectObject(Flatten(_vm.RootObject!).First(o => o.Name == "DC01"));
        Assert.False(_vm.CanCutSelected);

        var servers = Flatten(_vm.RootObject!).First(o => o.Name == "Servers");
        _vm.SelectObject(servers);
        _vm.CutObjectCommand.Execute(null);
        _vm.SelectObject(Flatten(_vm.RootObject!).First(o => o.Name == "SRV-FILE-01"));
        _vm.PasteObjectCommand.Execute(null);

        Assert.Same(_vm.RootObject, servers.Parent);
    }

    [Fact]
    public async Task SimulateTiering_OpensTheWindow_AndMigratesTheDomainInOneUndoableStep()
    {
        _vm.InitializeSampleDataCommand.Execute(null);
        _vm.SimulateTieringCommand.Execute(null);
        Assert.Contains("TierImpact", _dialogs.Opened);
        await _dialogs.LastTierImpact!.Loading;

        _dialogs.ConfirmAnswer = false;
        Assert.False(await _vm.MigrateToTierModel(TierModelCatalog.Find("microsoft")!));
        Assert.Null(_vm.RootObject!.TierModel);

        _dialogs.ConfirmAnswer = true;
        Assert.True(await _vm.MigrateToTierModel(TierModelCatalog.Find("microsoft")!));
        Assert.Equal("microsoft", _vm.RootObject!.TierModel);
        Assert.Contains("Tier 1 Member Servers", Flatten(_vm.RootObject).First(o => o.Name == "SRV-FILE-01").DistinguishedName);
        Assert.Contains("Microsoft", _vm.StatusMessage);

        _vm.UndoCommand.Execute(null);
        Assert.Null(_vm.RootObject!.TierModel);
        Assert.Contains("OU=Servers", Flatten(_vm.RootObject).First(o => o.Name == "SRV-FILE-01").DistinguishedName);
    }

    [Fact]
    public async Task CreateNewDomain_Cancelled_KeepsCurrentDomain()
    {
        _dialogs.NewDomain = null;

        await _vm.CreateNewDomainCommand.ExecuteAsync(null);

        Assert.Equal("contoso.com", _vm.RootObject!.Name);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsThroughDialogs()
    {
        var path = TempFile(".smad-x.json");
        _dialogs.SavePath = path;
        await _vm.SaveToFileCommand.ExecuteAsync(null);
        Assert.True(File.Exists(path));
        Assert.Contains(_dialogs.Opened, o => o.StartsWith("Save:contoso.com_") && o.EndsWith(".smad-x.json"));

        _dialogs.NewDomain = new NewDomainRequest("corp.local", true);
        await _vm.CreateNewDomainCommand.ExecuteAsync(null);
        _dialogs.OpenPath = path;
        await _vm.LoadFromFileCommand.ExecuteAsync(null);

        Assert.Equal("contoso.com", _vm.RootObject!.Name);
        Assert.Equal(3, _vm.SitesTopology!.Sites.Count);
    }

    [Fact]
    public async Task Save_Cancelled_WritesNothing()
    {
        _dialogs.SavePath = null;
        var before = _vm.StatusMessage;

        await _vm.SaveToFileCommand.ExecuteAsync(null);

        Assert.Equal(before, _vm.StatusMessage);
    }

    [Fact]
    public async Task Load_InvalidFile_ShowsErrorAndKeepsDomain()
    {
        var path = TempFile(".json");
        await File.WriteAllTextAsync(path, "pas du json");
        _dialogs.OpenPath = path;

        await _vm.LoadFromFileCommand.ExecuteAsync(null);

        Assert.Equal("contoso.com", _vm.RootObject!.Name);
        var expectedPrefix = LocalizationService.Instance["Status.ErrorLoadInvalid"].Split("{0}")[0];
        Assert.StartsWith(expectedPrefix, _vm.StatusMessage);
        Assert.True(_vm.StatusMessage.Length > expectedPrefix.Length, "le détail de l'erreur doit suivre");
    }

    [Fact]
    public async Task Load_NewerFormat_ExplainsAndKeepsDomain()
    {
        var path = TempFile(".smad-x.json");
        await File.WriteAllTextAsync(path, $$"""{ "Version": {{ADRootDocument.CurrentVersion + 1}}, "Domain": { "Name": "futur.local", "Type": "Domain" } }""");
        _dialogs.OpenPath = path;

        await _vm.LoadFromFileCommand.ExecuteAsync(null);

        Assert.Equal("contoso.com", _vm.RootObject!.Name);
        Assert.Equal(
            string.Format(LocalizationService.Instance["Status.ErrorLoadTooNew"], ADRootDocument.CurrentVersion + 1, ADRootDocument.CurrentVersion),
            _vm.StatusMessage);
    }

    [Fact]
    public async Task Load_OldFormat_SaysItWasConverted()
    {
        var path = TempFile(".json");
        await new ADDataService().SaveToFileAsync(BuildSmallDomain(), path); // export JSON simple = format v1
        _dialogs.OpenPath = path;

        await _vm.LoadFromFileCommand.ExecuteAsync(null);

        Assert.Equal("contoso.com", _vm.RootObject!.Name);
        Assert.EndsWith(string.Format(LocalizationService.Instance["Status.Loaded.Migrated"], 1, ADRootDocument.CurrentVersion), _vm.StatusMessage);
    }

    [Fact]
    public async Task GenerateImportScript_WritesReadOnlyScript()
    {
        var path = TempFile(".ps1");
        _dialogs.SavePath = path;

        await _vm.GenerateImportScriptCommand.ExecuteAsync(null);

        // SMAD-X lit un annuaire réel, il ne l'écrit jamais
        var script = await File.ReadAllTextAsync(path);
        Assert.Contains("Build-NodeJson", script);
        Assert.DoesNotMatch(@"\b(New|Set|Remove|Add)-AD\w+", script);
    }

    [Fact]
    public async Task ImportDescription_ReplacesSelectedDescription()
    {
        var path = TempFile(".md");
        await File.WriteAllTextAsync(path, "# Note de cours\n\nCompte de test.");
        _vm.SelectedNode = Node("Domain Admins");
        _dialogs.OpenPath = path;

        await _vm.ImportDescriptionCommand.ExecuteAsync(null);

        Assert.StartsWith("# Note de cours", _vm.SelectedObjectDescription);
        Assert.StartsWith("# Note de cours", Node("Domain Admins").Data.Description);
    }

    [Fact]
    public async Task ImportDescription_WithoutSelection_DoesNotOpenPicker()
    {
        _vm.SelectedNode = null;

        await _vm.ImportDescriptionCommand.ExecuteAsync(null);

        Assert.DoesNotContain("Open", _dialogs.Opened);
    }

    [Fact]
    public void CopyPaste_ClonesIntoSelectedContainer()
    {
        var ou = UsersContainer();
        _vm.SelectedNode = ou.Children.First(c => c.Data.Type == ADObjectType.User);
        var copied = _vm.SelectedNode.Data.Name;
        _vm.CopyObjectCommand.Execute(null);

        _vm.SelectedNode = ou;
        _vm.PasteObjectCommand.Execute(null);

        Assert.Equal($"{copied} (Copy)", _vm.SelectedNode!.Data.Name);
        Assert.Same(ou, _vm.SelectedNode.Parent);
        Assert.EndsWith(ou.Data.DistinguishedName, _vm.SelectedNode.Data.DistinguishedName);
    }

    [Fact]
    public void Delete_RemovesFromTreeAndModel()
    {
        var node = Node("Domain Admins");
        var parent = node.Parent!;
        _vm.SelectedNode = node;

        _vm.DeleteObjectCommand.Execute(null);

        Assert.DoesNotContain(node, parent.Children);
        Assert.DoesNotContain(node.Data, parent.Data.Children);
    }

    [Fact]
    public void ConfirmRename_UpdatesDistinguishedNamesOfChildren()
    {
        var ou = _vm.RootNodes[0].Children.First(c => c.Data.Type == ADObjectType.OrganizationalUnit && c.Children.Count > 0);
        _vm.SelectedNode = ou;

        _vm.ConfirmRenameCommand.Execute("Renamed");

        Assert.All(ou.Children, c => Assert.Contains("OU=Renamed,", c.Data.DistinguishedName));
    }

    [Fact]
    public void RenamingFromTheDetailsPanel_IsValidatedAndRewritesReferences()
    {
        var group = Node("Domain Users");
        var members = Flatten(_vm.RootObject!).Where(o => o.MemberOf.Contains("Domain Users")).ToList();
        _vm.SelectedNode = group;

        _vm.SelectedObjectName = "a,b";
        Assert.Equal("Domain Users", group.Data.Name);

        _vm.SelectedObjectName = "Utilisateurs du domaine";
        Assert.Equal("Utilisateurs du domaine", group.Data.Name);
        Assert.StartsWith("CN=Utilisateurs du domaine,", group.Data.DistinguishedName);
        Assert.NotEmpty(members);
        Assert.All(members, m => Assert.Contains("Utilisateurs du domaine", m.MemberOf));
    }

    [Fact]
    public void PastingTwice_GivesDistinctNames()
    {
        _vm.SelectedNode = Node("Domain Admins");
        _vm.CopyObjectCommand.Execute(null);
        var users = UsersContainer();

        _vm.SelectedNode = users;
        _vm.PasteObjectCommand.Execute(null);
        _vm.SelectedNode = users;
        _vm.PasteObjectCommand.Execute(null);

        var copies = users.Data.Children.Where(c => c.Name.StartsWith("Domain Admins (Copy)")).Select(c => c.Name).ToList();
        Assert.Equal(["Domain Admins (Copy)", "Domain Admins (Copy) 2"], copies);
    }

    [Fact]
    public void DeletingAGroup_RemovesTheMembershipsThatNamedIt()
    {
        Assert.Contains(Flatten(_vm.RootObject!), o => o.MemberOf.Contains("Domain Users"));
        _vm.SelectedNode = Node("Domain Users");

        _vm.DeleteObjectCommand.Execute(null);

        Assert.DoesNotContain(Flatten(_vm.RootObject!), o => o.MemberOf.Contains("Domain Users"));
    }

    [Fact]
    public void AfterUndo_ShowInTreeAndTheGraphFollowTheCurrentDomain()
    {
        var krbtgt = Node("krbtgt").Data;            // objet vu par une fenêtre ouverte avant Annuler
        _vm.ShowGraphViewCommand.Execute(null);
        _vm.SelectedNode = Node("Domain Users");
        _vm.ConfirmRenameCommand.Execute("Utilisateurs du domaine");

        _vm.UndoCommand.Execute(null);

        Assert.NotSame(krbtgt, Node("krbtgt").Data);
        _vm.SelectObject(krbtgt);
        Assert.Same(Node("krbtgt"), _vm.SelectedNode);
        Assert.Same(_vm.RootObject, _dialogs.LastGraph!.Root);
    }

    [Fact]
    public async Task Closing_AsksOnlyWhenTheDomainHasUnsavedChanges()
    {
        Assert.False(_vm.HasUnsavedChanges);
        Assert.True(await _vm.ConfirmCloseAsync());
        Assert.Equal(0, _dialogs.UnsavedAsked);

        _vm.SelectedNode = Node("Domain Users");
        _vm.ConfirmRenameCommand.Execute("Utilisateurs du domaine");
        Assert.True(_vm.HasUnsavedChanges);

        _dialogs.UnsavedAnswer = UnsavedChoice.Cancel;
        Assert.False(await _vm.ConfirmCloseAsync());
        _dialogs.UnsavedAnswer = UnsavedChoice.Save;
        _dialogs.SavePath = null;                         // sélecteur annulé : on reste
        Assert.False(await _vm.ConfirmCloseAsync());
        _dialogs.SavePath = TempFile(".smad-x.json");
        Assert.True(await _vm.ConfirmCloseAsync());
        Assert.False(_vm.HasUnsavedChanges);

        _vm.ConfirmRenameCommand.Execute("Domain Users");
        _dialogs.UnsavedAnswer = UnsavedChoice.Discard;
        Assert.True(await _vm.ConfirmCloseAsync());
    }

    [Fact]
    public void ConfirmRename_InvalidName_IsRefused()
    {
        var node = Node("Domain Admins");
        _vm.SelectedNode = node;

        _vm.ConfirmRenameCommand.Execute("a,b");

        Assert.Equal("Domain Admins", node.Data.Name);
    }

    [Fact]
    public void Search_HidesNonMatchingNodes()
    {
        _vm.SearchText = "krbtgt";

        Assert.True(Node("krbtgt").IsVisible);
        Assert.False(Node("Domain Admins").IsVisible);

        _vm.ClearSearchCommand.Execute(null);
        Assert.True(Node("Domain Admins").IsVisible);
    }

    [Fact]
    public async Task AddToGroup_OpensRelationsForSelectedObject()
    {
        _vm.SelectedNode = Node("krbtgt");

        await _vm.AddToGroupCommand.ExecuteAsync(null);

        Assert.NotNull(_dialogs.LastRelations);
    }

    [Fact]
    public async Task AddToGroup_WithoutSelection_OpensNothing()
    {
        _vm.SelectedNode = null;

        await _vm.AddToGroupCommand.ExecuteAsync(null);

        Assert.Null(_dialogs.LastRelations);
    }

    [Fact]
    public async Task WindowCommands_GoThroughDialogService()
    {
        _vm.ShowDelegationsCommand.Execute(null);
        await _vm.ShowSitesCommand.ExecuteAsync(null);
        await _vm.ShowTimelineCommand.ExecuteAsync(null);
        await _vm.ShowTierConfigurationCommand.ExecuteAsync(null);
        await _vm.ShowAboutCommand.ExecuteAsync(null);
        await _vm.ShowShortcutsCommand.ExecuteAsync(null);
        await _vm.ExportReportCommand.ExecuteAsync(null);
        _vm.ShowGraphViewCommand.Execute(null);

        Assert.Equal(
            ["Delegations:contoso.com", "Sites:3", "Timeline", "Tiers", "About", "Shortcuts", "Report:contoso.com", "Graph"],
            _dialogs.Opened);
    }

    /// <summary>
    /// La fenêtre des délégations n'est plus modale : elle suit le domaine affiché, et chaque délégation ajoutée ou
    /// retirée s'annule depuis la fenêtre principale.
    /// </summary>
    [Fact]
    public void Delegations_StayBesideTheMainWindow_AndEachChangeCanBeUndone()
    {
        _vm.ShowDelegationsCommand.Execute(null);
        var (getRoot, changed) = _dialogs.Delegations!.Value;
        var root = getRoot()!;
        Assert.Same(_vm.RootObject, root);

        var window = new DelegationsViewModel();
        window.Changed += changed;
        window.Refresh(root);
        window.SelectedOUNode = root;
        window.NewTrustee = "Undo-Test";
        window.NewCategory = RightCategory.PasswordReset;
        var before = root.Delegations.Count;
        window.AddDelegationCommand.Execute(null);
        Assert.Equal(before + 1, root.Delegations.Count);

        Assert.True(_vm.UndoCommand.CanExecute(null));
        _vm.UndoCommand.Execute(null);
        Assert.Equal(before, _vm.RootObject!.Delegations.Count);

        // Revenue dans la fenêtre des délégations, elle montre le domaine restauré
        window.Refresh(getRoot()!);
        Assert.Same(_vm.RootObject, Assert.Single(window.TreeRootItems));
        Assert.DoesNotContain(window.AllDelegations, d => d.TrusteeName == "Undo-Test");
    }
}
