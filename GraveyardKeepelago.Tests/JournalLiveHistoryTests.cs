using GraveyardKeepelago.Journal;

namespace GraveyardKeepelago.Tests;

public sealed class JournalLiveHistoryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "gk-journal-live-" + Guid.NewGuid().ToString("N"));
    private static JournalEntry Entry(string text, JournalKind kind = JournalKind.Chat) =>
        new() { Text = text, Kind = kind, Time = DateTimeOffset.UnixEpoch };
    private JournalHistory History() => new(_directory, _ => throw new Xunit.Sdk.XunitException("Unexpected journal warning"));
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Fact]
    public void NewestPageFollowsMatchingMessagesAndKeepsFilter()
    {
        var entries = new List<JournalEntry> { Entry("original") };
        var view = new JournalFilterSnapshot(); view.Open(entries); view.NextFilter();
        entries.Add(Entry("new item", JournalKind.Item)); view.Refresh(entries);
        Assert.EndsWith("original", view.Text); Assert.Equal(JournalFilter.Chat, view.Filter);
        entries.Add(Entry("new chat")); view.Refresh(entries);
        Assert.EndsWith("new chat", view.Text); Assert.Equal(0, view.Page);
        Assert.Equal(2, view.PageCount);
    }

    [Fact]
    public void OlderPageAnchorsTheExactEntryEvenWithIdenticalTextAndTime()
    {
        var entries = new List<JournalEntry> { Entry("same"), Entry("same"), Entry("latest") };
        var view = new JournalFilterSnapshot(); view.Open(entries); view.NextPage(); view.NextPage();
        var text = view.Text;
        entries.Add(Entry("same")); view.Refresh(entries);
        Assert.Equal(text, view.Text); Assert.Equal(3, view.Page); Assert.False(view.AnchorExpired);
        view.Latest(); Assert.Equal(0, view.Page); Assert.EndsWith("same", view.Text);
        entries.Add(Entry("fresh")); view.Refresh(entries); Assert.EndsWith("fresh", view.Text);
    }

    [Fact]
    public void OlderMultilineChunkKeepsItsOffsetAndExcludedMessagesDoNotMoveIt()
    {
        var entries = new List<JournalEntry> { Entry(string.Concat(Enumerable.Repeat("line\n", 15))) };
        var view = new JournalFilterSnapshot(); view.Open(entries); view.NextFilter(); view.NextPage();
        var text = view.Text;
        entries.Add(Entry("excluded", JournalKind.System)); view.Refresh(entries);
        Assert.Equal(text, view.Text); Assert.Equal(1, view.Page);
        entries.Add(Entry(new string('x', 500))); view.Refresh(entries);
        Assert.Equal(text, view.Text); Assert.Equal(4, view.Page);
    }

    [Fact]
    public void RetentionAtConstantCountPreservesSurvivingAnchorAndReportsExpiredOne()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append(Enumerable.Range(0, 200).Select(index => Entry("message " + index)));
        var view = new JournalFilterSnapshot(); view.Open(history.Entries);
        for (var index = 0; index < 198; index++) view.NextPage();
        var revision = history.Revision;
        history.Append([Entry("200")]); view.Refresh(history.Entries);
        Assert.Equal(200, history.Entries.Count); Assert.True(history.Revision > revision);
        Assert.EndsWith("message 1", view.Text); Assert.Equal(199, view.Page); Assert.False(view.AnchorExpired);
        history.Append([Entry("201")]); view.Refresh(history.Entries);
        Assert.EndsWith("message 2", view.Text); Assert.Equal(199, view.Page);
        Assert.True(view.AnchorExpired); Assert.Contains("oldest available", view.PositionNotice);
        view.Latest(); Assert.False(view.AnchorExpired); Assert.Empty(view.PositionNotice); Assert.EndsWith("201", view.Text);
    }

    [Fact]
    public void EmptyFilterBecomesPopulatedAndReopeningResetsNavigation()
    {
        var view = new JournalFilterSnapshot(); view.Open([]); view.NextFilter(); view.NextFilter();
        Assert.Contains("No item messages", view.Text);
        view.Refresh([Entry("received", JournalKind.Item)]);
        Assert.Equal(JournalFilter.Items, view.Filter); Assert.EndsWith("received", view.Text);
        view.Open([Entry("chat")]); Assert.Equal(JournalFilter.All, view.Filter); Assert.Equal(0, view.Page);
        view.Clear(); Assert.DoesNotContain("chat", view.Text);
    }

    [Fact]
    public void RevisionChangesOnlyWhenBoundHistoryChanges()
    {
        var history = History(); var initial = history.Revision;
        history.Leave(); history.Append([Entry("unbound")]); Assert.Equal(initial, history.Revision);
        history.Bind("seed", 0, 1); Assert.True(history.Revision > initial);
        var bound = history.Revision; history.Bind("seed", 0, 1); history.Append([]);
        Assert.Equal(bound, history.Revision);
        var transfer = Entry("item", JournalKind.Item); transfer.TransferKey = "sender-location";
        history.Append([transfer]); var appended = history.Revision; Assert.True(appended > bound);
        history.Append([transfer]); Assert.Equal(appended, history.Revision);
        history.Leave(); Assert.True(history.Revision > appended);
        var left = history.Revision; history.Leave(); Assert.Equal(left, history.Revision);
        history.Bind("other", 0, 2); Assert.True(history.Revision > left); Assert.Empty(history.Entries);
    }
}
