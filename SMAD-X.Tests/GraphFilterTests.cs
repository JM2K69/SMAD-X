using SMADX.Graph;
using SMADX.Models;
using SMADX.Services;
using SMADX.Services.Tiering;
using SMADX.ViewModels;

namespace SMADX.Tests;

/// <summary>
/// Les filtres du graphe des relations, sur tout domaine : l'héritage des GPO montré pour l'objet sélectionné, les
/// appartenances directes (transitives en option), les types d'objets et les tiers du domaine ouvert (quel que soit
/// le modèle), et le focus sur un objet et son voisinage.
/// </summary>
public class GraphFilterTests
{
    private static readonly DateTime Now = new(2026, 12, 5);

    public GraphFilterTests() => TierConfigurationService.Instance.ResetToDefaults();

    private static ADObject Domain(string? model)
    {
        var domain = new ADDataService().CreateFreshDomainStructure("corp.local");
        if (model is not null) TierModelService.Apply(domain, TierModelCatalog.Find(model)!, Now);
        return domain;
    }

    private static GraphBuilder Build(ADObject root, GraphFilter filter)
    {
        var builder = new GraphBuilder();
        builder.Build(root, filter);
        return builder;
    }

    [Fact]
    public void GpoInheritance_IsShownForTheSelectedObject_NotEverywhere()
    {
        var domain = Domain("hardenad");
        var everywhere = Build(domain, new GraphFilter { GpoInheritanceEverywhere = true });
        var selected = Build(domain, new GraphFilter());

        Assert.Contains(everywhere.Edges, e => e.Type == EdgeType.GpoInheritance);
        Assert.DoesNotContain(selected.Edges, e => e.Type == EdgeType.GpoInheritance);
        Assert.True(selected.Edges.Count * 5 < everywhere.Edges.Count, $"{selected.Edges.Count} arêtes, contre {everywhere.Edges.Count}");

        // Une OU sélectionnée montre les GPO qu'elle reçoit ; une GPO, les objets qui la reçoivent
        var ou = selected.Nodes.First(n => n.NodeType == ADObjectType.OrganizationalUnit && selected.InheritanceOf(n).Count > 0);
        Assert.All(selected.InheritanceOf(ou), e => Assert.Equal(ou, e.Source));
        var gpo = selected.InheritanceOf(ou)[0].Target;
        Assert.Contains(selected.InheritanceOf(gpo), e => e.Source == ou);
    }

    [Fact]
    public void AnEnforcedGpoLink_SaysSo_DirectAndInherited()
    {
        var builder = Build(Domain("hardenad"), new GraphFilter { GpoInheritanceEverywhere = true });
        var link = builder.Edges.First(e => e.Type == EdgeType.GpoLink && e.Enforced);
        var ordinary = builder.Edges.First(e => e.Type == EdgeType.GpoLink && e.Target.Label == "Default Domain Policy");
        var inherited = builder.Edges.First(e => e.Type == EdgeType.GpoInheritance && e.Enforced);

        Assert.EndsWith("(Enforced)", link.Label);
        Assert.False(ordinary.Enforced);
        Assert.DoesNotContain("Enforced", ordinary.Label);
        Assert.Equal($"{inherited.GpoName} (Enforced)", inherited.InheritedGpoLabel);
    }

    [Fact]
    public void Memberships_AreDirect_UnlessTransitiveIsAsked()
    {
        var domain = Domain("hardenad");
        int Count(GraphBuilder b) => b.Edges.Count(e => e.Type is EdgeType.MemberOf or EdgeType.GroupNesting);
        var direct = Count(Build(domain, new GraphFilter()));
        var transitive = Count(Build(domain, new GraphFilter { TransitiveMembership = true }));
        Assert.True(direct < transitive, $"{direct} directes, {transitive} transitives");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("microsoft")]
    [InlineData("hardenad")]
    public void TypesAndTiers_FilterAnyDomain(string? model)
    {
        var domain = Domain(model);
        var all = Build(domain, new GraphFilter());
        Assert.Contains("Tier 0", all.AvailableTiers);

        var noGpo = new GraphFilter();
        noGpo.HiddenTypes.Add(ADObjectType.Policy);
        Assert.DoesNotContain(Build(domain, noGpo).Nodes, n => n.NodeType == ADObjectType.Policy);

        var tier0 = new GraphFilter();
        foreach (var tier in all.AvailableTiers.Where(t => t != "Tier 0")) tier0.HiddenTiers.Add(tier);
        var onlyTier0 = Build(domain, tier0);
        Assert.NotEmpty(onlyTier0.Nodes);
        Assert.All(onlyTier0.Nodes, n => Assert.Equal("Tier 0", n.Tier));
    }

