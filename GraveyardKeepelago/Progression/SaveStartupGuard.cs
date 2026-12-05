using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace GraveyardKeepelago.Progression;

// The continuation includes the native scene transition or first save. Never
// run it until identity validation/binding has succeeded. No network writes.
public sealed class SaveStartupGuard
{
    private readonly string _seed;
    private readonly int _team;
    private readonly int _slot;
    public SaveStartupGuard(string seed, int team, int slot) { _seed = seed; _team = team; _slot = slot; }

    internal bool Matches(SaveStartupGuard other)
        => other != null && (_seed, _team, _slot) == (other._seed, other._team, other._slot);

    public static void ContinueLoadedSave(SaveStartupGuard connectedGuard, IList<string> records, Action continueLoading)
    {
        if (connectedGuard != null)
        {
            connectedGuard.ContinueLoadedSave(records, continueLoading);
            return;
        }
        ValidateRecords(records);
        // Recognize the namespace even if a newer or damaged record cannot be
        // decoded. Such a save must never fall through to vanilla gameplay.
        if (HasBinding(records))
            throw new InvalidDataException("This is an Archipelago save. Connect to its Archipelago server and slot before loading it.");
        continueLoading();
    }

    public void ContinueLoadedSave(IList<string> records, Action continueLoading)
    {
        ValidateRecords(records);
        if (!HasBinding(records))
            throw new InvalidDataException("This is not an Archipelago save. Disconnect to play it, or start a new Archipelago game.");
        SaveProgress.Bind(records, (_seed, _team, _slot), newSave: false);
        continueLoading();
    }

    public void ContinueNewSave(IList<string> records, Action firstSave)
    {
        ValidateRecords(records);
        if (HasBinding(records))
            throw new InvalidDataException("This save already has an Archipelago binding and cannot be rebound.");
        SaveProgress.Bind(records, (_seed, _team, _slot), newSave: true);
        firstSave();
    }

    private static bool HasBinding(IList<string> records)
        => records.Any(record => record.StartsWith(SaveProgress.RecordNamespace, StringComparison.Ordinal));

    private static void ValidateRecords(IList<string> records)
    {
        if (records == null || records.Any(record => record == null))
            throw new InvalidDataException("The selected save's record list is corrupt.");
    }
}
