using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Progression;
using GraveyardKeepelago.Technologies;

namespace GraveyardKeepelago.Tests;

public sealed class TechnologyRewardDialogTests
{
    private const string Book = "Simple and Tasty - Unlock 1";
    private const string Quest = "First Slice - Unlock 1";
    private static readonly Dictionary<string, long> Active = new()
    {
        [Book] = 30, [Quest] = 40, ["First Slice - Unlock 2"] = 41, ["First Slice - Unlock 3"] = 42,
        ["Hardspares - Unlock 1"] = 50,
        ["Important Parts - Unlock 1"] = 60, ["Important Parts - Unlock 2"] = 61, ["Important Parts - Unlock 3"] = 62,
        ["Vegetable Dishes - Unlock 1"] = 71, ["Vegetable Dishes - Unlock 2"] = 72, ["Vegetable Dishes - Unlock 3"] = 73,
    };
    private static IReadOnlyDictionary<long, RewardPlacement> Results(string recipient = "René") =>
        Active.Values.ToDictionary(id => id, id => new RewardPlacement { Item = "Crème " + id, Recipient = recipient, Game = "Other Game" });
    private static TechnologyRewardPreviews Feed(Func<long[], Task<IReadOnlyDictionary<long, RewardPlacement>>>? fetch = null) =>
        new(TechnologyCatalog.LoadDefault(), Active, _ => true, fetch ?? (_ => Task.FromResult(Results())),
            _ => throw new Xunit.Sdk.XunitException("Unexpected failure"));

    public static IEnumerable<object[]> DialogFlags()
    {
        foreach (var book in new[] { false, true })
            for (var flags = 0; flags < 16; flags++)
                yield return [book, (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0];
    }

    [Theory]
    [MemberData(nameof(DialogFlags))]
    public void OnlyForcedBookAndQuestRewardsAreReplaced(bool book, bool forced, bool reveal, bool pseudotech, bool sharedGrant)
    {
        var feed = Feed(_ => throw new Xunit.Sdk.XunitException("Opening must not make network calls"));
        var dialog = new TechnologyRewardDialog();
        dialog.Open(feed, book ? "2min" : "First slice", book ? "recipe_2min" : null!, forced, reveal, pseudotech, sharedGrant);
        Assert.Equal(forced && !reveal && !pseudotech && !sharedGrant, dialog.IsTracked);
        Assert.Equal(dialog.IsTracked, dialog.ShowRewardHeading);
        if (dialog.IsTracked)
            Assert.Equal(book ? [Book] : new[] { Quest, "First Slice - Unlock 2", "First Slice - Unlock 3" },
                dialog.Rows(feed).Select(row => row.Description));
        else
            Assert.Empty(dialog.Rows(feed));
    }

    [Theory]
    [InlineData("2min", null)]
    [InlineData("2min", "recipe_simple_snacks")]
    [InlineData("Hardspares", null)]
    [InlineData("unknown", null)]
    [InlineData(null, null)]
    public void UnrelatedDialogClearsPreviousRewardState(string? technology, string? usedBook)
    {
        var dialog = new TechnologyRewardDialog();
        var feed = Feed();
        dialog.Open(feed, "First slice", null!, true, false, false, false);
        Assert.True(dialog.IsTracked);
        dialog.Open(feed, technology!, usedBook!, true, false, false, false);
        Assert.False(dialog.IsTracked);
        Assert.Empty(dialog.Rows(feed));
    }

    [Fact]
    public void PendingDialogRefreshesFromTheSharedFeedWithoutRepeatedScouting()
    {
        var result = new TaskCompletionSource<IReadOnlyDictionary<long, RewardPlacement>>();
        var calls = 0;
        var feed = Feed(_ => { calls++; return result.Task; });
        var dialog = new TechnologyRewardDialog();
        dialog.Open(feed, "2min", "recipe_2min", true, false, false, false);
        Assert.Equal("Archipelago …", Assert.Single(dialog.Rows(feed)).Name);
        Assert.True(dialog.NeedsRefresh(feed));
        dialog.MarkRendered(feed);
        Assert.False(dialog.NeedsRefresh(feed));
        Assert.False(feed.Update(0));
        result.SetResult(Results());
        Assert.True(feed.Update(1));
        var row = Assert.Single(dialog.Rows(feed));
        Assert.Equal("Crème 30", row.Name);
        Assert.Equal("René · Other Game\n" + Book, row.Description);
        Assert.Equal("Crème 30", row.Placement.Item);
        dialog.Clear();
        dialog.Open(feed, "First slice", null!, true, false, false, false);
        Assert.Equal(new[] { "Crème 40", "Crème 41", "Crème 42" }, dialog.Rows(feed).Select(row => row.Name));
        Assert.False(feed.Update(2));
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData("Journalist", null)]
    [InlineData("Vegetable set", "recipe_vegetable_set")]
    public void EitherResearchSourcePreviewsTheSameLocations(string technology, string? book)
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var locations = catalog.Definitions[technology].Locations;
        var active = locations.Select((name, index) => (name, id: (long)index)).ToDictionary(pair => pair.name, pair => pair.id);
        var feed = new TechnologyRewardPreviews(catalog, active, _ => true, _ => throw new InvalidOperationException(), _ => { });
        var dialog = new TechnologyRewardDialog();

        dialog.Open(feed, technology, null!, true, false, false, false);
        Assert.Equal(locations, dialog.Rows(feed).Select(row => row.Description));
        dialog.Open(feed, technology, book!, book != null, false, false, false);
        Assert.Equal(locations, dialog.Rows(feed).Select(row => row.Description));
    }

