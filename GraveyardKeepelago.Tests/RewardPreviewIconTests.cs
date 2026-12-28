using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Technologies;
using Newtonsoft.Json;

namespace GraveyardKeepelago.Tests;

public sealed class RewardPreviewIconTests
{
    private const string Game = "Graveyard Keeper";
    private static RewardPlacement Placement(ClientContract contract, string key) =>
        new() { Item = contract.Items[key].Name, Game = Game, Recipient = "René" };
    private static RewardPreviewIconPolicy Policy(ClientContract contract) => new(contract, Game, _ => true);

    [Theory]
    [InlineData("ITEM_BP_BURNING_WITCH", "craft", "keeper_room_builddesk:p:keeper_room_picture_1")]
    [InlineData("ITEM_BP_CRATE_FACTORY", "craft", "garden_builddesk:p:packing_table_place")]
    [InlineData("ITEM_SALTY_FORK", "item", "fork_salty")]
    [InlineData("ITEM_LEARN_GATHERING_OLD_BOOKS", "perk", "p_t_old_books")]
    [InlineData("ITEM_LEARN_GATHERING_EDIBLE_MUSHROOM", "work", "t_mushroom")]
    [InlineData("ITEM_PERK_BUTCHER", "perk", "p_butcher")]
    [InlineData("ITEM_PBUFF_BERSERK_DMG", "sprite", "b_sword")]
    [InlineData("ITEM_MISS_CHAIN_HAPPINESS_10", "relation", "npc_mrs chain")]
    [InlineData("ITEM_UNLOCK_ANATOMY", "technology", "First slice")]
    [InlineData("ITEM_BP_PROGRESSIVE_PREPARATION_PLACE", "craft", "morgue_builddesk:p:mf_preparation_1_place")]
    [InlineData("ITEM_BP_PROGRESSIVE_ANVIL", "craft", "mf_wood_builddesk:p:mf_anvil_2")]
    [InlineData("ITEM_LEARN_GATHERING_PROGRESSIVE_TREE_FELLING", "work", "t_wood_small")]
    [InlineData("ITEM_RED_RESEARCH_POINTS", "sprite", "techno_point_icon04")]
    [InlineData("ITEM_GREEN_RESEARCH_POINTS", "sprite", "techno_point_icon03")]
    [InlineData("ITEM_BLUE_RESEARCH_POINTS", "sprite", "techno_point_icon02")]
    [InlineData("ITEM_BATS_TRAP", "sprite", "300_bat_face_fly_1")]
    [InlineData("ITEM_GREEN_SLIME_TRAP", "sprite", "320_slime_jump_1")]
    public void SharedGrantsChooseTheNativeSourceWithoutChangingTheGrant(string key, string kind, string id)
    {
        var contract = ClientContractLoader.LoadDefault();
        var before = JsonConvert.SerializeObject(contract.Items[key]);
        Assert.Equal((kind, id), Policy(contract).Candidates(Placement(contract, key)).First());
        Assert.Equal(before, JsonConvert.SerializeObject(contract.Items[key]));
    }

