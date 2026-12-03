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
    [Theory]
    [InlineData("ITEM_LEARN_CREATE_WOODEN_GRAVE_FENCE", 0, "destroy_wd_fence")]
    [InlineData("ITEM_LEARN_CREATE_PROGRESSIVE_STONE_GRAVE_MARKER", 6, "destroy_grave_top_sculpt_stn_1")]
    [InlineData("ITEM_LEARN_CREATE_PROGRESSIVE_STONE_GRAVE_MARKER", 7, "destroy_grave_top_sculpt_stn_2")]
    public void GraveMaterialRecoveryIsControlledAndGrantedAtTheCorrectStage(string key, int stage, string nativeID)
    {
        var contract = ClientContractLoader.LoadDefault();
        var catalog = TechnologyCatalog.LoadDefault();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var checks = new TechnologyGameChecks(service, catalog, contract.Items.Values, []);
        Assert.Empty(checks.GetCrafts([nativeID]));
        var grant = Assert.IsType<UnlockGrant>(new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>())
            .Create(contract.Items[key].Name, stage));
        Assert.Contains(grant.Unlocks, unlock => unlock.Type == GameModifications.PlayerUtilities.UnlockType.Craft
            && TechnologyGameChecks.Canonical(unlock.ID) == nativeID);
    }

    // Independently checked native IDs from the Paper crafting/Paper production,
    // bee, lighting, engineering and soul-writing technology definitions.
    [Theory]
    [InlineData("ITEM_LEARN_CREATE_CLEAN_PAPER", "paper_bad")]
    [InlineData("ITEM_LEARN_CREATE_CLEAN_PAPER", "paper_from_herb")]
    [InlineData("ITEM_BP_BEEHIVE", "beegarden_table:p:beehouse_place")]
    [InlineData("ITEM_BP_LANTERN_NETWORK", "mining_builddesk::lantern_network")]
    [InlineData("ITEM_BP_WATER_PUMP", "mf_wood_builddesk::well_pump_place")]
    [InlineData("ITEM_LEARN_CREATE_BOOK_ORGAN_WORKBENCH", "book_hard_souls")]
    // Native first character is CYRILLIC SMALL LETTER ES, not Latin c.
    [InlineData("ITEM_LEARN_CREATE_CHEESE_PATTY", "\u0441heese_patty")]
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
    public void LatinAPNameAndExactNativeCheeseIDAlsoWorkInTheLegacyRegistry()
    {
        var actions = new TestData.FakePlayerActions();
        var registry = new GKItemRegistry();
        new GKItemFactory(actions).BuildAll(registry);
        registry.GetRecipe("Create: Cheese patty").Apply();
        Assert.Equal([(GameModifications.PlayerUtilities.UnlockType.Craft, "\u0441heese_patty")], actions.LastUnlocks);
    }

    [Fact]
    public void DisabledGameOfCroneDoesNotControlOrGrantCheesePatties()
    {
        var contract = ClientContractLoader.LoadDefault();
        var dlcs = new Archipelago.DLCManager(Mock.Of<ILogger>(), []);
        var enabled = contract.Items.Values.Where(item => dlcs.IsContentEnabled(item.DLC)).ToArray();
        var catalog = TechnologyCatalog.LoadDefault();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var checks = new TechnologyGameChecks(service, catalog, enabled, []);
        Assert.Equal(["\u0441heese_patty"], checks.GetCrafts(["\u0441heese_patty"]));
        Assert.Null(new ItemGrantFactory(enabled, Mock.Of<ILogger>()).Create("Create: Cheese patty", 0));
    }

    [Fact]
    public void NativeTechnologySpellingDoesNotLeakIntoAPLocationNames()
    {
        var technology = TechnologyCatalog.LoadDefault().Definitions["\u0421omfort of faith"];
        Assert.All(technology.Locations, name => Assert.DoesNotContain('\u0421', name));
        var cheese = ClientContractLoader.LoadDefault().Items["ITEM_LEARN_CREATE_CHEESE_PATTY"];
        Assert.Equal("Create: Cheese patty", cheese.Name);
        Assert.DoesNotContain("cheese_patty", cheese.Grant.CraftIDs);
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
