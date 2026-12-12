using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Technologies;
using GraveyardKeepelago.Logic;

namespace GraveyardKeepelago.Tests;

public class NpcResearchIconPlacementTests
{
    [Theory]
    [InlineData(25, 2.5f)]
    [InlineData(32, 3)]
    [InlineData(40, 4)]
    [InlineData(48, 5)]
    public void NpcMovesDownByHalfThePreviousOffsetForItsIconSize(float height, float distance)
    {
        const float original = 3;
        var positioned = NpcResearchIconPlacement.PositionY(original, height, true, true);
        Assert.Equal(original - distance, positioned);
        Assert.True(positioned < original);
        Assert.True(original - positioned < height / 8);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void DialogPortraitsAndNonNpcRewardsKeepTheirNativePosition(bool tree, bool npc)
        => Assert.Equal(7, NpcResearchIconPlacement.PositionY(7, 40, tree, npc));

    [Fact]
    public void RedrawsDoNotAccumulateOffsetAndReusedRowsReturnToTheirOriginalPosition()
    {
        const float original = 5;
        var firstDraw = NpcResearchIconPlacement.PositionY(original, 40, true, true);
        for (var redraw = 0; redraw < 20; redraw++)
            Assert.Equal(firstDraw, NpcResearchIconPlacement.PositionY(original, 40, true, true));
        Assert.Equal(original, NpcResearchIconPlacement.PositionY(original, 40, true, false));
        Assert.Equal(firstDraw, NpcResearchIconPlacement.PositionY(original, 40, true, true));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidIconSizeDoesNotMoveTheCharacter(float height)
        => Assert.Equal(4, NpcResearchIconPlacement.PositionY(4, height, true, true));

    [Theory]
    [InlineData("Graveyard Keeper", "relation", true)]
    [InlineData("Other game", "relation", false)]
    [InlineData("Graveyard Keeper", "permanent_buff", false)]
    [InlineData("Graveyard Keeper", "game_item", false)]
    public void OnlyEnabledLocalRelationGrantsQualify(string game, string type, bool expected)
    {
        var contract = new ClientContract { Items = new() { ["reward"] = new ClientContractItem
            { Name = "Reward", DLC = "BASE_GAME", Grant = new ClientContractGrant { Type = type } } } };
        var policy = new RewardPreviewIconPolicy(contract, "Graveyard Keeper", _ => true);
        Assert.Equal(expected, policy.IsLocalRelation(new RewardPlacement { Game = game, Item = "Reward" }));
        Assert.False(policy.IsLocalRelation(null!));
        Assert.False(policy.IsLocalRelation(new RewardPlacement { Game = game, Item = "Unknown" }));
        Assert.False(new RewardPreviewIconPolicy(contract, "Graveyard Keeper", _ => false)
            .IsLocalRelation(new RewardPlacement { Game = game, Item = "Reward" }));
    }

    [Fact]
    public void ExactSharedNpcNamesQualifyWithoutChangingNativeIds()
    {
        var contract = ClientContractLoader.LoadDefault();
        var item = contract.Items["ITEM_MISS_CHAIN_HAPPINESS_10"];
        var policy = new RewardPreviewIconPolicy(contract, "Graveyard Keeper", _ => true);
        Assert.True(policy.IsLocalRelation(new RewardPlacement { Game = "Graveyard Keeper", Item = item.Name }));
        Assert.Equal("npc_mrs chain", item.Grant.NpcID);
    }

    [Fact]
    public void RelationAndBuffMarkersRemainSeparateAndRejectStaleFeeds()
    {
        TechnologyRewardPreviews Feed() => new(TechnologyCatalog.LoadDefault(), new Dictionary<string, long>(), _ => true,
            _ => throw new Xunit.Sdk.XunitException("Positioning must not fetch placements"), _ => { });
        var feed = Feed(); var replacement = Feed();
        var relation = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(relation, feed, false, true);
        Assert.True(RewardPreviewIcons.IsCurrentRelation(relation, feed));
        Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(relation, feed));
        Assert.False(RewardPreviewIcons.IsCurrentRelation(relation, replacement));
        Assert.False(RewardPreviewIcons.IsCurrentRelation(relation, null!));
        var buff = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(buff, feed, true);
        Assert.True(RewardPreviewIcons.IsCurrentPermanentBuff(buff, feed));
        Assert.False(RewardPreviewIcons.IsCurrentRelation(buff, feed));
        var fallback = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(fallback, feed, false);
        Assert.True(RewardPreviewIcons.IsPreview(fallback)); Assert.False(RewardPreviewIcons.IsCurrentRelation(fallback, feed));
        Assert.False(RewardPreviewIcons.IsCurrentRelation(new TechUnlock.TechUnlockData(), feed));
        Assert.False(RewardPreviewIcons.IsCurrentRelation(null!, feed));
    }
}
