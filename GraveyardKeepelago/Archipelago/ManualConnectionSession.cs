using System;

namespace GraveyardKeepelago.Archipelago;

// Saved credentials are not permission to connect or activate AP on a save.
public sealed class ManualConnectionSession
{
    private bool _explicitlyConnected;
    private object _save;
    private bool _entering;
    private int _revision;
    public bool IsInGame => _save != null;
    public void ConnectedFromMenu() => _explicitlyConnected = true;
    public void LeaveSave()
    {
        _save = null;
        _revision++;
    }
    public void Clear()
    {
        LeaveSave();
        _explicitlyConnected = false;
    }

    public bool IsCurrentSave(object save) => save != null && ReferenceEquals(_save, save);

    public bool TryEnterSave(object save, bool connected, Action initialize)
    {
        if (_entering) return false;
        if (IsCurrentSave(save)) return connected;
        LeaveSave();
        if (save == null || !_explicitlyConnected || !connected) return false;
        var revision = _revision;
        _entering = true;
        try
        {
            initialize();
            if (revision != _revision || !_explicitlyConnected) return false;
            _save = save;
            return true;
        }
        finally { _entering = false; }
    }
}
