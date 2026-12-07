using System;
using System.Collections.Generic;
using System.Linq;

namespace GraveyardKeepelago.Journal;

internal enum JournalFilter { All, Chat, Items, System }

internal sealed class JournalFilterSnapshot
{
    private JournalEntry[] _entries = Array.Empty<JournalEntry>();
    private string[] _pages = new[] { "No messages received for this slot." };
    internal JournalFilter Filter { get; private set; }
    internal int Page { get; private set; }
    internal int PageCount => _pages.Length;
    internal string Text => _pages[Page];
    internal string Header => $"Archipelago journal · {Filter} · {Page + 1}/{PageCount}";
    internal void Open(IEnumerable<JournalEntry> entries) { _entries = entries.ToArray(); Filter = JournalFilter.All; Rebuild(); }
    internal void NextPage() => Page = (Page + 1) % PageCount;
    internal void NextFilter() { Filter = (JournalFilter)(((int)Filter + 1) % 4); Rebuild(); }
    private void Rebuild()
    {
        Page = 0;
        var matches = _entries.Where(entry => Filter == JournalFilter.All || (Filter switch
        {
            JournalFilter.Chat => entry.Kind == JournalKind.Chat,
            JournalFilter.Items => entry.Kind == JournalKind.Item,
            JournalFilter.System => entry.Kind == JournalKind.System,
            _ => false,
        })).ToArray();
        var category = Filter == JournalFilter.Items ? "item" : Filter.ToString().ToLowerInvariant();
        _pages = matches.Length > 0 || Filter == JournalFilter.All ? JournalPages.Create(matches) :
            new[] { $"No {category} messages in this snapshot." };
    }
    internal void Clear() => Open(Array.Empty<JournalEntry>());
}
