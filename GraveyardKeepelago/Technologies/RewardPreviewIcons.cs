using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace GraveyardKeepelago.Technologies;

internal static class RewardPreviewIcons
{
    private sealed class Preview(TechnologyRewardPreviews feed, bool nativeBuff, bool nativeRelation)
    {
        internal bool IsCurrent(TechnologyRewardPreviews current) => feed != null && ReferenceEquals(feed, current);
        internal bool IsCurrentBuff(TechnologyRewardPreviews current) => nativeBuff && feed != null && ReferenceEquals(feed, current);
        internal bool IsCurrentRelation(TechnologyRewardPreviews current) => nativeRelation && feed != null && ReferenceEquals(feed, current);
    }
    private static readonly ConditionalWeakTable<TechUnlock.TechUnlockData, Preview> Previews = new();
    internal static bool IsPreview(TechUnlock.TechUnlockData data) => data != null && Previews.TryGetValue(data, out _);
    internal static bool IsCurrentPreview(TechUnlock.TechUnlockData data, TechnologyRewardPreviews current) =>
        data != null && Previews.TryGetValue(data, out var preview) && preview.IsCurrent(current);
    internal static bool IsCurrentPermanentBuff(TechUnlock.TechUnlockData data, TechnologyRewardPreviews current) =>
        data != null && Previews.TryGetValue(data, out var preview) && preview.IsCurrentBuff(current);
    internal static bool IsCurrentRelation(TechUnlock.TechUnlockData data, TechnologyRewardPreviews current) =>
        data != null && Previews.TryGetValue(data, out var preview) && preview.IsCurrentRelation(current);
    internal static void Mark(TechUnlock.TechUnlockData data, TechnologyRewardPreviews feed, bool nativeBuff, bool nativeRelation = false) =>
        Previews.Add(data, new Preview(feed, nativeBuff, nativeRelation));
    internal static TechUnlock.TechUnlockData Data(string name, string description, RewardPlacement placement, TechnologyRewardPreviews feed)
    {
        var policy = feed?.Icons;
        var native = policy?.Resolve(placement, (kind, id) => Read(kind, id, policy));
        var data = new TechUnlock.TechUnlockData
        {
            name = name, description = description,
            sprite = native ?? APSpriteLoader.GetSprite("archipelago_32x32"),
            quality_icon = RewardPreviewPresentation.CategoryIcon(placement?.Flags, Sprite),
        };
        Mark(data, feed, native != null && policy.IsLocalPermanentBuff(placement), native != null && policy.IsLocalRelation(placement));
        return data;
    }

    private static Sprite Sprite(string name) => string.IsNullOrEmpty(name) ? null : EasySpritesCollection.GetSprite(name, not_found_is_valid: true);
    private static Sprite Read(string kind, string id, RewardPreviewIconPolicy policy)
    {
        var balance = GameBalance.me;
        switch (kind)
        {
            case "sprite": return Sprite(id);
            case "craft":
                foreach (var craft in policy.Recipes.Candidates(id))
                {
                    var definition = balance.GetDataOrNull<CraftDefinition>(craft) ?? balance.GetDataOrNull<ObjectCraftDefinition>(craft);
                    var icon = Sprite(definition?.GetCraftIcon());
                    if (icon != null) return icon;
                }
                return null;
            case "work": return Sprite(balance.GetDataOrNull<ObjectGroupDefinition>(id)?.tech_icon);
            case "perk": return Sprite(balance.GetDataOrNull<PerkDefinition>(id)?.GetIcon());
            case "buff": return Sprite(balance.GetDataOrNull<BuffDefinition>(id)?.GetIconName());
            case "relation":
                var npc = balance.GetDataOrNull<ObjectDefinition>(id);
                return Sprite("char_" + (string.IsNullOrEmpty(npc?.npc_alias) ? id : npc.npc_alias));
            case "item":
                // Read definitions directly; do not construct items or roll native item quality.
                if (id == "preach_1") return Sprite("i_b_empty");
                var item = balance.GetDataOrNull<ItemDefinition>(id);
                if (item == null)
                {
                    var variant = balance.GetItemsOfBaseName(id).FirstOrDefault();
                    if (variant != null) item = balance.GetDataOrNull<ItemDefinition>(variant);
                }
                return Sprite(item?.GetIcon());
            case "technology":
                var technology = balance.GetDataOrNull<TechDefinition>(id);
                if (technology == null) return null;
                var explicitIcon = Sprite(technology.icon);
                if (explicitIcon != null) return explicitIcon;
                // Preserved native unlocks, never the randomized GetVisibleUnlocksList.
                foreach (var unlock in technology.GetUnlocksList().Where(unlock => unlock.visible))
                {
                    var type = unlock.type == TechUnlock.TechUnlockType.Craft ? "craft" :
                        unlock.type == TechUnlock.TechUnlockType.Work ? "work" :
                        unlock.type == TechUnlock.TechUnlockType.Perk ? "perk" : null;
                    if (type == null) continue;
                    var icon = Read(type, unlock.id, policy);
                    if (icon != null) return icon;
                }
                return null;
            default: return null;
        }
    }
}

[HarmonyPatch(typeof(TechTreeGUIUnlockItem), nameof(TechTreeGUIUnlockItem.Draw), typeof(TechUnlock.TechUnlockData), typeof(TechUnlock))]
internal static class RewardPreviewIconAspectPatch
{
    private sealed class Aspect(bool original) { internal bool Original = original; }
    private static readonly ConditionalWeakTable<TechTreeGUIUnlockItem, Aspect> Originals = new();
    private static void Prefix(TechTreeGUIUnlockItem __instance)
    {
        if (__instance.spr != null && Originals.TryGetValue(__instance, out var aspect)) __instance.spr.fixedAspect = aspect.Original;
    }
    private static void Postfix(TechTreeGUIUnlockItem __instance, TechUnlock.TechUnlockData unlock_data)
    {
        if (__instance.spr == null || !RewardPreviewIcons.IsPreview(unlock_data)) return;
        Originals.GetValue(__instance, row => new Aspect(row.spr.fixedAspect));
        __instance.spr.fixedAspect = true;
    }
}