    [Theory]
    [InlineData("Other Game", "same")]
    [InlineData("Graveyard Keeper", "unknown")]
    public void ForeignOrUnknownItemsKeepAPFallbackWithoutAccessingNativeAssets(string game, string name)
    {
        var contract = ClientContractLoader.LoadDefault();
        var placement = Placement(contract, "ITEM_PERK_BUTCHER");
        placement.Game = game;
        if (name == "unknown") placement.Item = "Unknown item";
        var calls = 0;
        object Read(string kind, string id) { calls++; return new object(); }
        Assert.Null(Policy(contract).Resolve(placement, Read));
        Assert.Null(Policy(contract).Resolve(null!, Read));
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void DisabledDLCItemsNeverAccessNativeAssets(int mask)
    {
        var contract = ClientContractLoader.LoadDefault();
        var dlcs = new[] { "STRANGER_SINS", "GAME_OF_CRONE", "BETTER_SAVE_SOUL" };
        bool Enabled(string dlc) => dlc == "BASE_GAME" || Array.IndexOf(dlcs, dlc) is var index && index >= 0 && (mask & 1 << index) != 0;
        var policy = new RewardPreviewIconPolicy(contract, Game, Enabled);
        foreach (var item in contract.Items.Values.Where(item => !Enabled(item.DLC)))
            Assert.Null(policy.Resolve(new RewardPlacement { Item = item.Name, Game = Game }, (_, _) => new object()));
    }

    [Theory]
    [InlineData("ITEM_UNLOCK_ZOMBIE_BASICS")]
    [InlineData("ITEM_UNLOCK_ZOMBIE_WORKSTATIONS")]
    public void DormantTechnologyGroupsRetainAPFallback(string key)
    {
        var contract = ClientContractLoader.LoadDefault();
        Assert.Empty(Policy(contract).Candidates(Placement(contract, key)));
    }

    [Fact]
    public void UnmappedFlowScriptsRetainAPFallback()
    {
        var contract = new ClientContract { Items = new() { ["x"] = new ClientContractItem
        {
            Name = "Other script", DLC = "BASE_GAME",
            Grant = new ClientContractGrant { Type = "flow_script", ScriptID = "other_script" },
        } } };
        Assert.Empty(Policy(contract).Candidates(Placement(contract, "x")));
    }

    [Fact]
    public void MissingOrThrowingAssetLookupTriesTheNextSourceAndCanFallBack()
    {
        var contract = new ClientContract { Items = new() { ["x"] = new ClientContractItem
        {
            Name = "Test", DLC = "BASE_GAME", Grant = new ClientContractGrant { Type = "work_unlock", WorkIDs = ["first", "second", "third"] },
        } } };
        var policy = Policy(contract);
        var placement = Placement(contract, "x");
        var calls = new List<string>();
        var icon = new object();
        Assert.Same(icon, policy.Resolve(placement, (_, id) =>
        {
            calls.Add(id);
            return id == "first" ? throw new IOException() : icon;
        }));
        Assert.Equal(new[] { "first", "second" }, calls);
        Assert.Null(policy.Resolve<object>(placement, (_, _) => null!));
    }

    [Theory]
    [InlineData("story_souls", "story")]
    [InlineData("chapter_souls", "chapter")]
    [InlineData("book_hard_souls", "book_hard")]
    [InlineData("sack_clock_silver_souls", "sack_clock_silver")]
    [InlineData("@sack_clock_gold_souls", "sack_clock_gold")]
    [InlineData("sack_star_silver_souls", "sack_star_silver")]
    [InlineData("@sack_star_gold_souls", "sack_star_gold")]
    public void OrganRecipeFallbacksUseExactSharedPairs(string organ, string normal)
    {
        var recipes = new RecipeIconFallbacks(ClientContractLoader.LoadDefault());
        Assert.Equal(new[] { organ.TrimStart('@'), normal }, recipes.Candidates(organ));
        Assert.Equal(new[] { "unknown_souls" }, recipes.Candidates("unknown_souls"));
        Assert.False(recipes.IsOrgan("book_souls"));
    }

    [Fact]
    public void HiddenOrganRecipeCanHaveAnIconWithoutUnhidingItsNativeGrant()
    {
        var contract = ClientContractLoader.LoadDefault();
        const string key = "ITEM_LEARN_CREATE_QUALITY_FERTILIZER_2_ORGAN_WORKBENCH";
        Assert.Equal(("craft", "sack_star_gold_souls"), Assert.Single(Policy(contract).Candidates(Placement(contract, key))));
        Assert.Equal(new[] { "@sack_star_gold_souls" }, contract.Items[key].Grant.CraftIDs);
        var hidden = new ClientContract { Items = new() { ["x"] = new ClientContractItem
            { Name = "Hidden", DLC = "BASE_GAME", Grant = new ClientContractGrant { Type = "craft_unlock", CraftIDs = ["@unrelated_hidden"] } } } };
        Assert.Empty(Policy(hidden).Candidates(Placement(hidden, "x")));
    }

    [Fact]
    public void RepresentativeProgressiveIconNeverInspectsLaterStagesOrChangesProgression()
    {
        var contract = ClientContractLoader.LoadDefault();
        var policy = Policy(contract);
        var key = "ITEM_BP_PROGRESSIVE_PREPARATION_PLACE";
        var before = JsonConvert.SerializeObject(contract.Items[key].Grant);
        var candidates = policy.Candidates(Placement(contract, key)).ToArray();
        Assert.Single(candidates);
        Assert.Equal(contract.Items[key].Grant.Stages[0][0], candidates[0].ID);
        Assert.DoesNotContain(candidates, entry => contract.Items[key].Grant.Stages[1].Contains(entry.ID));
        Assert.Equal(before, JsonConvert.SerializeObject(contract.Items[key].Grant));
    }

    [Fact]
    public void ProgressiveAnvilUsesTheIronAnvilIconWithoutChangingProgression()
    {
        var contract = ClientContractLoader.LoadDefault();
        const string key = "ITEM_BP_PROGRESSIVE_ANVIL";
        var grant = contract.Items[key].Grant;
        var before = JsonConvert.SerializeObject(grant);

        Assert.Equal(("craft", "mf_wood_builddesk:p:mf_anvil_2"),
            Assert.Single(Policy(contract).Candidates(Placement(contract, key))));
        Assert.Equal(before, JsonConvert.SerializeObject(grant));
        Assert.Equal(new[] { "mf_wood_builddesk:p:mf_anvil_1" }, grant.Stages[0]);
    }

    [Fact]
    public void ProgressiveHammerUsesTheNativeFirstStageItemWithoutChangingHiddenCrafts()
    {
        var contract = ClientContractLoader.LoadDefault();
        const string key = "ITEM_LEARN_CREATE_PROGRESSIVE_HAMMER";
        var grant = contract.Items[key].Grant;
        var before = JsonConvert.SerializeObject(grant);
        Assert.Equal(new[] { "@hammer_0" }, grant.Stages[0]);
        Assert.Equal(("item", "hammer_0"), Assert.Single(Policy(contract).Candidates(Placement(contract, key))));
        Assert.Equal(before, JsonConvert.SerializeObject(grant));

        grant.Stages[1] = ["unrelated_later_stage"];
        Assert.Equal(("item", "hammer_0"), Assert.Single(Policy(contract).Candidates(Placement(contract, key))));
        grant.Stages[0] = ["@unrelated_hidden"];
        Assert.Empty(Policy(contract).Candidates(Placement(contract, key)));
    }

    [Fact]
    public void NamesAndNativeIDsUseExactSpellingIncludingLatinAccents()
    {
        var contract = new ClientContract { Items = new() { ["x"] = new ClientContractItem
            { Name = "Crème", DLC = "BASE_GAME", Grant = new ClientContractGrant { Type = "game_item", ItemID = "Exact Native ID" } } } };
        var policy = Policy(contract);
        var placement = Placement(contract, "x");
        Assert.Equal(("item", "Exact Native ID"), Assert.Single(policy.Candidates(placement)));
        placement.Item = "crème";
        Assert.Empty(policy.Candidates(placement));
    }
}
