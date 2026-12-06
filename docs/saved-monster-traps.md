# Saved monster trap execution

The versioned item receiver accepts `Bats Trap` (`bats`) and `Green Slime Trap`
(`green_slimes`) into `SaveProgress.Data.PendingTraps` alongside the confirmed
receipt. `PendingTrapRunner` consumes this same ordered list; it has no second
in-memory queue. Connections require matching shared data, valid slot settings
and the configured native DLCs. Slots without a data version are rejected.

`Plugin.Update` runs pending traps on Unity's game thread, after received items.
Execution requires the currently bound save and matching connected seed/team/slot.
Disconnection, an active asynchronous grant, player death or nonpositive health,
loading, pause, main menu, GUI initialization, open modal windows, dialogue,
cinematics and scripted loss of player control delay activation. The runner starts
with a five-second delay, waits two seconds after an unsafe context and spaces
activations at least ten seconds apart. Binding a loaded save restarts these
timers; reconnecting cannot replenish a consumed queue entry.

Each trap creates four monsters of its exact type (`bat_test` or `slime_test`).
Preparation resolves the native definition and four distinct unblocked positions
one tile (96 world units) around the player. If preparation fails, the entry stays
pending and retries after ten seconds; repeated identical errors are suppressed.
Unsupported IDs fail explicitly, without a random fallback or silent deletion.

Before invoking native spawning, consumption is stored in the same progress
record as the receipts. If storage fails, the queue entry is restored and spawning
does not start. After spawning starts, an exception or null result is uncertain:
the trap stays consumed, already created monsters remain and the error is logged.
There is no retry or refund, including a failure in the first native call. The
next trap may run after its cooldown. This avoids duplicating a partial group.

`SaveProgress.Store` updates the native save's phrase record in memory. It does
not force a disk save or make native world effects a disk transaction. Reloading
an older disk snapshot restores its queue and world together through the game's
normal save lifecycle.

Monsters use `WorldMap.SpawnWGO` as standalone native world objects. The client
adds no temporary lifetime, dismissal, combat protection, respawn mechanism or
serialization filter. Native combat/death, drops, world transitions and saving
govern their behavior, including after a trap activates and the player later
enters a dialogue. This deliberately differs from the temporary-monster subsystem
in reference PR #2.

Native evidence: `WorldMap.SpawnWGO` creates and registers each object;
`SerializableGameMap.SaveSceneToMe` includes non-player objects below `world_root`
and `RestoreScene` restores them; `WorldGameObject` handles native death and drops.
No custom `MobSpawner` or shared balance definitions are inserted.

## Validation boundary

Unit tests exercise the shared grant/factory -> receipt -> pending queue path,
history replay, reload, availability callback and context changes, timing,
storage failure, preparation retry, exact monster mappings and uncertain/partial
spawn failures. Position tests cover distance, blocked directions, uniqueness
and insufficient room. These tests do not execute native Unity objects.

Native spawning, collision placement, menus/cinematics and native persistence,
death and drops are not exercised by these unit tests.
