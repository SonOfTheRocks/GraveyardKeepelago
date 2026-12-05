using System;
using System.Collections.Generic;
using System.IO;

namespace GraveyardKeepelago.Progression;

internal static class SaveStartupCallbacks
{
    // Validate after deserialization, before the native continuation assigns/restores the world.
    internal static void Load(Func<SaveStartupGuard> currentGuard, IList<string> records,
        Action continueLoading, Action<string> reject)
    {
        try { SaveStartupGuard.ContinueLoadedSave(currentGuard(), records, () => { }); }
        catch (InvalidDataException ex) { reject(ex.Message); return; }
        continueLoading();
    }

    // Native creation is asynchronous. Capture the selected identity now and recheck at completion.
    internal static Action New(SaveStartupGuard selected, Func<SaveStartupGuard> currentGuard,
        Func<IList<string>> records, Action firstSave, Action<string> reject)
        => () =>
        {
            try
            {
                var current = currentGuard();
                if (selected == null ? current != null : !selected.Matches(current))
                    throw new InvalidDataException("The Archipelago connection changed while creating this save. Select the connection and start again.");
                selected?.ContinueNewSave(records(), () => { });
            }
            catch (InvalidDataException ex) { reject(ex.Message); return; }
            // Native continuation errors are not validation failures; preserve their original behavior.
            firstSave?.Invoke();
        };
}
