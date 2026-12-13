using Archipelago.MultiClient.Net;
using GraveyardKeepelago.Journal;
using GraveyardKeepelago.Logic;
using Moq;
using System.Reflection;

namespace GraveyardKeepelago.Tests;

public sealed class JournalCompletionTests
{
    private readonly JournalCompletion _source = new(["Stone", "Stone cutter", "Furnace", "Advanced furnace", "Crème", "Stone"],
        ["Church: First sermon", "Garden: Harvest carrots"]);
    private JournalCompletionSuggestion[] Suggest(string text) => _source.Suggest(text, text.Length, text.Length, text.Length);

    [Theory]
    [InlineData("!hint", "[item name]")]
    [InlineData("!hint_location", "[location name]")]
    [InlineData("!missing", "[location filter]")]
    [InlineData("!checked", "[location filter]")]
    [InlineData("!status", "[tag]")]
    [InlineData("!countdown", "[seconds]")]
    [InlineData("!alias", "[name]")]
    [InlineData("!getitem", "<item name>")]
    public void ParameterHelpExplainsSyntaxWithoutInsertingOrSendingIt(string command, string parameter)
    {
        var suggestion = Assert.Single(Suggest(command), value => value.Value == command + " ");
        Assert.StartsWith(parameter + " — ", suggestion.Description);
        var session = new Mock<IArchipelagoSession>(MockBehavior.Strict);
        var composer = new JournalComposer(() => true, session.Object.Say, _source) { Draft = command };
        var state = new JournalCompletionState(); state.Update(_source, command, command.Length, command.Length, command.Length);
        var current = Assert.Single(state.Suggestions, value => value.Value == suggestion.Value);
        Assert.True(state.Select(current, 6));
        Assert.True(composer.ApplyCompletion(state));
        Assert.Equal(command + " ", composer.Draft);
        session.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("!hi", "!hint ")] [InlineData("!HIN", "!hint ")] [InlineData("!hont", "!hint ")]
    [InlineData("!hint sto", "!hint Stone")] [InlineData("!hint FURN", "!hint Furnace")]
    [InlineData("!hint Furnce", "!hint Furnace")] [InlineData("!getItem sto", "!getitem Stone")]
    [InlineData("!hint_location sermon", "!hint_location Church: First sermon")]
    [InlineData("!missing carrots", "!missing Garden: Harvest carrots")]
    [InlineData("!checked Church", "!checked Church: First sermon")]
    [InlineData("!hint_location Church: sermon", "!hint_location Church: First sermon")]
    public void CommandsAndArgumentsUseTheirOwnCanonicalNamespace(string text, string expected)
        => Assert.Contains(Suggest(text), suggestion => suggestion.Value == expected);

    [Theory]
    [InlineData("normal chat")] [InlineData("/help")] [InlineData("!alias my name")]
    [InlineData("!countdown 10")] [InlineData("!admin password")] [InlineData("!unknown stuff")]
    [InlineData("!hint Church")] [InlineData("!hint_location Furnace")]
    [InlineData("!missing carrots Garden:")]
    public void OrdinaryChatFreeArgumentsAndUnknownCommandsRemainUntouched(string text) => Assert.Empty(Suggest(text));

    [Fact]
    public void PrefixMatchesAreFirstAndCanonicalAccentsAndCaseArePreserved()
    {
        Assert.Equal(new[] { "!hint Stone", "!hint Stone cutter" }, Suggest("!hint sto").Select(s => s.Value));
        Assert.Equal("!hint Furnace", Suggest("!hint furn")[0].Value);
        Assert.Equal("!hint Crème", Assert.Single(Suggest("!hint CRÈME")).Value);
        var caseNames = new JournalCompletion(["stone", "Stone"], []);
        Assert.Equal(2, caseNames.Suggest("!hint sto", 9, 9, 9).Length);
    }

