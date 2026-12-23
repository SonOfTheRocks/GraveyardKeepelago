using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Items;
using static GraveyardKeepelago.GameModifications.PlayerUtilities;

namespace GraveyardKeepelago.Technologies;

internal sealed class TechnologyGameChecks
{
    private readonly LocationTriggerService _locations;
    private readonly TechnologyCatalog _catalog;
    private readonly HashSet<string> _scripts;
    private readonly HashSet<string> _crafts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _works = new(StringComparer.Ordinal);
    private readonly HashSet<string> _perks = new(StringComparer.Ordinal);
    private readonly string[] _campfireTechnologies;

    public TechnologyGameChecks(LocationTriggerService locations, TechnologyCatalog catalog,
        IEnumerable<ClientContractItem> enabledItems, IEnumerable<string> technologyScripts)
    {
        _locations = locations;
        _catalog = catalog;
        _campfireTechnologies = catalog.Definitions.Where(entry => entry.Value.CampfireResearch)
            .Select(entry => entry.Key).ToArray();
        _scripts = new HashSet<string>(technologyScripts, StringComparer.Ordinal);

        foreach (var item in enabledItems)
        {
            foreach (var (type, id) in ItemGrantFactory.AllUnlocks(item.Grant))
            {
                if (string.IsNullOrEmpty(id)) continue;
                var controlled = type == UnlockType.Craft ? _crafts : type == UnlockType.Work ? _works : _perks;
                controlled.Add(Canonical(id));
            }
        }
    }

    public bool TryUnlock(string technologyID, bool purchased, Action complete, bool fromSharedGrant = false)
    {
        if (fromSharedGrant)
        {
            complete();
            return true;
        }

        if (technologyID == null)
            return false;

        if (_catalog.Definitions.TryGetValue(technologyID, out var definition) &&
            (definition.QuestUnlock || definition.QuestReward != null) && !purchased)
        {
            if (!_locations.HandleQuestResearch(technologyID))
                return false;
        }
        else if (!_locations.HandleTechnology(technologyID))
        {
            if (!_locations.HasTechnologyResearch(technologyID))
                return false;

            if (purchased && definition.AllowsManualResearch)
                _locations.HandleTechnologyResearch(technologyID);
        }

        complete();
        return true;
    }

    public bool TryUseRecipeBook(string itemID, string technologyID, Action complete)
    {
        if (itemID == null || technologyID == null || !_catalog.Definitions.TryGetValue(technologyID, out var definition) ||
            definition.RecipeItem != itemID || !_locations.HasTechnologyResearch(technologyID))
            return false;

        _locations.HandleTechnologyResearch(technologyID);
        complete();
        return true;
    }

    // All three ending technologies use the same saved AP location.
    private bool CompletedCampStory => _locations.HasCheckedTechnologyReward("Persistence");

    internal bool CanReflectAtCampfire()
        => CompletedCampStory && _campfireTechnologies.Any(_locations.HasUncheckedTechnologyResearch);

    internal void ReflectAtCampfire(Func<string, Action> prepareResearch)
    {
        if (!CompletedCampStory)
            return;

        foreach (var id in _campfireTechnologies.Where(_locations.HasUncheckedTechnologyResearch))
        {
            var complete = prepareResearch(id);
            if (complete == null)
                continue;
            _locations.HandleTechnologyResearch(id);
            complete();
        }
    }

    public bool ShouldSuppressScriptCraft(string graph, string craftID)
        => _scripts.Contains(graph) && ControlsCraft(craftID);

    internal bool ShouldSuppressCraftReveal(IReadOnlyCollection<string> craftIDs)
        => craftIDs != null && (_locations.ShouldSuppressCraftReveal(craftIDs) || craftIDs.Any(ControlsCraft));

    private bool ControlsCraft(string craftID) => _crafts.Contains(Canonical(craftID));

    public void Complete(string technologyID, ICollection<string> researched, Action applyWorldEffects)
    {
        if (researched.Contains(technologyID))
            return;

        researched.Add(technologyID);
        applyWorldEffects();
    }

    public IEnumerable<string> GetCrafts(IEnumerable<string> ids) => Uncontrolled(ids, _crafts);
    public IEnumerable<string> GetWorks(IEnumerable<string> ids) => Uncontrolled(ids, _works);
    public IEnumerable<string> GetPerks(IEnumerable<string> ids) => Uncontrolled(ids, _perks);
    public static string Canonical(string id) => id?.TrimStart('@');

    private static IEnumerable<string> Uncontrolled(IEnumerable<string> ids, HashSet<string> controlled)
        => ids.Select(Canonical).Where(id => !string.IsNullOrEmpty(id) && !controlled.Contains(id));

}
