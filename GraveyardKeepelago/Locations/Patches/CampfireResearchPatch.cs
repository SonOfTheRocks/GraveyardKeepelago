using GraveyardKeepelago.Technologies;
using HarmonyLib;

namespace GraveyardKeepelago.Locations.Patches;

[HarmonyPatch(typeof(BaseCharacterComponent), "ProcessInteraction")]
internal static class CampfireResearchPatch
{
    private const string CampfirePoint = "gd_refugee_camp_campfire_place";
    private const float InteractionDistance = 1.25f;
    private static WorldGameObject _promptTarget;
    private static string _promptText;

    internal static void UpdatePrompt()
    {
        var (checks, player) = GetInteraction();
        var target = checks == null ? null : FindCampfire();
        if (checks != null && target == null)
            target = player;
        var text = target == null ? null : GameKeyTip.Get(GameKey.Interaction,
            GJL.GetCurrentLocaleCode() == "de" ? "Über das Schicksal der Flüchtlinge nachdenken"
                : "Reflect on the fate of the refugees", translate: false);
        if (_promptTarget == target && _promptText == text)
            return;

        if (_promptTarget != null)
            _promptTarget.SetBubbleWidgetData((string)null, BubbleWidgetData.WidgetID.Interaction);
        _promptTarget = target;
        _promptText = text;
        if (target != null)
            target.SetBubbleWidgetData(text, BubbleWidgetData.WidgetID.Interaction);
    }

    private static bool Prefix(BaseCharacterComponent __instance, ref bool __result)
    {
        if (!LazyInput.GetKeyDown(GameKey.Interaction))
            return true;

        var (checks, player) = GetInteraction();
        if (checks == null || player.components.character != __instance)
            return true;

        var save = MainGame.me.save;
        checks.ReflectAtCampfire(id =>
        {
            var tech = GameBalance.me.GetData<TechDefinition>(id);
            return tech == null ? null : () => UnlockTechnologyCheckPatch.CompleteResearch(save, checks, id, tech);
        });
        UpdatePrompt();
        __result = true;
        return false;
    }

    private static (TechnologyGameChecks Checks, WorldGameObject Player) GetInteraction()
    {
        var game = MainGame.me;
        var player = game?.player;
        if (!MainGame.game_started || player == null || LoadingGUI.is_shown || !BaseGUI.all_guis_closed ||
            !player.components.character.control_enabled || game.build_mode_logics.IsBuilding() ||
            player.components.interaction.nearest_has_interaction || DropResGameObject.currently_higlighted_obj != null)
            return (null, null);

        var checks = Plugin.Instance?.GetTechnologyChecks(game.save);
        if (checks == null)
            return (null, null);

        var point = WorldMap.GetGDPointByGDTag(CampfirePoint, log_if_null: false, skip_disabled: false);
        if (point == null || !player.IsInRange(point.gameObject, InteractionDistance) || !checks.CanReflectAtCampfire())
            return (null, null);

        return (checks, player);
    }

    private static WorldGameObject FindCampfire()
    {
        var upgraded = WorldMap.GetWorldGameObjectByObjId("refugee_camp_campfire_2", ignore_not_found_error: true);
        return upgraded != null ? upgraded :
            WorldMap.GetWorldGameObjectByObjId("refugee_camp_campfire", ignore_not_found_error: true);
    }
}
