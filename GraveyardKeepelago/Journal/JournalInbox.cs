using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;

namespace GraveyardKeepelago.Journal;

internal enum JournalKind { Uncategorized, Chat, Item, System }

internal sealed class JournalEntry
{
    public DateTimeOffset Time { get; set; }
    public string Text { get; set; }
    public string TransferKey { get; set; }
    public JournalKind Kind { get; set; }
    public bool? RelatedToMe { get; set; }
}

// One subscription per actual network session. Network callbacks never touch Unity or storage.
internal sealed class JournalInbox : IDisposable
{
    internal const int Limit = 200, TextLimit = 2048;
    private readonly object _gate = new();
    private readonly Queue<JournalEntry> _pending = new();
    private readonly IMessageLogHelper _messages;
    private readonly Func<string, string> _redact;
    private bool _disposed;
    internal JournalInbox(IMessageLogHelper messages, Func<string, string> redact)
    {
        _messages = messages; _redact = redact;
        if (messages != null) messages.OnMessageReceived += Receive;
    }
    private void Receive(LogMessage message)
    {
        if (message == null) return;
        try
        {
            // Real sender locations are unique; cheats/start inventory and repeated chat may repeat.
            var transfer = message as ItemSendLogMessage;
            var key = transfer != null && !(message is HintItemSendLogMessage) && !(message is ItemCheatLogMessage) && transfer.Item.LocationId >= 0
                ? $"{transfer.Sender.Team}:{transfer.Sender.Slot}:{transfer.Receiver.Slot}:{transfer.Item.LocationId}:{transfer.Item.ItemId}" : null;
            var kind = Classify(message);
            Capture(string.Concat(message.Parts.Take(256).Select(part => part.Text)), key, kind,
                kind == JournalKind.Item ? transfer.IsRelatedToActivePlayer : (bool?)null);
        }
        catch (Exception) { /* A malformed presentation message must not interrupt the network receiver. */ }
    }
    internal static JournalKind Classify(LogMessage message) => message is ChatLogMessage || message is ServerChatLogMessage
        ? JournalKind.Chat : message is ItemSendLogMessage && !(message is HintItemSendLogMessage) ? JournalKind.Item : JournalKind.System;
    internal void Capture(string text, string transferKey = null, JournalKind kind = JournalKind.Uncategorized, bool? relatedToMe = null)
    {
        lock (_gate)
        {
            if (_disposed || string.IsNullOrWhiteSpace(text)) return;
            text = _redact(text).Replace("\r", "");
            if (text.Length > TextLimit)
            {
                var length = char.IsHighSurrogate(text[TextLimit - 1]) ? TextLimit - 1 : TextLimit;
                text = text.Substring(0, length);
            }
            if (_pending.Count == Limit) _pending.Dequeue();
            _pending.Enqueue(new JournalEntry { Time = DateTimeOffset.UtcNow, Text = text, TransferKey = transferKey, Kind = kind, RelatedToMe = relatedToMe });
        }
    }
    internal JournalEntry[] Drain()
    {
        lock (_gate) { var entries = _pending.ToArray(); _pending.Clear(); return entries; }
    }
    public void Dispose()
    {
        lock (_gate) { _disposed = true; _pending.Clear(); }
        if (_messages != null) _messages.OnMessageReceived -= Receive;
    }
}
