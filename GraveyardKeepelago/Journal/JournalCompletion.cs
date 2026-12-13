using System;
using System.Collections.Generic;
using System.Linq;
using GraveyardKeepelago.Logic;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalCompletionSuggestion(string value, string description)
{
    internal string Value { get; } = value;
    internal string Description { get; } = description;
}

// Matches this checkout's MultiServer.ClientMessageProcessor. No network actions here.
internal sealed class JournalCompletion
{
    // Same command-to-argument transition as the reference popup in PR #2.
    internal bool HasParameterSuggestions(string acceptedValue) => acceptedValue != null &&
        acceptedValue.EndsWith(" ", StringComparison.Ordinal) &&
        Suggest(acceptedValue, acceptedValue.Length, acceptedValue.Length, acceptedValue.Length).Length > 0;
    private static readonly Dictionary<string, string> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["!help"] = "List server commands",
        ["!hint"] = "[item name] — Find an item; may cost hint points",
        ["!hint_location"] = "[location name] — Hint for a location",
        ["!missing"] = "[location filter] — List missing checks",
        ["!checked"] = "[location filter] — List completed checks",
        ["!players"] = "List connected and missing players",
        ["!status"] = "[tag] — Team status",
        ["!remaining"] = "List remaining items; server rules apply",
        ["!countdown"] = "[seconds] — Start a countdown",
        ["!alias"] = "[name] — Set or clear your display name",
        ["!release"] = "Send remaining items in your world; server rules apply",
        ["!collect"] = "Collect your remaining items; server rules apply",
        ["!getitem"] = "<item name> — Cheat an item; server permission required",
        ["!options"] = "Show server options",
        ["!license"] = "Show license information",
    };
    private readonly string[] _items, _locations;
    internal JournalCompletion(IEnumerable<string> items, IEnumerable<string> locations)
    { _items = Names(items); _locations = Names(locations); }
    internal static JournalCompletion ForSlot(ClientContract contract, Func<string, bool> enabledDLC, IEnumerable<string> locations)
        => new(contract.Items.Values.Where(item => enabledDLC(item.DLC)).Select(item => item.Name), locations);
    private static string[] Names(IEnumerable<string> names) => (names ?? Array.Empty<string>())
        .Where(name => !string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl)).Distinct(StringComparer.Ordinal)
        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ThenBy(name => name, StringComparer.Ordinal).ToArray();

    internal JournalCompletionSuggestion[] Suggest(string text, int cursor, int start, int end)
    {
        if (string.IsNullOrEmpty(text) || !text.StartsWith("!", StringComparison.Ordinal) || cursor != text.Length || start != cursor || end != cursor)
            return Array.Empty<JournalCompletionSuggestion>();
        var split = text.IndexOf(' ');
        if (split < 0)
            return Commands.Select(pair => (pair, rank: Rank(pair.Key, text))).Where(match => match.rank < 3)
                .OrderBy(match => match.rank).ThenBy(match => match.pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(match => new JournalCompletionSuggestion(match.pair.Key + " ", match.pair.Value)).ToArray();
        var command = text.Substring(0, split).ToLowerInvariant();
        var query = text.Substring(split + 1).Trim();
        var names = command is "!hint" or "!getitem" ? _items :
            command is "!hint_location" or "!missing" or "!checked" ? _locations : Array.Empty<string>();
        return names.Select(name => (name, rank: ArgumentRank(name, query))).Where(match => match.rank < 3)
            .OrderBy(match => match.rank).ThenBy(match => match.name, StringComparer.OrdinalIgnoreCase).ThenBy(match => match.name, StringComparer.Ordinal)
            .Select(match => new JournalCompletionSuggestion(command + " " + match.name, match.name))
            .Where(suggestion => suggestion.Value.Length <= JournalComposer.Limit).ToArray();
    }
    private static int ArgumentRank(string name, string query)
    {
        var rank = Rank(name, query);
        var terms = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (rank < 2 || terms.Length < 2) return rank;
        var start = 0;
        foreach (var term in terms)
        {
            var index = name.IndexOf(term, start, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return rank;
            start = index + term.Length;
        }
        return 2;
    }
    private static int Rank(string name, string query)
    {
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return 1;
        if (query.Length < 4 || Math.Abs(name.Length - query.Length) > 1) return 3;
        var previous = Enumerable.Range(0, query.Length + 1).ToArray();
        for (var i = 1; i <= name.Length; i++)
        {
            var row = new int[query.Length + 1]; row[0] = i;
            for (var j = 1; j <= query.Length; j++) row[j] = Math.Min(Math.Min(row[j - 1] + 1, previous[j] + 1),
                previous[j - 1] + (char.ToUpperInvariant(name[i - 1]) == char.ToUpperInvariant(query[j - 1]) ? 0 : 1));
            previous = row;
        }
        return previous[query.Length] <= 1 ? 2 : 3;
    }
}

internal sealed class JournalCompletionState
{
    private JournalCompletion _source;
    private string _text;
    private int _cursor, _start, _end;
    private int _revision, _dismissed = -1;
    internal JournalCompletionSelection Selection { get; } = new();
    internal JournalCompletionSuggestion[] Suggestions => _suggestions;
    internal bool CanShow => Selected != null && _dismissed != _revision;
    internal void Dismiss() => _dismissed = _revision;
    private JournalCompletionSuggestion[] _suggestions = Array.Empty<JournalCompletionSuggestion>();
    internal JournalCompletionSuggestion Selected => _suggestions.Length == 0 ? null : _suggestions[Selection.Index];
    internal void Update(JournalCompletion source, string text, int cursor, int start, int end)
    {
        if (ReferenceEquals(_source, source) && _text == text && _cursor == cursor && _start == start && _end == end) return;
        _source = source;
        _text = text; _cursor = cursor; _start = start; _end = end; Selection.Reset(); _revision++;
        _suggestions = source.Suggest(text, cursor, start, end);
    }
    internal void Move(int delta, int visibleRows) => Selection.Move(delta, _suggestions.Length, visibleRows);
    internal bool Select(JournalCompletionSuggestion offered, int visibleRows)
    {
        var index = Array.IndexOf(_suggestions, offered);
        if (index < 0 || !CanShow) return false;
        Selection.Select(index, _suggestions.Length, visibleRows); return true;
    }
    internal bool TryApply(JournalCompletion source, string current, out string value)
    {
        value = current;
        if (!ReferenceEquals(source, _source) || current != _text || Selected == null) return false;
        value = Selected.Value;
        return true;
    }
    internal void Clear() { _source = null; _text = null; _suggestions = Array.Empty<JournalCompletionSuggestion>(); Selection.Reset(); _revision++; }
}