    [Fact]
    public void HardenAD_AddsItsLegacyTiers()
    {
        var tiers = Build(Domain("hardenad"), new GraphFilter()).AvailableTiers;
        Assert.Contains("Tier 1 Legacy", tiers);
        Assert.Contains("Tier 2 Legacy", tiers);
        Assert.Equal("", tiers[^1]);
    }

    [Fact]
    public void Focus_KeepsTheObjectAndItsNeighbours()
    {
        var domain = Domain("hardenad");
        var all = Build(domain, new GraphFilter());
        var admins = all.AllObjects.First(o => o.Label == "Domain Admins");

        var focus = Build(domain, new GraphFilter { FocusId = admins.Id, FocusDepth = 1 });
        Assert.Equal("Domain Admins", focus.FocusNode?.Label);
        Assert.True(focus.Nodes.Count < all.Nodes.Count);
        // Profondeur 1 : chaque nœud est l'objet du focus, ou lié à lui
        Assert.All(focus.Nodes, n => Assert.True(n == focus.FocusNode
            || focus.Edges.Any(e => e.Source == n && e.Target == focus.FocusNode || e.Target == n && e.Source == focus.FocusNode)));
        Assert.True(Build(domain, new GraphFilter { FocusId = admins.Id, FocusDepth = 2 }).Nodes.Count > focus.Nodes.Count);

        // L'objet du focus reste, même d'un type ou d'un tier masqué
        var hidden = new GraphFilter { FocusId = admins.Id };
        hidden.HiddenTypes.Add(ADObjectType.Group);
        Assert.Equal("Domain Admins", Build(domain, hidden).FocusNode?.Label);
    }

    [Fact]
    public void AttackPath_StaysWhole_WithFocusFiltersAndWithoutIsolatedObjects()
    {
        // Le chemin de la démonstration de la doc : GG-HelpDesk, propriétaire de Schema Admins, atteint le domaine.
        // La propriété n'est pas une arête du graphe : sans KeptIds, le focus et les filtres couperaient le chemin.
        var domain = new ADDataService().CreateSampleStructure();
        ADDataService.RestoreParentReferences(domain, null);
        static IEnumerable<ADObject> Flatten(ADObject o) => new[] { o }.Concat(o.Children.SelectMany(Flatten));
        Flatten(domain).First(o => o.Type == ADObjectType.Group && o.Name == "Schema Admins").Owner = "GG-HelpDesk";
        var path = new AttackPathsViewModel(() => domain, _ => { }, new NullDialogService()).Paths.First(p => p.Label == "GG-HelpDesk").Path;
        var ids = new[] { path.Start }.Concat(path.Steps.Select(s => s.To)).Where(n => n.Object != null).Select(n => n.Id).ToList();
        Assert.True(ids.Count >= 3);

        var vm = new GraphViewModel(() => domain, ids);
        Assert.False(vm.ShowIsolated);
        void AssertWhole(GraphFilter filter) => Assert.All(ids, id => Assert.Contains(Build(domain, filter).Nodes, n => n.Id == id));

        AssertWhole(vm.BuildFilter());
        vm.ShowGroups = false;
        AssertWhole(vm.BuildFilter());
        vm.ShowGroups = true;

        // Le focus sur le point de départ : le chemin entier, et peu d'objets en plus
        vm.UpdateObjects(Build(domain, vm.BuildFilter()).AllObjects);
        vm.SearchText = "GG-HelpDesk";
        vm.FocusSearchCommand.Execute(null);
        AssertWhole(vm.BuildFilter());
        Assert.True(Build(domain, vm.BuildFilter()).Nodes.Count < 10);

        // Sans chemin, le même focus garde le seul voisinage
        var plain = new GraphFilter { FocusId = ids[0] };
        Assert.DoesNotContain(Build(domain, plain).Nodes, n => n.Id == ids[^1]);
    }

