using System.Reflection.Emit;
using GraveyardKeepelago.GameModifications.Patches;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.Tests;

public class MeditationSpeedTests
{
    [Fact]
    public void NativeMeditationRunsFourTimesFasterWithProportionalPhysicsStep()
    {
        var target = MeditationSpeedPatch.TargetMethod();
        Assert.Equal(typeof(WaitingGUI), target.DeclaringType);
        var original = PatchProcessor.GetOriginalInstructions(target).ToArray();
        var patched = MeditationSpeedPatch.Transpiler(original.Select(instruction => new CodeInstruction(instruction))).ToArray();

        Assert.Equal(10f, EvaluateClock(original, nameof(Time.timeScale)));
        Assert.Equal(1f / 12f, EvaluateClock(original, nameof(Time.fixedDeltaTime)));
        Assert.Equal(40f, EvaluateClock(patched, nameof(Time.timeScale)));
        Assert.Equal(1f / 3f, EvaluateClock(patched, nameof(Time.fixedDeltaTime)));
        Assert.Equal(original.Length + 4, patched.Length);
    }

    [Fact]
    public void NativeMeditationExitStillRestoresNormalClocks()
    {
        var stop = AccessTools.Method(typeof(WaitingGUI), "StopWaiting");
        Assert.NotEqual(stop, MeditationSpeedPatch.TargetMethod());
        var instructions = PatchProcessor.GetOriginalInstructions(stop).ToArray();
        Assert.Equal(1f, EvaluateClock(instructions, nameof(Time.timeScale)));
        Assert.Equal(1f / 60f, EvaluateClock(instructions, nameof(Time.fixedDeltaTime)));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void UnexpectedNativeClockSetupFailsExplicitly(bool includeScale, bool includePhysics)
    {
        var instructions = new List<CodeInstruction>();
        if (includeScale)
            instructions.Add(new CodeInstruction(OpCodes.Call, AccessTools.PropertySetter(typeof(Time), nameof(Time.timeScale))));
        if (includePhysics)
            instructions.Add(new CodeInstruction(OpCodes.Call, AccessTools.PropertySetter(typeof(Time), nameof(Time.fixedDeltaTime))));
        Assert.Throws<InvalidOperationException>(() => MeditationSpeedPatch.Transpiler(instructions).ToArray());
    }

    // Execute the actual clock argument's IL without invoking Unity's native setters.
    private static float EvaluateClock(CodeInstruction[] instructions, string property)
    {
        var setter = AccessTools.PropertySetter(typeof(Time), property);
        var end = Array.FindIndex(instructions, instruction => instruction.Calls(setter));
        Assert.True(end > 0);
        var start = end - 1;
        if (instructions[start].opcode == OpCodes.Mul) start -= 2;
        var method = new DynamicMethod("MeditationClock", typeof(float), Type.EmptyTypes, typeof(MeditationSpeedTests).Module);
        var generator = method.GetILGenerator();
        for (var index = start; index < end; index++)
        {
            var instruction = instructions[index];
            if (instruction.operand is float value) generator.Emit(instruction.opcode, value);
            else generator.Emit(instruction.opcode);
        }
        generator.Emit(OpCodes.Ret);
        return ((Func<float>)method.CreateDelegate(typeof(Func<float>)))();
    }
}
