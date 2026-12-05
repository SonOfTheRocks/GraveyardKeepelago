using System.Reflection;
using Archipelago.MultiClient.Net;
using GraveyardKeepelago.Archipelago;
using KaitoKid.ArchipelagoUtilities.Net.Client;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public class ConnectionClientLifecycleTests
{
    [Fact]
    public void MenuSessionSetupAndRepeatedCleanupWithDeathLinkOffNeedNoNativeHooks()
    {
        var client = new MenuClient();
        Assert.Null(client.GetSaveStartupGuard());
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // Reproduce library setup after authentication without opening a socket or bypassing the login gate.
            var session = ArchipelagoSessionFactory.CreateSession("localhost", 38281);
            typeof(ArchipelagoClient).GetField("_session", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(client, session);
            typeof(ArchipelagoClient).GetField("_connectionInfo", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(client, new ArchipelagoConnectionInfo("localhost", 38281, "Keeper", false));
            client.InitializeMenuSession();
            Assert.True(client.IsConnected);
            Assert.False(client.DeathLink);
            Assert.Null(client.ItemPackets);
            Assert.Throws<InvalidDataException>(() => client.GetSaveStartupGuard());
            client.DisconnectAndCleanup();
            Assert.False(client.IsConnected);
            Assert.Null(client.ItemPackets);
            Assert.Null(client.GetSaveStartupGuard());
        }
    }

    private sealed class MenuClient() : GKArchipelagoClient(Mock.Of<ILogger>(), null!, () => { })
    {
        // Use the real override: attempting native Harmony hooks would fail with the null Harmony above.
        public void InitializeMenuSession() => InitializeAfterConnection();
    }
}
