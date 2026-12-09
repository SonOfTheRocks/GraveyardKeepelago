using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.UI;

[HarmonyPatch]
internal static class JournalCompletionKeyPatch
{
    // NGUI sends Tab to both components; consume it before either can deselect the input.
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(UIInput), "OnKey", new[] { typeof(KeyCode) });
        yield return AccessTools.Method(typeof(UIKeyNavigation), nameof(UIKeyNavigation.OnKey), new[] { typeof(KeyCode) });
    }

    private static bool Prefix(Component __instance, KeyCode key)
    {
        var modifiers = EventModifiers.None;
        if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) modifiers |= EventModifiers.Shift;
        if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) modifiers |= EventModifiers.Control;
        if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) modifiers |= EventModifiers.Alt;
        if (Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand)) modifiers |= EventModifiers.Command;
        return !JournalGUI.HandleCompletionKey(__instance.gameObject, key, modifiers);
    }
}

[HarmonyPatch(typeof(UIInput), nameof(UIInput.ProcessEvent))]
internal static class JournalCompletionEventPatch
{
    [HarmonyPriority(Priority.First)]
    private static bool Prefix(UIInput __instance, Event ev, ref bool __result)
    {
        if (ev.type != EventType.KeyDown || !JournalGUI.HandleCompletionKey(__instance.gameObject, ev.keyCode, ev.modifiers)) return true;
        ev.Use();
        __result = true;
        return false;
    }
}

internal enum JournalCompletionKey { None, Previous, Next, Accept, Dismiss }
internal static class JournalCompletionKeyPolicy
{
    internal static JournalCompletionKey Action(bool focused, bool visible, KeyCode key, EventModifiers modifiers)
    {
        if (!focused || !visible || (modifiers & (EventModifiers.Shift | EventModifiers.Control | EventModifiers.Alt | EventModifiers.Command)) != 0)
            return JournalCompletionKey.None;
        return key == KeyCode.UpArrow ? JournalCompletionKey.Previous : key == KeyCode.DownArrow ? JournalCompletionKey.Next :
            key == KeyCode.Tab || key == KeyCode.Return || key == KeyCode.KeypadEnter ? JournalCompletionKey.Accept :
            key == KeyCode.Escape ? JournalCompletionKey.Dismiss : JournalCompletionKey.None;
    }
}
