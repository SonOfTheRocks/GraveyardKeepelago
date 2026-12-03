# Runtime contract audit and game validation

Audit date: 2026-12-04. Client baseline: `887ff93` (merged #22).
APWorld baseline: development branch `57a923f7` (merged #9), not the upstream
`origin/main` at `1116dc90`. Shared baseline: v12 / `980c031`.
The corrections below require matching shared v13 data and newly generated seeds.

## Code and data findings

| Boundary | Evidence and result |
| --- | --- |
| Game and Data Package | Both use `Graveyard Keeper`. APWorld owns numeric IDs; the client resolves received IDs through the authenticated session's Data Package. Names and numeric IDs do not change in v13. |
| Shared payload | 487 item definitions and matching grants; 25 legacy technology-group definitions are intentionally excluded from generated pools. All grant types have a concrete client handler. |
| Slot settings | APWorld emits `goal`, `graveyard_goal_rating`, the three DLC toggles, `trap_percentage`, `trap_weights`, `client_version`, and `graveyard_keeper_data_version`. |
| Runtime settings | Client requires exact matching positive Int32 data version, nonempty APWorld version metadata, integer goal 0/1 and explicit boolean or integer 0/1 DLC settings. Graveyard requires an integer rating 0..2484. Missing versions do not select a legacy fallback. |
| Generation settings | Trap percentage and relative weights affect server-generated item distribution. Client execution depends on the received trap type; it does not need to reapply generation weights. |
| Identity and delivery | Save binding uses authenticated seed/team/slot. Persistent ordered receipts control progressive stages. Shorter/conflicting history and uncertain interrupted grants stop delivery rather than replaying native effects. |
| Reconnect | A new receiver buffers while unvalidated. Contract/native DLC checks run before its delivery, traps, goal reporting or check resynchronization become eligible. Exact session and slot identity are checked again. |
| DLC filtering | Server generates enabled content; client grant/control sets use those same three DLC toggles. Installed DLC availability is checked through the native API on the game thread. |
| Goals | Portal reads both completed one-time crafts, `craft_barrel` and `craft_emitter`. Graveyard reads native zone quality against the transmitted effective target. Target zero requires quality >=0. Completion waits for the correct ready bound session and retries failed sends. |
| Research and quest checks | 487 research locations plus 286 authored locations. All native catalog technology keys and recipe-book IDs resolve. All 299 flow triggers match the exported node at their one-based runtime index; configured answer indices are in range. |
| Native quest state | Bishop's tutorial completion parameter and Euric's repaired-room phrase are check sources, not item grants to suppress. The current service records these checks and preserves those native state changes. |
| World rewards | Six shared world-item targets resolve. Ground/chest hooks persist checks before consuming sources; received copies carry a native saved marker and are protected from being converted back into checks. |
| Buffs and traps | Permanent buffs use saved per-instance duration; native ticks remain enabled. Only positive Berserk is an AP reward. Both trap definitions resolve to native monsters, four per trap; persistence, lifetime and drops remain native. |

The exact-ID audit found eight unresolved extra craft references in v12:

- Correct `destroy_grave_bot_wd_1` to native `destroy_wd_fence` (needs `grave_bot_wd_1`).
- Correct `destroy_top_sculpt_stn_1/2` to `destroy_grave_top_sculpt_stn_1/2` (needs the corresponding sculpture).
- Remove nonexistent `destroy_top_sculpt_stn_4/5`; their real sculpture crafting recipes and stage positions remain.
- Remove nonexistent `b_grat_points_incr_2`, `b_souls_2`, `b_sin_shard_2`; each prayer's real craft remains.

The three recovery recipes require unlocking in native `CraftDefinition`; the
wrong IDs both missed native filtering and failed to grant the intended unlock.
All three client regressions failed on v12 and pass with v13. The five removed
extras have no native craft entry. No stage count, classification or item count changes.

After correction, `audit_native_targets.py` reports no missing targets across
1,537 reference checks, including 508 craft references and 299 flow-node checks.
Craft catalogs include native object crafts and technology-declared unlock tokens;
work catalogs include native technology work tokens, not just `works_data`.
For example `stone_plate_3b` is a native technology-declared token and is retained.
This verifies exact native references, not execution of every native side effect.

Reproduce from the shared checkout with Python after APWorld `ModuleUpdate.py`:

```powershell
python audit_native_targets.py --game-balance <GameBalance.json> --flow-graphs <FlowGraphExports>
python -m unittest discover -s tests -t .
```

## Controlled game test prerequisites

Versioned login remains blocked. This audit does not enable a gameplay build.
After the shared and consumer changes are merged, a separate controlled-test
change must provide an explicit local test connection and deliberate test access.
The current entry point still hardcodes a server/slot, and `IsInGame` is not reset
on leaving play; connection UI/lifecycle work is separate from this data correction.
Legacy unversioned reward code is unreachable through current login validation
and is not evidence that the versioned path has been tested in Unity.

Use disposable new saves and v13 seeds. Record build/data commit, seed, slot,
team, enabled/installed DLC, scenario and outcome. Keep backups before testing
interrupted effects. Do not copy the candidate DLL into a game installation as
part of this audit. Packaging/type-discovery checks do not start Unity.

## Game test checklist

All rows below are pending; unit tests do not count as game-test completion.

| Scenario | Expected observation |
| --- | --- |
| Initial login, no save, loading/cutscene/menu | No items, traps or goal report before the correct world/session is ready. |
| New save -> save -> reload -> reconnect | Checks and receipts replay without duplicated rewards; already reached goal is reported after binding. |
| Change seed, team, slot or save | Mismatched progress is rejected; old receiver/goal state cannot apply to the new save. |
| Item packets during reconnect | Packets buffer until native DLC validation; rejected settings or missing installed DLC permit no new delivery. Repeat without a loaded save and while switching saves. |
| All eight DLC settings combinations | Only enabled content appears in seed/checks/grants. Enabled-but-uninstalled DLC rejects before delivery. |
| Recipe, work, perk and progressive receipt | Correct effect/stage; native research cannot grant the controlled effect early; repeated history does not advance another stage. |
| Cheese Patty | AP name stays Latin; native recipe unlocks on receipt, survives reload and remains vanilla when Game of Crone is excluded. |
| Wooden fence and stone sculpture stages 7/8 | Correct manufacture and material-recovery recipes unlock at their corresponding AP receipt stage. Stages 11/12 still manufacture their native sculptures. |
| Three soul prayers | Real recipes work with Better Save Soul; no nonexistent secondary recipes are required. |
| Physical rewards, full inventory and bags | One reward per receipt; native drop fallback works; persistent received-item marker survives reload and bag transfers. |
| Six world rewards | Test ground pickup, individual chest transfer and take-all, with full/free inventory. The source becomes a check; an AP-received copy is retained as an item. |
| NPC relation, research points and crate-factory flow | Correct NPC/amount/color; flow finishes and confirms only once. Save/exit during a pending effect exposes uncertainty rather than silently repeating it. |
| Research purchase, recipe book, quest technology | Correct number of checks, no early controlled unlock, required world/quest effects preserved. Repeat after reconnect/reload and graph restart. |
| Quest choice and direct reward | Item/relation reward is replaced once, required payment and quest state remain. Test representative combined rewards, Bishop tutorial exit and Euric repaired-room phrase. |
| Permanent Restoring and Berserk | Healing ticks with saved permanence; Berserk grants damage without permanent poison. An ordinary Berserk potion keeps its native temporary poison. |
| Both monster traps | Four native monsters at a safe gameplay moment; none during menus/dialogs/cutscenes. Check drops and save persistence. An uncertain partial spawn does not repeat the consumed trap. |
| Portal | Finishing both required crafts reports during the ending sequence; starting a craft alone does not. Reload/reconnect can report an already completed goal. |
| Graveyard zero, positive target and capped target | Negative starting quality does not complete zero; completion occurs at the transmitted effective threshold. Repeated frames do not repeat a successful report. |
| Goal send failure/disconnect | Retry after failure, one report per accepted binding; a new binding resets the reporter without affecting the old save. |

Static audit conclusion: after the v13 correction, no additional blocking target
mismatch was found in the inspected contract. Unity lifecycle, Harmony execution,
native side effects and the connection entry point remain unverified until the
controlled tests above are run. This is not a release approval.
