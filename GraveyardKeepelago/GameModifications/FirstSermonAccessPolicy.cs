namespace GraveyardKeepelago.GameModifications;

internal static class FirstSermonAccessPolicy
{
    // npc_bishop export refs 525 and 535 are runtime nodes 215 and 220.
    // The following randomized b_empty reward cannot supply a guaranteed prayer.
    internal static bool SkipTutorialRestriction(bool apActive, string graph, int nodeID,
        string nodeType, bool enable, int lockReason = 0) =>
        apActive && graph == "npc_bishop" &&
        (nodeID == 215 && nodeType == "Flow_LockTeleports" && enable && lockReason == 0 ||
         nodeID == 220 && nodeType == "Flow_TimeEnable" && !enable);

    // Also cover saves which already entered the native tutorial. Only the door
    // read is bypassed; the pending first-sermon flags and rewards stay intact.
    internal static bool BypassSavedExitLock(bool apActive, string graph, string parameter,
        float lockReason, float firstTimePreaching, float firstSermon) =>
        apActive && graph == "Teleport" && parameter == "lock_tp" &&
        lockReason == 0f && firstTimePreaching >= 1f && firstSermon >= 1f;
}
