using System.Text.Json;
using GraveyardKeepelago.GameModifications;

namespace GraveyardKeepelago.Tests;

public class FirstSermonAccessTests
{
    [Theory]
    [InlineData(true, "npc_bishop", 215, "Flow_LockTeleports", true, 0, true)]
    [InlineData(true, "npc_bishop", 220, "Flow_TimeEnable", false, 0, true)]
    [InlineData(false, "npc_bishop", 215, "Flow_LockTeleports", true, 0, false)]
    [InlineData(false, "npc_bishop", 220, "Flow_TimeEnable", false, 0, false)]
    [InlineData(true, "other_quest", 215, "Flow_LockTeleports", true, 0, false)]
    [InlineData(true, "npc_bishop", 215, "Flow_LockTeleports", false, 0, false)]
    [InlineData(true, "npc_bishop", 215, "Flow_LockTeleports", true, 1, false)]
    [InlineData(true, "npc_bishop", 220, "Flow_TimeEnable", true, 0, false)]
    [InlineData(true, "npc_bishop", 379, "Flow_TimeEnable", false, 0, false)]
    [InlineData(true, "npc_bishop", 523, "Flow_TimeEnable", false, 0, false)]
    [InlineData(true, "npc_bishop", 216, "Flow_SetPlayerParam", true, 0, false)]
    public void OnlyTheFirstSermonWaitingRestrictionsAreSkipped(bool active, string graph,
        int node, string type, bool enable, int reason, bool expected) =>
        Assert.Equal(expected, FirstSermonAccessPolicy.SkipTutorialRestriction(active, graph, node, type, enable, reason));

    [Fact]
    public void PendingFirstSermonAllowsLeavingAfterReloadUntilARealSermonRuns()
    {
        Assert.True(FirstSermonAccessPolicy.BypassSavedExitLock(true, "Teleport", "lock_tp", 0, 1, 1));
        // pray consumes first_sermon, then the Bishop clears first_time_preaching.
        Assert.False(FirstSermonAccessPolicy.BypassSavedExitLock(true, "Teleport", "lock_tp", 0, 1, 0));
        Assert.False(FirstSermonAccessPolicy.BypassSavedExitLock(true, "Teleport", "lock_tp", 0, 0, 0));
    }

    [Theory]
    [InlineData(false, "Teleport", "lock_tp", 0f, 1f, 1f)]
    [InlineData(true, "npc_bishop", "lock_tp", 0f, 1f, 1f)]
    [InlineData(true, "Teleport", "first_sermon", 0f, 1f, 1f)]
    [InlineData(true, "Teleport", "lock_tp", 1f, 1f, 1f)]
    [InlineData(true, "Teleport", "lock_tp", 2f, 1f, 1f)]
    [InlineData(true, "Teleport", "lock_tp", 0f, 0f, 1f)]
    public void SavedGameBypassPreservesOtherLocks(bool active, string graph, string parameter,
        float reason, float firstTimePreaching, float firstSermon) =>
        Assert.False(FirstSermonAccessPolicy.BypassSavedExitLock(
            active, graph, parameter, reason, firstTimePreaching, firstSermon));

    [Fact]
    public void RestrictionNodeIDsMatchTheNativeBishopExportWhenAvailable()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "GraveyardKeepelago.sln")))
            root = root.Parent;
        if (root == null) return;
        var path = Path.Combine(root.FullName, "GraveyardKeepelago", "Dumps", "FlowGraphExports", "npc_bishop.json");
        if (!File.Exists(path)) return;
        using var export = JsonDocument.Parse(File.ReadAllText(path));
        var nodes = export.RootElement.GetProperty("nodes");
        var skipped = new List<string>();
        for (var index = 0; index < nodes.GetArrayLength(); index++)
        {
            var node = nodes[index];
            if (!node.TryGetProperty("$type", out var nodeType)) continue;
            var type = nodeType.GetString()!.Split('.').Last();
            if (type is not ("Flow_LockTeleports" or "Flow_TimeEnable")) continue;
            var ports = node.GetProperty("_inputPortValues");
            var enable = ports.GetProperty(type == "Flow_LockTeleports" ? "Lock" : "Time Enable")
                .GetProperty("$content").GetBoolean();
            var reason = type == "Flow_LockTeleports" ? ports.GetProperty("Lock Param").GetProperty("$content").GetInt32() : 0;
            if (FirstSermonAccessPolicy.SkipTutorialRestriction(true, "npc_bishop", index + 1, type, enable, reason))
                skipped.Add(node.GetProperty("$id").GetString()!);
        }
        Assert.Equal(["525", "535"], skipped);
    }
}
