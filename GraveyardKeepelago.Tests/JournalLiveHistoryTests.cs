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
    public void TwoThousandEntryRetentionKeepsReadingAnchorUntilThatEntryExpires()
    {
        var history = History(); history.Bind("seed", 0, 1);
        history.Append(Enumerable.Range(0, 2000).Select(index => Entry(index.ToString())));
        var view = new JournalScrollView();
        void Refresh() => view.Refresh(history.Entries, 30, _ => 10, 5);
        Refresh(); view.SetNormalized(0); view.Move(15);
        var anchor = history.Entries[1];
        history.Append([Entry("2000")]); Refresh();
        Assert.Equal(2000, history.Entries.Count);
        Assert.Same(anchor, history.Entries[0]); Assert.Equal(5, view.Offset); Assert.False(view.AnchorExpired);
        view.Move(1); history.Append([Entry("2001")]); Refresh();
        Assert.True(view.AnchorExpired); Assert.Equal(0, view.Offset);
        Assert.Equal("2", history.Entries[0].Text);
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
