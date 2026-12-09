using System;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

internal sealed class JournalHistoryInput : MonoBehaviour
{
    internal Action<int> Move;
}

[HarmonyPatch(typeof(UIInput), nameof(UIInput.ProcessEvent))]
internal static class JournalHistoryInputPatch
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(UIInput __instance, Event ev, ref bool __result)
    {
        var target = __instance.GetComponent<JournalHistoryInput>();
        var direction = Direction(target != null && target.Move != null && __instance.enabled &&
            __instance.gameObject.activeInHierarchy && UIInput.selection == __instance,
            ev.type, ev.keyCode, ev.modifiers);
        if (direction == 0) return true;
        target.Move(direction); ev.Use(); __result = true;
        return false;
    }
    internal static int Direction(bool focused, EventType type, KeyCode key, EventModifiers modifiers)
    {
        if (!focused || type != EventType.KeyDown ||
            (modifiers & (EventModifiers.Shift | EventModifiers.Control | EventModifiers.Alt | EventModifiers.Command)) != 0) return 0;
        return key == KeyCode.UpArrow ? -1 : key == KeyCode.DownArrow ? 1 : 0;
    }
}
