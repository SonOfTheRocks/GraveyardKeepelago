using System.Linq;

namespace GraveyardKeepelago.GameModifications;

internal static class PlayerCombatSafety
{
    internal static CombatSafetyState ReadState()
    {
        var gui = GUIElements.me;
        var character = MainGame.me?.player_char;
        var conversation = gui != null &&
            ((gui.speech_bubble != null && gui.speech_bubble.gameObject.activeInHierarchy) ||
             (gui.multi_answer != null && gui.multi_answer.gameObject.activeInHierarchy) ||
             (gui.corner_talk != null && gui.corner_talk.is_shown) ||
             SpeechBubbleGUI.all.Values.Any(bubble => bubble != null && bubble.gameObject.activeInHierarchy));
        var cinematic = (gui?.cinematic_text != null && gui.cinematic_text.is_shown) ||
            CameraTools.cinematics.IsPlaying || CameraTools.letterbox.Amount > 0;
        var locked = character != null && (!character.control_enabled ||
            !character.can_be_locally_controlled || character.player_controlled_by_script);
        return new CombatSafetyState(conversation, cinematic, locked,
            gui?.sleep_gui != null && gui.sleep_gui.is_shown,
            gui?.waiting_gui != null && gui.waiting_gui.is_shown);
    }

    internal static bool ShouldBlockHit(WorldGameObject target)
    {
        var game = MainGame.me;
        if (target == null || !ReferenceEquals(target, game?.player) ||
            Plugin.Instance?.GetUnlockOwnership(game?.save) == null) return false;
        return ReadState().ShouldBlockHit(true, true);
    }
}
