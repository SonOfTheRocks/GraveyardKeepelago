using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch]
internal static class MeditationSpeedPatch
{
    // The native meditation fade-in callback sets both clocks; StopWaiting restores them.
    internal static MethodBase TargetMethod() => typeof(WaitingGUI)
        .GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
        .Single(method => method.Name.StartsWith("<Open>b__", StringComparison.Ordinal));

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var result = new List<CodeInstruction>();
        var timeScale = AccessTools.PropertySetter(typeof(Time), nameof(Time.timeScale));
        var fixedDeltaTime = AccessTools.PropertySetter(typeof(Time), nameof(Time.fixedDeltaTime));
        var scaleCalls = 0;
        var fixedCalls = 0;
        foreach (var instruction in instructions)
        {
            var scalesTime = instruction.Calls(timeScale);
            var scalesPhysics = instruction.Calls(fixedDeltaTime);
            if (scalesTime || scalesPhysics)
            {
                // Scale the physics step too, retaining the native number of physics ticks.
                var multiplier = new CodeInstruction(OpCodes.Ldc_R4, 4f);
                multiplier.MoveLabelsFrom(instruction);
                multiplier.MoveBlocksFrom(instruction);
                result.Add(multiplier);
                result.Add(new CodeInstruction(OpCodes.Mul));
                if (scalesTime) scaleCalls++;
                if (scalesPhysics) fixedCalls++;
            }
            result.Add(instruction);
        }

        if (scaleCalls != 1 || fixedCalls != 1)
            throw new InvalidOperationException("Unexpected native meditation clock setup.");
        return result;
    }
}
