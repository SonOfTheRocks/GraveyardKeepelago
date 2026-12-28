using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Logic;

namespace GraveyardKeepelago.Technologies;

internal sealed class RewardPreviewIconPolicy
{
    private readonly string _game;
    private readonly Dictionary<string, ClientContractGrant> _grants;
    internal RecipeIconFallbacks Recipes { get; }
    internal bool IsLocalPermanentBuff(RewardPlacement placement) => placement?.Game == _game && placement.Item != null &&
        _grants.TryGetValue(placement.Item, out var grant) && grant.Type == "permanent_buff";
    internal bool IsLocalRelation(RewardPlacement placement) => placement?.Game == _game && placement.Item != null &&
        _grants.TryGetValue(placement.Item, out var grant) && grant.Type == "relation";
    internal RewardPreviewIconPolicy(ClientContract contract, string game, Func<string, bool> enabledDLC)
    {
        _game = game;
        _grants = contract.Items.Values.Where(item => enabledDLC(item.DLC)).ToDictionary(item => item.Name, item => item.Grant, StringComparer.Ordinal);
        Recipes = new RecipeIconFallbacks(contract);
    }

    internal IEnumerable<(string Kind, string ID)> Candidates(RewardPlacement placement)
    {
        if (placement?.Game != _game || placement.Item == null || !_grants.TryGetValue(placement.Item, out var grant)) yield break;
        IEnumerable<(string, string)> Entries(string kind, IEnumerable<string> ids) =>
            (ids ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id) && id[0] != '@').Select(id => (kind, id));
        IEnumerable<(string, string)> entries = Array.Empty<(string, string)>();
        switch (grant.Type)
        {
            case "flow_script" when grant.ScriptID == "elevator_and_supplies_place":
                // Represent crate production with its native packing-table blueprint.
                // Delivery still runs the original flow script.
                entries = Entries("craft", new[] { "garden_builddesk:p:packing_table_place" });
                break;
            case "craft_unlock":
                entries = Entries("craft", grant.CraftIDs);
                if (!entries.Any()) entries = (grant.CraftIDs ?? new List<string>()).Where(Recipes.IsOrgan)
                    .Select(id => ("craft", id.TrimStart('@')));
                break;
            case "work_unlock": entries = Entries("work", grant.WorkIDs).Concat(Entries("perk", grant.PerkIDs)); break;
            case "perk_unlock": entries = Entries("perk", new[] { grant.PerkID }); break;
            case "game_item": entries = Entries("item", new[] { grant.ItemID }); break;
            case "permanent_buff": entries = Entries("sprite", new[] { grant.Icon }).Concat(Entries("buff", new[] { grant.BuffID })); break;
            case "relation": entries = Entries("relation", new[] { grant.NpcID }); break;
            case "technology_unlock": entries = Entries("technology", grant.TechnologyIDs); break;
            case "progressive_craft_unlock" when grant.Stages?.FirstOrDefault()?.SequenceEqual(new[] { "@hammer_0" }) == true:
                // The hidden first-stage recipe still has a native item icon.
                entries = Entries("item", new[] { "hammer_0" }); break;
            case "progressive_craft_unlock" when grant.Stages?.FirstOrDefault()?.SequenceEqual(new[] { "mf_wood_builddesk:p:mf_anvil_1" }) == true:
                // The iron anvil is more recognizable than the first-stage wooden anvil.
                entries = Entries("craft", new[] { "mf_wood_builddesk:p:mf_anvil_2" }); break;
            case "progressive_craft_unlock":
            case "progressive_work_unlock":
                // A fixed representative icon; never inspect or predict the receiver's current stage.
                entries = Entries(grant.Type == "progressive_craft_unlock" ? "craft" : "work", grant.Stages?.FirstOrDefault()); break;
            case "research_points":
                entries = Entries("sprite", new[] { grant.Color == "red" ? "techno_point_icon04" :
                    grant.Color == "green" ? "techno_point_icon03" : grant.Color == "blue" ? "techno_point_icon02" : null }); break;
            case "trap":
                entries = Entries("sprite", new[] { grant.TrapID == "bats" ? "300_bat_face_fly_1" :
                    grant.TrapID == "green_slimes" ? "320_slime_jump_1" : null }); break;
        }
        foreach (var entry in entries) yield return entry;
    }

    internal T Resolve<T>(RewardPlacement placement, Func<string, string, T> read) where T : class
    {
        foreach (var (kind, id) in Candidates(placement))
        {
            try { var icon = read(kind, id); if (icon != null) return icon; }
            catch (Exception) { /* Presentation failures must not stop preview rows or item delivery. */ }
        }
        return null;
    }
}
