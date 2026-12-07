using System;
using System.Collections.Generic;
using System.Linq;

namespace GraveyardKeepelago.Journal;

internal enum JournalFilter { All, Chat, Items, System }

internal sealed class JournalFilterSnapshot
{
    private JournalEntry[] _entries = Array.Empty<JournalEntry>();
    private JournalPage[] _pages = new[] { new JournalPage(null, 0, "No messages received for this slot.") };
    internal JournalFilter Filter { get; private set; }
    internal int Page { get; private set; }
    internal int PageCount => _pages.Length;
    internal string Text => _pages[Page].Text;
    internal bool AnchorExpired { get; private set; }
    internal string PositionNotice => AnchorExpired ? "Earlier entry left the retained history; showing the oldest available page.\n" : string.Empty;
    internal string Header => $"Archipelago journal · {Filter} · {Page + 1}/{PageCount}";
    internal void Open(IEnumerable<JournalEntry> entries) { _entries = entries.ToArray(); Filter = JournalFilter.All; Rebuild(); }
    internal void NextPage() { Page = (Page + 1) % PageCount; AnchorExpired = false; }
    internal void Latest() { Page = 0; AnchorExpired = false; }
    internal void Refresh(IEnumerable<JournalEntry> entries)
    {
        var follow = Page == 0;
        var anchor = _pages[Page];
        _entries = entries.ToArray(); Rebuild();
        if (follow) return;
        var index = Array.FindIndex(_pages, page => ReferenceEquals(page.Entry, anchor.Entry) && page.Offset == anchor.Offset);
        if (index >= 0) Page = index;
        else { Page = PageCount - 1; AnchorExpired = true; }
    }
    internal void NextFilter() { Filter = (JournalFilter)(((int)Filter + 1) % 4); Rebuild(); }
    private void Rebuild()
    {
        Page = 0;
        AnchorExpired = false;
        var matches = _entries.Where(entry => Filter == JournalFilter.All || (Filter switch
        {
            JournalFilter.Chat => entry.Kind == JournalKind.Chat,
            JournalFilter.Items => entry.Kind == JournalKind.Item,
            JournalFilter.System => entry.Kind == JournalKind.System,
            _ => false,
        })).ToArray();
        var category = Filter == JournalFilter.Items ? "item" : Filter.ToString().ToLowerInvariant();
        _pages = matches.Length > 0 || Filter == JournalFilter.All ? JournalPages.Build(matches) :
            new[] { new JournalPage(null, 0, $"No {category} messages in this view.") };
    }
    internal void Clear() => Open(Array.Empty<JournalEntry>());
}
