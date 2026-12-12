using System;
using System.Collections.Generic;

namespace GraveyardKeepelago.Items.Notifications;

// Position tracking and exponential interpolation from PR #2's ItemNotificationHud.Draw.
// Kept independent of Unity so receipt identity changes can be tested directly.
internal sealed class ItemNotificationMotion
{
    private readonly ItemNotificationQueue.VisibleReceipt[] _receipts = new ItemNotificationQueue.VisibleReceipt[ItemNotificationQueue.Capacity];
    private readonly float[] _positions = new float[ItemNotificationQueue.Capacity];
    private readonly float[] _oldPositions = new float[ItemNotificationQueue.Capacity];
    internal float Position(int row) => _positions[row];
    internal void Update(IReadOnlyList<ItemNotificationQueue.VisibleReceipt> visible, float[] targets, float elapsed)
    {
        Array.Copy(_positions, _oldPositions, _positions.Length);
        var blend = 1f - (float)Math.Exp(-12f * Math.Max(0, elapsed));
        for (var row = 0; row < _positions.Length; row++)
        {
            var index = visible.Count - 1 - row;
            if (index < 0) { _positions[row] = 0; continue; }
            var previous = Array.IndexOf(_receipts, visible[index]);
            var oldPosition = previous >= 0 ? _oldPositions[previous] : targets[row];
            _positions[row] = oldPosition + (targets[row] - oldPosition) * blend;
        }
        // Assign after positioning: a pooled row must not overwrite another receipt's identity.
        for (var row = 0; row < _receipts.Length; row++)
            _receipts[row] = row < visible.Count ? visible[visible.Count - 1 - row] : null;
    }
}
