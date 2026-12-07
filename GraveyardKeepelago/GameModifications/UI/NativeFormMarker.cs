using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

internal sealed class NativeFormMarker : MonoBehaviour { }

// The game's dialog shortcuts do not test input focus. Restrict this guard to our own form.
[HarmonyPatch(typeof(DialogButtonsGUI), "Update")]
internal static class NativeFormKeyboardFocusPatch
{
    private static bool Prefix(DialogButtonsGUI __instance)
    {
        var input = UIInput.selection;
        var selected = input?.gameObject ?? UICamera.selectedObject;
        var form = selected?.GetComponentInParent<NativeFormMarker>();
        var current = __instance.GetComponentInParent<DialogGUI>() == GUIElements.me?.dialog;
        if (BlockUpdate(form != null, current, input != null)) return false;
        // A selected form button handles Select through NGUI, but Back must still close the dialog.
        if (ClearSelect(form != null, current, input != null)) LazyInput.ClearKeyDown(GameKey.Select);
        return true;
    }
    internal static bool ShouldBlock(bool selectedNativeForm, bool currentDialog) => selectedNativeForm && currentDialog;
    internal static bool BlockUpdate(bool form, bool current, bool editing) => ShouldBlock(form, current) && editing;
    internal static bool ClearSelect(bool form, bool current, bool editing) => ShouldBlock(form, current) && !editing;
}
