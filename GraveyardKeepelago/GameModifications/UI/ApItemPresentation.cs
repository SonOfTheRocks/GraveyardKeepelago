using Archipelago.MultiClient.Net.Enums;

namespace GraveyardKeepelago.GameModifications.UI;

public static class ApItemPresentation
{
    // Matches Archipelago's item-name palette and flag precedence (NetUtils.py).
    public static string Color(ItemFlags flags, bool lightBackground = false) =>
        (flags & ItemFlags.Advancement) != 0 ? (lightBackground ? "79439C" : "AF99EF") :
        (flags & ItemFlags.NeverExclude) != 0 ? "6D8BE8" :
        (flags & ItemFlags.Trap) != 0 ? "FA8072" : "00EEEE";

    // NGUI's [c] preserves the AP color even when the native tooltip title has a tint.
    // Close both scopes so subsequent text and reused labels retain their native colors.
    public static string Name(string name, ItemFlags? flags, bool lightBackground = false) => flags.HasValue
        ? $"[c][{Color(flags.Value, lightBackground)}]{name}[-][/c]" : name;

}
