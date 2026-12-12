using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Technologies;
using GraveyardKeepelago.Logic;

namespace GraveyardKeepelago.Tests;

public class BuffResearchIconTests
{
    [Theory]
    [InlineData(32, 32, 26, 26, 1, 26, 26)]
    [InlineData(64, 64, 26, 26, 1, 26, 26)]
    [InlineData(16, 16, 26, 26, 1, 16, 16)]
    [InlineData(32, 16, 26, 26, 1, 16, 16)]
    [InlineData(32, 32, 26, 13, 1, 26, 13)]
    [InlineData(32, 32, 26, 26, 2, 32, 32)]
    public void BuffsKeepNativePixelSizeAndNeverExceedTheirIconBox(float boxW, float boxH, float spriteW,
        float spriteH, float pixels, float expectedW, float expectedH)
    {
        var fit = BuffResearchIconGeometry.Fit(boxW, boxH, spriteW, spriteH, pixels, .5f, .5f);
        Assert.Equal(expectedW, fit.Width);
        Assert.Equal(expectedH, fit.Height);
        Assert.Equal(0, fit.X);
        Assert.Equal(0, fit.Y);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.5f)]
    [InlineData(1)]
    public void ResizingPreservesTheIconCenterForEveryPivot(float pivot)
    {
        var fit = BuffResearchIconGeometry.Fit(32, 32, 26, 26, 1, pivot, pivot);
        Assert.Equal((.5f - pivot) * 32, fit.X + (.5f - pivot) * fit.Width);
        Assert.Equal((.5f - pivot) * 32, fit.Y + (.5f - pivot) * fit.Height);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void UnavailableSpriteDimensionsLeaveTheWidgetAlone(float width)
        => Assert.Equal((32f, 32f, 0f, 0f), BuffResearchIconGeometry.Fit(32, 32, width, 26, 1, .5f, .5f));

    [Theory]
    [InlineData("Graveyard Keeper", "permanent_buff", true)]
    [InlineData("Other game", "permanent_buff", false)]
    [InlineData("Graveyard Keeper", "game_item", false)]
    [InlineData("Graveyard Keeper", "relation", false)]
    public void OnlyLocalPermanentBuffPreviewsAreResized(string game, string type, bool expected)
    {
        var definitions = new Dictionary<string, ClientContractItem>
        { ["Reward"] = new() { Name = "Reward", DLC = "BASE_GAME", Grant = new ClientContractGrant { Type = type } } };
        var policy = new RewardPreviewIconPolicy(new ClientContract { Items = definitions }, "Graveyard Keeper", _ => true);
        Assert.Equal(expected, policy.IsLocalPermanentBuff(new RewardPlacement { Game = game, Item = "Reward" }));
        Assert.False(policy.IsLocalPermanentBuff(null!));
        Assert.False(policy.IsLocalPermanentBuff(new RewardPlacement { Game = game, Item = "Unknown" }));
    }

    [Fact]
    public void DisabledBuffDefinitionsCannotBecomeSizedPreviews()
    {
        var contract = ClientContractLoader.LoadDefault();
        var policy = new RewardPreviewIconPolicy(contract, "Graveyard Keeper", _ => false);
        foreach (var item in contract.Items.Values.Where(item => item.Grant.Type == "permanent_buff"))
            Assert.False(policy.IsLocalPermanentBuff(new RewardPlacement { Item = item.Name, Game = "Graveyard Keeper" }));
    }

    [Fact]
    public void NativeBuffMarkerOnlyAppliesToItsExactCurrentFeed()
    {
        TechnologyRewardPreviews Feed() => new(TechnologyCatalog.LoadDefault(), new Dictionary<string, long>(), _ => true,
            _ => throw new Xunit.Sdk.XunitException("Sizing must not fetch placements"), _ => { });
        var original = Feed(); var replacement = Feed();
        var buff = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(buff, original, true);
        Assert.True(RewardPreviewIcons.IsPreview(buff));
        Assert.True(RewardPreviewIcons.IsCurrentPermanentBuff(buff, original));
        Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(buff, replacement));
        Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(buff, null!));
        var fallback = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(fallback, original, false);
        Assert.True(RewardPreviewIcons.IsPreview(fallback)); Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(fallback, original));
        Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(new TechUnlock.TechUnlockData(), original));
        Assert.False(RewardPreviewIcons.IsCurrentPermanentBuff(null!, original));
    }
}
