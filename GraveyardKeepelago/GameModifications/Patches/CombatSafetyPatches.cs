using System.Collections.Generic;
using GraveyardKeepelago.Items.Traps;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch(typeof(CombatComponent), nameof(CombatComponent.WasHitBy))]
internal static class ProtectedMeleeHitPatch
{
    internal static bool Prefix(CombatComponent __instance)
        => !PlayerCombatSafety.ShouldBlockHit(__instance.wgo);
}

[HarmonyPatch(typeof(ProjectileObject), nameof(ProjectileObject.OnHitCombat))]
internal static class ProtectedProjectileHitPatch
{
    internal static bool Prefix(ProjectileObject __instance, CombatComponent combat)
    {
        if (!PlayerCombatSafety.ShouldBlockHit(combat.wgo)) return true;
        // Consume blocked projectiles, without invoking damage or on-hit actions.
        __instance.gameObject.SetActive(false);
        Object.Destroy(__instance.gameObject);
        return false;
    }
}

[HarmonyPatch(typeof(MainGame), nameof(MainGame.OnPlayerDied))]
internal static class RemoveTrapMonstersOnDeathPatch
{
    internal static void Prefix() => NativeTrapMonsters.RemoveAll();
}

[HarmonyPatch(typeof(SerializableGameMap), nameof(SerializableGameMap.SaveSceneToMe))]
internal static class ExcludeTrapMonstersFromSavePatch
{
    // The native public wgos getter is recursive; inject the actual backing field.
    internal static void Postfix(List<SerializableWGO> ____wgos)
        => NativeTrapMonsters.ExcludeFromSave(____wgos);
}
