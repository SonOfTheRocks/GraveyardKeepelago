namespace GraveyardKeepelago.GameModifications;

internal readonly struct CombatSafetyState
{
    internal CombatSafetyState(bool conversation, bool cinematic, bool controlsLocked,
        bool sleeping, bool meditating)
    {
        Conversation = conversation;
        Cinematic = cinematic;
        ControlsLocked = controlsLocked;
        Resting = sleeping || meditating;
    }

    private bool Conversation { get; }
    private bool Cinematic { get; }
    private bool ControlsLocked { get; }
    private bool Resting { get; }
    internal bool PreventHits => Conversation || Cinematic || ControlsLocked || Resting;
    // Rest disables player control as well, but its accelerated world clock must count.
    internal bool PauseMonsterLifetime => Conversation || Cinematic || (ControlsLocked && !Resting);
    internal bool ShouldBlockHit(bool apActive, bool targetIsPlayer) => apActive && targetIsPlayer && PreventHits;
}
