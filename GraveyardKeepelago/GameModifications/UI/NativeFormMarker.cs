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
        var selected = UIInput.selection?.gameObject ?? UICamera.selectedObject;
        var form = selected?.GetComponentInParent<NativeFormMarker>();
        return !ShouldBlock(form != null, __instance.GetComponentInParent<DialogGUI>() == GUIElements.me?.dialog);
    }
    internal static bool ShouldBlock(bool selectedNativeForm, bool currentDialog) => selectedNativeForm && currentDialog;
}