    [Theory]
    [InlineData("Important parts", false, 60)]
    [InlineData("Vegetable dishes", true, 71)]
    public void ResearchDialogShowsTheThreeApRewardsWhenPlacementsArrive(string technology, bool forced, int firstLocation)
    {
        var result = new TaskCompletionSource<IReadOnlyDictionary<long, RewardPlacement>>();
        var feed = Feed(_ => result.Task);
        var dialog = new TechnologyRewardDialog();

        dialog.Open(feed, technology, null!, forced, false, false, false);
        Assert.True(dialog.IsTracked);
        Assert.Equal(forced, dialog.ShowRewardHeading);
        Assert.All(dialog.Rows(feed), row => Assert.Equal("Archipelago …", row.Name));
        Assert.Equal(3, dialog.Rows(feed).Count);

        Assert.False(feed.Update(0));
        result.SetResult(Results());
        Assert.True(feed.Update(1));
        Assert.Equal(Enumerable.Range(firstLocation, 3).Select(id => "Crème " + id),
            dialog.Rows(feed).Select(row => row.Name));
    }

    [Theory]
    [InlineData("Important parts", false, false, false, true)]
    [InlineData("Important parts", true, false, false, false)]
    [InlineData("Important parts", false, true, false, false)]
    [InlineData("Important parts", false, false, true, false)]
    [InlineData("Softspares", false, false, false, false)]
    [InlineData("2min", false, false, false, false)]
    [InlineData("First slice", false, false, false, false)]
    public void ResearchConfirmationRequiresActivePurchasableTechnology(
        string technology, bool reveal, bool pseudotech, bool sharedGrant, bool expected)
    {
        var dialog = new TechnologyRewardDialog();
        dialog.Open(Feed(), technology, null!, false, reveal, pseudotech, sharedGrant);
        Assert.Equal(expected, dialog.IsTracked);
    }