    [Fact]
    public void MiddleEditsAndSelectionsNeverOfferWholeLineReplacement()
    {
        const string text = "!hint sto";
        Assert.Empty(_source.Suggest(text, 5, 5, 5));
        Assert.Empty(_source.Suggest(text, text.Length, 5, text.Length));
        Assert.Empty(_source.Suggest(text, text.Length, 3, 3));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void SlotSourcesContainOnlyEnabledItemsAndActualActiveLocations(int mask)
    {
        var contract = ClientContractLoader.LoadDefault();
        var dlcs = new[] { "STRANGER_SINS", "GAME_OF_CRONE", "BETTER_SAVE_SOUL" };
        bool Enabled(string dlc) => dlc == "BASE_GAME" || Array.IndexOf(dlcs, dlc) is var index && index >= 0 && (mask & 1 << index) != 0;
        var completion = JournalCompletion.ForSlot(contract, Enabled, ["Active location"]);
        var items = completion.Suggest("!hint ", 6, 6, 6).Select(suggestion => suggestion.Description).ToHashSet();
        Assert.Equal(contract.Items.Values.Where(item => Enabled(item.DLC)).Select(item => item.Name).ToHashSet(), items);
        Assert.Equal("!hint_location Active location", Assert.Single(completion.Suggest("!hint_location ", 15, 15, 15)).Value);
    }

    [Fact]
    public void OverlongAndControlCharacterNamesCannotBecomeDrafts()
    {
        var completion = new JournalCompletion([new string('x', JournalComposer.Limit), "bad\nname", "", "Normal"], []);
        Assert.Equal("!hint Normal", Assert.Single(completion.Suggest("!hint ", 6, 6, 6)).Value);
    }

    [Fact]
    public void SelectionMovesWithinListAppliesOnlyToTheSameTextAndClears()
    {
        var state = new JournalCompletionState();
        const string text = "!hint sto";
        state.Update(_source, text, text.Length, text.Length, text.Length);
        Assert.Equal("!hint Stone", state.Selected.Value);
        state.Move(1, 6); Assert.Equal("!hint Stone cutter", state.Selected.Value);
        state.Update(_source, text, text.Length, text.Length, text.Length);
        Assert.Equal("!hint Stone cutter", state.Selected.Value);
        Assert.False(state.TryApply(_source, text + " edited", out _));
        Assert.True(state.TryApply(_source, text, out var value)); Assert.Equal("!hint Stone cutter", value);
        state.Move(1, 6); Assert.Equal("!hint Stone cutter", state.Selected.Value);
        state.Move(-1, 6); Assert.Equal("!hint Stone", state.Selected.Value);
        state.Clear(); Assert.Null(state.Selected); Assert.False(state.TryApply(_source, text, out _));
    }

    [Fact]
    public void OldSourceSuggestionsCannotBeAdoptedByAnotherComposer()
    {
        var state = new JournalCompletionState(); const string text = "!hint ";
        state.Update(_source, text, text.Length, text.Length, text.Length);
        var other = new JournalCompletion(["Other slot item"], []);
        var composer = new JournalComposer(() => true, _ => throw new Xunit.Sdk.XunitException("Completion must never send"), other) { Draft = text };
        Assert.False(composer.ApplyCompletion(state)); Assert.Equal(text, composer.Draft);
        state.Update(other, text, text.Length, text.Length, text.Length);
        Assert.True(composer.ApplyCompletion(state)); Assert.Equal("!hint Other slot item", composer.Draft);
    }

    [Fact]
    public void CompletionNeverSendsOrHintsAndBindingLossDiscardsItsState()
    {
        var session = new Mock<IArchipelagoSession>(MockBehavior.Strict);
        var active = true;
        var composer = new JournalComposer(() => active, session.Object.Say, _source) { Draft = "!hin" };
        var state = new JournalCompletionState(); state.Update(_source, composer.Draft, 4, 4, 4);
        state.Move(1, 6); composer.ApplyCompletion(state); session.VerifyNoOtherCalls();
        composer.Draft = "!hint sto"; state.Update(_source, composer.Draft, 9, 9, 9);
        active = false; Assert.False(composer.ApplyCompletion(state));
        Assert.Empty(composer.Draft); Assert.Null(state.Selected); session.VerifyNoOtherCalls();
        composer.Draft = "late old UI text"; composer.Refresh(); Assert.Empty(composer.Draft);
    }

    [Fact]
    public void ReferencedNativeInputExposesThePreservedSelectionFields()
    {
        foreach (var name in new[] { "mSelectionStart", "mSelectionEnd" })
        {
            var field = typeof(UIInput).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field); Assert.Equal(typeof(int), field.FieldType);
        }
    }
}
