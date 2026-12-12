using System;
using Archipelago.MultiClient.Net.Enums;

namespace GraveyardKeepelago.Technologies;

internal static class RewardPreviewPresentation
{
    // Category priority and native sprite IDs from PR #2.
    internal static string CategorySpriteName(ItemFlags? flags) => !flags.HasValue ? null :
        (flags.Value & ItemFlags.Advancement) != 0 ? "item_star_3" :
        (flags.Value & ItemFlags.NeverExclude) != 0 ? "item_star_2" :
        (flags.Value & ItemFlags.Trap) != 0 ? "i_skull" : "item_star_1";

    internal static T CategoryIcon<T>(ItemFlags? flags, Func<string, T> read) where T : class
    {
        var name = CategorySpriteName(flags);
        if (name == null) return null;
        try { return read(name); }
        catch { return null; } // Missing native assets must not suppress the reward row.
    }
}
