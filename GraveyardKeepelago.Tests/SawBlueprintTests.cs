using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Logic;
using KaitoKid.Utilities.Interfaces;
using Moq;
using static GraveyardKeepelago.GameModifications.PlayerUtilities.UnlockType;

namespace GraveyardKeepelago.Tests;

public sealed class SawBlueprintTests
{
    [Theory]
    [InlineData("ITEM_BP_PROGRESSIVE_SAW", 0, "mf_wood_builddesk:p:mf_beam_gantry_1_place")]
    [InlineData("ITEM_BP_PROGRESSIVE_SAW", 1, "mf_wood_builddesk:p:mf_saw_1_place")]
    [InlineData("ITEM_BP_TIMBER_STOCKPILE", 0, "mf_wood_builddesk:p:mf_timber_1_place")]
    public void EmbeddedBlueprintGrantsTheCorrectNativeRecipe(string key, int previousReceipts, string nativeID)
    {
        var contract = ClientContractLoader.LoadDefault();
        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        var grant = Assert.IsType<UnlockGrant>(factory.Create(contract.Items[key].Name, previousReceipts));

        Assert.Equal((Craft, nativeID), Assert.Single(grant.Unlocks));
    }

    [Fact]
    public void LegacyRegistryUnlocksSawhorseThenCircularSaw()
    {
        var actions = new TestData.FakePlayerActions();
        var registry = new GKItemRegistry();
        new GKItemFactory(actions).BuildAll(registry);
        var saw = registry.GetRecipe("Blueprint: Progressive Saw");

        saw.Apply();
        Assert.Equal((Craft, "mf_wood_builddesk:p:mf_beam_gantry_1_place"), Assert.Single(actions.LastUnlocks));
        saw.Apply();
        Assert.Equal((Craft, "mf_wood_builddesk:p:mf_saw_1_place"), Assert.Single(actions.LastUnlocks));
        registry.GetRecipe("Blueprint: Timber stockpile").Apply();
        Assert.Equal((Craft, "mf_wood_builddesk:p:mf_timber_1_place"), Assert.Single(actions.LastUnlocks));
    }
}
