using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Utilities;
using GraveyardKeepelago.GameModifications;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Logic;
using KaitoKid.Utilities.Interfaces;
using static GraveyardKeepelago.GameModifications.PlayerUtilities.UnlockType;

namespace GraveyardKeepelago.Items;

internal sealed class ItemGrantFactory
{
    private readonly Dictionary<string, ClientContractGrant> _definitions;
    private readonly ILogger _logger;
    private readonly DiagnosticLog _diagnostics;

    public ItemGrantFactory(IEnumerable<ClientContractItem> enabledItems, ILogger logger)
    {
        _definitions = enabledItems.ToDictionary(item => item.Name, item => item.Grant, StringComparer.Ordinal);
        _logger = logger;
        _diagnostics = new DiagnosticLog(logger.LogInfo);
    }

    public IItemGrant Create(string itemName, int previousReceipts)
    {
        if (previousReceipts < 0)
            throw new ArgumentOutOfRangeException(nameof(previousReceipts));

        if (itemName == null || !_definitions.TryGetValue(itemName, out var grant))
        {
            _logger.LogError($"No enabled shared grant for received item '{itemName}'.");
            return null;
        }

        _diagnostics.State("plan", "grant-plan", new { itemName, previousReceipts, definition = grant });
        switch (grant.Type)
        {
            case "trap": return new TrapGrant(grant.TrapID);
            case "game_item": return new PhysicalItemGrant(grant.ItemID);
            case "craft_unlock":
            case "work_unlock":
            case "perk_unlock":
                return new UnlockGrant(Unlocks(grant, previousReceipts).ToArray());
            case "progressive_craft_unlock":
            case "progressive_work_unlock":
                return previousReceipts < grant.Stages.Count
                    ? new UnlockGrant(Unlocks(grant, previousReceipts).ToArray())
                    : new CompletedGrant();
            case "permanent_buff": return new PermanentBuffGrant(grant.BuffID);
            case "relation": return new RelationGrant(grant.NpcID, grant.Amount);
            case "research_points": return new ResearchPointsGrant(grant.Color, grant.Amount);
            case "technology_unlock": return new TechnologyUnlockGrant(grant.TechnologyIDs);
            case "flow_script": return new FlowScriptGrant(grant.ScriptID);
            default:
                _logger.LogError($"Unsupported grant type '{grant.Type}' for received item '{itemName}'.");
                return null;
        }
    }

    internal static IEnumerable<(PlayerUtilities.UnlockType Type, string ID)> Unlocks(ClientContractGrant grant, int previous)
    {
        IEnumerable<(PlayerUtilities.UnlockType, string)> IDs(PlayerUtilities.UnlockType type, IEnumerable<string> ids)
            => (ids ?? Enumerable.Empty<string>()).Select(id => (type, id));
        return grant.Type switch
        {
            "craft_unlock" => IDs(Craft, grant.CraftIDs),
            "work_unlock" => IDs(Work, grant.WorkIDs).Concat(IDs(Perk, grant.PerkIDs)),
            "perk_unlock" => IDs(Perk, new[] { grant.PerkID }).Concat(IDs(Craft, grant.CraftIDs)).Concat(IDs(Work, grant.WorkIDs)),
            "progressive_craft_unlock" or "progressive_work_unlock" => previous < grant.Stages.Count
                ? IDs(grant.Type == "progressive_craft_unlock" ? Craft : Work, grant.Stages[previous])
                : Enumerable.Empty<(PlayerUtilities.UnlockType, string)>(),
            _ => Enumerable.Empty<(PlayerUtilities.UnlockType, string)>(),
        };
    }

    internal static IEnumerable<(PlayerUtilities.UnlockType Type, string ID)> AllUnlocks(ClientContractGrant grant)
        => grant.Type is "progressive_craft_unlock" or "progressive_work_unlock"
            ? Enumerable.Range(0, grant.Stages.Count).SelectMany(stage => Unlocks(grant, stage)) : Unlocks(grant, 0);

    internal sealed class CompletedGrant : IItemGrant
    {
        public GrantResult Apply(GrantContext context) => GrantResult.Applied;
    }
}
