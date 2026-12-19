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
        history.Append(Enumerable.Range(0, 2003).Select(i => Entry(i.ToString())));
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(2000, reload.Entries.Count);
        Assert.Equal("3", reload.Entries[0].Text);
    }

    [Fact]
    public void InboxKeepsTheLatestTwoThousandInOrder()
    {
        using var inbox = new JournalInbox(null!, text => text);
        for (var index = 0; index < 2001; index++) inbox.Capture(index.ToString());
        var entries = inbox.Drain();
        Assert.Equal(2000, entries.Length);
        Assert.Equal(Enumerable.Range(1, 2000).Select(index => index.ToString()), entries.Select(entry => entry.Text));
        Assert.Empty(inbox.Drain());
    }

    [Fact]
    public void FullLengthFormattedHistoryReloadsBeyondThePreviousFileSizeBound()
    {
        var text = new string('é', 4096);
        var history = History(); history.Bind("seed", 0, 1);
        history.Append(Enumerable.Range(0, 2000).Select(_ => new JournalEntry
        {
            Text = text, Kind = JournalKind.Item,
            Parts = [new JournalPart { Text = text, Role = JournalRole.Item, Flags = ItemFlags.Advancement }],
        }));
        var path = Path.Combine(_directory, history.Key + ".json");
        Assert.True(new FileInfo(path).Length > 4 * 1024 * 1024);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(2000, reload.Entries.Count);
        Assert.All(reload.Entries, entry =>
        {
            Assert.Equal(text, entry.Text);
            Assert.Equal(ItemFlags.Advancement, Assert.Single(entry.Parts).Flags);
        });
    }

    [Fact]
    public void ArchiveBoundAccommodatesEscapedTextAndMaximumPartMetadata()
    {
        var text = new string('\u0001', 4096);
        var entry = new JournalEntry { Text = text, TransferKey = new string('x', 128),
            Parts = Enumerable.Range(0, 256).Select(_ => new JournalPart
            { Text = new string('\u0001', 16), Role = JournalRole.Item, Flags = ItemFlags.Advancement }).ToList() };
        Assert.True(JournalPresentation.ValidParts(entry));
        var entryBytes = System.Text.Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(entry));
        Assert.True((entryBytes + 1L) * 2000 > 96 * 1024 * 1024);
        Assert.True((entryBytes + 1L) * 2000 + 1024 < JournalHistory.MaxArchiveBytes);
    }

    [Theory]
    [InlineData(2049, 2049)]
    [InlineData(4096, 4096)]
    [InlineData(4097, 4096)]
    public void LongerNetworkMessagesKeepTheirPrefixFormattingAndPersistence(int length, int expected)
    {
        var text = "Crème [url=x] " + new string('x', length - 14);
        var part = Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = text }, null!);
        var message = Construct<ServerChatLogMessage>(new[] { part }, text);
        var messages = new Mock<IMessageLogHelper>(); using var inbox = new JournalInbox(messages.Object, value => value);
        messages.Raise(value => value.OnMessageReceived += null!, message);
        var captured = Assert.Single(inbox.Drain());
        Assert.Equal(text[..expected], captured.Text);
        Assert.Equal(captured.Text, Assert.Single(captured.Parts).Text);
        Assert.StartsWith("Crème ［url=x］ ", JournalPresentation.Format(captured));
        var history = History(); history.Bind("seed", 0, 1); history.Append([captured]);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(captured.Text, Assert.Single(reload.Entries).Text);
        Assert.Equal(JournalPresentation.Format(captured), JournalPresentation.Format(reload.Entries[0]));
    }

    [Fact]
    public void LongMessageCredentialsAreRedactedAcrossPartsBeforeTruncationAndStorage()
    {
        var logger = new ConnectionLogger(Mock.Of<ILogger>());
        logger.Protect(new ConnectionSettings("host", 38281, "slot", "secret-password", false));
        using var inbox = new JournalInbox(null!, logger.Redact);
        var first = new string('x', 4080) + "secret-";
        var last = "password" + new string('y', 50);
        inbox.Capture(first + last, parts: [new JournalPart { Text = first }, new JournalPart { Text = last }]);
        var entry = Assert.Single(inbox.Drain());
        Assert.Equal(4096, entry.Text.Length); Assert.Null(entry.Parts);
        Assert.Contains("[redacted]", entry.Text); Assert.DoesNotContain("secret", entry.Text);
        var history = History(); history.Bind("seed", 0, 1); history.Append([entry]);
        var stored = File.ReadAllText(Path.Combine(_directory, history.Key + ".json"));
        Assert.DoesNotContain("secret", stored); Assert.DoesNotContain("password", stored);
    }

    [Fact]
    public void ExistingTwoHundredEntryArchiveLoadsWithoutMigrationOrRewrite()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append(Enumerable.Range(0, 200).Select(index => Entry(index.ToString())));
        var path = Path.Combine(_directory, history.Key + ".json"); var saved = File.ReadAllText(path);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(200, reload.Entries.Count);
        Assert.Equal(saved, File.ReadAllText(path));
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
    public void ScrollRowsPreserveAllTextMarkupAndSurrogates()
    {
        var text = new string('x', 219) + "😀" + string.Concat(Enumerable.Repeat("\nCrème [link=x]", 20));
        var view = new JournalScrollView();
        view.Refresh([Entry("old"), Entry(text)], 20, _ => 100, 5);
        Assert.Equal(new[] { "old", text }, view.Rows.Where(row => !row.IsDayHeader).Select(row => row.Entry.Text));
        view.Refresh([], 20, _ => 100, 5); Assert.Empty(view.Rows);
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
        var view = new JournalScrollView();
        foreach (var filter in Enum.GetValues<JournalFilter>())
        {
            view.SelectFilter(filter);
            view.Refresh(reload.Entries, 20, _ => 100, 5);
        }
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
        var view = new JournalScrollView(); view.Refresh(history.Entries, 20, _ => 100, 5); Assert.Equal("older entry", Assert.Single(view.Rows, row => !row.IsDayHeader).Entry.Text);
        foreach (var filter in new[] { JournalFilter.Chat, JournalFilter.Items, JournalFilter.System })
        {
            view.SelectFilter(filter);
            view.Refresh(history.Entries, 20, _ => 100, 5);
            Assert.Empty(view.Rows);
        }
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