    [Theory]
    [InlineData("contoso")]
    [InlineData("hardenad")]
    public void Layout_LeavesNoOverlappingNodes(string domainName)
    {
        var domain = domainName == "contoso" ? new ADDataService().CreateSampleStructure() : Domain("hardenad");
        var builder = Build(domain, new GraphFilter());
        new ForceSimulation(builder.Nodes, builder.Edges).Step(300);

        // Deux nœuds gardent entre leurs bords au moins la place d'un nom
        var nodes = builder.Nodes;
        for (var i = 0; i < nodes.Count; i++)
            for (var j = i + 1; j < nodes.Count; j++)
            {
                var distance = Math.Sqrt(Math.Pow(nodes[i].X - nodes[j].X, 2) + Math.Pow(nodes[i].Y - nodes[j].Y, 2));
                Assert.True(distance >= nodes[i].Radius + nodes[j].Radius,
                    $"{nodes[i].Label} et {nodes[j].Label} se chevauchent ({distance:0} < {nodes[i].Radius + nodes[j].Radius})");
            }
    }

    [Fact]
    public void List_ShowsTheDisplayedObjects_FilteredByName()
    {
        LocalizationService.Instance.SetLanguage("fr-FR");
        var domain = Domain("hardenad");
        var vm = new GraphViewModel(domain);
        var builder = Build(domain, vm.BuildFilter());
        vm.UpdateDisplayed(builder.Nodes);
        Assert.Equal(builder.Nodes.Count, vm.ListItems.Count);
        Assert.Equal(vm.ListItems.Select(i => i.Label).Order(StringComparer.CurrentCultureIgnoreCase), vm.ListItems.Select(i => i.Label));

        vm.ListFilter = "admins";
        Assert.NotEmpty(vm.ListItems);
        Assert.All(vm.ListItems, i => Assert.Contains("admins", i.Label, StringComparison.CurrentCultureIgnoreCase));
        Assert.Equal($"{vm.ListItems.Count} / {builder.Nodes.Count} objets", vm.ListCount);

        // Un rechargement garde le filtre de la liste
        vm.UpdateDisplayed(builder.Nodes);
        Assert.All(vm.ListItems, i => Assert.Contains("admins", i.Label, StringComparison.CurrentCultureIgnoreCase));
    }

    [Fact]
    public void ViewModel_FocusesBySearch_AndKeepsTierChoices()
    {
        var domain = Domain("hardenad");
        var vm = new GraphViewModel(domain);
        var builder = Build(domain, vm.BuildFilter());
        vm.UpdateTiers(builder.AvailableTiers);
        vm.UpdateObjects(builder.AllObjects);
        Assert.True(vm.HasTiers);

        vm.Tiers.First(t => t.Key == "Tier 2").IsChecked = false;
        Assert.Contains("Tier 2", vm.BuildFilter().HiddenTiers);
        vm.UpdateTiers(builder.AvailableTiers);
        Assert.False(vm.Tiers.First(t => t.Key == "Tier 2").IsChecked);

        vm.SearchText = "domain admins";
        vm.FocusSearchCommand.Execute(null);
        Assert.True(vm.IsFocused);
        Assert.Equal("Domain Admins", vm.SearchText);
        Assert.NotNull(vm.BuildFilter().FocusId);
        vm.ClearFocusCommand.Execute(null);
        Assert.Null(vm.BuildFilter().FocusId);

        vm.ShowGpos = false;
        Assert.Contains(ADObjectType.Policy, vm.BuildFilter().HiddenTypes);
    }
}
