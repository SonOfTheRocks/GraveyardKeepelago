using System;
using System.Collections.Generic;
using System.IO;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.Models;
using Archipelago.MultiClient.Net.Packets;
using GraveyardKeepelago.Journal;
using GraveyardKeepelago.Utilities;

namespace GraveyardKeepelago.Archipelago;

// Keep the server's indices. MultiClient handles the socket and gap recovery.
internal sealed class ItemPacketReceiver : IDisposable
{
    private readonly ReceivedItemHistory _history = new();
    private volatile bool _sessionValidated;
    private volatile bool _disposed;
    private readonly DiagnosticLog _diagnostics;

    public IArchipelagoSession Session { get; }
    public SlotData Slot { get; }
    public IReadOnlyList<NetworkItem> History => _history.Snapshot;
    public bool IsSessionValidated => _sessionValidated && !_disposed;
    internal JournalInbox Journal { get; }
    internal JournalInputHistory SentInputs { get; } = new();

    // Called on the game thread. Packets may be buffered before native DLC
    // validation, but they must not be delivered during that handoff.
    internal bool TryValidateSession(Func<bool> isCurrent, Func<bool> validate)
    {
        if (_disposed || !isCurrent() || !validate() || !isCurrent() || _disposed)
            return false;

        _sessionValidated = true;
        return IsSessionValidated;
    }

    public ItemPacketReceiver(IArchipelagoSession session, SlotData slot, Func<string, string> redact = null, Action<string> logInfo = null)
    {
        Session = session;
        Slot = slot;
        _diagnostics = new DiagnosticLog(logInfo);
        Journal = new JournalInbox(session.MessageLog, redact ?? (text => text));
        Session.Socket.PacketReceived += Receive;
    }

    public void RequestInitialHistory()
    {
        // The first batch can arrive before the post-login subscription.
        if (History == null)
            Session.Socket.SendPacket(new SyncPacket());
    }

    public void Dispose()
    {
        _disposed = true;
        Journal.Dispose();
        SentInputs.Clear();
        Session.Socket.PacketReceived -= Receive;
    }

    public string GetItemName(long id)
    {
        var game = Session.ConnectionInfo.Game;
        var name = Session.Items.GetItemName(id, game);
        if (name == null)
            throw new InvalidDataException($"No {game} Data Package name for item ID {id}.");

        return name;
    }

    private void Receive(ArchipelagoPacketBase packet)
    {
        if (packet is ReceivedItemsPacket items)
        {
            _history.Receive(items.Index, items.Items);
            _diagnostics.Write("items-packet", new { seed = Session.RoomState?.Seed,
                team = Session.ConnectionInfo?.Team, slot = Session.ConnectionInfo?.Slot,
                index = items.Index, items = items.Items, contiguousCount = History?.Count });
        }
        else if (packet is DataPackagePacket)
            _history.RefreshItemNames();
    }
}
