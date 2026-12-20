using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net.Enums;
using GraveyardKeepelago.GameModifications.UI;

namespace GraveyardKeepelago.Technologies;

internal sealed class RewardPlacement
{
    internal string Item { get; set; }
    internal string Recipient { get; set; }
    internal string Game { get; set; }
    internal ItemFlags? Flags { get; set; }
}

// One instance per validated session and save binding. No game state or check-writing API.
internal sealed class TechnologyRewardPreviews
{
    private readonly Dictionary<string, string[]> _technologies;
    private readonly TechnologyCatalog _catalog;
    private readonly IReadOnlyDictionary<string, long> _locations;
    private readonly Func<long[], Task<IReadOnlyDictionary<long, RewardPlacement>>> _fetch;
    private readonly Action<string> _warning;
    private IReadOnlyDictionary<long, RewardPlacement> _placements;
    private Task<IReadOnlyDictionary<long, RewardPlacement>> _request;
    private float _started, _retryAt;
    internal RewardPreviewIconPolicy Icons { get; }

    internal TechnologyRewardPreviews(TechnologyCatalog catalog, IReadOnlyDictionary<string, long> active,
        Func<string, bool> enabledDLC, Func<long[], Task<IReadOnlyDictionary<long, RewardPlacement>>> fetch,
        Action<string> warning, RewardPreviewIconPolicy icons = null)
    {
        _locations = active;
        _catalog = catalog;
        Icons = icons;
        _fetch = fetch;
        _warning = warning;
        _technologies = catalog.Definitions.Where(pair => enabledDLC(pair.Value.DLC)).ToDictionary(pair => pair.Key,
            pair => (pair.Value.QuestReward != null
                    ? pair.Value.Locations.Append(pair.Value.QuestReward)
                    : pair.Value.Locations)
                .Where(active.ContainsKey).ToArray(), StringComparer.Ordinal);
    }

    internal string[] Locations(string technology) => technology != null && _technologies.TryGetValue(technology, out var names)
        ? names : Array.Empty<string>();

    internal RewardPlacement Get(string location) => _placements != null && _locations.TryGetValue(location, out var id) &&
        _placements.TryGetValue(id, out var placement) ? placement : null;

    internal bool IsRewardDialog(string technology, string usedBook, bool forced, bool reveal, bool pseudotech, bool sharedGrant)
    {
        if (reveal || pseudotech || sharedGrant || Locations(technology).Length == 0)
            return false;

        var definition = _catalog.Definitions[technology];
        var questUnlock = definition.QuestReward != null || definition.QuestUnlock;
        return forced
            ? questUnlock || definition.RecipeItem != null && definition.RecipeItem == usedBook
            : !questUnlock && definition.RecipeItem == null;
    }

    internal bool Update(float now)
    {
        if (_placements != null || now < _retryAt) return false;
        try
        {
            if (_request == null)
            {
                var ids = _technologies.Values.SelectMany(names => names).Select(name => _locations[name]).Distinct().OrderBy(id => id).ToArray();
                if (ids.Length == 0) { _placements = new Dictionary<long, RewardPlacement>(); return false; }
                _request = _fetch(ids);
                // Abandoned session/timeout tasks must never publish data or unobserved exceptions.
                _ = _request.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted |
                    TaskContinuationOptions.ExecuteSynchronously);
                _started = now;
            }
            if (!_request.IsCompleted)
            {
                if (now - _started >= 20) throw new TimeoutException();
                return false;
            }
            var result = _request.GetAwaiter().GetResult();
            var expected = _technologies.Values.SelectMany(names => names).Select(name => _locations[name]).Distinct().ToArray();
            if (result == null || expected.Any(id => !result.TryGetValue(id, out var item) || item == null ||
                    string.IsNullOrWhiteSpace(item.Item) || string.IsNullOrWhiteSpace(item.Recipient) || string.IsNullOrWhiteSpace(item.Game)))
                throw new InvalidOperationException("Incomplete reward placements.");
            _placements = expected.ToDictionary(id => id, id => result[id]);
            _request = null;
            return true;
        }
        catch (Exception)
        {
            _request = null;
            _retryAt = now + 5;
            _warning("AP technology previews unavailable; retrying in five seconds.");
            return false;
        }
    }

    internal static string Name(RewardPlacement placement) => placement == null ? "Archipelago …" :
        ApItemPresentation.Name(Escape(placement.Item), placement.Flags, lightBackground: true);
    internal static string Description(RewardPlacement placement, string location) => placement == null ? Escape(location) :
        $"{Escape(placement.Recipient)} · {Escape(placement.Game)}\n{Escape(location)}";
    private static string Escape(string value) => value?.Replace("[", "［").Replace("]", "］");
}
