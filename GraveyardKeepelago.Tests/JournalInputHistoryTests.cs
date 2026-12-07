using GraveyardKeepelago.Journal;
using GraveyardKeepelago.GameModifications.UI;
using UnityEngine;

namespace GraveyardKeepelago.Tests;

public sealed class JournalInputHistoryTests
{
    [Fact]
    public void RecallPreservesExactSentTextAndRestoresEditedDraft()
    {
        var sent = new List<string>();
        var composer = new JournalComposer(() => true, sent.Add);
        composer.Draft = "  Crème  "; Assert.True(composer.Send());
        composer.Draft = "!help"; Assert.True(composer.Send());
        composer.Draft = "unfinished";
        Assert.True(composer.Recall(-1)); Assert.Equal("!help", composer.Draft);
        composer.Recall(-1); Assert.Equal("  Crème  ", composer.Draft);
        composer.Recall(-1); Assert.Equal("  Crème  ", composer.Draft);
        composer.Recall(1); Assert.Equal("!help", composer.Draft);
        composer.Recall(1); Assert.Equal("unfinished", composer.Draft);
        composer.Recall(-1); composer.Draft = "edited recall";
        composer.Recall(-1); Assert.Equal("!help", composer.Draft);
        composer.Recall(1); Assert.Equal("edited recall", composer.Draft);
        Assert.Equal(new[] { "  Crème  ", "!help" }, sent);
    }

    [Fact]
    public void OnlySuccessfulSubmissionsEnterHistory()
    {
        var history = new JournalInputHistory();
        var invalid = new JournalComposer(() => true, _ => { }, history: history) { Draft = "line\nbreak" };
        Assert.False(invalid.Send()); Assert.Equal(0, history.Count);
        var failed = new JournalComposer(() => true, _ => throw new IOException(), history: history) { Draft = "uncertain" };
        Assert.False(failed.Send()); Assert.Equal(0, history.Count); Assert.False(failed.Recall(-1));
        var valid = new JournalComposer(() => true, _ => { }, history: history) { Draft = "sent" };
        Assert.True(valid.Send()); Assert.Equal(1, history.Count);
        valid.Draft = "unsent"; valid.Close();
        Assert.False(valid.Recall(-1)); Assert.Empty(valid.Draft); Assert.Equal(1, history.Count);
    }

    [Fact]
    public void ReopeningKeepsSentLinesButNotDraftAndScopeChangesClearHistory()
    {
        var history = new JournalInputHistory(); var scope = new object(); history.Bind(scope);
        var current = true;
        var first = new JournalComposer(() => current, _ => { }, history: history) { Draft = "sent" };
        first.Send(); first.Draft = "private draft"; first.Recall(-1); first.Close();
        var reopened = new JournalComposer(() => current, _ => { }, history: history);
        reopened.Recall(-1); Assert.Equal("sent", reopened.Draft);
        reopened.Recall(1); Assert.Empty(reopened.Draft);
        history.Bind(scope); Assert.Equal(1, history.Count);
        current = false; reopened.Draft = "obsolete";
        Assert.False(reopened.Recall(-1)); Assert.Empty(reopened.Draft);
        history.Bind(new object()); Assert.Equal(0, history.Count);
        history.Record("other"); history.Clear(); Assert.Equal(0, history.Count);
        Assert.Equal("draft", history.Move(-1, "draft"));
    }

    [Fact]
    public void DisconnectDuringSubmissionCannotRepopulateClearedHistory()
    {
        var history = new JournalInputHistory(); var current = true;
        var composer = new JournalComposer(() => current, _ => { current = false; history.Clear(); }, history: history) { Draft = "sent" };
        Assert.True(composer.Send()); Assert.Equal(0, history.Count);
        Assert.False(composer.CanEdit); Assert.Empty(composer.Draft);
    }

    [Fact]
    public void CapacityAndConsecutiveDuplicatesAreBounded()
    {
        var history = new JournalInputHistory();
        Assert.Equal("draft", history.Move(1, "draft"));
        history.Record(" "); Assert.Equal(0, history.Count);
        for (var index = 0; index <= JournalInputHistory.Capacity; index++)
        { history.Record("line " + index); history.Record("line " + index); }
        Assert.Equal(JournalInputHistory.Capacity, history.Count);
        var text = "draft";
        for (var index = 0; index < JournalInputHistory.Capacity + 5; index++) text = history.Move(-1, text);
        Assert.Equal("line 1", text);
        history.Reset(); Assert.Equal("line 100", history.Move(-1, "fresh"));
        Assert.Equal("fresh", history.Move(1, "line 100"));
    }

    [Theory]
    [InlineData(true, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.None, -1)]
    [InlineData(true, EventType.KeyDown, KeyCode.DownArrow, EventModifiers.CapsLock, 1)]
    [InlineData(false, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.None, 0)]
    [InlineData(true, EventType.KeyUp, KeyCode.UpArrow, EventModifiers.None, 0)]
    [InlineData(true, EventType.KeyDown, KeyCode.LeftArrow, EventModifiers.None, 0)]
    [InlineData(true, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.Shift, 0)]
    [InlineData(true, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.Control, 0)]
    [InlineData(true, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.Alt, 0)]
    [InlineData(true, EventType.KeyDown, KeyCode.UpArrow, EventModifiers.Command, 0)]
    public void OnlyUnmodifiedUpDownInFocusedJournalInputRecall(bool focused, EventType type, KeyCode key, EventModifiers modifiers, int direction)
        => Assert.Equal(direction, JournalHistoryInputPatch.Direction(focused, type, key, modifiers));
}
