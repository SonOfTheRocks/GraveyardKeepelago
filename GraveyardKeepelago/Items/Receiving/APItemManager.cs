using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Archipelago.MultiClient.Net.Models;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Items.Notifications;
using GraveyardKeepelago.Progression;
using GraveyardKeepelago.Utilities;

namespace GraveyardKeepelago.Items.Receiving;

// All calls are on the game thread. Only a confirmed prefix contributes progressive stages.
internal sealed class APItemManager
{
    private readonly SaveProgress _progress;
    private readonly Func<string, int, IItemGrant> _createGrant;
    private IItemGrant _activeGrant;
    private readonly Dictionary<string, int> _counts;
    private ItemReceipt _pendingReceipt;
    private bool _draining;
    private IReadOnlyList<NetworkItem> _processedHistory;
    private float _retryAt;
    private string _lastError;
    private readonly Func<int, string> _senderName;
    private readonly DiagnosticLog _diagnostics;

    internal enum ProcessingResult
    {
        Waiting,
        Finished,
        Retry,
    }

    public bool HasPendingGrant => _pendingReceipt != null;
    internal ItemNotificationQueue Notifications { get; } = new();

    public APItemManager(SaveProgress progress, Func<string, int, IItemGrant> createGrant, Func<int, string> senderName = null,
        Action<string> logInfo = null)
    {
        _progress = progress;
        _createGrant = createGrant;
        _senderName = senderName;
        _diagnostics = new DiagnosticLog(logInfo);
        _counts = progress.Data.Receipts.GroupBy(receipt => receipt.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
    }

    public bool HasWork(IReadOnlyList<NetworkItem> history, float now)
    {
        return history != null && !ReferenceEquals(history, _processedHistory) && now >= _retryAt;
    }

    public void Update(IReadOnlyList<NetworkItem> history, float now, Func<bool> canDeliver,
        Func<long, string> getName, Func<IItemGrant, Action<string>, GrantResult> apply, Action<string> logError)
    {
        if (!HasWork(history, now))
            return;

        try
        {
            var result = ProcessReceivedItems(history, canDeliver, getName, apply);
            if (result == ProcessingResult.Finished)
                _processedHistory = history;
            if (result == ProcessingResult.Retry)
                _retryAt = now + 1f;

            _lastError = null;
        }
        catch (Exception ex)
        {
            _diagnostics.State("delivery", "item-paused", new { index = _progress.Data.Receipts.Count, reason = ex.Message });
            _processedHistory = history;
            if (_lastError != ex.Message)
                logError($"Archipelago item processing paused: {ex}");
            _lastError = ex.Message;
        }
    }

    public ProcessingResult ProcessReceivedItems(IReadOnlyList<NetworkItem> history, Func<bool> canDeliver, Func<long, string> getName,
        Func<IItemGrant, Action<string>, GrantResult> apply)
    {
        if (_draining || !canDeliver())
        {
            _diagnostics.State("delivery", "item-waiting", new { index = _progress.Data.Receipts.Count, reason = "game-or-session-not-ready" });
            return ProcessingResult.Waiting;
        }

        _draining = true;
        try
        {
            return ProcessInOrder(history, canDeliver, getName, apply);
        }
        finally
        {
            _draining = false;
        }
    }

    internal void StopActiveGrant()
    {
        var grant = _activeGrant;
        _activeGrant = null;
        _pendingReceipt = null;
        (grant as IDisposable)?.Dispose();
    }

    private ProcessingResult ProcessInOrder(IReadOnlyList<NetworkItem> history, Func<bool> canDeliver, Func<long, string> getName,
        Func<IItemGrant, Action<string>, GrantResult> apply)
    {
        var data = _progress.Data;
        if (data.InterruptedReceipt is int interrupted && !HasPendingGrant)
            throw new InvalidDataException($"The outcome of AP item {interrupted} is uncertain. Load a save from before its delivery attempt.");

        if (history.Count < data.Receipts.Count + (HasPendingGrant ? 1 : 0))
            throw new InvalidDataException("The server item history is shorter than this save's delivery history.");

        for (var index = 0; index < data.Receipts.Count; index++)
            if (!data.Receipts[index].Matches(history[index]))
                throw new InvalidDataException($"The server item history differs from this save at index {index}.");

        for (var index = data.Receipts.Count; index < history.Count; index++)
        {
            if (!canDeliver())
                return ProcessingResult.Waiting;

            var item = history[index];
            if (HasPendingGrant && !_pendingReceipt.Matches(item))
                throw new InvalidDataException($"The server item history changed during delivery at index {index}.");

            var name = _pendingReceipt?.Name ?? getName(item.Item);
            if (string.IsNullOrWhiteSpace(name))
            {
                _diagnostics.State("delivery", "item-waiting", new { index, itemID = item.Item, reason = "name-unavailable" });
                return ProcessingResult.Finished;
            }

            _counts.TryGetValue(name, out var previousReceipts);
            var receipt = _pendingReceipt ?? new ItemReceipt
            {
                Index = index, ItemID = item.Item, LocationID = item.Location, PlayerID = item.Player, Name = name,
            };

            var grant = HasPendingGrant ? _activeGrant : _createGrant(name, previousReceipts);
            if (grant == null)
            {
                _diagnostics.State("delivery", "item-waiting", new { index, itemID = item.Item, name, reason = "grant-unavailable" });
                return ProcessingResult.Finished;
            }

            // Native code can throw after changing game state, or save while an async grant is pending.
            // Leave an interruption marker in such a save and require an intact earlier snapshot to retry.
            if (!HasPendingGrant)
            {
                data.InterruptedReceipt = index;
                try
                {
                    _progress.Store();
                }
                catch
                {
                    data.InterruptedReceipt = null;
                    throw;
                }
            }
            _pendingReceipt = null;
            string trapID = null;
            _activeGrant = grant;
            var result = GrantResult.Retry;
            ItemProcessor.ApplyItem(() => result = apply(grant, id =>
                trapID = id ?? throw new InvalidDataException($"Missing trap ID at AP item index {index}.")));
            _diagnostics.State("delivery", "item-result", new { index, itemID = item.Item, locationID = item.Location,
                senderSlot = item.Player, name, occurrence = previousReceipts + 1,
                grant = grant.GetType().Name, result = result.ToString() });
            if (!ReferenceEquals(_activeGrant, grant))
                return ProcessingResult.Finished;

            if (trapID != null && (result != GrantResult.Applied || string.IsNullOrWhiteSpace(trapID)))
                throw new InvalidDataException($"Invalid trap acceptance at AP item index {index}.");

            if (result == GrantResult.Pending)
            {
                _pendingReceipt = receipt;
                return ProcessingResult.Waiting;
            }

            StopActiveGrant();
            if (result == GrantResult.Retry)
            {
                data.InterruptedReceipt = null;
                try
                {
                    _progress.Store();
                }
                catch
                {
                    data.InterruptedReceipt = index;
                    throw;
                }
                return ProcessingResult.Retry;
            }

            if (trapID != null)
                data.PendingTraps.Add(trapID);
            data.Receipts.Add(receipt);
            data.InterruptedReceipt = null;
            try
            {
                _progress.Store();
            }
            catch
            {
                data.InterruptedReceipt = index;
                data.Receipts.RemoveAt(index);
                if (trapID != null)
                    data.PendingTraps.RemoveAt(data.PendingTraps.Count - 1);
                throw;
            }
            _counts[name] = previousReceipts + 1;
            _diagnostics.Write("item-stored", new { index, itemID = item.Item, name, trapID });
            string sender = null;
            if (item.Player > 0 && item.Player != _progress.Identity.Slot)
            {
                try { sender = _senderName?.Invoke(item.Player); }
                catch (Exception) { /* Presentation lookup cannot interrupt a confirmed grant. */ }
            }
            Notifications.Enqueue(new ItemNotification(receipt.Name,
                ItemNotification.ReceiptSourceText(item.Player, sender, _progress.Identity.Slot), item.Flags));
        }

        return ProcessingResult.Finished;
    }
}
