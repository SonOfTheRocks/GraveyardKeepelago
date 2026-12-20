using System;
using System.Collections.Generic;
using System.Linq;
using Archipelago.MultiClient.Net.Helpers;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using Archipelago.MultiClient.Net.MessageLog.Parts;

namespace GraveyardKeepelago.Journal;

internal enum JournalKind { Uncategorized, Chat, Item, System }

internal sealed class JournalEntry
{
    public DateTimeOffset Time { get; set; }
    public string Text { get; set; }
    public string TransferKey { get; set; }
    public JournalKind Kind { get; set; }
    public bool? RelatedToMe { get; set; }
    public List<JournalPart> Parts { get; set; }
}

// One subscription per actual network session. Network callbacks never touch Unity or storage.
internal sealed class JournalInbox : IDisposable
{
    internal const int Limit = 2000, TextLimit = 4096;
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
            var parts = message.Parts.Take(JournalPresentation.PartLimit).Select(part => new JournalPart
            {
                Text = part.Text ?? string.Empty,
                Role = part is ItemMessagePart ? JournalRole.Item : part is PlayerMessagePart ? JournalRole.Player : JournalRole.Text,
                Flags = part is ItemMessagePart item ? item.Flags : 0,
            }).ToList();
            Capture(string.Concat(parts.Select(part => part.Text)), key, kind,
                kind == JournalKind.Item ? transfer.IsRelatedToActivePlayer : (bool?)null, parts);
        }
        catch (Exception) { /* A malformed presentation message must not interrupt the network receiver. */ }
    }
    internal static JournalKind Classify(LogMessage message) => message is ChatLogMessage || message is ServerChatLogMessage
        ? JournalKind.Chat : message is ItemSendLogMessage && !(message is HintItemSendLogMessage) ? JournalKind.Item : JournalKind.System;
    internal void Capture(string text, string transferKey = null, JournalKind kind = JournalKind.Uncategorized, bool? relatedToMe = null, List<JournalPart> parts = null)
    {
        lock (_gate)
        {
            if (_disposed || string.IsNullOrWhiteSpace(text)) return;
            var original = text.Replace("\r", "");
            text = _redact(original).Replace("\r", "");
            if (parts != null && string.Concat(parts.Select(part => part.Text)).Replace("\r", "") != original)
                parts = null;
            if (parts != null && text != original)
            {
                var redactedParts = parts.Select(part => new JournalPart
                {
                    Text = _redact((part.Text ?? string.Empty).Replace("\r", "")).Replace("\r", ""),
                    Role = part.Role,
                    Flags = part.Flags,
                }).ToList();
                // Whole-message redaction also catches credentials split across SDK parts.
                // Keep colors only if the typed text equals the fully redacted message.
                parts = string.Concat(redactedParts.Select(part => part.Text)) == text ? redactedParts : null;
            }
            if (text.Length > TextLimit)
            {
                var length = char.IsHighSurrogate(text[TextLimit - 1]) ? TextLimit - 1 : TextLimit;
                text = text.Substring(0, length);
            }
            if (_pending.Count == Limit) _pending.Dequeue();
            _pending.Enqueue(new JournalEntry { Time = DateTimeOffset.UtcNow, Text = text, TransferKey = transferKey, Kind = kind,
                RelatedToMe = relatedToMe, Parts = JournalPresentation.Trim(parts, text) });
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
