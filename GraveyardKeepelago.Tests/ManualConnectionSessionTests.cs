using GraveyardKeepelago.Archipelago;

namespace GraveyardKeepelago.Tests;

public class ManualConnectionSessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LoadingOrCreatingSaveWithoutMenuConnectDoesNotActivateAp(bool socketConnected)
    {
        var session = new ManualConnectionSession();
        var applied = 0;
        Assert.False(session.TryEnterSave(new object(), socketConnected, () => applied++));
        Assert.Equal(0, applied);
    }

    [Fact]
    public void ExplicitConnectAllowsSaveInitializationAndItems()
    {
        var session = new ManualConnectionSession();
        var initialized = 0;
        session.ConnectedFromMenu();
        Assert.True(session.TryEnterSave(new object(), true, () => initialized++));
        Assert.Equal(1, initialized);
    }

    [Fact]
    public void DisconnectThenLoadDoesNotReactivateAp()
    {
        var session = new ManualConnectionSession();
        session.ConnectedFromMenu();
        session.Clear();
        Assert.False(session.TryEnterSave(new object(), true, () => Assert.Fail("Disconnected session activated AP")));
    }

    [Fact]
    public void LostConnectionDoesNotActivateSaveButExplicitReconnectCan()
    {
        var session = new ManualConnectionSession();
        session.ConnectedFromMenu();
        Assert.False(session.TryEnterSave(new object(), false, () => Assert.Fail("Disconnected save initialized")));
        session.ConnectedFromMenu();
        var initialized = false;
        Assert.True(session.TryEnterSave(new object(), true, () => initialized = true));
        Assert.True(initialized);
    }

    [Fact]
    public void RepeatedLoadAndReconnectDoNotInitializeTheSameSaveTwice()
    {
        var session = new ManualConnectionSession();
        var save = new object();
        var initialized = 0;
        session.ConnectedFromMenu();
        Assert.True(session.TryEnterSave(save, true, () => initialized++));
        Assert.True(session.IsInGame);
        Assert.True(session.IsCurrentSave(save));
        Assert.False(session.TryEnterSave(save, false, () => initialized++));
        Assert.True(session.IsInGame); // A temporary disconnect keeps this save locked to the session.
        Assert.True(session.TryEnterSave(save, true, () => initialized++));
        Assert.Equal(1, initialized);
    }

    [Fact]
    public void LeavingSaveClearsActiveStateAndAllowsReload()
    {
        var session = new ManualConnectionSession();
        var save = new object();
        var initialized = 0;
        session.ConnectedFromMenu();
        session.TryEnterSave(save, true, () => initialized++);
        session.LeaveSave();
        Assert.False(session.IsInGame);
        Assert.False(session.IsCurrentSave(save));
        Assert.True(session.TryEnterSave(save, true, () => initialized++));
        Assert.Equal(2, initialized);
    }

    [Fact]
    public void SaveSwitchRevokesPreviousSaveBeforeInitializingReplacement()
    {
        var session = new ManualConnectionSession();
        var first = new object();
        var second = new object();
        session.ConnectedFromMenu();
        session.TryEnterSave(first, true, () => { });
        Assert.True(session.TryEnterSave(second, true, () =>
        {
            Assert.False(session.IsInGame);
            Assert.False(session.IsCurrentSave(first));
        }));
        Assert.False(session.IsCurrentSave(first));
        Assert.True(session.IsCurrentSave(second));
    }

    [Fact]
    public void FailedSaveBindingDoesNotActivateSaveAndCanBeRetried()
    {
        var session = new ManualConnectionSession();
        var save = new object();
        session.ConnectedFromMenu();
        Assert.Throws<InvalidOperationException>(() => session.TryEnterSave(save, true,
            () => throw new InvalidOperationException("Save belongs to another slot")));
        Assert.False(session.IsInGame);
        Assert.True(session.TryEnterSave(save, true, () => { }));
        session.Clear();
        Assert.False(session.IsInGame);
        Assert.False(session.TryEnterSave(save, true, () => Assert.Fail("Cleared connection activated a save")));
    }

    [Fact]
    public void MissingSaveAndReentrantInitializationCannotActivateAnotherSave()
    {
        var session = new ManualConnectionSession();
        var save = new object();
        session.ConnectedFromMenu();
        Assert.False(session.TryEnterSave(null!, true, () => Assert.Fail("Missing save initialized")));
        Assert.True(session.TryEnterSave(save, true, () =>
            Assert.False(session.TryEnterSave(new object(), true, () => Assert.Fail("Reentered initialization")))));
        Assert.True(session.IsCurrentSave(save));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavingOrDisconnectingDuringInitializationCancelsActivation(bool disconnect)
    {
        var session = new ManualConnectionSession();
        var save = new object();
        session.ConnectedFromMenu();
        Assert.False(session.TryEnterSave(save, true, () =>
        {
            if (disconnect) session.Clear();
            else session.LeaveSave();
        }));
        Assert.False(session.IsInGame);
        Assert.False(session.IsCurrentSave(save));
    }

    [Fact]
    public void DisconnectedSaveSwitchRevokesPreviousActiveSave()
    {
        var session = new ManualConnectionSession();
        var save = new object();
        session.ConnectedFromMenu();
        session.TryEnterSave(save, true, () => { });
        Assert.False(session.TryEnterSave(new object(), false, () => Assert.Fail("Disconnected initialization")));
        Assert.False(session.IsInGame);
        Assert.False(session.IsCurrentSave(save));
    }
}
