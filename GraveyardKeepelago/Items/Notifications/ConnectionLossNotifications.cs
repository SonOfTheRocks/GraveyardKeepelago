using GraveyardKeepelago.Archipelago;

namespace GraveyardKeepelago.Items.Notifications;

// Independent of the item receiver, which cannot serve notifications while offline.
internal sealed class ConnectionLossNotifications
{
    private readonly ConnectionLossMonitor _monitor = new();
    private object _save;
    internal ItemNotificationQueue Queue { get; } = new();

    internal void Observe(object boundSave, bool connected)
    {
        if (!ReferenceEquals(_save, boundSave)) Clear();
        _save = boundSave;
        if (_monitor.Observe(boundSave != null, connected))
            Queue.Enqueue(new ItemNotification(
                "Connection lost. Open Connection in the pause menu to reconnect.", "Archipelago"));
        if (boundSave == null || connected) Queue.Clear();
    }

    internal void Clear()
    {
        _save = null;
        _monitor.Observe(false, false);
        Queue.Clear();
    }
}
