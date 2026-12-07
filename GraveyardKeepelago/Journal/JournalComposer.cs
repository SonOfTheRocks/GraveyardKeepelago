using System;
using System.Linq;

namespace GraveyardKeepelago.Journal;

internal sealed class JournalComposer
{
    internal const int Limit = 500;
    private readonly Func<bool> _current;
    private readonly Action<string> _send;
    private bool _invalid, _busy, _uncertain;
    internal JournalCompletion Completion { get; }
    internal string Draft { get; set; } = string.Empty;
    internal string Status { get; private set; } = "Select Send to submit a message. Enter only ends editing.";
    internal bool CanSend => !_invalid && !_busy && !_uncertain && Valid(Draft);
    internal bool CanEdit => !_invalid && !_busy && !_uncertain;
    internal JournalComposer(Func<bool> current, Action<string> send, JournalCompletion completion = null)
    { _current = current; _send = send; Completion = completion ?? new JournalCompletion(null, null); }
    internal bool ApplyCompletion(JournalCompletionState state)
    {
        Refresh();
        if (!CanEdit) { state.Clear(); return false; }
        if (!state.TryApply(Completion, Draft, out var value)) return false;
        Draft = value;
        return true;
    }
    private static bool Valid(string text) => !string.IsNullOrWhiteSpace(text) && text.Length <= Limit && !text.Any(char.IsControl);
    internal void Refresh()
    {
        if (_invalid) { Draft = string.Empty; return; }
        try { if (_current()) return; } catch (Exception) { }
        _invalid = true; Draft = string.Empty;
        Status = "Connection changed. Reopen the journal to write again.";
    }
    internal bool Send()
    {
        Refresh();
        if (_invalid || _busy || _uncertain) return false;
        if (!Valid(Draft)) { Status = "Enter a single-line message of 1–500 characters."; return false; }
        var text = Draft;
        _busy = true;
        try
        {
            // Revalidate immediately before using the captured session's sender.
            Refresh();
            if (_invalid) return false;
            _send(text);
            Draft = string.Empty;
            Status = "Message submitted. Reopen the journal for the server's response.";
            return true;
        }
        catch (Exception)
        {
            _uncertain = true;
            Status = "Delivery uncertain. Reopen and check the history before retrying.";
            return false;
        }
        finally { _busy = false; }
    }
    internal void Close() { Draft = string.Empty; _invalid = true; }
}
