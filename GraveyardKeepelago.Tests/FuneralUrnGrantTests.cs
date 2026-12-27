using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Logic;
using KaitoKid.Utilities.Interfaces;
using Moq;
using static GraveyardKeepelago.GameModifications.PlayerUtilities.UnlockType;

namespace GraveyardKeepelago.Tests;

public sealed class FuneralUrnGrantTests
{
    [Theory]
    [InlineData("ITEM_LEARN_CREATE_CERAMIC_FUNERAL_URN", "Create: Ceramic funeral urn", "funeral_urn_1")]
    [InlineData("ITEM_LEARN_CREATE_PORCELAIN_FUNERAL_URN", "Create: Porcelain funeral urn", "funeral_urn_2")]
    public void UrnGrantMatchesTheNativeMaterialAndOutput(string key, string name, string nativeID)
    {
        // Native Corpses burning / Corpses burning 2 and craft_data outputs.
        var contract = ClientContractLoader.LoadDefault();
        var factory = new ItemGrantFactory(contract.Items.Values, Mock.Of<ILogger>());
        var grant = Assert.IsType<UnlockGrant>(factory.Create(contract.Items[key].Name, 0));
        Assert.Equal((Craft, nativeID), Assert.Single(grant.Unlocks));

        var actions = new TestData.FakePlayerActions();
        var registry = new GKItemRegistry();
        new GKItemFactory(actions).BuildAll(registry);
        registry.GetRecipe(name).Apply();
        Assert.Equal((Craft, nativeID), Assert.Single(actions.LastUnlocks));
    }
}
