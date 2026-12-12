using Archipelago.MultiClient.Net.DataPackage;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.Technologies;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class TechnologyRewardPreviewTests
{
    private static readonly Dictionary<string, long> Active = new() { ["Hardspares - Unlock 1"] = 20 };
    private static RewardPlacement Placement(string name = "Crème") => new() { Item = name, Recipient = "René", Game = "Other Game" };
    private static IReadOnlyDictionary<long, RewardPlacement> Results(string name = "Crème") =>
        new Dictionary<long, RewardPlacement> { [20] = Placement(name) };
    private static TechnologyRewardPreviews Feed(Func<long[], Task<IReadOnlyDictionary<long, RewardPlacement>>> fetch,
        Action<string>? warning = null) => new(TechnologyCatalog.LoadDefault(), Active, _ => true, fetch,
            warning ?? (_ => throw new Xunit.Sdk.XunitException("Unexpected failure")));

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void OnlyActiveLocationsFromEnabledDLCsAreScoutedInStableOrder(int mask)
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var dlcs = new[] { "STRANGER_SINS", "GAME_OF_CRONE", "BETTER_SAVE_SOUL" };
        bool Enabled(string dlc) => dlc == "BASE_GAME" || Array.IndexOf(dlcs, dlc) is var index && index >= 0 && (mask & 1 << index) != 0;
        var names = catalog.Definitions.Values.SelectMany(def => def.QuestReward != null ? new[] { def.QuestReward } : def.Locations)
            .Distinct().ToArray();
        var active = names.Where((_, index) => index % 2 == 0).Select((name, index) => (name, id: (long)(1000 - index)))
            .ToDictionary(pair => pair.name, pair => pair.id);
        long[]? requested = null;
        var feed = new TechnologyRewardPreviews(catalog, active, Enabled, ids =>
        {
            requested = ids;
            return Task.FromResult<IReadOnlyDictionary<long, RewardPlacement>>(ids.ToDictionary(id => id, _ => Placement()));
        }, _ => throw new Xunit.Sdk.XunitException("Unexpected failure"));
        Assert.True(feed.Update(0));
        foreach (var (id, definition) in catalog.Definitions)
        {
            var expected = Enabled(definition.DLC)
                ? (definition.QuestReward != null ? new[] { definition.QuestReward } : definition.Locations).Where(active.ContainsKey)
                : [];
            Assert.Equal(expected, feed.Locations(id));
        }
        var expectedIDs = catalog.Definitions.Where(pair => Enabled(pair.Value.DLC))
            .SelectMany(pair => feed.Locations(pair.Key)).Select(name => active[name]).Distinct().Order().ToArray();
        Assert.Equal(expectedIDs, requested);
        Assert.Empty(feed.Locations("not a technology"));
    }

    [Fact]
    public void PendingRequestIsNotRepeatedAndResultsArePublishedOnlyWhenComplete()
    {
        var task = new TaskCompletionSource<IReadOnlyDictionary<long, RewardPlacement>>();
        var calls = 0;
        var feed = Feed(_ => { calls++; return task.Task; });
        Assert.False(feed.Update(0));
        Assert.False(feed.Update(1));
        Assert.Null(feed.Get(Active.Keys.Single()));
        task.SetResult(Results());
        Assert.True(feed.Update(2));
        Assert.Equal("Crème", feed.Get(Active.Keys.Single()).Item);
        Assert.False(feed.Update(3));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void TimedOutOldResponseCannotOverwriteRetryOrAnotherSession()
    {
        var old = new TaskCompletionSource<IReadOnlyDictionary<long, RewardPlacement>>();
        var calls = 0;
        var warnings = new List<string>();
        var feed = Feed(_ => ++calls == 1 ? old.Task : Task.FromResult(Results("New")), warnings.Add);
        Assert.False(feed.Update(0));
        Assert.False(feed.Update(20));
        Assert.False(feed.Update(24));
        Assert.True(feed.Update(25));
        old.SetResult(Results("Old"));
        Assert.False(feed.Update(26));
        Assert.Equal("New", feed.Get(Active.Keys.Single()).Item);
        var otherSession = Feed(_ => Task.FromResult(Results("Other slot")));
        Assert.Null(otherSession.Get(Active.Keys.Single()));
        Assert.True(otherSession.Update(0));
        Assert.Equal("Other slot", otherSession.Get(Active.Keys.Single()).Item);
        Assert.Single(warnings);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void FailureOrPartialResponseRetriesWithoutPublishingIncompleteData(bool partial)
    {
        var calls = 0;
        var warnings = new List<string>();
        var feed = Feed(_ => ++calls > 1 ? Task.FromResult(Results()) : partial
            ? Task.FromResult<IReadOnlyDictionary<long, RewardPlacement>>(new Dictionary<long, RewardPlacement>())
            : throw new IOException("Do not log arbitrary server error text"), warnings.Add);
        Assert.False(feed.Update(0));
        Assert.Null(feed.Get(Active.Keys.Single()));
        Assert.False(feed.Update(4));
        Assert.True(feed.Update(5));
        Assert.Single(warnings);
        Assert.DoesNotContain("server error", warnings.Single());
    }

    [Fact]
    public void EmptySlotDoesNotSendAScoutRequest()
    {
        var feed = new TechnologyRewardPreviews(TechnologyCatalog.LoadDefault(), new Dictionary<string, long>(),
            _ => true, _ => throw new Xunit.Sdk.XunitException("No network call expected"), _ => { });
        Assert.False(feed.Update(0));
        Assert.False(feed.Update(50));
        Assert.Empty(feed.Locations("Hardspares"));
    }

    [Fact]
    public void FaultedAsyncRequestCanRetryAndDoesNotExposeErrorText()
    {
        var calls = 0;
        var warnings = new List<string>();
        var feed = Feed(_ => ++calls == 1
            ? Task.FromException<IReadOnlyDictionary<long, RewardPlacement>>(new IOException("private details"))
            : Task.FromResult(Results()), warnings.Add);
        Assert.False(feed.Update(0));
        Assert.True(feed.Update(5));
        Assert.DoesNotContain("private details", Assert.Single(warnings));
    }

    [Fact]
    public void TooltipTextKeepsLatinAccentsAndEscapesNGUIMarkup()
    {
        var placement = Placement("Crème [FF0000]");
        Assert.Equal("Crème ［FF0000］", TechnologyRewardPreviews.Name(placement));
        Assert.Equal("René · Other Game\nLocation", TechnologyRewardPreviews.Description(placement, "Location"));
        Assert.Equal("Archipelago …", TechnologyRewardPreviews.Name(null!));
        Assert.Equal("Location", TechnologyRewardPreviews.Description(null!, "Location"));
    }

    [Fact]
    public void UnknownClassificationStaysPlainRatherThanBecomingFiller()
    {
        var placement = Placement("Crème [c]");
        Assert.Equal("Crème ［c］", TechnologyRewardPreviews.Name(placement));
        Assert.Null(placement.Flags);
        placement.Flags = 0;
        Assert.Equal("[c][00EEEE]Crème ［c］[-][/c]", TechnologyRewardPreviews.Name(placement));
    }

    [Theory]
    [InlineData(0, "00EEEE")] [InlineData(1, "79439C")] [InlineData(2, "6D8BE8")] [InlineData(4, "FA8072")]
    [InlineData(3, "79439C")] [InlineData(5, "79439C")] [InlineData(6, "6D8BE8")] [InlineData(7, "79439C")]
    public void PreviewNamesUseReferenceLightBackgroundPaletteAndEscapeNetworkMarkup(int flags, string color)
    {
        var placement = Placement("Crème [url=x][00]item[/url]");
        placement.Flags = (ItemFlags)flags;
        Assert.Equal("[c][" + color + "]Crème ［url=x］［00］item［/url］[-][/c]", TechnologyRewardPreviews.Name(placement));
        Assert.Equal("Crème [url=x][00]item[/url]", placement.Item);
        Assert.Equal("René · Other Game\nLocation", TechnologyRewardPreviews.Description(placement, "Location"));
    }

    [Fact]
    public async Task ServerReadsPlacementsWithNoHintsAndNoCompletedChecks()
    {
        var helper = new Mock<ILocationCheckHelper>(MockBehavior.Strict);
        var resolver = new Mock<IItemInfoResolver>();
        resolver.Setup(value => value.GetItemName(1, "Foreign")).Returns("Crème");
        var player = new PlayerInfo(0, 2, "Bob", "René", "Foreign", [], []);
        var item = new ScoutedItemInfo(new NetworkItem { Item = 1, Location = 20, Player = 2, Flags = ItemFlags.Advancement | ItemFlags.Trap }, "Foreign", "Graveyard Keeper",
            resolver.Object, Mock.Of<IPlayerHelper>(), player);
        helper.Setup(value => value.ScoutLocationsAsync(HintCreationPolicy.None, It.Is<long[]>(ids => ids.SequenceEqual(new long[] { 20 }))))
            .ReturnsAsync(new Dictionary<long, ScoutedItemInfo> { [20] = item });
        var result = await ServerRewardPreviewSource.Read(helper.Object, [20]);
        Assert.Equal("Crème", result[20].Item);
        Assert.Equal("René", result[20].Recipient);
        Assert.Equal("Foreign", result[20].Game);
        Assert.Equal(ItemFlags.Advancement | ItemFlags.Trap, result[20].Flags);
        Assert.Equal("[c][79439C]Crème[-][/c]", TechnologyRewardPreviews.Name(result[20]));
        helper.VerifyAll();
        helper.VerifyNoOtherCalls();
    }

    [Fact]
    public void NativeListsChangeOnlyInsideTheMatchingTreeDrawAndRemainUnmodified()
    {
        var tech = new TechDefinition { id = "Hardspares", crafts = ["vanilla"] };
        var other = new TechDefinition { id = "Other", crafts = ["other vanilla"] };
        try
        {
            Assert.Equal("vanilla", Assert.Single(tech.GetVisibleUnlocksList()).id);
            Assert.False(TechnologyTreeVisibleRewardsPatch.TryList(tech, out _));
            TechnologyTreeDrawScope.Current = (tech, Feed(_ => Task.FromResult(Results())));
            Assert.True(TechnologyTreeVisibleRewardsPatch.TryList(tech, out var previews));
            Assert.Equal(Active.Keys.Single(), Assert.Single(previews).id);
            Assert.False(TechnologyTreeVisibleRewardsPatch.TryList(other, out _));
            Assert.Equal("other vanilla", Assert.Single(other.GetVisibleUnlocksList()).id);
            Assert.Equal("vanilla", Assert.Single(tech.GetUnlocksList()).id);
            TechnologyTreeDrawScope.Current = default;
            Assert.False(TechnologyTreeVisibleRewardsPatch.TryList(tech, out _));
            // The same native method used by book/quest dialogs retains its original result.
            Assert.Equal("vanilla", Assert.Single(tech.GetVisibleUnlocksList()).id);
        }
        finally { TechnologyTreeDrawScope.Current = default; }
    }
}
