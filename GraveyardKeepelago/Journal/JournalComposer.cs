using System;
using System.Linq;

namespace GraveyardKeepelago.Journal;

internal enum JournalSubmitResult { Ignored, Completed, Sent }

internal sealed class JournalComposer
{
    internal const int Limit = 500;
    private readonly Func<bool> _current;
    private readonly Action<string> _send;
    private readonly JournalInputHistory _history;
    private bool _invalid, _busy, _uncertain;
    internal JournalCompletion Completion { get; }
    internal string Draft { get; set; } = string.Empty;
    internal string Status { get; private set; } = "Enter or Send submits; an open suggestion is inserted first.";
    internal bool CanSend => !_invalid && !_busy && !_uncertain && Valid(Draft);
    internal bool CanEdit => !_invalid && !_busy && !_uncertain;
    internal JournalComposer(Func<bool> current, Action<string> send, JournalCompletion completion = null, JournalInputHistory history = null)
    {
        _current = current; _send = send; Completion = completion ?? new JournalCompletion(null, null);
        _history = history ?? new JournalInputHistory(); _history.Reset();
    }
    internal bool Recall(int direction)
    {
        Refresh();
        if (!CanEdit) return false;
        Draft = _history.Move(direction, Draft);
        return true;
    }
    internal bool ApplyCompletion(JournalCompletionState state)
    {
        Refresh();
        if (!CanEdit) { state.Clear(); return false; }
        if (!state.TryApply(Completion, Draft, out var value)) return false;
        Draft = value;
        return true;
    }
    internal JournalSubmitResult SubmitInput(JournalCompletionState state, bool popupOpen) => popupOpen
        ? ApplyCompletion(state) ? JournalSubmitResult.Completed : JournalSubmitResult.Ignored
        : Send() ? JournalSubmitResult.Sent : JournalSubmitResult.Ignored;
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
            Refresh();
            if (!_invalid) _history.Record(text);
            Draft = string.Empty;
            if (!_invalid) Status = "Message submitted. Server responses are added to the journal.";
            return true;
        }
        catch (Exception)
        {
            _uncertain = true;
            Status = "Delivery uncertain. Check history, then reopen to retry.";
            return false;
        }
        finally { _busy = false; }
    }
    internal void Close() { Draft = string.Empty; _invalid = true; _history.Reset(); }
}
