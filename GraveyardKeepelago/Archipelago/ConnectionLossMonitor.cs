namespace GraveyardKeepelago.Archipelago;

// From PR #2: one notification per outage, only after an active in-game connection.
internal sealed class ConnectionLossMonitor
{
    private bool _connected;
    internal bool Observe(bool inGame, bool connected)
    {
        var lost = inGame && _connected && !connected;
        _connected = inGame && connected;
        return lost;
    }
}
