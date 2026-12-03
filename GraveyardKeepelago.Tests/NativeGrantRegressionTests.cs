using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class NativeGrantRegressionTests
{
    // Independently checked native IDs from the Paper crafting/Paper production,
    // bee, lighting, engineering and soul-writing technology definitions.
    [Theory]
    [InlineData("ITEM_LEARN_CREATE_CLEAN_PAPER", "paper_bad")]
    [InlineData("ITEM_LEARN_CREATE_CLEAN_PAPER", "paper_from_herb")]
    [InlineData("ITEM_BP_BEEHIVE", "beegarden_table:p:beehouse_place")]
    [InlineData("ITEM_BP_LANTERN_NETWORK", "mining_builddesk::lantern_network")]
    [InlineData("ITEM_BP_WATER_PUMP", "mf_wood_builddesk::well_pump_place")]
    [InlineData("ITEM_LEARN_CREATE_BOOK_ORGAN_WORKBENCH", "book_hard_souls")]
    public void CorrectNativeRecipeStaysControlledUntilItsAPItemIsReceived(string itemKey, string nativeID)
    {
        var contract = ClientContractLoader.LoadDefault();
        var catalog = TechnologyCatalog.LoadDefault();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var checks = new TechnologyGameChecks(service, catalog, contract.Items.Values, []);
        Assert.Empty(checks.GetCrafts([nativeID]));
        Assert.Equal(["unmanaged_native_recipe"], checks.GetCrafts([nativeID, "unmanaged_native_recipe"]));

        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        var grant = Assert.IsType<UnlockGrant>(factory.Create(contract.Items[itemKey].Name, 0));
        Assert.Contains((GameModifications.PlayerUtilities.UnlockType.Craft, nativeID), grant.Unlocks);
    }

    [Fact]
    public void MissChainRelationTargetsHerActualNativeObjectID()
    {
        var contract = ClientContractLoader.LoadDefault();
        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        var grant = Assert.IsType<RelationGrant>(factory.Create(contract.Items["ITEM_MISS_CHAIN_HAPPINESS_10"].Name, 0));
        Assert.Equal("npc_mrs chain", grant.NpcID);
        Assert.Equal(10, grant.Amount);
    }

    [Fact]
    public void DisabledBetterSaveSoulDoesNotControlOrGrantTheOrganWorkbenchBook()
    {
        var contract = ClientContractLoader.LoadDefault();
        var catalog = TechnologyCatalog.LoadDefault();
        var dlcs = new Archipelago.DLCManager(Mock.Of<ILogger>(), []);
        var enabled = contract.Items.Values.Where(item => dlcs.IsContentEnabled(item.DLC)).ToArray();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var checks = new TechnologyGameChecks(service, catalog, enabled, []);
        Assert.Equal(["book_hard_souls"], checks.GetCrafts(["book_hard_souls"]));
        var factory = new ItemGrantFactory(enabled, Mock.Of<ILogger>());
        Assert.Null(factory.Create(contract.Items["ITEM_LEARN_CREATE_BOOK_ORGAN_WORKBENCH"].Name, 0));
    }
}
