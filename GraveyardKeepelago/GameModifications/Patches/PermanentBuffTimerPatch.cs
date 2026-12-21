using System.Linq;
using System.Runtime.CompilerServices;
using GraveyardKeepelago.Items.Grants;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch(typeof(BuffIcon), nameof(BuffIcon.Redraw))]
internal static class PermanentBuffTimerPatch
{
    private const string InfinitySpriteName = "ui_btn_icon_infinity";
    private static readonly ConditionalWeakTable<UILabel, UI2DSprite> Markers = new();
    private static Sprite _infinitySprite;
    private static bool _lookedUpSprite;

    internal static bool ShouldShowSprite(PlayerBuff buff, bool showTimer) =>
        showTimer && buff != null && PermanentBuffGrant.IsPermanent(buff.end_time);

    private static bool Prefix(BuffIcon __instance) =>
        RedrawTimer(__instance.txt_timer, ShouldShowSprite(__instance.linked_buff, __instance.show_timer));

    internal static bool RedrawTimer(UILabel label, bool showSprite, bool useLabelAlignment = false)
    {
        if (label == null)
            return true;

        if (!showSprite)
        {
            if (Markers.TryGetValue(label, out var hiddenMarker) && hiddenMarker != null)
                hiddenMarker.enabled = false;
            return true;
        }

        if (!_lookedUpSprite)
        {
            // Scene UI sprites can be loaded without being in the item sprite collection.
            _infinitySprite = EasySpritesCollection.GetSprite(InfinitySpriteName, not_found_is_valid: true)
                ?? Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(sprite => sprite.name == InfinitySpriteName);
            _lookedUpSprite = true;
        }

        if (_infinitySprite == null)
        {
            label.text = "∞";
            return false;
        }

        label.text = string.Empty;
        var marker = Markers.GetValue(label, CreateMarker);
        var center = label.localCenter;
        var x = useLabelAlignment
            ? AlignedSpriteCenterX(center.x, label.width, marker.width, label.alignment, label.pivotOffset.x)
            : center.x;
        var position = new Vector3(Mathf.Round(x), Mathf.Round(center.y), 0);
        if (marker.transform.localPosition != position)
            marker.transform.localPosition = position;
        marker.enabled = true;
        return false;
    }

    internal static float AlignedSpriteCenterX(float center, int labelWidth, int spriteWidth,
        NGUIText.Alignment alignment, float pivotX)
    {
        var space = labelWidth - spriteWidth;
        if (alignment == NGUIText.Alignment.Left || (alignment == NGUIText.Alignment.Automatic && pivotX == 0f))
            return center - space / 2f;
        if (alignment == NGUIText.Alignment.Right || (alignment == NGUIText.Alignment.Automatic && pivotX == 1f))
            return center + space / 2f;
        return center;
    }

    private static UI2DSprite CreateMarker(UILabel label)
    {
        var marker = label.gameObject.AddWidget<UI2DSprite>(label.depth);
        marker.name = "Permanent Buff Infinity";
        marker.pivot = UIWidget.Pivot.Center;
        marker.sprite2D = _infinitySprite;
        marker.MakePixelPerfect();
        return marker;
    }
}

[HarmonyPatch(typeof(PerkBuffItemGUI), nameof(PerkBuffItemGUI.Redraw))]
internal static class CharacterBuffTimerPatch
{
    private static bool Prefix(PerkBuffItemGUI __instance)
    {
        var buff = __instance.linked_buff;
        var showSprite = PermanentBuffTimerPatch.ShouldShowSprite(buff, showTimer: true) && !buff.definition.do_not_show_timer;
        return PermanentBuffTimerPatch.RedrawTimer(__instance.txt_timer, showSprite, useLabelAlignment: true);
    }
}
