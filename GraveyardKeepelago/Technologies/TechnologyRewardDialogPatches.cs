using System.Collections.Generic;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Locations.Patches;
using HarmonyLib;

namespace GraveyardKeepelago.Technologies;

[HarmonyPatch(typeof(TechUnlockDialogGUI), nameof(TechUnlockDialogGUI.Open),
    typeof(TechDefinition), typeof(GJCommons.VoidDelegate), typeof(bool), typeof(bool), typeof(bool), typeof(bool))]
internal static class TechnologyRewardDialogPatch
{
    private static void Prefix(TechUnlockDialogGUI __instance, TechDefinition tech,
        bool forced_unlock, bool reveal_tech, bool pseudotech)
    {
        if (!ReferenceEquals(__instance, GUIElements.me?.tech_dialog)) return;
        var save = MainGame.me?.save;
        Plugin.Instance?.RewardDialog.Open(TechnologyTreePreviewObjects.Current, tech?.id,
            RecipeBookUseCheckPatch.GetUsedItem(save), forced_unlock, reveal_tech, pseudotech, ItemProcessor.IsApplyingItem);
    }

    private static void Postfix(TechUnlockDialogGUI __instance)
    {
        if (ReferenceEquals(__instance, GUIElements.me?.tech_dialog) && __instance.is_shown)
            Plugin.Instance?.RefreshRewardDialog(__instance, TechnologyTreePreviewObjects.Current);
    }
}

[HarmonyPatch(typeof(TechUnlockDialogGUI), nameof(TechUnlockDialogGUI.OpenAsItemsList))]
internal static class TechnologyRewardItemListPatch
{
    private static void Prefix(TechUnlockDialogGUI __instance)
    {
        if (ReferenceEquals(__instance, GUIElements.me?.tech_dialog)) Plugin.Instance?.RewardDialog.Clear();
    }
}

internal static class TechnologyRewardDialogView
{
    internal static void Draw(TechUnlockDialogGUI dialog, TechnologyRewardDialog context, TechnologyRewardPreviews current)
    {
        if (context?.IsTracked != true) return;
        var data = context.Rows(current);
        var rows = Traverse.Create(dialog).Field("_unlocks").GetValue<List<TechTreeGUIUnlockItem>>();
        for (var index = 0; index < rows.Count; index++)
            rows[index].Draw(index < data.Count ? new TechUnlock.TechUnlockData
            {
                name = data[index].Name,
                description = data[index].Description,
                sprite = APSpriteLoader.GetSprite("archipelago_32x32"),
            } : null);
        dialog.label_header.text = TechnologyRewardDialog.Title;
        dialog.subheader.text = TechnologyRewardDialog.Subtitle;
        dialog.table.Reposition();
        Traverse.Create(dialog).Method("UpdatePixelPerfect").GetValue();
        dialog.UpdateAllAnchors();
        // Reuse the native deferred resize after asynchronously replacing row descriptions.
        Traverse.Create(dialog).Field("_needs_resize").SetValue(true);
        context.MarkRendered(current);
    }
}
