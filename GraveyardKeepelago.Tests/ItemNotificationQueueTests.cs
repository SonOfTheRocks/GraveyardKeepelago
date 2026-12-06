using GraveyardKeepelago.Items.Notifications;

namespace GraveyardKeepelago.Tests;

public sealed class ItemNotificationQueueTests
{
    [Fact]
    public void MessagesRemainOrderedAndVisibleCountIsBounded()
    {
        var queue = new ItemNotificationQueue();
        for (var i = 0; i < 8; i++) queue.Enqueue("Item " + i);
        Advance(queue, 6);
        Assert.Equal(Enumerable.Range(0, 4).Select(i => "You received:\nItem " + i),
            queue.Visible.Select(receipt => receipt.Text));
        Assert.Equal(4, queue.PendingCount);
        Advance(queue, 6);
        Assert.DoesNotContain(queue.Visible, receipt => receipt.Text == "You received:\nItem 0");
        Assert.True(queue.Visible.Count <= ItemNotificationQueue.Capacity);
    }

    [Fact]
    public void HiddenMessagesDoNotAgeOrLeaveThePendingQueue()
    {
        var queue = new ItemNotificationQueue();
        queue.Enqueue("First");
        queue.Update(30, false);
        Assert.Empty(queue.Visible);
        Assert.Equal(1, queue.PendingCount);
        queue.Update(0, true);
        queue.Enqueue("Second");
        queue.Update(30, false);
        Assert.Equal(0, Assert.Single(queue.Visible).Age);
        Assert.Equal(1, queue.PendingCount);
        // Frame stalls cannot expire unseen messages or release a whole batch.
        queue.Update(30, true);
        Assert.InRange(Assert.Single(queue.Visible).Age, 0, 0.1f);
        Assert.Equal(1, queue.PendingCount);
    }

    [Fact]
    public void ClearDropsPendingAndVisibleMessagesAndResetsPacing()
    {
        var queue = new ItemNotificationQueue();
        queue.Enqueue("Old");
        queue.Update(0, true);
        queue.Enqueue("Also old");
        queue.Clear();
        Assert.Empty(queue.Visible);
        Assert.Equal(0, queue.PendingCount);
        queue.Enqueue("New");
        queue.Update(0, true);
        Assert.Equal("You received:\nNew", Assert.Single(queue.Visible).Text);
    }

    [Fact]
    public void LargeInitialBatchKeepsTheMostRecentPendingMessages()
    {
        var queue = new ItemNotificationQueue();
        for (var i = 0; i < 1000; i++) queue.Enqueue("Item " + i);
        Assert.Equal(ItemNotificationQueue.PendingLimit, queue.PendingCount);
        queue.Update(0, true);
        Assert.Equal("You received:\nItem " + (1000 - ItemNotificationQueue.PendingLimit),
            Assert.Single(queue.Visible).Text);
    }

    [Fact]
    public void MessagesFadeAndExpireAfterReadableTime()
    {
        var queue = new ItemNotificationQueue();
        queue.Enqueue("Crème [FF0000]");
        queue.Update(0, true);
        var receipt = Assert.Single(queue.Visible);
        Assert.Equal("You received:\nCrème [FF0000]", receipt.Text);
        Assert.Equal(0, receipt.Opacity);
        Advance(queue, 1);
        Assert.Equal(1, receipt.Opacity);
        Advance(queue, 9.5f);
        Assert.InRange(receipt.Opacity, 0.1f, 0.9f);
        Advance(queue, 1);
        Assert.Empty(queue.Visible);
    }

    private static void Advance(ItemNotificationQueue queue, float seconds)
    {
        for (var i = 0; i < (int)Math.Round(seconds * 10); i++) queue.Update(0.1f, true);
    }
}
