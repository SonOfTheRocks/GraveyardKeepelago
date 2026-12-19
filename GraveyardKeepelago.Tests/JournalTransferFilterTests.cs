using System.Reflection;
using BepInEx.Configuration;
using Archipelago.MultiClient.Net.DataPackage;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Journal;
using Moq;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Tests;

public sealed class JournalTransferFilterTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gk-journal-transfers-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
    private static JournalEntry Entry(bool? related, JournalKind kind = JournalKind.Item) => new() { Text = "same literal text", Kind = kind, RelatedToMe = related };
    private static JournalEntry[] Visible(JournalScrollView view, IEnumerable<JournalEntry> entries)
    { view.Refresh(entries, 15, _ => 10, 5); return view.Rows.Where(row => !row.IsDayHeader).Select(row => row.Entry).ToArray(); }
    private JournalHistory History() => new(_directory, _ => throw new Xunit.Sdk.XunitException("Unexpected journal warning"));

    [Theory]
    [InlineData(2, 1, true)] [InlineData(1, 2, true)] [InlineData(1, 1, true)] [InlineData(2, 3, false)]
    public void CaptureUsesSdkTransferRelationForIncomingOutgoingAndUnrelatedTransfers(int sender, int receiver, bool expected)
    {
        var players = new Mock<IPlayerHelper>();
        PlayerInfo Player(int team, int slot) => new(team, slot, "same name", "same name", "Graveyard Keeper", [], []);
        players.SetupGet(value => value.ActivePlayer).Returns(Player(0, 1));
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>(), It.IsAny<int>())).Returns((int team, int slot) => Player(team, slot));
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>())).Returns((int slot) => Player(0, slot));
        var part = Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = "same literal text" }, null!);
        var item = new NetworkItem { Item = 100, Location = 200, Player = sender };
        var transfer = Construct<ItemSendLogMessage>(new[] { part }, players.Object, receiver, sender, item, Mock.Of<IItemInfoResolver>());
        var hint = Construct<HintItemSendLogMessage>(new[] { part }, players.Object, receiver, sender, item, false, Mock.Of<IItemInfoResolver>());
        var messages = new Mock<IMessageLogHelper>();
        using var inbox = new JournalInbox(messages.Object, text => text);
        messages.Raise(value => value.OnMessageReceived += null!, transfer);
        messages.Raise(value => value.OnMessageReceived += null!, hint);
        var captured = inbox.Drain();
        Assert.Equal(expected, captured[0].RelatedToMe); Assert.Equal(JournalKind.Item, captured[0].Kind);
        Assert.Null(captured[1].RelatedToMe); Assert.Equal(JournalKind.System, captured[1].Kind);
        Assert.All(captured, entry => Assert.Equal("same literal text", entry.Text));
    }

    [Fact]
    public void ToggleOnlyHidesKnownUnrelatedItemsAndNeverMutatesHistory()
    {
        JournalEntry[] entries = [Entry(true), Entry(false), Entry(null), Entry(false, JournalKind.Chat), Entry(false, JournalKind.System)];
        var before = JsonConvert.SerializeObject(entries); var view = new JournalScrollView(TimeZoneInfo.Utc);
        Assert.Equal(new[] { entries[0], entries[2], entries[3], entries[4] }, Visible(view, entries));
        view.ToggleOtherItems(); Assert.Equal(entries, Visible(view, entries));
        view.SelectFilter(JournalFilter.Chat); Assert.Equal(new[] { entries[3] }, Visible(view, entries));
        view.SelectFilter(JournalFilter.Items); Assert.Equal(entries[..3], Visible(view, entries));
        view.ToggleOtherItems(); Assert.Equal(new[] { entries[0], entries[2] }, Visible(view, entries));
        view.SelectFilter(JournalFilter.System); Assert.Equal(new[] { entries[4] }, Visible(view, entries));
        Assert.Equal(before, JsonConvert.SerializeObject(entries));
    }

    [Fact]
    public void ToggleReturnsToLatestAndReopeningRestoresSavedPreference()
    {
        var entries = Enumerable.Range(0, 10).Select(index => Entry(index % 2 == 0)).ToList();
        var preferences = new JournalPreferences(new ConfigFile(Path.Combine(_directory, "client.cfg"), true));
        var view = new JournalScrollView(preferences: preferences); Visible(view, entries); view.Move(-10); Assert.False(view.AtLatest);
        view.ToggleOtherItems(); Visible(view, entries); Assert.True(view.AtLatest);
        view.SelectFilter(JournalFilter.Items); Visible(view, entries); Assert.True(view.IncludeOtherItems);
        view.Open(); Assert.True(view.IncludeOtherItems); Assert.Equal(JournalFilter.All, view.Filter);
        Assert.Equal(10, Visible(view, entries).Length);
        entries.Add(Entry(false)); Assert.Equal(11, Visible(view, entries).Length);
        entries.Add(Entry(true)); Assert.Equal(12, Visible(view, entries).Length);
    }

    [Fact]
    public void OtherItemsSurvivesConfigReloadAndNewViewsInBothDirections()
    {
        var path = Path.Combine(_directory, "client.cfg");
        JournalPreferences Reload() => new(new ConfigFile(path, true));
        var preferences = Reload();
        Assert.False(preferences.IncludeOtherItems);
        var first = new JournalScrollView(preferences: preferences); first.Open();
        first.ToggleOtherItems();
        var afterRestart = Reload();
        Assert.True(afterRestart.IncludeOtherItems);
        var nextSaveView = new JournalScrollView(preferences: afterRestart); nextSaveView.Open();
        Assert.Equal(2, Visible(nextSaveView, [Entry(true), Entry(false)]).Length);
        nextSaveView.ToggleOtherItems();
        var last = new JournalScrollView(preferences: Reload()); last.Open();
        Assert.False(last.IncludeOtherItems);
        Assert.Single(Visible(last, [Entry(true), Entry(false)]));
    }

    [Fact]
    public void HiddenDaysDoNotCreateHeadersAndBecomingVisibleRebuildsTheScrollRange()
    {
        var own = Entry(true); own.Time = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
        var other = Entry(false); other.Time = own.Time.AddDays(1);
        var view = new JournalScrollView(TimeZoneInfo.Utc); Visible(view, [own, other]);
        Assert.Single(view.Rows, row => row.IsDayHeader); Assert.Equal(15, view.Total);
        view.ToggleOtherItems(); Visible(view, [own, other]);
        Assert.Equal(2, view.Rows.Count(row => row.IsDayHeader)); Assert.Equal(30, view.Total); Assert.True(view.AtLatest);
    }

    [Fact]
    public void RelationMetadataRoundTripsAndOldMissingMetadataRemainsVisible()
    {
        var history = History(); history.Bind("seed", 0, 1); history.Append([Entry(true), Entry(false), Entry(null)]);
        var reload = History(); reload.Bind("seed", 0, 1);
        Assert.Equal(new bool?[] { true, false, null }, reload.Entries.Select(entry => entry.RelatedToMe));
        Assert.Equal(2, Visible(new JournalScrollView(), reload.Entries).Length);
        var path = Path.Combine(_directory, history.Key + ".json");
        File.WriteAllText(path, JsonConvert.SerializeObject(new { Version = 1, Key = history.Key, Entries = new[] { new { Text = "older item", Kind = JournalKind.Item } } }));
        var old = History(); old.Bind("seed", 0, 1);
        Assert.Null(Assert.Single(old.Entries).RelatedToMe);
        Assert.Equal("older item", Assert.Single(Visible(new JournalScrollView(), old.Entries)).Text);
    }

    [Fact]
    public void InvalidRelationMetadataPreservesArchive()
    {
        Directory.CreateDirectory(_directory); var key = JournalHistory.IdentityKey("seed", 0, 1);
        var path = Path.Combine(_directory, key + ".json");
        var original = JsonConvert.SerializeObject(new { Version = 1, Key = key, Entries = new[] { new { Text = "item", Kind = JournalKind.Item, RelatedToMe = "invalid" } } });
        File.WriteAllText(path, original); var warnings = new List<string>();
        var history = new JournalHistory(_directory, warnings.Add); history.Bind("seed", 0, 1); history.Append([Entry(true)]);
        Assert.Single(warnings); Assert.Equal(original, File.ReadAllText(path));
    }

    private static T Construct<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
}
