using System.Runtime.CompilerServices;
using GraveyardKeepelago.Items.Grants;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch(typeof(BuffIcon), nameof(BuffIcon.Redraw))]
internal static class PermanentBuffTimerPatch
{
    private const string Infinity = "∞";
    private static readonly ConditionalWeakTable<UILabel, Object> OriginalFonts = new();
    private static Font _fallbackFont;

    internal static string GetTimerOverride(PlayerBuff buff, bool showTimer) =>
        showTimer && buff != null && PermanentBuffGrant.IsPermanent(buff.end_time) ? Infinity : null;

    private static bool Prefix(BuffIcon __instance)
    {
        var label = __instance.txt_timer;
        if (label == null)
            return true;

        var timer = GetTimerOverride(__instance.linked_buff, __instance.show_timer);
        if (timer == null)
        {
            if (OriginalFonts.TryGetValue(label, out var original))
            {
                label.ambigiousFont = original;
                OriginalFonts.Remove(label);
            }
            return true;
        }

        if (label.text != timer)
        {
            // Some native bitmap fonts omit mathematical symbols.
            var supportsInfinity = label.trueTypeFont != null
                ? label.trueTypeFont.HasCharacter(Infinity[0])
                : label.bitmapFont?.bmFont?.GetGlyph(Infinity[0]) != null;
            if (!supportsInfinity)
            {
                _fallbackFont ??= Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (_fallbackFont != null)
                {
                    OriginalFonts.GetValue(label, current => current.ambigiousFont);
                    label.trueTypeFont = _fallbackFont;
                }
            }
            label.text = timer;
        }
        return false;
    }
}
