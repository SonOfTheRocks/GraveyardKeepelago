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

    private static bool Prefix(BuffIcon __instance)
    {
        var label = __instance.txt_timer;
        if (label == null)
            return true;

        if (!ShouldShowSprite(__instance.linked_buff, __instance.show_timer))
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
        var position = new Vector3(Mathf.Round(center.x), Mathf.Round(center.y), 0);
        if (marker.transform.localPosition != position)
            marker.transform.localPosition = position;
        marker.enabled = true;
        return false;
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
