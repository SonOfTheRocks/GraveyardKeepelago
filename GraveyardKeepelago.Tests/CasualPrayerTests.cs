using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Technologies;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public class CasualPrayerTests
{
    [Fact]
    public void CasualPrayerDeliveryUsesTheNativeSermonBook()
    {
        var prayer = ClientContractLoader.LoadDefault().Items["ITEM_CASUAL_PRAYER"];

        Assert.Equal("game_item", prayer.Grant.Type);
        Assert.Equal("b_empty", prayer.Grant.ItemID);
        var factory = new ItemGrantFactory([prayer], Mock.Of<ILogger>());
        Assert.Equal("b_empty", Assert.IsType<PhysicalItemGrant>(factory.Create(prayer.Name, 0)).ItemID);
    }

    [Fact]
    public void CasualPrayerPreviewUsesTheSameNativeItemAsDelivery()
    {
        var contract = ClientContractLoader.LoadDefault();
        var policy = new RewardPreviewIconPolicy(contract, "Graveyard Keeper", _ => true);
        var placement = new RewardPlacement
        {
            Item = contract.Items["ITEM_CASUAL_PRAYER"].Name,
            Game = "Graveyard Keeper",
        };

        Assert.Equal(("item", "b_empty"), Assert.Single(policy.Candidates(placement)));
    }
}
