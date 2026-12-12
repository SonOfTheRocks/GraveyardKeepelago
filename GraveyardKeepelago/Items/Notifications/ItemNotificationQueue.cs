using System;
using System.Collections.Generic;

namespace GraveyardKeepelago.Items.Notifications;

// Owned by one save's item receiver. Only the game thread reads or writes this feed.
internal sealed class ItemNotificationQueue
{
    internal const int Capacity = 4;
    internal const int PendingLimit = 128;
    internal const float Lifetime = 11f;
    private readonly Queue<ItemNotification> _pending = new();
    private readonly List<VisibleReceipt> _visible = new();
    private float _untilNext;
    internal int PendingCount => _pending.Count;
    internal IReadOnlyList<VisibleReceipt> Visible => _visible;

    internal sealed class VisibleReceipt(ItemNotification notification)
    {
        internal ItemNotification Notification { get; } = notification;
        internal string Text => Notification.Text;
        internal float Age { get; set; }
        internal float Opacity => Math.Min(Math.Min(1f, Age / 0.2f), Math.Max(0f, (Lifetime - Age) / 0.8f));
    }

    internal void Enqueue(string name) => Enqueue(new ItemNotification(name));
    internal void Enqueue(ItemNotification notification)
    {
        if (_pending.Count == PendingLimit) _pending.Dequeue();
        _pending.Enqueue(notification);
    }

    internal void Update(float elapsed, bool canShow)
    {
        if (!canShow) return;
        // A stalled frame must not consume messages the player has not seen.
        elapsed = Math.Max(0, Math.Min(elapsed, 0.1f));
        foreach (var receipt in _visible) receipt.Age += elapsed;
        _visible.RemoveAll(receipt => receipt.Age >= Lifetime);
        _untilNext = Math.Max(0, _untilNext - elapsed);
        if (_untilNext > 0 || _pending.Count == 0 || _visible.Count >= Capacity) return;
        _visible.Add(new VisibleReceipt(_pending.Dequeue()));
        _untilNext = 1.2f;
    }

    internal void Clear()
    {
        _pending.Clear();
        _visible.Clear();
        _untilNext = 0;
    }
}
