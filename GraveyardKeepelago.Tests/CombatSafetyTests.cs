using System.Reflection;
using GraveyardKeepelago.GameModifications;
using GraveyardKeepelago.GameModifications.Patches;
using HarmonyLib;

namespace GraveyardKeepelago.Tests;

public class CombatSafetyTests
{
    [Theory]
    [InlineData(false, false, false, false, false, false, false)] // Normal gameplay.
    [InlineData(true, false, false, false, false, true, true)] // Conversation.
    [InlineData(false, true, false, false, false, true, true)] // Cinematic.
    [InlineData(false, false, true, false, false, true, true)] // Scripted control lock.
    [InlineData(false, false, false, true, false, true, false)] // Sleep.
    [InlineData(false, false, false, false, true, true, false)] // Meditation.
    [InlineData(false, false, true, true, false, true, false)] // Rest also locks control.
    [InlineData(false, false, true, false, true, true, false)]
    [InlineData(true, false, true, true, false, true, true)] // Dialogue still pauses during rest.
    [InlineData(false, true, true, false, true, true, true)]
    public void ProtectionAndClockHaveDifferentRestBehavior(bool dialogue, bool cinematic, bool locked,
        bool sleeping, bool meditating, bool protectedPlayer, bool pauseClock)
    {
        var state = new CombatSafetyState(dialogue, cinematic, locked, sleeping, meditating);
        Assert.Equal(protectedPlayer, state.ShouldBlockHit(apActive: true, targetIsPlayer: true));
        Assert.Equal(pauseClock, state.PauseMonsterLifetime);
        Assert.False(state.ShouldBlockHit(apActive: false, targetIsPlayer: true));
        Assert.False(state.ShouldBlockHit(apActive: true, targetIsPlayer: false));
    }

    [Theory]
    [InlineData(typeof(CombatComponent), nameof(CombatComponent.WasHitBy), typeof(ProtectedMeleeHitPatch))]
    [InlineData(typeof(ProjectileObject), nameof(ProjectileObject.OnHitCombat), typeof(ProtectedProjectileHitPatch))]
    public void BothNativeDamagePathsAreInterceptedBeforeDamageAndHitReaction(Type nativeType,
        string methodName, Type patchType)
    {
        var target = AccessTools.Method(nativeType, methodName);
        var original = PatchProcessor.GetOriginalInstructions(target).ToArray();
        Assert.Contains(original, instruction => instruction.Calls(AccessTools.Method(typeof(HPActionComponent), nameof(HPActionComponent.DecHP))));
        Assert.Contains(original, instruction => instruction.Calls(AccessTools.Method(typeof(BaseCharacterComponent), nameof(BaseCharacterComponent.OnWasDamaged))));
        // A projectile doesn't use WasHitBy: a melee-only patch would miss it.
        Assert.DoesNotContain(original, instruction => instruction.Calls(AccessTools.Method(typeof(CombatComponent), nameof(CombatComponent.WasHitBy))));

        var patch = Assert.Single(patchType.GetCustomAttributes<HarmonyPatch>());
        Assert.Equal(nativeType, patch.info.declaringType);
        Assert.Equal(methodName, patch.info.methodName);
        var prefix = AccessTools.Method(patchType, "Prefix");
        Assert.Equal(typeof(bool), prefix.ReturnType);
        Assert.Contains(PatchProcessor.GetOriginalInstructions(prefix), instruction =>
            instruction.Calls(AccessTools.Method(typeof(PlayerCombatSafety), nameof(PlayerCombatSafety.ShouldBlockHit))));
    }

    [Fact]
    public void WorldMapSnapshotIsFilteredBeforeBothDiskSerializationFormats()
    {
        var snapshot = AccessTools.Method(typeof(SerializableGameMap), nameof(SerializableGameMap.SaveSceneToMe));
        var field = AccessTools.Field(typeof(SerializableGameMap), "_wgos");
        Assert.Equal(typeof(List<SerializableWGO>), field.FieldType);
        Assert.Contains(PatchProcessor.GetOriginalInstructions(snapshot), instruction =>
            instruction.Calls(AccessTools.Method(typeof(SerializableWGO), nameof(SerializableWGO.FromWGO))));
        foreach (var method in new[] { nameof(SerializableGameMap.ToBinary), nameof(SerializableGameMap.ToJSON) })
            Assert.Contains(PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(SerializableGameMap), method)),
                instruction => instruction.Calls(snapshot));

        var patch = Assert.Single(typeof(ExcludeTrapMonstersFromSavePatch).GetCustomAttributes<HarmonyPatch>());
        Assert.Equal(snapshot.DeclaringType, patch.info.declaringType);
        Assert.Equal(snapshot.Name, patch.info.methodName);
        var parameter = Assert.Single(AccessTools.Method(typeof(ExcludeTrapMonstersFromSavePatch), "Postfix").GetParameters());
        Assert.Equal("___" + field.Name, parameter.Name);
        Assert.Equal(field.FieldType, parameter.ParameterType);
    }
}