    [Fact]
    public void DisconnectOrNewBindingCannotShowPlacementsFromTheOldDialog()
    {
        var old = new TaskCompletionSource<IReadOnlyDictionary<long, RewardPlacement>>();
        var feed = Feed(_ => old.Task);
        var dialog = new TechnologyRewardDialog();
        dialog.Open(feed, "2min", "recipe_2min", true, false, false, false);
        feed.Update(0);
        dialog.MarkRendered(feed);
        Assert.True(dialog.NeedsRefresh(null!));
        var unavailable = Assert.Single(dialog.Rows(null!));
        Assert.Equal("Preview unavailable", unavailable.Description);
        Assert.Null(unavailable.Placement);
        var newFeed = Feed(_ => Task.FromResult(Results("New slot")));
        old.SetResult(Results("Old slot"));
        Assert.True(feed.Update(1));
        Assert.True(newFeed.Update(1));
        Assert.Equal(unavailable, Assert.Single(dialog.Rows(newFeed)));
        dialog.Clear();
        Assert.False(dialog.IsTracked);
        Assert.Empty(dialog.Rows(feed));
        dialog.Open(newFeed, "2min", "recipe_2min", true, false, false, false);
        Assert.Contains("New slot", Assert.Single(dialog.Rows(newFeed)).Description);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void DisabledDLCsAndInactiveLocationsCannotCreateRewardDialogs(int mask)
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var dlcs = new[] { "STRANGER_SINS", "GAME_OF_CRONE", "BETTER_SAVE_SOUL" };
        bool Enabled(string dlc) => dlc == "BASE_GAME" || Array.IndexOf(dlcs, dlc) is var index && index >= 0 && (mask & 1 << index) != 0;
        var active = catalog.Definitions.Values.SelectMany(def => def.QuestReward != null ? new[] { def.QuestReward }.Concat(def.Locations) : def.Locations)
            .Distinct().Select((name, index) => (name, id: (long)index)).ToDictionary(pair => pair.name, pair => pair.id);
        foreach (var name in catalog.Definitions["2min"].Locations)
            active.Remove(name);
        var feed = new TechnologyRewardPreviews(catalog, active, Enabled, _ => throw new InvalidOperationException(), _ => { });
        foreach (var (technology, definition) in catalog.Definitions.Where(pair => pair.Value.RecipeItem != null || pair.Value.QuestReward != null || pair.Value.QuestUnlock))
        {
            var dialog = new TechnologyRewardDialog();
            dialog.Open(feed, technology, definition.RecipeItem, true, false, false, false);
            Assert.Equal(Enabled(definition.DLC) && technology != "2min", dialog.IsTracked);
        }
        Assert.False(feed.IsRewardDialog("2min", "recipe_2min", true, false, false, false));
    }

    [Theory]
    [InlineData("First slice", null, 3)]
    [InlineData("2min", "recipe_2min", 3)]
    public void RewardDialogShowsEveryActiveCheck(string technology, string? book, int count)
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var definition = catalog.Definitions[technology];
        var active = definition.Locations.ToDictionary(name => name, name => (long)Array.IndexOf(definition.Locations, name) + 1);
        if (definition.QuestReward is { } reward)
            active.Add(reward, 4);
        var feed = new TechnologyRewardPreviews(catalog, active, _ => true, _ => throw new InvalidOperationException(), _ => { });
        var dialog = new TechnologyRewardDialog();
        dialog.Open(feed, technology, book!, true, false, false, false);
        Assert.Equal(count, dialog.Rows(feed).Count);
    }

    [Fact]
    public void PreviewLeavesBookCompletionAndQuestOKCheckTimingUnchanged()
    {
        var contract = ClientContractLoader.LoadDefault();
        var catalog = TechnologyCatalog.LoadDefault();
        var bound = SaveBoundLocationChecks.Bind(new List<string>(), ("seed", 0, 1), Active, newSave: true);
        var sent = new List<long[]>();
        bound.Connect(("seed", 0, 1), sent.Add);
        var triggers = new LocationTriggerService(bound, new LocationTriggerRegistry(contract, Active.Keys, catalog));
        var checks = new TechnologyGameChecks(triggers, catalog, contract.Items.Values, []);
        var researched = new List<string>();
        var effects = 0;
        void Complete(string id) => checks.Complete(id, researched, () => effects++);
        // The existing book-use hook runs before the dialog's native OK callback.
        Assert.True(checks.TryUseRecipeBook("recipe_2min", "2min", () => Complete("2min")));
        var feed = Feed();
        var dialog = new TechnologyRewardDialog();
        dialog.Open(feed, "2min", "recipe_2min", true, false, false, false);
        feed.Update(0);
        Assert.Single(dialog.Rows(feed));
        Assert.Equal(1, effects);
        Assert.Equal([30L], Assert.Single(sent));
        Assert.True(checks.TryUnlock("2min", false, () => Complete("2min")));
        Assert.Equal(1, effects);
        dialog.Open(feed, "First slice", null!, true, false, false, false);
        Assert.Equal(3, dialog.Rows(feed).Count);
        Assert.Single(sent);
        Assert.DoesNotContain("First slice", researched);
        // The quest's native OK path reports the research checks.
        Assert.True(checks.TryUnlock("First slice", false, () => Complete("First slice")));
        Assert.Equal(2, effects);
        Assert.Equal([40L, 41L, 42L], sent.Last());
        Assert.Equal(3, dialog.Rows(feed).Count);
        Assert.Equal(2, sent.Count);
    }
}
