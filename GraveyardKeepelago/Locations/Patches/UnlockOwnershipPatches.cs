using GraveyardKeepelago.Items;
using HarmonyLib;
using static GraveyardKeepelago.GameModifications.PlayerUtilities;

namespace GraveyardKeepelago.Locations.Patches;

[HarmonyPatch(typeof(CraftDefinition), nameof(CraftDefinition.IsLocked))]
internal static class OwnedCraftLockPatch
{
    private static void Postfix(CraftDefinition __instance, ref bool __result)
    {
        if (Plugin.Instance?.GetUnlockOwnership(MainGame.me?.save)?.Locked(UnlockType.Craft, __instance.id) == true)
            __result = true;
    }
}

[HarmonyPatch(typeof(GameSave), nameof(GameSave.IsWorkAvailible))]
internal static class OwnedWorkAccessPatch
{
    private static void Postfix(GameSave __instance, ObjectDefinition work_obj, ref bool __result)
    {
        var id = work_obj.object_groups.Count > 0 ? work_obj.object_groups[0].id : null;
        if (Plugin.Instance?.GetUnlockOwnership(__instance)?.Locked(UnlockType.Work, id) == true) __result = false;
    }
}

[HarmonyPatch(typeof(GameSave), nameof(GameSave.UnlockPerk))]
internal static class OwnedPerkUnlockPatch
{
    private static bool Prefix(GameSave __instance, string perk_id)
        => Plugin.Instance?.GetUnlockOwnership(__instance)?.CanUnlock(UnlockType.Perk, perk_id, ItemProcessor.IsApplyingItem) != false;
}
