using GraveyardKeepelago.Journal;
using GraveyardKeepelago.GameModifications.UI;
using UnityEngine;

namespace GraveyardKeepelago.Tests;

public sealed class JournalPopupInputTests
{
    [Theory]
    [InlineData(true, true, KeyCode.UpArrow, EventModifiers.None, (int)JournalCompletionKey.Previous)]
    [InlineData(true, true, KeyCode.DownArrow, EventModifiers.CapsLock, (int)JournalCompletionKey.Next)]
    [InlineData(true, true, KeyCode.Tab, EventModifiers.None, (int)JournalCompletionKey.Accept)]
    [InlineData(true, true, KeyCode.Return, EventModifiers.None, (int)JournalCompletionKey.Accept)]
    [InlineData(true, true, KeyCode.KeypadEnter, EventModifiers.None, (int)JournalCompletionKey.Accept)]
    [InlineData(true, true, KeyCode.Escape, EventModifiers.None, (int)JournalCompletionKey.Dismiss)]
    [InlineData(true, false, KeyCode.UpArrow, EventModifiers.None, (int)JournalCompletionKey.None)]
    [InlineData(true, false, KeyCode.Return, EventModifiers.None, (int)JournalCompletionKey.None)]
    [InlineData(true, false, KeyCode.Tab, EventModifiers.None, (int)JournalCompletionKey.None)]
    [InlineData(false, true, KeyCode.Tab, EventModifiers.None, (int)JournalCompletionKey.None)]
    [InlineData(true, true, KeyCode.LeftArrow, EventModifiers.None, (int)JournalCompletionKey.None)]
    [InlineData(true, true, KeyCode.Tab, EventModifiers.Shift, (int)JournalCompletionKey.None)]
    [InlineData(true, true, KeyCode.UpArrow, EventModifiers.Control, (int)JournalCompletionKey.None)]
    [InlineData(true, true, KeyCode.DownArrow, EventModifiers.Alt, (int)JournalCompletionKey.None)]
    [InlineData(true, true, KeyCode.Return, EventModifiers.Command, (int)JournalCompletionKey.None)]
    public void KeysBelongToCompletionOnlyInAnOpenFocusedUnmodifiedList(bool focused, bool visible, KeyCode key, EventModifiers modifiers, int expected)
        => Assert.Equal((JournalCompletionKey)expected, JournalCompletionKeyPolicy.Action(focused, visible, key, modifiers));

    [Fact]
    public void DismissalStaysUntilDraftOrCaretChangesAndRecalledDraftCanStayDismissed()
    {
        var source = new JournalCompletion(["Stone", "Stone cutter"], []); var state = new JournalCompletionState();
        const string text = "!hint sto"; state.Update(source, text, text.Length, text.Length, text.Length);
        Assert.True(state.CanShow); var offered = state.Selected;
        state.Dismiss(); state.Update(source, text, text.Length, text.Length, text.Length);
        Assert.False(state.CanShow); Assert.False(state.Select(offered, 6));
        state.Update(source, text, 2, 2, 2); Assert.False(state.CanShow);
        state.Update(source, text, text.Length, text.Length, text.Length); Assert.True(state.CanShow);
        Assert.False(state.Select(offered, 6));
        state.Dismiss(); state.Update(source, "!hint Stone", 11, 11, 11); Assert.True(state.CanShow);
        state.Dismiss(); Assert.False(state.CanShow);
    }

    [Fact]
    public void OfferedObjectsCannotSelectReplacementDraftOrSourceAndAcceptNeverSends()
    {
        var source = new JournalCompletion(["Stone", "Stone cutter"], []); var state = new JournalCompletionState(); var sends = 0;
        var composer = new JournalComposer(() => true, _ => sends++, source) { Draft = "!hint sto" };
        state.Update(source, composer.Draft, 9, 9, 9); var old = state.Selected;
        composer.Draft = "!hint stone"; state.Update(source, composer.Draft, 11, 11, 11);
        Assert.False(state.Select(old, 6));
        var offered = state.Suggestions[1]; Assert.True(state.Select(offered, 6));
        Assert.True(composer.ApplyCompletion(state)); Assert.Equal("!hint Stone cutter", composer.Draft); Assert.Equal(0, sends);
        var replacement = new JournalCompletion(["Other item"], []); state.Update(replacement, "!hint ", 6, 6, 6);
        Assert.False(state.Select(offered, 6)); Assert.False(composer.ApplyCompletion(state)); Assert.Equal(0, sends);
        composer.Close(); state.Clear(); Assert.Empty(state.Suggestions); Assert.False(state.CanShow);
    }

