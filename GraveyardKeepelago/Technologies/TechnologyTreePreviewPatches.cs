using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace GraveyardKeepelago.Technologies;

[HarmonyPatch(typeof(TechTreeGUIItem), nameof(TechTreeGUIItem.Draw))]
internal static class TechnologyTreeDrawScope
{
    [ThreadStatic] internal static (TechDefinition Technology, TechnologyRewardPreviews Feed) Current;
    private static void Prefix(TechDefinition tech, out (TechDefinition, TechnologyRewardPreviews) __state)
    { __state = Current; Current = (tech, TechnologyTreePreviewObjects.Current); }
    private static void Finalizer((TechDefinition, TechnologyRewardPreviews) __state) => Current = __state;
}

internal static class TechnologyTreePreviewObjects
{
    private sealed class Reference(TechnologyRewardPreviews feed, string location)
    {
        internal TechnologyRewardPreviews Feed = feed;
        internal string Location = location;
    }
    private static readonly ConditionalWeakTable<TechUnlock, Reference> Objects = new();
    internal static TechnologyRewardPreviews Current => Plugin.Instance?.GetTechnologyPreviews(MainGame.me?.save);

    internal static List<TechUnlock> Create(TechnologyRewardPreviews feed, string technology) => feed.Locations(technology).Select(location =>
    {
        // Never insert these objects into TechDefinition unlocks or a save.
        var unlock = new TechUnlock { id = location, visible = true };
        Objects.Add(unlock, new Reference(feed, location));
        return unlock;
    }).ToList();

    internal static bool TryData(TechUnlock unlock, out TechUnlock.TechUnlockData data)
    {
        data = null;
        if (unlock == null || !Objects.TryGetValue(unlock, out var reference)) return false;
        var current = ReferenceEquals(Current, reference.Feed);
        var placement = current ? reference.Feed.Get(reference.Location) : null;
        data = new TechUnlock.TechUnlockData
        {
            name = TechnologyRewardPreviews.Name(placement),
            description = current ? TechnologyRewardPreviews.Description(placement, reference.Location) : "Preview unavailable",
            sprite = APSpriteLoader.GetSprite("archipelago_32x32"),
        };
        return true;
    }
}

[HarmonyPatch(typeof(TechDefinition), nameof(TechDefinition.GetVisibleUnlocksList))]
internal static class TechnologyTreeVisibleRewardsPatch
{
    private static bool Prefix(TechDefinition __instance, ref List<TechUnlock> __result)
    {
        if (!TryList(__instance, out var previews)) return true;
        __result = previews;
        return false;
    }

    internal static bool TryList(TechDefinition technology, out List<TechUnlock> previews)
    {
        previews = null;
        if (!ReferenceEquals(TechnologyTreeDrawScope.Current.Technology, technology)) return false;
        var feed = TechnologyTreeDrawScope.Current.Feed;
        if (feed == null || feed.Locations(technology.id).Length == 0) return false;
        previews = TechnologyTreePreviewObjects.Create(feed, technology.id);
        return true;
    }
}

[HarmonyPatch(typeof(TechUnlock), nameof(TechUnlock.GetData))]
internal static class TechnologyTreeRewardDataPatch
{
    private static bool Prefix(TechUnlock __instance, ref TechUnlock.TechUnlockData __result)
        => !TechnologyTreePreviewObjects.TryData(__instance, out __result);
}

[HarmonyPatch(typeof(TechUnlock), nameof(TechUnlock.GetTooltip))]
internal static class TechnologyTreeRewardTooltipPatch
{
    private static bool Prefix(TechUnlock __instance, Tooltip tooltip)
    {
        if (!TechnologyTreePreviewObjects.TryData(__instance, out var data)) return true;
        if (tooltip != null)
        {
            tooltip.AddData(new BubbleWidgetTextData(data.name, UITextStyles.TextStyle.HintTitle, NGUIText.Alignment.Left));
            tooltip.AddData(new BubbleWidgetTextData(data.description, UITextStyles.TextStyle.TinyDescription, NGUIText.Alignment.Left));
        }
        return false;
    }
}
