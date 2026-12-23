using System;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Technologies;
using HarmonyLib;

namespace GraveyardKeepelago.Locations.Patches;

[HarmonyPatch(typeof(GameSave), nameof(GameSave.BuyTech))]
internal static class BuyTechnologyCheckPatch
{
    [ThreadStatic] private static (GameSave Save, string ID) _purchase;

    internal static bool IsPurchase(GameSave save, string id)
        => ReferenceEquals(_purchase.Save, save) && _purchase.ID == id;

    private static void Prefix(GameSave __instance, string tech_id, out (GameSave, string) __state)
    {
        __state = _purchase;
        _purchase = (__instance, tech_id);
    }

    private static void Finalizer((GameSave, string) __state) => _purchase = __state;
}

[HarmonyPatch(typeof(GameSave), nameof(GameSave.UnlockTech))]
internal static class UnlockTechnologyCheckPatch
{
    private static bool Prefix(GameSave __instance, string tech_id)
    {
        var checks = Plugin.Instance?.GetTechnologyChecks(__instance);
        if (checks == null || string.IsNullOrEmpty(tech_id))
            return true;

        var tech = GameBalance.me.GetData<TechDefinition>(tech_id);
        return tech == null || !checks.TryUnlock(tech_id, BuyTechnologyCheckPatch.IsPurchase(__instance, tech_id),
            () => CompleteResearch(__instance, checks, tech_id, tech), ItemProcessor.IsApplyingItem);
    }

    internal static void CompleteResearch(GameSave save, TechnologyGameChecks checks, string id, TechDefinition tech)
        => checks.Complete(id, save.unlocked_techs, () =>
        {
            if (tech.hidden) save.RevealHiddenTech(id);
            if (tech.invisible) save.MakeVisibleInvisibleTech(id);
            foreach (var craft in checks.GetCrafts(tech.crafts)) save.UnlockCraft(craft);
            foreach (var work in checks.GetWorks(tech.works))
                if (!save.unlocked_works.Contains(work)) save.unlocked_works.Add(work);
            foreach (var phrase in tech.phrases) save.UnlockPhrase(TechnologyGameChecks.Canonical(phrase));
            foreach (var perk in checks.GetPerks(tech.perks)) save.UnlockPerk(perk);
            if (!ItemProcessor.IsApplyingItem && !string.IsNullOrEmpty(tech.flowscript))
                GS.RunFlowScript(tech.flowscript);
            Stats.DesignEvent("Tech:" + id);
        });
}

[HarmonyPatch(typeof(Item), nameof(Item.UseItem))]
internal static class RecipeBookUseCheckPatch
{
    [ThreadStatic] private static (GameSave Save, string ID) _itemUse;

    internal static string GetUsedItem(GameSave save) => ReferenceEquals(_itemUse.Save, save) ? _itemUse.ID : null;

    private static void Prefix(Item __instance, out (GameSave, string) __state)
    {
        __state = _itemUse;
        var save = MainGame.me?.save;
        _itemUse = ItemProcessor.IsApplyingItem || Plugin.Instance?.GetTechnologyChecks(save) == null
            ? default : (save, __instance.id);
    }

    private static void Finalizer((GameSave, string) __state) => _itemUse = __state;
}

[HarmonyPatch(typeof(TechUnlockDialogGUI), nameof(TechUnlockDialogGUI.Open),
    typeof(TechDefinition), typeof(GJCommons.VoidDelegate), typeof(bool), typeof(bool), typeof(bool), typeof(bool))]
internal static class RecipeBookDialogCheckPatch
{
    private static void Prefix(TechDefinition tech, bool forced_unlock, bool reveal_tech, bool pseudotech)
    {
        if (!forced_unlock || reveal_tech || pseudotech || tech == null)
            return;

        var save = MainGame.me?.save;
        var itemID = RecipeBookUseCheckPatch.GetUsedItem(save);
        if (itemID != null)
        {
            // Inventory use has already consumed the book. The native OK callback
            // can now repeat UnlockTech without rerunning the technology effects.
            Plugin.Instance?.GetTechnologyChecks(save)?.TryUseRecipeBook(itemID, tech.id, () => save.UnlockTech(tech.id));
        }
    }
}
