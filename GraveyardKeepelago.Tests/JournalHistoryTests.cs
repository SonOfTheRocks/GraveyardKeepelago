using System.Reflection;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Journal;
using KaitoKid.Utilities.Interfaces;
using Moq;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Tests;

public sealed class JournalHistoryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gk-journal-tests-" + Guid.NewGuid().ToString("N"));
    private static JournalEntry Entry(string text, string? key = null) => new() { Text = text, TransferKey = key!, Time = DateTimeOffset.UtcNow };
    private JournalHistory History(Action<string>? warning = null) => new(_directory,
        warning ?? (_ => throw new Xunit.Sdk.XunitException("Unexpected journal warning")));
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Fact]
    public void ServerMessagesAreLiteralAndOldSubscriptionsCannotAdoptANewSession()
    {
        var messages = new Mock<IMessageLogHelper>();
        var part = Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = "Crème [FF0000]" }, null!);
        var chat = Construct<ServerChatLogMessage>(new[] { part }, "Crème [FF0000]");
        var old = new JournalInbox(messages.Object, text => text);
        messages.Raise(value => value.OnMessageReceived += null!, chat);
        Assert.Equal("Crème [FF0000]", Assert.Single(old.Drain()).Text);
        old.Dispose(); old.Dispose();
        using var current = new JournalInbox(messages.Object, text => text);
        old.Capture("late old message");
        messages.Raise(value => value.OnMessageReceived += null!, chat);
        Assert.Empty(old.Drain());
        Assert.Equal("Crème [FF0000]", Assert.Single(current.Drain()).Text);
    }

    [Fact]
    public void CredentialsAreRedactedBeforePersistenceAndInputIsBounded()
    {
        var logger = new ConnectionLogger(Mock.Of<ILogger>());
        logger.Protect(new ConnectionSettings("private-host", 38281, "private-slot", "private-password", false));
        using var inbox = new JournalInbox(null!, logger.Redact);
        inbox.Capture("private-host private-slot private-password " + new string('x', 4000));
        var history = History(); history.Bind("seed", 0, 1); history.Append(inbox.Drain());
        var stored = File.ReadAllText(Directory.GetFiles(_directory).Single());
        Assert.DoesNotContain("private-host", stored); Assert.DoesNotContain("private-slot", stored); Assert.DoesNotContain("private-password", stored);
        Assert.StartsWith("[redacted] [redacted] [redacted]", Assert.Single(history.Entries).Text);
        Assert.True(history.Entries[0].Text.Length <= JournalInbox.TextLimit);
        for (var i = 0; i < JournalInbox.Limit + 5; i++) inbox.Capture(i.ToString());
        Assert.Equal("5", inbox.Drain()[0].Text);
    }

    [Fact]
    public void PersistenceSeparatesSeedTeamAndSlotAndReloadsOnlyTheMatchingHistory()
    {
        var history = History(); history.Bind("../seed", 0, 1); history.Append([Entry("ours")]);
        var key = history.Key;
        Assert.Matches("^[A-F0-9]{64}$", key);
        foreach (var identity in new[] { ("other", 0, 1), ("../seed", 1, 1), ("../seed", 0, 2) })
        { history.Bind(identity.Item1, identity.Item2, identity.Item3); Assert.Empty(history.Entries); }
        history.Bind("../seed", 0, 1); Assert.Equal("ours", Assert.Single(history.Entries).Text);
        history.Leave(); history.Append([Entry("not bound")]); Assert.Empty(history.Entries); Assert.Null(history.Key);
        var reload = History(); reload.Bind("../seed", 0, 1); Assert.Equal("ours", Assert.Single(reload.Entries).Text);
    }

    [Fact]
    public void ItemTransferReplayIsDeduplicatedButRepeatedChatAndCheatsAreRetained()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append([Entry("transfer", "0:1:2:30:40"), Entry("same chat"), Entry("same chat"), Entry("cheat"), Entry("cheat")]);
        var reload = History(); reload.Bind("seed", 0, 1);
        reload.Append([Entry("transfer replay", "0:1:2:30:40")]);
        Assert.Equal(5, reload.Entries.Count);
        Assert.DoesNotContain(reload.Entries, entry => entry.Text == "transfer replay");
    }

    [Fact]
    public void ArchiveAndInboxKeepOnlyTheBoundedRecentHistory()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append(Enumerable.Range(0, JournalInbox.Limit + 3).Select(i => Entry(i.ToString())));
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(JournalInbox.Limit, reload.Entries.Count);
        Assert.Equal("3", reload.Entries[0].Text);
    }

    [Fact]
    public void CorruptArchiveIsPreservedAndDoesNotStopInMemoryCapture()
    {
        var warnings = new List<string>();
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, JournalHistory.IdentityKey("seed", 0, 1) + ".json");
        File.WriteAllText(path, "{broken");
        var history = History(warnings.Add); history.Bind("seed", 0, 1);
        history.Append([Entry("new message")]); history.Bind("seed", 0, 1);
        Assert.Equal("new message", Assert.Single(history.Entries).Text);
        Assert.Equal("{broken", File.ReadAllText(path)); Assert.Single(warnings);
    }

    [Fact]
    public void WriteFailureIsNonfatalAndWarnsOnlyOnceForTheBinding()
    {
        Directory.CreateDirectory(_directory);
        var blocker = Path.Combine(_directory, "file"); File.WriteAllText(blocker, "occupied");
        var warnings = new List<string>();
        var history = new JournalHistory(blocker, warnings.Add); history.Bind("seed", 0, 1);
        history.Append([Entry("first")]); history.Append([Entry("second")]);
        Assert.Equal(2, history.Entries.Count); Assert.Single(warnings);
        Assert.Equal("occupied", File.ReadAllText(blocker));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void WrongIdentityAndUnsupportedArchivesAreNotAdoptedOrOverwritten(bool wrongIdentity)
    {
        Directory.CreateDirectory(_directory);
        var key = JournalHistory.IdentityKey("seed", 0, 1);
        var path = Path.Combine(_directory, key + ".json");
        var original = JsonConvert.SerializeObject(new { Version = wrongIdentity ? 1 : 99,
            Key = wrongIdentity ? JournalHistory.IdentityKey("other", 0, 1) : key, Entries = new[] { Entry("foreign") } });
        File.WriteAllText(path, original);
        var warnings = new List<string>();
        var history = History(warnings.Add); history.Bind("seed", 0, 1);
        Assert.Empty(history.Entries); Assert.Single(warnings);
        history.Append([Entry("local")]); Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void PagesPreserveAllTextMarkupAndSurrogatesWithBoundedHeight()
    {
        var text = new string('x', 219) + "😀" + string.Concat(Enumerable.Repeat("\nCrème [link=x]", 20));
        var pages = JournalPages.Create([Entry("old"), Entry(text)]);
        Assert.EndsWith("old", pages.Last());
        var chunks = pages[..^1].Select(page => page[(page.IndexOf("\n\n", StringComparison.Ordinal) + 2)..]).ToArray();
        Assert.Equal(text, string.Concat(chunks));
        Assert.All(chunks, chunk => { Assert.True(chunk.Length <= 220); Assert.True(chunk.Count(c => c == '\n') <= 6); Assert.False(char.IsHighSurrogate(chunk[^1])); });
        Assert.Single(JournalPages.Create([]));
    }

    [Fact]
    public void CategoriesRoundTripWithoutChangingTheArchiveDuringFiltering()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append([new JournalEntry { Text = "chat", Kind = JournalKind.Chat }, new JournalEntry { Text = "item", Kind = JournalKind.Item },
            new JournalEntry { Text = "system", Kind = JournalKind.System }]);
        var path = Path.Combine(_directory, history.Key + ".json"); var saved = File.ReadAllText(path);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(new[] { JournalKind.Chat, JournalKind.Item, JournalKind.System }, reload.Entries.Select(entry => entry.Kind));
        var view = new JournalFilterSnapshot(); view.Open(reload.Entries);
        for (var i = 0; i < 4; i++) view.NextFilter();
        Assert.Equal(saved, File.ReadAllText(path));
    }

    [Fact]
    public void MissingCategoriesStayUncategorizedAndInvalidCategoriesPreserveTheArchive()
    {
        Directory.CreateDirectory(_directory);
        var key = JournalHistory.IdentityKey("seed", 0, 1); var path = Path.Combine(_directory, key + ".json");
        File.WriteAllText(path, JsonConvert.SerializeObject(new { Version = 1, Key = key, Entries = new[] { new { Text = "older entry" } } }));
        var history = History(); history.Bind("seed", 0, 1);
        Assert.Equal(JournalKind.Uncategorized, Assert.Single(history.Entries).Kind);
        var view = new JournalFilterSnapshot(); view.Open(history.Entries); Assert.EndsWith("older entry", view.Text);
        for (var i = 0; i < 3; i++) { view.NextFilter(); Assert.DoesNotContain("older entry", view.Text); }
        var invalid = JsonConvert.SerializeObject(new { Version = 1, Key = key, Entries = new[] { new { Text = "bad", Kind = 99 } } });
        File.WriteAllText(path, invalid); var warnings = new List<string>();
        var rejected = History(warnings.Add); rejected.Bind("seed", 0, 1); rejected.Append([Entry("local")]);
        Assert.Single(warnings); Assert.Equal(invalid, File.ReadAllText(path));
    }

    [Fact]
    public void SharedPauseEntriesInsertAfterThePreviousEntryAndBeforeOptions()
        => Assert.Equal(2, PauseMenuPlacement.ConnectionIndex(["OnPressedContinue", "Journal or Connection", "OnPressedOptions"]));

    private static T Construct<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
}
