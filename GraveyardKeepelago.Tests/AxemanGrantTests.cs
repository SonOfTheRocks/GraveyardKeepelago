using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using KaitoKid.Utilities.Interfaces;
using Moq;
using static GraveyardKeepelago.GameModifications.PlayerUtilities.UnlockType;

namespace GraveyardKeepelago.Tests;

public sealed class AxemanGrantTests
{
    [Fact]
    public void AxemanGrantsOnlyThePerkAndBigTreesBelongOnlyToTreeFellingStageTwo()
    {
        var contract = ClientContractLoader.LoadDefault();
        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        var axeman = Assert.IsType<UnlockGrant>(factory.Create(contract.Items["ITEM_PERK_AXEMAN"].Name, 0));
        Assert.Equal((Perk, "p_axeman"), Assert.Single(axeman.Unlocks));

        var tree = contract.Items["ITEM_LEARN_GATHERING_PROGRESSIVE_TREE_FELLING"];
        Assert.Equal((Work, "t_wood_small"), Assert.Single(Assert.IsType<UnlockGrant>(factory.Create(tree.Name, 0)).Unlocks));
        Assert.Equal((Work, "t_wood_big"), Assert.Single(Assert.IsType<UnlockGrant>(factory.Create(tree.Name, 1)).Unlocks));
        var owners = contract.Items.Values.Where(item => ItemGrantFactory.AllUnlocks(item.Grant)
            .Any(unlock => unlock.Type == Work && TechnologyGameChecks.Canonical(unlock.ID) == "t_wood_big"));
        Assert.Equal(tree.Name, Assert.Single(owners).Name);
    }

    [Fact]
    public void LegacyAxemanDoesNotGrantAnyWorkAndTreeFellingStillAdvancesInOrder()
    {
        var actions = new TestData.FakePlayerActions();
        var registry = new GKItemRegistry();
        new GKItemFactory(actions).BuildAll(registry);

        registry.GetPerk("Perk: Axeman").Apply();
        Assert.Equal((Perk, "p_axeman"), Assert.Single(actions.LastUnlocks));

        var tree = registry.GetRecipe("Gathering: Progressive Tree felling");
        tree.Apply();
        Assert.Equal((Work, "t_wood_small"), Assert.Single(actions.LastUnlocks));
        tree.Apply();
        Assert.Equal((Work, "t_wood_big"), Assert.Single(actions.LastUnlocks));
    }
}
