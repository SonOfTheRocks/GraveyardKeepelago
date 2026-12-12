using GraveyardKeepelago.Items.Notifications;

namespace GraveyardKeepelago.Tests;

public class ConnectionLossNotificationsTests
{
    [Fact]
    public void OneNoticePerOutageOnlyAfterConnectedBoundSave()
    {
        var notices = new ConnectionLossNotifications();
        var save = new object();
        notices.Observe(null!, false);
        notices.Observe(null!, true);
        notices.Observe(save, false);
        Assert.Equal(0, notices.Queue.PendingCount);
        notices.Observe(save, true);
        for (var i = 0; i < 100; i++) notices.Observe(save, false);
        Assert.Equal(1, notices.Queue.PendingCount);
        notices.Queue.Update(0, true);
        var receipt = Assert.Single(notices.Queue.Visible);
        Assert.Equal("Archipelago\nConnection lost. Open Connection in the pause menu to reconnect.", receipt.Text);
        Assert.Contains("Connection lost.", receipt.Notification.HudText);
        for (var i = 0; i < 200; i++) { notices.Queue.Update(.1f, true); notices.Observe(save, false); }
        Assert.Empty(notices.Queue.Visible);
        Assert.Equal(0, notices.Queue.PendingCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReconnectionClearsPendingOrVisibleNoticeAndRearmsTheNextOutage(bool visible)
    {
        var notices = new ConnectionLossNotifications(); var save = new object();
        notices.Observe(save, true); notices.Observe(save, false);
        if (visible) notices.Queue.Update(0, true);
        notices.Observe(save, true);
        Assert.Empty(notices.Queue.Visible);
        Assert.Equal(0, notices.Queue.PendingCount);
        notices.Observe(save, false);
        Assert.Equal(1, notices.Queue.PendingCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DifferentSaveCannotInheritPendingOrVisibleNotice(bool visible)
    {
        var notices = new ConnectionLossNotifications(); var original = new object(); var next = new object();
        notices.Observe(original, true); notices.Observe(original, false);
        if (visible) notices.Queue.Update(0, true);
        notices.Observe(next, false);
        Assert.Empty(notices.Queue.Visible);
        Assert.Equal(0, notices.Queue.PendingCount);
        notices.Observe(next, true); notices.Observe(next, false);
        Assert.Equal(1, notices.Queue.PendingCount);
    }

    [Fact]
    public void LeavingSaveAndExplicitCleanupResetOutageState()
    {
        var notices = new ConnectionLossNotifications(); var save = new object();
        notices.Observe(save, true);
        notices.Observe(null!, false);
        notices.Observe(save, false);
        Assert.Equal(0, notices.Queue.PendingCount);
        notices.Observe(save, true); notices.Observe(save, false);
        notices.Queue.Update(0, true);
        notices.Clear(); notices.Observe(save, false);
        Assert.Empty(notices.Queue.Visible);
        Assert.Equal(0, notices.Queue.PendingCount);
    }

    [Fact]
    public void HiddenNoticeWaitsWithoutAgingUntilHudCanShow()
    {
        var notices = new ConnectionLossNotifications(); var save = new object();
        notices.Observe(save, true); notices.Observe(save, false);
        notices.Queue.Update(30, false);
        Assert.Equal(1, notices.Queue.PendingCount);
        notices.Queue.Update(0, true);
        notices.Queue.Update(30, false);
        Assert.Equal(0, Assert.Single(notices.Queue.Visible).Age);
    }
}
