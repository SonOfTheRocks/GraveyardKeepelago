using Archipelago.MultiClient.Net.Enums;
using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Technologies;

namespace GraveyardKeepelago.Tests;

public class QualityBadgeTests
{
    [Theory]
    [InlineData(0, "item_star_1")]
    [InlineData(1, "item_star_3")]
    [InlineData(2, "item_star_2")]
    [InlineData(3, "item_star_3")]
    [InlineData(4, "i_skull")]
    [InlineData(5, "item_star_3")]
    [InlineData(6, "item_star_2")]
    [InlineData(7, "item_star_3")]
    public void CategoryUsesReferencePriorityAndNativeAssets(int flags, string expected)
    {
        Assert.Equal(expected, RewardPreviewPresentation.CategorySpriteName((ItemFlags)flags));
        var icon = new object();
        Assert.Same(icon, RewardPreviewPresentation.CategoryIcon((ItemFlags)flags, name =>
        {
            Assert.Equal(expected, name);
            return icon;
        }));
    }

    [Fact]
    public void UnknownFlagsDoNotPretendToBeFillerOrAccessAssets()
        => Assert.Null(RewardPreviewPresentation.CategoryIcon<object>(null, _ => throw new Xunit.Sdk.XunitException("Unexpected lookup")));

    [Fact]
    public void UnavailableAssetsOmitOnlyTheCategory()
    {
        Assert.Null(RewardPreviewPresentation.CategoryIcon<object>(ItemFlags.Trap, _ => null!));
        Assert.Null(RewardPreviewPresentation.CategoryIcon<object>(ItemFlags.Trap, _ => throw new IOException()));
    }

    [Fact]
    public void BadgeAdjustmentRequiresTheExactCurrentPreviewIncludingAPFallbacks()
    {
        TechnologyRewardPreviews Feed() => new(TechnologyCatalog.LoadDefault(), new Dictionary<string, long>(), _ => true,
            _ => throw new Xunit.Sdk.XunitException("Badges must not scout"), _ => { });
        var feed = Feed(); var replacement = Feed();
        var data = new TechUnlock.TechUnlockData();
        RewardPreviewIcons.Mark(data, feed, false);
        Assert.True(RewardPreviewIcons.IsCurrentPreview(data, feed));
        Assert.False(RewardPreviewIcons.IsCurrentPreview(data, replacement));
        Assert.False(RewardPreviewIcons.IsCurrentPreview(data, null!));
        Assert.False(RewardPreviewIcons.IsCurrentPreview(new TechUnlock.TechUnlockData(), feed));
        Assert.False(RewardPreviewIcons.IsCurrentPreview(null!, feed));
        var stale = new TechUnlock.TechUnlockData(); RewardPreviewIcons.Mark(stale, null!, false);
        Assert.False(RewardPreviewIcons.IsCurrentPreview(stale, null!));
    }

    [Theory]
    [InlineData("i_skull", true)]
    [InlineData("i_skull(Clone)", true)]
    [InlineData("item_star_1", false)]
    [InlineData(null, false)]
    public void OnlyTheNativeSkullNeedsScaling(string? name, bool expected)
        => Assert.Equal(expected, QualityBadgeGeometry.IsTrapBadge(name!));

    [Theory]
    [InlineData(-16, -16, 16, 16, 1, 2, 16, 16)]
    [InlineData(-64, -64, 64, 64, 49, 50, 64, 64)]
    [InlineData(0, 0, 8, 7, 0, 0, 8, 7)]
    public void AtlasCanvasCannotEnlargeSkullBeyondNativeStar(float left, float bottom, float right,
        float top, float expectedLeft, float expectedBottom, float expectedRight, float expectedTop)
    {
        var target = QualityBadgeGeometry.StarReference(left, bottom, right, top, 15, 14, 1);
        Assert.Equal((expectedLeft, expectedBottom, expectedRight, expectedTop), target);
        var fit = QualityBadgeGeometry.FitRendered(left, bottom, right, top, target.Left, target.Bottom, target.Right, target.Top);
        Assert.True((right - left) * fit.Scale <= 15);
        Assert.True((top - bottom) * fit.Scale <= 14);
    }

    [Theory]
    [InlineData(0, 0, 24, 30, 0, 0, 15, 14)]
    [InlineData(40, 32, 64, 62, 60, 70, 75, 84)]
    [InlineData(-88, -96, -64, -66, -68, -58, -53, -44)]
    public void PackedSkullFitsVisibleStarAndKeepsTopRight(float left, float bottom, float right, float top,
        float starLeft, float starBottom, float starRight, float starTop)
    {
        var fit = QualityBadgeGeometry.FitRendered(left, bottom, right, top, starLeft, starBottom, starRight, starTop);
        Assert.InRange(fit.Scale, 0, 1);
        Assert.True((right - left) * fit.Scale <= starRight - starLeft);
        Assert.True((top - bottom) * fit.Scale <= starTop - starBottom + .00001f);
        Assert.Equal(starRight, right * fit.Scale + fit.X, 4);
        Assert.Equal(starTop, top * fit.Scale + fit.Y, 4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void InvalidRenderedBoundsKeepTheTransform(float width)
        => Assert.Equal((1f, 0f, 0f), QualityBadgeGeometry.FitRendered(0, 0, width, 30, 0, 0, 15, 14));

    [Fact]
    public void SmallBadgeIsNotEnlargedAndRecalculationDoesNotAccumulate()
    {
        var fit = QualityBadgeGeometry.FitRendered(0, 0, 8, 8, 0, 0, 15, 14);
        Assert.Equal(1, fit.Scale);
        Assert.Equal(fit, QualityBadgeGeometry.FitRendered(0, 0, 8, 8, 0, 0, 15, 14));
    }
}
