using System;
using System.Collections.Generic;

namespace GraveyardKeepelago.Journal;

// Owned by one receiver and bound to one save; never persisted or logged.
internal sealed class JournalInputHistory
{
    internal const int Capacity = 100;
    private readonly List<string> _sent = new();
    private object _scope;
    private int _index;
    private bool _browsing;
    private string _draft = string.Empty, _lastRecall;
    internal int Count => _sent.Count;
    internal void Bind(object scope)
    {
        if (ReferenceEquals(_scope, scope)) return;
        Clear(); _scope = scope;
    }
    internal void Clear() { _sent.Clear(); _scope = null; Reset(); }
    internal void Reset() { _browsing = false; _index = _sent.Count; _draft = string.Empty; _lastRecall = null; }
    internal void Record(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (_sent.Count == 0 || _sent[_sent.Count - 1] != text) _sent.Add(text);
        if (_sent.Count > Capacity) _sent.RemoveAt(0);
        Reset();
    }
    internal string Move(int direction, string current)
    {
        current ??= string.Empty;
        if (_sent.Count == 0 || direction == 0) return current;
        if (_browsing && current != _lastRecall) Reset();
        if (!_browsing)
        {
            if (direction > 0) return current;
            _draft = current; _index = _sent.Count; _browsing = true;
        }
        _index = Math.Max(0, Math.Min(_sent.Count, _index + (direction < 0 ? -1 : 1)));
        if (_index == _sent.Count) { _browsing = false; return _draft; }
        return _lastRecall = _sent[_index];
    }
}
