using Archipelago.MultiClient.Net;
using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Journal;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class JournalComposerTests
{
    [Theory]
    [InlineData("Crème [FF0000]")]
    [InlineData("!hint Progressive preparation place")]
    [InlineData("  spaces retained  ")]
    public void ExplicitSendSubmitsExactTextOnceAndClearsTheDraft(string text)
    {
        var session = new Mock<IArchipelagoSession>(MockBehavior.Strict);
        session.Setup(value => value.Say(text));
        var composer = new JournalComposer(() => true, session.Object.Say) { Draft = text };
        Assert.True(composer.CanSend);
        // Merely editing, checking state, and refreshing must not submit anything.
        composer.Refresh(); session.VerifyNoOtherCalls();
        Assert.True(composer.Send());
        Assert.Empty(composer.Draft); Assert.False(composer.CanSend);
        Assert.False(composer.Send());
        session.Verify(value => value.Say(text), Times.Once); session.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("")] [InlineData("  ")] [InlineData("line\nbreak")]
    [InlineData("line\rbreak")] [InlineData("tab\there")] [InlineData("control\0text")]
    public void EmptyAndMultilineOrControlTextNeverReachesTheNetwork(string text)
    {
        var calls = 0;
        var composer = new JournalComposer(() => true, _ => calls++) { Draft = text };
        Assert.False(composer.CanSend); Assert.False(composer.Send()); Assert.Equal(0, calls);
        Assert.Equal(text, composer.Draft);
    }

    [Fact]
    public void MessageLengthLimitIsValidatedWithoutSilentlyTruncating()
    {
        var sent = new List<string>();
        var composer = new JournalComposer(() => true, sent.Add) { Draft = new string('é', JournalComposer.Limit + 1) };
        Assert.False(composer.Send()); Assert.Empty(sent);
        Assert.Equal(JournalComposer.Limit + 1, composer.Draft.Length);
        composer.Draft = new string('é', JournalComposer.Limit);
        Assert.True(composer.Send()); Assert.Equal(JournalComposer.Limit, Assert.Single(sent).Length);
    }

    [Theory]
    [InlineData("session")] [InlineData("save")] [InlineData("slot")]
    public void ChangedScopeDropsTheOldDraftAndCannotAdoptAReplacement(string change)
    {
        var originalSession = new Mock<IArchipelagoSession>(MockBehavior.Strict);
        var replacement = new Mock<IArchipelagoSession>(MockBehavior.Strict);
        var session = originalSession.Object;
        var save = "original"; var slot = "original";
        var composer = new JournalComposer(() => ReferenceEquals(session, originalSession.Object) && save == "original" && slot == "original",
            originalSession.Object.Say) { Draft = "old draft" };
        if (change == "session") session = replacement.Object;
        if (change == "save") save = "new";
        if (change == "slot") slot = "new";
        composer.Refresh();
        Assert.Empty(composer.Draft); Assert.False(composer.CanSend); Assert.False(composer.CanEdit);
        session = originalSession.Object; save = slot = "original";
        composer.Draft = "cannot resurrect this window";
        Assert.False(composer.Send());
        originalSession.VerifyNoOtherCalls(); replacement.VerifyNoOtherCalls();
    }

    [Fact]
    public void ScopeIsRecheckedImmediatelyBeforeSubmitting()
    {
        var checks = 0; var calls = 0;
        var composer = new JournalComposer(() => ++checks == 1, _ => calls++) { Draft = "message" };
        Assert.False(composer.Send()); Assert.Equal(0, calls); Assert.Empty(composer.Draft);
    }

    [Fact]
    public void ReentrantSubmitCannotSendTwice()
    {
        var calls = 0;
        JournalComposer composer = null!;
        composer = new JournalComposer(() => true, _ =>
        { calls++; Assert.False(composer.CanSend); Assert.False(composer.Send()); }) { Draft = "message" };
        Assert.True(composer.Send()); Assert.Equal(1, calls);
    }

    [Fact]
    public void SendFailureDoesNotRetryOrExposeExceptionText()
    {
        var calls = 0;
        var composer = new JournalComposer(() => true, _ => { calls++; throw new IOException("private password in exception"); }) { Draft = "message" };
        Assert.False(composer.Send()); Assert.Equal("message", composer.Draft);
        Assert.False(composer.Send()); composer.Refresh(); Assert.Equal(1, calls);
        Assert.False(composer.CanSend); Assert.False(composer.CanEdit);
        Assert.DoesNotContain("private password", composer.Status);
        composer.Close(); Assert.Empty(composer.Draft);
    }

    [Fact]
    public void FailedReadinessCheckAndClosingNeverSubmitDrafts()
    {
        var calls = 0;
        var composer = new JournalComposer(() => throw new InvalidOperationException(), _ => calls++) { Draft = "message" };
        Assert.False(composer.Send()); Assert.Empty(composer.Draft); Assert.Equal(0, calls);
        var closed = new JournalComposer(() => true, _ => calls++) { Draft = "unsent" };
        closed.Close(); Assert.Empty(closed.Draft); Assert.False(closed.Send()); Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(true, true, true)] [InlineData(true, false, false)]
    [InlineData(false, true, false)] [InlineData(false, false, false)]
    public void NativeFormFocusPreventsTheSameKeyFromAlsoPagingTheDialog(bool selectedForm, bool currentDialog, bool block)
        => Assert.Equal(block, NativeFormKeyboardFocusPatch.ShouldBlock(selectedForm, currentDialog));
}
