using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using KaitoKid.Utilities.Interfaces;
using Moq;

namespace GraveyardKeepelago.Tests;

public sealed class TechnologyGameChecksTests
{
    [Fact]
    public void CampfireIsUnavailableWhenTheDlcChecksAreInactive()
    {
        var (checks, sent) = BindOnline(new Dictionary<string, long> { [Book] = 30 });
        Assert.False(checks.TryUnlock("Persistence", purchased: false, () => { }));
        Assert.False(checks.CanReflectAtCampfire());
        checks.ReflectAtCampfire(_ => throw new InvalidOperationException());
        Assert.Empty(sent);
    }

    [Theory]
    [InlineData("Persistence", false)]
    [InlineData("Industriousness", false)]
    [InlineData("Eloquence", false)]
    [InlineData("Eloquence", true)]
    public void CampfireAfterAnyEndingReportsOnlyTheOriginalThreeChecksPerMissingTechnology(
        string ending, bool readBookBeforeEnding)
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var eligible = catalog.Definitions.Where(entry => entry.Value.CampfireResearch).ToArray();
        Assert.Equal(20, eligible.Length);
        var endingLocation = ClientContractLoader.LoadDefault().Locations["LOCATION_GAME_OF_CRONE_REWARD_COMPLETE_STORY"].Name;
        var unrelated = catalog.Definitions["tech_bag_universal"].Locations;
        var active = eligible.SelectMany(entry => entry.Value.Locations).Concat(unrelated).Append(endingLocation)
            .Select((name, index) => (name, id: (long)index + 1)).ToDictionary(pair => pair.name, pair => pair.id);
        var (checks, sent) = BindOnline(active);
        var completed = new List<string>();
        Action Prepare(string id) => () => completed.Add(id);

        Assert.False(checks.CanReflectAtCampfire());
        checks.ReflectAtCampfire(Prepare);
        Assert.Empty(sent);

        if (readBookBeforeEnding)
        {
            var cooked = catalog.Definitions["Vegetable set"];
            Assert.True(checks.TryUseRecipeBook(cooked.RecipeItem, "Vegetable set", () => { }));
            Assert.Equal(cooked.Locations.Select(name => active[name]).Order(), Assert.Single(sent));
            sent.Clear();
        }

        Assert.True(checks.TryUnlock(ending, purchased: false, () => { }));
        Assert.Equal([active[endingLocation]], Assert.Single(sent));
        sent.Clear();

