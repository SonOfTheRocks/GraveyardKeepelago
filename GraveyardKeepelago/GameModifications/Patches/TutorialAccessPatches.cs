using FlowCanvas;
using FlowCanvas.Nodes;
using HarmonyLib;

namespace GraveyardKeepelago.GameModifications.Patches;

[HarmonyPatch(typeof(WorldGameObject), nameof(WorldGameObject.GetParam))]
internal static class MorgueAccessPatch
{
    private static bool Prefix(WorldGameObject __instance, string param_name, ref float __result)
    {
        var active = Plugin.Instance?.GetUnlockOwnership(MainGame.me?.save) != null;
        var player = ReferenceEquals(__instance, MainGame.me?.player);
        // Raw data avoids recursively entering the patched GetParam.
        var reason = active && player && param_name == "lock_tp" ? __instance.data.GetParam("lock_tp_param") : 0f;
        if (!MorgueAccessPolicy.ShouldBypassFlag(active, player, param_name, reason) &&
            !TutorialAccessPolicy.IgnoreTutorialStatus(active, player, param_name)) return true;
        __result = 0;
        return false;
    }
}

[HarmonyPatch(typeof(WorldGameObject), nameof(WorldGameObject.AttachFlowScript))]
internal static class TutorialBedAccessPatch
{
    private static void Prefix(WorldGameObject __instance, ref string flowscript_name)
        => flowscript_name = TutorialAccessPolicy.ResolveBedScript(
            Plugin.Instance?.GetUnlockOwnership(MainGame.me?.save) != null, __instance.obj_id, flowscript_name);
}

internal static class TutorialDoorAccess
{
    internal static bool TryHandle(string graph, FlowNode node, Flow flow)
    {
        if (FirstSermonAccess.TryHandle(graph, node, flow)) return true;
        if (!(node is Flow_PlayerFlag flag)) return false;
        var game = MainGame.me;
        var active = Plugin.Instance?.GetUnlockOwnership(game?.save) != null;
        var parameter = (flag.GetInputPort("param") as ValueInput<string>)?.value;
        string output;
        var resumeFirstSermonTime = false;
        if (TutorialAccessPolicy.OpenCellarDoor(active, graph, parameter)) output = ">= 1";
        else
        {
            if (!active || graph != "Teleport" || parameter != "lock_tp" || game?.save?.quests == null || game.player == null)
                return false;
            resumeFirstSermonTime = FirstSermonAccessPolicy.BypassSavedExitLock(active, graph, parameter,
                game.player.data.GetParam("lock_tp_param"),
                game.player.data.GetParam("first_time_preaching"), game.player.data.GetParam("first_sermon"));
            if (!resumeFirstSermonTime && !TutorialAccessPolicy.BypassHomeExitLock(active, graph, parameter,
                    game.player.data.GetParam("lock_tp_param"), game.save.quests.IsQuestSucced("get_out_from_house"),
                    game.save.quests.IsQuestSucced("go_to_talk_with_donkey_first_time"))) return false;
            output = "== 0";
        }
        var allowed = flag.GetOutputPort(output) as FlowOutput;
        if (allowed == null) return false;
        if (resumeFirstSermonTime) EnvironmentEngine.me.EnableTime(true);
        allowed.Call(flow);
        return true;
    }
}

internal static class FirstSermonAccess
{
    internal static bool TryHandle(string graph, FlowNode node, Flow flow)
    {
        if (graph != "npc_bishop" || !(node is Flow_LockTeleports || node is Flow_TimeEnable)) return false;
        var active = Plugin.Instance?.GetUnlockOwnership(MainGame.me?.save) != null;
        var enable = node.GetInputPort(node is Flow_LockTeleports ? "Lock" : "Time Enable") as ValueInput<bool>;
        var reason = node is Flow_LockTeleports ? (node.GetInputPort("Lock Param") as ValueInput<int>)?.value ?? 0 : 0;
        if (enable == null || !FirstSermonAccessPolicy.SkipTutorialRestriction(
                active, graph, node.ID, node.GetType().Name, enable.value, reason)) return false;
        var continuation = node.GetOutputPort("Out") as FlowOutput;
        if (continuation == null) return false;
        if (node is Flow_TimeEnable) EnvironmentEngine.me.EnableTime(true);
        continuation.Call(flow);
        return true;
    }
}
