using System;
using System.IO;
using GraveyardKeepelago.Progression;
using HarmonyLib;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch(typeof(PlatformSpecific), nameof(PlatformSpecific.LoadGame))]
internal static class ExistingSaveStartupPatch
{
    private static void Prefix(ref PlatformSpecific.OnGameLoadedDelegate on_lodaded)
    {
        var plugin = Plugin.Instance;
        if (plugin == null) return;
        var original = on_lodaded;
        var previousSlot = MainGame.me.save_slot;
        on_lodaded = save => SaveStartupCallbacks.Load(plugin.ConnectedSaveGuard, save?.unlocked_phrases,
            () => original?.Invoke(save), message =>
            {
                MainGame.me.save_slot = previousSlot;
                plugin.RejectSaveStartup(message);
            });
    }
}

[HarmonyPatch(typeof(GameSave), nameof(GameSave.CreateNewSave))]
internal static class NewSaveStartupPatch
{
    private sealed class Creation { internal GameSave Save; }

    private static bool Prefix(ref Action on_complete, out Creation __state)
    {
        __state = null;
        var plugin = Plugin.Instance;
        if (plugin == null) return true;
        try
        {
            var creation = new Creation();
            on_complete = SaveStartupCallbacks.New(plugin.ConnectedSaveGuard(), plugin.ConnectedSaveGuard,
                () => creation.Save != null && ReferenceEquals(creation.Save, MainGame.me.save)
                    ? creation.Save.unlocked_phrases
                    : throw new InvalidDataException("The selected save changed while creating this Archipelago game."),
                on_complete, plugin.RejectSaveStartup);
            __state = creation;
            return true;
        }
        catch (InvalidDataException ex) { plugin.RejectSaveStartup(ex.Message); return false; }
    }

    // CreateNewSave assigns the object synchronously, then initializes it through native timers.
    private static void Postfix(Creation __state)
    {
        if (__state != null) __state.Save = MainGame.me.save;
    }
}