    [Theory]
    [InlineData("!hint ", true)] [InlineData("!hint_location ", true)]
    [InlineData("!help ", false)] [InlineData("!hint Stone", false)]
    public void AcceptedCommandsOfferArgumentsOnlyWhenAvailable(string accepted, bool expected)
        => Assert.Equal(expected, new JournalCompletion(["Stone"], ["Church"]).HasParameterSuggestions(accepted));

    [Fact]
    public void EnterCompletesCommandsAndArgumentsBeforeSendingTheCompletedDraft()
    {
        var sent = new List<string>(); var source = new JournalCompletion(["Stone"], []);
        var composer = new JournalComposer(() => true, sent.Add, source) { Draft = "!hin" };
        var state = new JournalCompletionState(); state.Update(source, composer.Draft, 4, 4, 4);
        Assert.Equal(JournalSubmitResult.Completed, composer.SubmitInput(state, true));
        Assert.Equal("!hint ", composer.Draft); Assert.Empty(sent);
        state.Update(source, composer.Draft, 6, 6, 6);
        Assert.Equal(JournalSubmitResult.Completed, composer.SubmitInput(state, true));
        Assert.Equal("!hint Stone", composer.Draft); Assert.Empty(sent);
        state.Dismiss();
        Assert.Equal(JournalSubmitResult.Sent, composer.SubmitInput(state, false));
        Assert.Equal("!hint Stone", Assert.Single(sent)); Assert.Empty(composer.Draft);
        Assert.Equal(JournalSubmitResult.Ignored, composer.SubmitInput(state, false)); Assert.Single(sent);
    }

    [Fact]
    public void EnterWithoutAnOpenListSendsTheExactTextAndKeepsValidation()
    {
        var sent = new List<string>(); var composer = new JournalComposer(() => true, sent.Add) { Draft = "  Crème [text]  " };
        var state = new JournalCompletionState();
        Assert.Equal(JournalSubmitResult.Sent, composer.SubmitInput(state, false));
        Assert.Equal("  Crème [text]  ", Assert.Single(sent));
        composer.Draft = "line\nbreak";
        Assert.Equal(JournalSubmitResult.Ignored, composer.SubmitInput(state, false)); Assert.Single(sent);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void EnterCannotUseAnInvalidatedSessionForCompletionOrSending(bool popupOpen)
    {
        var source = new JournalCompletion(["Stone"], []); var state = new JournalCompletionState(); var sent = new List<string>();
        var composer = new JournalComposer(() => false, sent.Add, source) { Draft = "!hin" };
        state.Update(source, composer.Draft, 4, 4, 4);
        Assert.Equal(JournalSubmitResult.Ignored, composer.SubmitInput(state, popupOpen));
        Assert.Empty(sent); Assert.Empty(composer.Draft);
    }

    [Fact]
    public void AnUnusableOpenSuggestionNeverFallsThroughToSending()
    {
        var source = new JournalCompletion(["Stone"], []); var other = new JournalCompletion(["Other"], []);
        var sent = new List<string>(); var state = new JournalCompletionState();
        var composer = new JournalComposer(() => true, sent.Add, source) { Draft = "!hint " };
        state.Update(other, composer.Draft, 6, 6, 6);
        Assert.Equal(JournalSubmitResult.Ignored, composer.SubmitInput(state, true));
        Assert.Empty(sent); Assert.Equal("!hint ", composer.Draft);
    }
}
