using System;
using System.Collections.Generic;
using System.Linq;

namespace GraveyardKeepelago.Technologies;

// Presentation state only. It cannot consume a book, complete a technology or report checks.
internal sealed class TechnologyRewardDialog
{
    internal const string Title = "Archipelago rewards";
    internal const string Subtitle = "Items placed at these locations:";
    private TechnologyRewardPreviews _feed;
    private TechnologyRewardPreviews _renderedFeed;
    private bool _rendered;
    private string[] _locations = Array.Empty<string>();
    internal bool IsTracked => _feed != null;
    internal bool ShowRewardHeading { get; private set; }
    internal bool NeedsRefresh(TechnologyRewardPreviews current) => IsTracked &&
        (!_rendered || !ReferenceEquals(_renderedFeed, current));
    internal void MarkRendered(TechnologyRewardPreviews current) { _renderedFeed = current; _rendered = true; }

    internal void Open(TechnologyRewardPreviews feed, string technology, string usedBook,
        bool forced, bool reveal, bool pseudotech, bool sharedGrant)
    {
        Clear();
        if (feed?.IsRewardDialog(technology, usedBook, forced, reveal, pseudotech, sharedGrant) != true) return;
        _feed = feed;
        ShowRewardHeading = forced;
        _locations = feed.Locations(technology).ToArray();
    }

    internal IReadOnlyList<(string Name, string Description, RewardPlacement Placement)> Rows(TechnologyRewardPreviews current)
    {
        var matches = ReferenceEquals(_feed, current);
        return _locations.Select(location =>
        {
            var placement = matches ? _feed.Get(location) : null;
            return (TechnologyRewardPreviews.Name(placement), matches
                ? TechnologyRewardPreviews.Description(placement, location) : "Preview unavailable", placement);
        }).ToArray();
    }

    internal void Clear()
    {
        _feed = _renderedFeed = null;
        _rendered = false;
        ShowRewardHeading = false;
        _locations = Array.Empty<string>();
    }
}
