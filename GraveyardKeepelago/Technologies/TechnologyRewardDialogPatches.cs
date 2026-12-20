using System.Collections.Generic;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Locations.Patches;
using HarmonyLib;

namespace GraveyardKeepelago.Technologies;

[HarmonyPatch(typeof(TechUnlockDialogGUI), nameof(TechUnlockDialogGUI.Open),
    typeof(TechDefinition), typeof(GJCommons.VoidDelegate), typeof(bool), typeof(bool), typeof(bool), typeof(bool))]
internal static class TechnologyRewardDialogPatch
{
    private static bool Prefix(TechUnlockDialogGUI __instance, TechDefinition tech, GJCommons.VoidDelegate on_hide,
        bool forced_unlock, bool reveal_tech, bool pseudotech)
    {
        if (!ReferenceEquals(__instance, GUIElements.me?.tech_dialog)) return true;
        var save = MainGame.me?.save;
        var plugin = Plugin.Instance;
        if (TrySkipCraftReveal(tech?.crafts, pseudotech, ItemProcessor.IsApplyingItem, plugin?.GetTechnologyChecks(save), on_hide))
            return false;

        plugin?.RewardDialog.Open(TechnologyTreePreviewObjects.Current, tech?.id,
            RecipeBookUseCheckPatch.GetUsedItem(save), forced_unlock, reveal_tech, pseudotech, ItemProcessor.IsApplyingItem);
        return true;
    }

    internal static bool TrySkipCraftReveal(IReadOnlyCollection<string> craftIDs, bool pseudotech, bool applyingItem,
        TechnologyGameChecks checks, GJCommons.VoidDelegate continueQuest)
    {
        if (!pseudotech || applyingItem || checks?.ShouldSuppressCraftReveal(craftIDs) != true)
            return false;

        // The reveal node already applied its world effects. Continue the flow as if OK was pressed.
        continueQuest?.Invoke();
        return true;
    }

    private static void Postfix(TechUnlockDialogGUI __instance, bool __runOriginal)
    {
        if (__runOriginal && ReferenceEquals(__instance, GUIElements.me?.tech_dialog) && __instance.is_shown)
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
        // The native dialog starts with three rows. Quest research can also have a quest reward.
        while (rows.Count < data.Count)
            rows.Add(ExtentionTools.Copy(rows[0], null, true, ""));
        for (var index = 0; index < rows.Count; index++)
            rows[index].Draw(index < data.Count ? RewardPreviewIcons.Data(
                data[index].Name, data[index].Description, data[index].Placement, current) : null);
        if (context.ShowRewardHeading)
        {
            dialog.label_header.text = TechnologyRewardDialog.Title;
            dialog.subheader.text = TechnologyRewardDialog.Subtitle;
        }
        dialog.table.Reposition();
        Traverse.Create(dialog).Method("UpdatePixelPerfect").GetValue();
        dialog.UpdateAllAnchors();
        // Reuse the native deferred resize after asynchronously replacing row descriptions.
        Traverse.Create(dialog).Field("_needs_resize").SetValue(true);
        context.MarkRendered(current);
    }
}