        Assert.True(checks.CanReflectAtCampfire());
        checks.ReflectAtCampfire(Prepare);
        var missing = eligible.Where(entry => !readBookBeforeEnding || entry.Key != "Vegetable set").ToArray();
        Assert.Equal(missing.Select(entry => entry.Key), completed);
        Assert.Equal(missing.Length, sent.Count);
        for (var index = 0; index < missing.Length; index++)
            Assert.Equal(missing[index].Value.Locations.Select(name => active[name]).Order(), sent[index]);
        Assert.False(checks.CanReflectAtCampfire());
        checks.ReflectAtCampfire(Prepare);
        Assert.Equal(missing.Length, completed.Count);
        Assert.Equal(missing.Length, sent.Count);
    }

    [Fact]
    public void ReceivedTechnologyCompletesWithoutReportingItsQuestCheck()
    {
        var questName = ClientContractLoader.LoadDefault().Locations[Quest].Name;
        var (checks, sent) = BindOnline(new Dictionary<string, long> { [questName] = 40 });
        var researched = new List<string>();
        var effects = 0;
        void Complete() => checks.Complete("First slice", researched, () => effects++);

        Assert.True(checks.TryUnlock("First slice", purchased: false, Complete, fromSharedGrant: true));
        Assert.True(checks.TryUnlock("First slice", purchased: false, Complete, fromSharedGrant: true));
        Assert.Equal(["First slice"], researched);
        Assert.Equal(1, effects);
        Assert.Empty(sent);

        Assert.True(checks.TryUnlock("First slice", purchased: false, Complete));
        Assert.Equal([40L], Assert.Single(sent));
        Assert.Equal(1, effects);
    }

    private const string Book = "Simple and Tasty - Unlock 1";
    private const string Quest = "LOCATION_TUTORIAL_REWARD_ENTER_MORGUE_WITH_CORPSE";
    private static readonly (string, int, int) Identity = ("seed", 0, 1);

    [Fact]
    public void ResearchReportsOnlyPurchasedActiveLocationsAndRunsEffectsOnce()
    {
        var active = new Dictionary<string, long>
        {
            ["Hardspares - Unlock 1"] = 10,
            ["Hardspares - Unlock 3"] = 12,
        };
        var (checks, sent) = BindOnline(active);
        var researched = new List<string>();
        var effects = 0;
        void Complete() => checks.Complete("Hardspares", researched, () => effects++);

        Assert.True(checks.TryUnlock("Hardspares", purchased: true, Complete));
        Assert.True(checks.TryUnlock("Hardspares", purchased: true, Complete));
        Assert.False(checks.TryUnlock("soul_sins_2", purchased: true, Complete));
        Assert.False(checks.TryUnlock("hardspares", purchased: true, Complete));
        Assert.Equal(["Hardspares"], researched);
        Assert.Equal(1, effects);
        Assert.Equal([10L, 12L], Assert.Single(sent));
    }

    [Fact]
    public void DirectUnlockAndPurchaseCannotClaimARecipeBookCheck()
    {
        var (checks, sent) = BindOnline(new Dictionary<string, long>
        {
            [Book] = 30,
            ["Hardspares - Unlock 1"] = 10,
        });

        Assert.True(checks.TryUnlock("2min", purchased: false, () => { }));
        Assert.True(checks.TryUnlock("2min", purchased: true, () => { }));
        Assert.True(checks.TryUnlock("Hardspares", purchased: false, () => { }));
        Assert.False(checks.TryUseRecipeBook("recipe_2min", "Hardspares", () => throw new InvalidOperationException()));
        Assert.False(checks.TryUseRecipeBook("recipe_simple_snacks", "2min", () => throw new InvalidOperationException()));
        Assert.Empty(sent);
    }

    [Fact]
    public void BookIsRecordedBeforeCompletionAndItsDialogDoesNotRepeatEffects()
    {
        var (checks, sent) = BindOnline(new Dictionary<string, long>
        {
            [Book] = 30,
            ["Simple and Tasty - Unlock 2"] = 31,
            ["Simple and Tasty - Unlock 3"] = 32,
        });
        var researched = new List<string>();
        var effects = 0;
        void Complete()
        {
            Assert.Equal([30L, 31L, 32L], Assert.Single(sent));
            checks.Complete("2min", researched, () => effects++);
        }

        Assert.True(checks.TryUseRecipeBook("recipe_2min", "2min", Complete));
        Assert.True(checks.TryUnlock("2min", purchased: false, Complete));
        Assert.True(checks.TryUseRecipeBook("recipe_2min", "2min", Complete));
        Assert.Equal(1, effects);
        Assert.Equal(["2min"], researched);
    }

    [Fact]
    public void QuestUnlockReportsTheQuestRewardAndThreeResearchChecks()
    {
        var questName = ClientContractLoader.LoadDefault().Locations[Quest].Name;
        var (checks, sent) = BindOnline(new Dictionary<string, long>
        {
            [questName] = 40,
            ["First Slice - Unlock 1"] = 41,
            ["First Slice - Unlock 2"] = 42,
            ["First Slice - Unlock 3"] = 43,
        });
        var researched = new List<string>();

        Assert.True(checks.TryUnlock("First slice", purchased: false,
            () => checks.Complete("First slice", researched, () => Assert.Contains("First slice", researched))));
        Assert.Equal(["First slice"], researched);
        Assert.Equal([40L, 41L, 42L, 43L], Assert.Single(sent));
    }

    [Theory]
    [InlineData("Jelly", "Jelly - Unlock", 3)]
    [InlineData("Garden beds", "Garden Beds - Unlock", 3)]
    [InlineData("Honey cake", "Honey Cake - Unlock", 3)]
    [InlineData("Fish", "Fish Dishes - Unlock", 3)]
    [InlineData("French cuisine", "Egg Dishes - Unlock", 3)]
    [InlineData("soul_sins_1", "Beginner Healer - Unlock", 3)]
    public void NativeQuestUnlockReportsItsResearchChecks(string technology, string prefix, int count)
    {
        var active = Enumerable.Range(1, count).ToDictionary(index => $"{prefix} {index}", index => (long)index);
        var (checks, sent) = BindOnline(active);
        Assert.True(checks.TryUnlock(technology, purchased: false, () => { }, fromSharedGrant: true));
        Assert.Empty(sent);
        Assert.True(checks.TryUnlock(technology, purchased: false, () => { }));
        Assert.True(checks.TryUnlock(technology, purchased: false, () => { }));
        Assert.Equal(active.Values.ToArray(), Assert.Single(sent));
    }

    [Theory]
    [InlineData("Journalist", null)]
    [InlineData("Advanced gravestones", "recipe_advanced_gravestones")]
    [InlineData("Advanced gravestones II", "recipe_advanced_gravestones_2")]
    [InlineData("Vegetable set", "recipe_vegetable_set")]
    [InlineData("Milk processing", "recipe_milk_processing")]
    [InlineData("In Lentil We Trust", "recipe_in_lentil_we_trust")]
    [InlineData("tech_bag_farming", "recipe_bag_farming")]
    [InlineData("tech_bag_fishing", "recipe_bag_fishing")]
    public void AlternateResearchRoutesUseTheSameChecksInEitherOrder(string technology, string? book)
    {
        var names = TechnologyCatalog.LoadDefault().Definitions[technology].Locations;
        var active = names.Select((name, index) => (name, id: (long)index + 1)).ToDictionary(pair => pair.name, pair => pair.id);
        foreach (var questFirst in new[] { true, false })
        {
            var (checks, sent) = BindOnline(active);
            var researched = new List<string>();
            var effects = 0;
            void Complete() => checks.Complete(technology, researched, () => effects++);
            void Quest() => Assert.True(checks.TryUnlock(technology, purchased: false, Complete));
            void Alternate()
            {
                if (book == null)
                    Assert.True(checks.TryUnlock(technology, purchased: true, Complete));
                else
                    Assert.True(checks.TryUseRecipeBook(book, technology, Complete));
            }

            if (questFirst) Quest(); else Alternate();
            Assert.Equal(active.Values.ToArray(), Assert.Single(sent));
            if (questFirst) Alternate(); else Quest();
            Assert.Single(sent);
            Assert.Equal(1, effects);
        }
    }

    [Fact]
    public void UnusedAlchemistBookIsNotAResearchSource()
    {
        var (checks, sent) = BindOnline(new Dictionary<string, long> { ["Alchemists Bag - Unlock 1"] = 31 });
        Assert.False(checks.TryUseRecipeBook("recipe_bag_alchemy", "tech_bag_alchemy", () => { }));
        Assert.Empty(sent);
        Assert.True(checks.TryUnlock("tech_bag_alchemy", purchased: false, () => { }));
        Assert.Equal([31L], Assert.Single(sent));
    }

    [Theory]
    [InlineData("Vegetable dishes", "Farmer - Ask about farming", "Vegetable Dishes")]
    [InlineData("Fish", "Lighthouse Keeper - Ask about fish dishes", "Fish Dishes")]
    [InlineData("French cuisine", "The Village - Look at Eggs", "Egg Dishes")]
    [InlineData("Gathering", "Gerry Reward - Come back from the village (1)", "Gathering")]
    [InlineData("Bread", "Gerry Reward - Come back from the village (2)", "Bread")]
    public void ResearchDialogueReportsItsOwnCheckAndAllThreeResearchChecksTogether(
        string technology, string dialogue, string research)
    {
        var (checks, sent) = BindOnline(new Dictionary<string, long>
        {
            [dialogue] = 20,
            [$"{research} - Unlock 1"] = 21,
            [$"{research} - Unlock 2"] = 22,
            [$"{research} - Unlock 3"] = 23,
        });
        var researched = new List<string>();
        var effects = 0;
        void Complete() => checks.Complete(technology, researched, () => effects++);

        Assert.True(checks.TryUnlock(technology, purchased: false, () => { }, fromSharedGrant: true));
        Assert.Empty(sent);
        Assert.True(checks.TryUnlock(technology, purchased: false, Complete));
        Assert.True(checks.TryUnlock(technology, purchased: false, Complete));

        Assert.Equal([20L, 21L, 22L, 23L], Assert.Single(sent));
        Assert.Equal([technology], researched);
        Assert.Equal(1, effects);
    }

    [Fact]
    public void OfflineActionsReloadAndReplayOnlyForTheOriginalSlot()
    {
        var active = new Dictionary<string, long> { ["Hardspares - Unlock 2"] = 11, [Book] = 30 };
        var phrases = new List<string> { "vanilla_phrase" };
        var original = SaveBoundLocationChecks.Bind(phrases, Identity, active, newSave: true);
        var checks = Create(original, active.Keys);
        var sent = new List<long[]>();
        original.Connect(Identity, sent.Add);
        original.Disconnect();
        checks.TryUnlock("Hardspares", purchased: true, () => { });
        checks.TryUseRecipeBook("recipe_2min", "2min", () => { });
        Assert.Empty(sent);

        var saved = new List<string>(phrases);
        Assert.Throws<InvalidDataException>(() =>
            SaveBoundLocationChecks.Bind(saved, ("seed", 0, 2), active, newSave: false));
        var otherSave = SaveBoundLocationChecks.Bind(new List<string>(), ("seed", 0, 2), active, newSave: true);
        Assert.True(otherSave.Connect(("seed", 0, 2), sent.Add));
        Assert.Empty(sent);

        var reloaded = SaveBoundLocationChecks.Bind(saved, Identity, active, newSave: false);
        Assert.True(reloaded.Connect(Identity, sent.Add));
        var rebound = Create(reloaded, active.Keys);
        rebound.TryUnlock("Hardspares", purchased: true, () => { });
        rebound.TryUseRecipeBook("recipe_2min", "2min", () => { });
        Assert.Equal([11L, 30L], Assert.Single(sent));
        Assert.Contains("vanilla_phrase", saved);
    }

    [Fact]
    public void TechnologyLeavesControlledGrantsForItemReceiptAndKeepsNativeUnlocks()
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var contract = ClientContractLoader.LoadDefault();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var dlcs = new DLCManager(Mock.Of<ILogger>(), []);
        var checks = new TechnologyGameChecks(service, catalog,
            contract.Items.Values.Where(item => dlcs.IsContentEnabled(item.DLC)), ["tech_alchemy_begins", "unlock_totems"]);

        Assert.Equal(["souls_builddesk:p:corpse_bed_place"],
            checks.GetCrafts(["ex:mf_preparation_1:flesh", "@ex:mf_preparation_2:flesh", "@morgue_builddesk:p:corpse_bed_place", "@souls_builddesk:p:corpse_bed_place"]));
        Assert.Equal(["unmanaged_work"], checks.GetWorks(["@t_iron_ore_1", "@unmanaged_work"]));
        Assert.Equal(["unmanaged_perk"], checks.GetPerks(["@p_t_beeswax", "@unmanaged_perk"]));
        Assert.True(checks.ShouldSuppressScriptCraft("tech_alchemy_begins", "@keeper_room_builddesk:p:keeper_room_picture_1"));
        Assert.False(checks.ShouldSuppressScriptCraft("unrelated_flow", "keeper_room_builddesk:p:keeper_room_picture_1"));
        Assert.False(checks.ShouldSuppressScriptCraft("unlock_totems", "souls_builddesk::soul_totem_souls"));

        var withSouls = Create(Mock.Of<ILocationChecker>(), []);
        Assert.True(withSouls.ShouldSuppressScriptCraft("unlock_totems", "souls_builddesk::soul_totem_souls"));
    }

    [Theory]
    [InlineData(true, false, true, true, true)]
    [InlineData(true, false, false, true, false)]
    [InlineData(false, false, true, true, false)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, false, true, false, false)]
    public void MappedBlueprintRevealResumesTheQuestWithoutSendingAnotherCheck(
        bool pseudotech, bool applyingItem, bool activeLocation, bool boundSave, bool skip)
    {
        var name = ClientContractLoader.LoadDefault().Locations["LOCATION_DONKEY_MEET"].Name;
        var active = new Dictionary<string, long>();
        if (activeLocation) active[name] = 6;
        var (checks, sent) = BindOnline(active, enabledItems: []);
        var resumes = 0;

        Assert.Equal(skip, TechnologyRewardDialogPatch.TrySkipCraftReveal(
            ["keeper_room_builddesk:p:keeper_room_picture_7"], pseudotech, applyingItem,
            boundSave ? checks : null!, () => resumes++));
        Assert.Equal(skip ? 1 : 0, resumes);
        Assert.Empty(sent);
    }

    [Fact]
    public void CraftRevealUsesEnabledApGrantsOutsideTechnologyScripts()
    {
        var catalog = TechnologyCatalog.LoadDefault();
        var contract = ClientContractLoader.LoadDefault();
        var service = new LocationTriggerService(Mock.Of<ILocationChecker>(), new LocationTriggerRegistry(contract, [], catalog));
        var dlcs = new DLCManager(Mock.Of<ILogger>(), []);
        var checks = new TechnologyGameChecks(service, catalog,
            contract.Items.Values.Where(item => dlcs.IsContentEnabled(item.DLC)), []);
        var resumes = 0;

        Assert.True(TechnologyRewardDialogPatch.TrySkipCraftReveal(
            ["vanilla_craft", "@ex:mf_preparation_1:flesh"], true, false, checks, () => resumes++));
        Assert.False(TechnologyRewardDialogPatch.TrySkipCraftReveal(
            ["vanilla_craft", "souls_builddesk::soul_totem_souls"], true, false, checks, () => resumes++));
        Assert.Equal(1, resumes);
    }

    private static (TechnologyGameChecks Checks, List<long[]> Sent) BindOnline(IReadOnlyDictionary<string, long> active, IEnumerable<ClientContractItem>? enabledItems = null)
    {
        var recorder = SaveBoundLocationChecks.Bind(new List<string>(), Identity, active, newSave: true);
        var sent = new List<long[]>();
        recorder.Connect(Identity, sent.Add);
        return (Create(recorder, active.Keys, enabledItems), sent);
    }

    private static TechnologyGameChecks Create(ILocationChecker checker, IEnumerable<string> active, IEnumerable<ClientContractItem>? enabledItems = null)
    {
        var contract = ClientContractLoader.LoadDefault();
        var catalog = TechnologyCatalog.LoadDefault();
        var service = new LocationTriggerService(checker, new LocationTriggerRegistry(contract, active, catalog),
            isChecked: name => checker is SaveBoundLocationChecks recorder && recorder.Progress.Data.Checks.Contains(name));
        return new TechnologyGameChecks(service, catalog, enabledItems ?? contract.Items.Values, ["tech_alchemy_begins", "unlock_totems"]);
    }
}
