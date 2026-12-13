using System.Security.Cryptography;
using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.Goals;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Progression;
using GraveyardKeepelago.Utilities;
using KaitoKid.Utilities.Interfaces;
using Moq;
using Newtonsoft.Json.Linq;
using APItemManager = GraveyardKeepelago.Items.Receiving.APItemManager;
using static GraveyardKeepelago.Tests.ReceivedItemHistoryTests;

namespace GraveyardKeepelago.Tests;

public class DiagnosticLogTests
{
    [Fact]
    public void RuntimeIdentifiesTheActualBinaryAndEmbeddedData()
    {
        var lines = new List<string>();
        new DiagnosticLog(lines.Add).Runtime("test-game-version");
        var line = Assert.Single(lines);
        Assert.StartsWith("AP diagnostic runtime ", line);
        var record = JObject.Parse(line[line.IndexOf('{')..]);
        using var stream = File.OpenRead(typeof(DiagnosticLog).Assembly.Location);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(stream)), record["buildSha256"]!.Value<string>());
        Assert.Equal(64, record["dataSha256"]!.Value<string>()!.Length);
        Assert.Equal(ClientContractLoader.LoadDefault().DataVersion, record["sharedData"]!.Value<int>());
        Assert.Equal("test-game-version", record["gameVersion"]!.Value<string>());
    }

    [Theory]
    [InlineData("secret\"\nline")]
    [InlineData("\"")]
    [InlineData("\\")]
    public void StructuredEventsEscapeLinesRedactCredentialsAndDeduplicateStates(string password)
    {
        var target = new Mock<ILogger>(); var lines = new List<string>();
        target.Setup(logger => logger.LogInfo(It.IsAny<string>())).Callback<string>(lines.Add);
        var logger = new ConnectionLogger(target.Object);
        logger.Protect(new ConnectionSettings("server.example", 38281, "PrivateSlot", password, false));
        var diagnostics = new DiagnosticLog(logger.LogInfo);
        var details = new { text = "server.example PrivateSlot " + password };
        for (var i = 0; i < 100; i++) diagnostics.State("item", "waiting", details);
        diagnostics.State("item", "applied", new { });
        diagnostics.State("item", "waiting", details);
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line =>
        {
            Assert.DoesNotContain("\n", line); Assert.DoesNotContain("server.example", line);
            Assert.DoesNotContain("PrivateSlot", line); Assert.DoesNotContain("secret", line);
            JObject.Parse(line[line.IndexOf('{')..]);
        });
    }

    [Fact]
    public void NativeTriggerAndSavedCheckAreDistinctAndRepeatedCallbacksDoNotFlood()
    {
        var contract = ClientContractLoader.LoadDefault();
        var name = contract.Locations["LOCATION_FARMER_REWARD_REACT_TO_SONS_SECRET_DRINKING"].Name;
        var lines = new List<string>();
        var checks = SaveBoundLocationChecks.Bind(new List<string>(), ("Seed", 0, 1),
            new Dictionary<string, long> { [name] = 17 }, true, lines.Add);
        var triggers = new LocationTriggerService(checks, new LocationTriggerRegistry(contract, [name]), lines.Add);
        for (var i = 0; i < 50; i++) triggers.HandleFlowNode("farmer_comes_to_pl_house", 10, "Flow_AddRelation");
        Assert.Equal(2, lines.Count);
        Assert.Contains("native-trigger", lines[0]); Assert.Contains("farmer_comes_to_pl_house:10", lines[0]);
        Assert.Contains("checks-stored", lines[1]); Assert.Contains("\"id\":17", lines[1]);
        triggers.HandleCraftCompletion("not_an_active_check");
        Assert.Contains("\"locations\":[]", lines.Last());
        Assert.Single(checks.Progress.Data.Checks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ItemRetryPendingAndPersistenceRemainObservableWithoutChangingDelivery(bool brokenLogger)
    {
        var lines = new List<string>(); var results = new Queue<GrantResult>([GrantResult.Retry, GrantResult.Pending, GrantResult.Pending, GrantResult.Applied]);
        var progress = SaveProgress.Bind(new List<string>(), ("Seed", 0, 1), true);
        var manager = new APItemManager(progress, (_, _) => new TestGrant(), logInfo: text =>
        { if (brokenLogger) throw new IOException(); lines.Add(text); });
        for (var i = 0; i < 4; i++) manager.ProcessReceivedItems([Item(1, 17, 2)], () => true, _ => "Crème",
            (_, _) => results.Dequeue());
        Assert.Single(progress.Data.Receipts);
        Assert.Equal(1, manager.Notifications.PendingCount);
        if (brokenLogger) { Assert.Empty(lines); return; }
        Assert.Equal(3, lines.Count(line => line.Contains("item-result")));
        Assert.Contains(lines, line => line.Contains("\"result\":\"Retry\""));
        Assert.Contains(lines, line => line.Contains("\"result\":\"Pending\""));
        var stored = Assert.Single(lines, line => line.Contains("item-stored"));
        Assert.Contains("\"index\":0", stored); Assert.Contains("\"itemID\":1", stored);
        Assert.Contains("\"senderSlot\":2", lines.First());
    }

    [Fact]
    public void FailedPersistenceCannotLogAnItemAsStored()
    {
        var lines = new List<string>(); var records = new FailingRecords();
        var progress = SaveProgress.Bind(records, ("Seed", 0, 1), true);
        var manager = new APItemManager(progress, (_, _) => new TestGrant(), logInfo: lines.Add);
        Assert.Throws<IOException>(() => manager.ProcessReceivedItems([Item(1)], () => true, _ => "Item",
            (_, _) => { records.Fail = true; return GrantResult.Applied; }));
        Assert.DoesNotContain(lines, line => line.Contains("item-stored"));
        Assert.Empty(progress.Data.Receipts);
    }

    [Fact]
    public void LoggingFailureCannotSuppressACheckOrGoal()
    {
        var checks = SaveBoundLocationChecks.Bind(new List<string>(), ("Seed", 0, 1),
            new Dictionary<string, long> { ["Check"] = 17 }, true, _ => throw new IOException());
        checks.AddCheckedLocation("Check"); Assert.Contains("Check", checks.Progress.Data.Checks);
        var goal = new GoalManager(); var sends = 0; var lines = new List<string>();
        goal.Update(0, () => true, () => true, () => { sends++; return Task.CompletedTask; }, _ => { }, lines.Add);
        goal.Update(1, () => true, () => true, () => { sends++; return Task.CompletedTask; }, _ => { }, lines.Add);
        Assert.Equal(1, sends); Assert.Equal(2, lines.Count);
        Assert.Contains("goal-complete", lines[0]); Assert.Contains("goal-send-completed", lines[1]);
    }

    private sealed class TestGrant : IItemGrant
    {
        public GrantResult Apply(GrantContext context) => throw new NotSupportedException();
    }

    private sealed class FailingRecords : System.Collections.ObjectModel.Collection<string>
    {
        internal bool Fail;
        protected override void SetItem(int index, string item)
        { if (Fail) throw new IOException(); base.SetItem(index, item); }
    }
}
