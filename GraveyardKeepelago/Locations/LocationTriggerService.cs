using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Utilities;

namespace GraveyardKeepelago.Locations;

[Flags]
public enum FlowRewardSuppression
{
    None = 0,
    Quest = 1,
    Relation = 2,
}

public sealed class LocationTriggerService
{
    private readonly ILocationChecker _locationChecker;
    private readonly LocationTriggerRegistry _registry;
    private readonly DiagnosticLog _diagnostics;
    private readonly Func<string, bool> _isChecked;

    public LocationTriggerService(ILocationChecker locationChecker, LocationTriggerRegistry registry,
        Action<string> logInfo = null, Func<string, bool> isChecked = null)
    {
        _locationChecker = locationChecker ?? throw new ArgumentNullException(nameof(locationChecker));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _diagnostics = new DiagnosticLog(logInfo);
        _isChecked = isChecked ?? (_ => false);
    }

    public FlowRewardSuppression HandleFlowChoice(string graph, int nodeID, int answerIndex)
    {
        var matches = _registry.GetFlow(graph, nodeID, answerIndex);
        Check(matches, $"flow-choice:{graph}:{nodeID}:{answerIndex}");
        return GetFlowSuppression(matches);
    }

    public bool HandleFlowNode(string graph, int nodeID, string nodeType,
        FlowRewardSuppression inheritedSuppression = FlowRewardSuppression.None)
    {
        if (string.IsNullOrWhiteSpace(graph) || nodeID <= 0 || string.IsNullOrWhiteSpace(nodeType))
            return false;

        var matches = _registry.GetFlow(graph, nodeID);
        Check(matches, $"flow-node:{graph}:{nodeID}:{nodeType}");

        var reward = nodeType switch
        {
            "Flow_DropItem" or "Flow_AddItemToWGO" => FlowRewardSuppression.Quest,
            "Flow_AddRelation" or "Flow_AddWGOParam" => FlowRewardSuppression.Relation,
            _ => FlowRewardSuppression.None,
        };
        return ((GetFlowSuppression(matches) | inheritedSuppression) & reward) != 0;
    }

    public void HandleCraftCompletion(string craftID) => Check(_registry.GetCraftCompletion(craftID), "craft-complete:" + craftID);

    public bool HandleCraftUnlock(string craftID) => Check(_registry.GetCraftUnlock(craftID), "craft-unlock:" + craftID);

    public bool ShouldSuppressCraftReveal(IEnumerable<string> craftIDs)
        => craftIDs != null && craftIDs.Any(craftID => _registry.GetCraftUnlock(craftID).Count > 0);

    public bool HandleTechnology(string technologyID) => Check(_registry.GetTechnology(technologyID), "technology:" + technologyID);

    internal bool HandleQuestResearch(string technologyID)
        => Check(_registry.GetTechnology(technologyID).Concat(_registry.GetTechnologyResearch(technologyID)).ToArray(),
            "quest-research:" + technologyID);

    internal bool HasTechnologyResearch(string technologyID) => _registry.GetTechnologyResearch(technologyID).Count > 0;
    internal bool HasUncheckedTechnologyResearch(string technologyID)
        => _registry.GetTechnologyResearch(technologyID).Any(match => !_isChecked(match.LocationName));
    internal bool HasCheckedTechnologyReward(string technologyID)
        => _registry.GetTechnology(technologyID).Any(match => _isChecked(match.LocationName));
    public void HandleTechnologyResearch(string technologyID) => Check(_registry.GetTechnologyResearch(technologyID), "research:" + technologyID);

    public bool HandleTechnologyDialog(string technologyID, bool forcedUnlock, bool revealTech, bool pseudotech)
        => forcedUnlock && !revealTech && !pseudotech && HandleTechnology(technologyID);

    public bool HandleWorldItem(string itemID) => Check(_registry.GetWorldItem(itemID), "world-item:" + itemID);
    internal bool HasWorldItem(string itemID) => _registry.GetWorldItem(itemID).Count > 0;

    private static FlowRewardSuppression GetFlowSuppression(IReadOnlyList<LocationTriggerMatch> matches)
    {
        var suppression = FlowRewardSuppression.None;
        foreach (var match in matches)
        {
            if (!match.PreserveVanilla)
                suppression |= match.TriggerType == LocationTriggerTypes.FlowQuestReward
                    ? FlowRewardSuppression.Quest
                    : FlowRewardSuppression.Relation;
        }
        return suppression;
    }

    private bool Check(IReadOnlyList<LocationTriggerMatch> matches, string source)
    {
        _diagnostics.State(source, "native-trigger", new { source, locations = matches.Select(match => match.LocationName).Distinct().ToArray() });
        if (matches.Count == 0)
            return false;

        // The checker owns persistence and deduplication across separate events.
        _locationChecker.AddCheckedLocations(matches.Select(match => match.LocationName).Distinct().ToArray());
        return true;
    }
}
