using System.Reflection;
using Archipelago.MultiClient.Net.DataPackage;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Journal;
using Moq;
using Newtonsoft.Json;
using GraveyardKeepelago.GameModifications.UI;

namespace GraveyardKeepelago.Tests;

public sealed class JournalFilterTests
{
    private static JournalEntry Entry(string text, JournalKind kind) => new() { Text = text, Kind = kind, Time = DateTimeOffset.UtcNow };

    [Fact]
    public void CaptureUsesMessageTypesRatherThanGuessingFromText()
    {
        var messages = new Mock<IMessageLogHelper>();
        using var inbox = new JournalInbox(messages.Object, text => text);
        var part = Construct<MessagePart>(MessagePartType.Text, new JsonMessagePart { Text = "same literal text" }, null!);
        var parts = new[] { part };
        var active = new PlayerInfo(0, 1, "Me", "Me", "Graveyard Keeper", [], []);
        var friend = new PlayerInfo(0, 2, "Friend", "Friend", "Other", [], []);
        var players = new Mock<IPlayerHelper>();
        players.SetupGet(value => value.ActivePlayer).Returns(active);
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>(), It.IsAny<int>())).Returns((int _, int slot) => slot == 1 ? active : friend);
        players.Setup(value => value.GetPlayerInfo(It.IsAny<int>())).Returns((int slot) => slot == 1 ? active : friend);
        var item = new NetworkItem { Item = 100, Location = 200, Player = 2 };
        LogMessage[] log = [Construct<ServerChatLogMessage>(parts, "same literal text"),
            Construct<CommandResultLogMessage>((object)parts),
            Construct<ItemSendLogMessage>(parts, players.Object, 0, 1, item, Mock.Of<IItemInfoResolver>()),
            Construct<HintItemSendLogMessage>(parts, players.Object, 0, 1, item, false, Mock.Of<IItemInfoResolver>())];
        foreach (var message in log) messages.Raise(value => value.OnMessageReceived += null!, message);
        var captured = inbox.Drain();
        Assert.Equal(new[] { JournalKind.Chat, JournalKind.System, JournalKind.Item, JournalKind.System }, captured.Select(entry => entry.Kind));
        Assert.All(captured, entry => Assert.Equal("same literal text", entry.Text));
        Assert.NotNull(captured[2].TransferKey); Assert.Null(captured[3].TransferKey);
    }

    [Fact]
    public void FiltersAreExclusiveAndNeverMutateHistoryOrInferOlderCategories()
    {
        JournalEntry[] entries = [Entry("old chat", JournalKind.Chat), Entry("item", JournalKind.Item),
            Entry("system", JournalKind.System), Entry("Chat looking old text", JournalKind.Uncategorized)];
        var before = JsonConvert.SerializeObject(entries);
        var view = new JournalFilterSnapshot(); view.Open(entries);
        Assert.Equal(JournalFilter.All, view.Filter); Assert.Equal(4, view.PageCount);
        view.NextFilter(); Assert.Equal(JournalFilter.Chat, view.Filter); Assert.Equal(1, view.PageCount); Assert.EndsWith("old chat", view.Text);
        view.NextFilter(); Assert.Equal(JournalFilter.Items, view.Filter); Assert.Equal(1, view.PageCount); Assert.EndsWith("item", view.Text);
        view.NextFilter(); Assert.Equal(JournalFilter.System, view.Filter); Assert.Equal(1, view.PageCount); Assert.EndsWith("system", view.Text);
        view.NextFilter(); Assert.Equal(JournalFilter.All, view.Filter); Assert.Equal(4, view.PageCount);
        Assert.Equal(before, JsonConvert.SerializeObject(entries));
    }

    [Fact]
    public void SwitchingResetsPagingAndEmptyFiltersRemainNavigable()
    {
        var view = new JournalFilterSnapshot(); view.Open([Entry(new string('x', 500), JournalKind.Chat)]);
        view.NextPage(); Assert.Equal(1, view.Page);
        view.NextFilter(); Assert.Equal(0, view.Page); Assert.Equal(3, view.PageCount);
        view.NextPage(); view.NextFilter(); Assert.Equal(0, view.Page); Assert.Equal(1, view.PageCount);
        Assert.Contains("No item messages", view.Text); view.NextPage(); Assert.Equal(0, view.Page);
        view.Clear(); Assert.Equal(JournalFilter.All, view.Filter); Assert.DoesNotContain("xxx", view.Text);
    }

    [Fact]
    public void IncomingEntriesDoNotChangeAnOpenSnapshotAndReopeningResetsTheFilter()
    {
        var entries = new List<JournalEntry> { Entry("original", JournalKind.Chat) };
        var view = new JournalFilterSnapshot(); view.Open(entries); view.NextFilter();
        entries.Add(Entry("new", JournalKind.Item));
        view.NextFilter(); Assert.Contains("No item messages", view.Text);
        view.Open(entries); Assert.Equal(JournalFilter.All, view.Filter); Assert.Equal(2, view.PageCount); Assert.EndsWith("new", view.Text);
    }

    [Theory]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, true, false, false, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    public void FilterButtonKeepsBackAvailableWhileSelectCannotAlsoPage(bool form, bool current, bool editing, bool block, bool clearSelect)
    {
        Assert.Equal(block, NativeFormKeyboardFocusPatch.BlockUpdate(form, current, editing));
        Assert.Equal(clearSelect, NativeFormKeyboardFocusPatch.ClearSelect(form, current, editing));
    }

    private static T Construct<T>(params object[] args) => (T)Activator.CreateInstance(typeof(T),
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)!;
}
