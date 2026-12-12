using GraveyardKeepelago.Items.Notifications;

namespace GraveyardKeepelago.Tests;

public sealed class ItemNotificationMotionTests
{
    private static ItemNotificationQueue.VisibleReceipt Receipt(string text = "same") => new(new ItemNotification(text));

    [Fact]
    public void NewReceiptStartsAtItsTargetAndExistingReceiptsFollowTheirOwnPositions()
    {
        var first = Receipt(); var second = Receipt(); var third = Receipt(); var motion = new ItemNotificationMotion();
        motion.Update([first, second], [0, 40, 0, 0], 0);
        motion.Update([first, second, third], [0, 40, 80, 0], 0);
        Assert.Equal(0, motion.Position(0)); // new third
        Assert.Equal(0, motion.Position(1)); // second was in row zero
        Assert.Equal(40, motion.Position(2)); // first was in row one
        motion.Update([first, second, third], [0, 40, 80, 0], 0.1f);
        Assert.InRange(motion.Position(1), 0.01f, 39.99f);
        Assert.InRange(motion.Position(2), 40.01f, 79.99f);
        Assert.Equal(40, motion.Position(2) - motion.Position(1), 4);
    }

    [Fact]
    public void SurvivingReceiptKeepsItsPositionWhenEarlierRowsDisappear()
    {
        var first = Receipt("old"); var second = Receipt("second"); var third = Receipt("new");
        var motion = new ItemNotificationMotion();
        motion.Update([first, second, third], [0, 40, 80, 0], 0);
        // Reorder/replace pooled rows while retaining receipt identities.
        motion.Update([first, third], [0, 40, 0, 0], 0);
        Assert.Equal(0, motion.Position(0)); Assert.Equal(80, motion.Position(1));
        motion.Update([first, third], [0, 40, 0, 0], 0.1f);
        Assert.InRange(motion.Position(1), 40.01f, 79.99f);
    }

    [Fact]
    public void ReflowMovesTowardNewTargetsWithoutOvershooting()
    {
        var first = Receipt(); var second = Receipt(); var motion = new ItemNotificationMotion();
        motion.Update([first, second], [0, 40, 0, 0], 0);
        motion.Update([first, second], [0, 120, 0, 0], 0.05f);
        Assert.InRange(motion.Position(1), 40.01f, 119.99f);
        motion.Update([first, second], [0, 20, 0, 0], 0.05f);
        Assert.InRange(motion.Position(1), 20.01f, 119.99f);
        motion.Update([first, second], [0, 20, 0, 0], 10);
        Assert.Equal(20, motion.Position(1));
    }

    [Fact]
    public void EqualTotalElapsedTimeHasTheSameResultAcrossFrameRates()
    {
        var first = Receipt(); var second = Receipt();
        var single = new ItemNotificationMotion(); var split = new ItemNotificationMotion();
        foreach (var motion in new[] { single, split }) motion.Update([first, second], [0, 40, 0, 0], 0);
        single.Update([first, second], [0, 100, 0, 0], 0.1f);
        for (var frame = 0; frame < 10; frame++) split.Update([first, second], [0, 100, 0, 0], 0.01f);
        Assert.Equal(single.Position(1), split.Position(1), 4);
    }

    [Theory]
    [InlineData(0)] [InlineData(-1)]
    public void NonpositiveElapsedTimeDoesNotAdvanceExistingMovement(float elapsed)
    {
        var first = Receipt(); var second = Receipt(); var motion = new ItemNotificationMotion();
        motion.Update([first, second], [0, 40, 0, 0], 0);
        motion.Update([first, second], [0, 100, 0, 0], elapsed);
        Assert.Equal(40, motion.Position(1));
    }

    [Fact]
    public void EmptyFeedReleasesOldPositionsAndReplacementReceiptsStartFresh()
    {
        var first = Receipt(); var second = Receipt(); var motion = new ItemNotificationMotion();
        motion.Update([first, second], [0, 100, 0, 0], 0);
        motion.Update([], [0, 0, 0, 0], 0);
        motion.Update([first, second], [0, 40, 0, 0], 0);
        Assert.Equal(40, motion.Position(1));
        motion.Update([Receipt(), Receipt()], [0, 75, 0, 0], 0);
        Assert.Equal(75, motion.Position(1));
    }
}
