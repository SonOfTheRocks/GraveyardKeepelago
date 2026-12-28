# Building and testing

Use the .NET SDK specified in `global.json` and a local Graveyard Keeper installation.
Run the commands from the repository root in PowerShell.

```powershell
$game = (Resolve-Path 'C:\Games\Graveyard Keeper').Path
dotnet build GraveyardKeepelago.sln "-p:GamePath=$game"
dotnet test GraveyardKeepelago.sln "-p:GamePath=$game"
```

An explicit `GamePath` takes precedence. To set a local default for Rider,
command-line builds and packaging, create the Git-ignored `GamePath.props.user`
in the repository root. For a debug copy next to the repository, use:

```xml
<Project>
    <PropertyGroup>
        <GamePath>$(MSBuildThisFileDirectory)..\Graveyard Keeper Debug</GamePath>
    </PropertyGroup>
</Project>
```

Without an override, the build checks the default Steam library under
`Program Files (x86)\Steam\steamapps\common` and then the usual GOG Galaxy
library under `Program Files (x86)\GOG Galaxy\Games`. Use an override for a
custom library or a standalone GOG installation. The game directory must
contain both managed game assemblies used by the project.

Build and test write to the projects' output directories. Set `PluginsPath`
explicitly to copy the loose development files to a separate directory.

## Runtime diagnostics

Diagnostics use the existing credential-redacting `ConnectionLogger` at Info
level and its BepInEx sink. A collected log must include Info messages and cover
startup, connection/save binding and the reported failure. The mod does not enable
disk logging or change the user's BepInEx log configuration. Journal JSON is not
required for diagnosis. No journal backup is maintained.

The console filter applies to BepInEx's console listener. It hides Debug messages,
routine Unity Info and Message output, and the known Unity messages listed in
`ConsoleNoiseWhitelist`. AP diagnostics and server messages use the mod's log
source. The BepInEx disk listener receives events according to its configured
levels, including messages hidden from the console. Include Debug in the disk
levels when collecting resource, inventory, combat or dump diagnostics.

`AP diagnostic` records carry a stable event name and single-line JSON payload.
Runtime context includes the actual on-disk DLL SHA-256, module ID, client version,
Unity-reported application version, shared-data version and a digest over the
ordered embedded data files. The fingerprint distinguishes builds even when their
display version is unchanged; it does not claim to identify a Git commit. Session
binding records include seed/team/numeric slot, APWorld metadata version, runtime
goal/DLC options and active-location count. Credentials remain redacted, including
their JSON-escaped forms. Do not dump connection settings or raw slot dictionaries.

Item packets record network indices/IDs and contiguous history count. Delivery
records distinguish waiting, native result and successfully stored receipt, with
item identity, sender slot and occurrence number; the grant plan records native
IDs and progressive definitions. Occurrence is not necessarily a progressive
stage: the grant type/definition determines that. Native trigger records include
the exact source ID/flow node/answer and matched locations, including empty
matches. They are deduplicated per source for the lifetime of that save binding.
Check storage and send attempts/completion are distinct events; send completion
means the SDK task completed, not an independently observed server acknowledgement.
Goals log completion and send completion. Reconnection, validation and save binding
changes are logged without per-frame repetition.

Diagnostic serialization/sink errors cannot interrupt gameplay. Repeated item
states and grant plans are deduplicated; native event records do not instrument
every game action or every APWorld reachability rule. A client log can identify
the build, slot and observed client behavior, but cannot recreate generation from
APWorld metadata alone. Seed-generation inputs/outputs may still be needed to
reproduce an APWorld logic issue. Tests exercise fingerprints, redaction,
deduplication and the item/check/goal diagnostic boundaries; real game/native
logging configuration is not exercised by these tests.

## Journal history reader

Each item receiver owns a separate MessageLog subscription and bounded inbox.
Callbacks capture literal text without Unity or file operations. Only the game
thread drains the current validated receiver into the currently bound save's
seed/team/slot history. Replaced receivers dispose their subscriptions and clear
pending messages. Existing history remains readable offline for the same bound
save; leaving the save clears the displayed identity.

The archive uses a hashed identity filename under
`BepInEx/config/GraveyardKeepelago/Journal`. It retains 2,000 messages of at most
4,096 UTF-16 code units each, matching PR #2's incoming-message limit. Credentials
pass through the existing connection logger's
redaction before truncation and persistence. Real sender-location item transfers
are deduplicated; chat, hints and negative-location/cheat messages can repeat.
Atomic replacement protects completed files. Corrupt, unsupported or mismatched
archives are kept unchanged; storage errors leave an in-memory history and emit
a generic warning. The journal is presentation history, not an item/check ledger.
The pending inbox also retains at most 2,000 messages. The archive read limit is
128 MiB, accommodating duplicated text/typed parts and JSON
escaping at full capacity. Existing version-1 archives load without migration;
the 256-part bound, 500-character composer limit and lack of journal backups remain.

The journal mounts a native GameTabItemGUI after Map for the bound AP save.
GameGUI's tab dictionaries and physical table share that order, including shoulder
navigation. Disposal removes the tab/view and returns selection to Map, with a
teardown path that avoids character callbacks after the scene has stopped.
Initialization failures preserve native tabs and log one generic warning per menu.

The view uses the Map viewport, native character background, existing bitmap fonts, button/selection assets,
UIInput, UIPanel clipping and UIScrollBar. Time and literal message text occupy
separate columns. Local-date headings (dd.MM.yyyy) precede each consecutive group
of filtered messages, with HH:mm beside each message. Grouping preserves arrival
order, including backwards date changes, and emits no headers for empty filters.
The archive's oldest-to-newest order places Latest at the bottom.
Measured whole-message heights are cached only for retained entries at the current
width. Only visible rows need labels; the pool grows to the largest visible set.
Resolution/UI-scale changes recalculate bounds and measurements; smaller viewports
scale the view as a unit to keep the controls separate. Controls, history
and the scrollbar occupy separate areas. No new artwork is created.

Wheel, history drag, scrollbar handle/track, Up/Down and Page Up/Down share the
same bounded pixel offset. Latest/End follows incoming messages. Reading earlier
messages anchors the exact entry object and relative vertical position inside it,
including identical text/timestamps, retention at constant count and text reflow.
Headers participate in scroll height and anchoring; a header cannot be confused
with the message beneath it. The view and timestamps use the local timezone.
If retention removes the anchor, the view selects the oldest available message and
shows a notice. The scrollbar hides when history fits; its minimum handle remains
usable for long histories. Gamepad Up/Down scrolls continuously, Left/Right cycles
enabled actions, Select activates one, Option1 edits and Option2 selects Latest.

## Journal filters

Message capture records a category from the SDK message type: ChatLogMessage and
ServerChatLogMessage are Chat, ItemSendLogMessage transfers/cheats are Items, and
other messages, including hints and command replies, are System. Text is never
parsed to guess a category. The category is persisted and validated with the
archive. Records without it remain Uncategorized and appear only under All;
unsupported category values preserve the archive through the existing load-error
path. No slot or shared-data version changes are involved.

Filter cycles All, Chat, Items and System and returns to Latest without changing
the draft, completion source or archive. Empty categories show a dedicated message.
Accepted history batches and identity changes advance an in-memory revision;
duplicate-only batches do not. Refresh retains the filter, form and composer.
Reopening starts with All; closing releases the view. Offline reading retains the
same bound-save behavior. The archive retains at most 2,000 messages using format version 1.

The native Other items button applies to All and Items. `JournalPreferences` uses
PR #2's BepInEx setting `Journal.IncludeOtherPlayersItems` (default false). The
button saves changes through the normal config entry, and each journal opening
reads that setting. It is a client-wide preference across saves and restarts;
filter category and scroll position retain their existing opening behavior.
Tests reload the actual configuration file and verify both enabled and disabled
states through new view instances.
It hides only item entries whose optional RelatedToMe metadata is explicitly false.
The inbox captures the SDK's IsRelatedToActivePlayer value for item transfers;
hints retain their System category without transfer ownership. Incoming/outgoing
items and older entries with missing/null ownership stay visible. The optional
field roundtrips in the archive; unreadable values use the existing preservation
path. No names or message text are parsed to infer ownership. Changing the toggle
returns to Latest while retaining input/completion; category changes retain the
toggle. Hidden entries remain in the archive and do not produce day headers.
Tests cover literal text, exclusive/live filtering, scrolling, retention, reflow,
layout separation, revision changes, native tab ordering, local-day boundaries,
daylight-saving clock changes and header/message anchoring. Actual layout,
clipping, input focus, scrollbar drag and controller transitions are not exercised
by the automated tests.

## Journal colors

Capture snapshots up to 256 SDK message parts with Text/Player/Item roles and item
flags. Player names use FFE0A0; items use the dark-background AP palette with
Advancement, NeverExclude, Trap, then filler precedence. Custom network color
commands are ignored. Parts are optional additive archive metadata, validated for
role/flag values, count/length bounds and exact concatenation to the stored Text.
Older entries without parts remain plain; invalid archived parts preserve the
file through the existing load-error path. The archive version stays unchanged.

Credential redaction runs across the entire message before truncation. If it
changes text, parts are discarded so unredacted fragments cannot reach storage.
CR normalization and surrogate-safe truncation keep stored text and parts aligned;
surrogate pairs spanning part boundaries fall back to plain text. Formatting
replaces network square brackets with fullwidth brackets before adding only
constant, balanced NGUI color scopes. Plain/older entries are escaped too. Only
message-body and measurement labels enable encoding; headings, timestamps, input
and status remain literal. Measurement uses the same formatted body as rendering.
Tests cover SDK roles/spacing/flags, palette precedence, markup injection, split
credentials, truncation, Unicode and archive roundtrips/rejection. Native color
contrast and bitmap glyph appearance are not exercised by these tests.

## Journal message input

The reader reuses NativeTextInput and cloned native action buttons for explicit
Send, filtering and Latest. The journal's onSubmit handler follows the reference:
Enter accepts an open completion candidate, otherwise sends through the current
composer. Controller Select while editing uses the same path. Other native forms
keep their default submit behavior. Editing suppresses
player-menu shortcuts, including the Escape/Tab transition frame. Back dismisses
an open suggestion list, then releases input focus before closing the menu.
Reopening binds new button/recall callbacks to the exact composer; old callbacks
cannot operate its replacement. Tab retains native focus navigation outside the list.

Each composer captures the exact receiver, session, item manager, save object and
journal identity. Readiness is checked on refresh and immediately before calling
the captured session's `Say`. Old UI callbacks cannot operate a replacement
composer. Changed or invalid bindings permanently invalidate the composer and
discard its draft; reopening creates a new one. Drafts remain in memory while
scrolling and filtering, are cleared on close/success, and are never saved or logged.

The local input limit is 500 characters. Empty, whitespace-only, multiline,
control-character and oversized messages are rejected without sending. Valid
text, including accents and explicit AP commands, is submitted unchanged. No
local echo is manufactured; server responses arrive through the journal inbox.
A send exception is treated as uncertain delivery without exposing exception
text or retrying. Check history, then reopen before a deliberate retry. Tests use
strict session mocks and cover scope changes, late validation failure, reentrancy,
payload validation, failures and the input focus decision.

## Journal input history

With completion closed, the focused journal input intercepts unmodified Up/Down
in native UIInput.ProcessEvent before native caret movement. Other inputs, modified arrows, other keys and key-up
events retain native behavior. The existing dialog/game shortcut guards still apply.
Recall uses the current composer's binding guard and never sends. Only successful
Say returns enter the bounded 100-line input history, with exact whitespace preserved
and consecutive duplicates suppressed. Failed, uncertain or rejected submissions and
unsent drafts are excluded. Down restores the pre-recall draft; editing a recalled
line creates a new draft for subsequent navigation.

The receiver owns this memory-only history. Reopening resets navigation and drafts
but retains submitted lines for the same save object. Binding a different save,
clearing save checks or disposing the receiver clears it. Tests cover recall, exact
payloads, edits, capacity, failures, scope changes and keyboard routing decisions.
Physical keyboard/focus behavior still requires native runtime verification.

## Journal completion

The composer snapshots enabled shared item names and the validated session's
active location names. Commands follow this checkout's MultiServer
ClientMessageProcessor: item arguments for `!hint`/`!getitem`, location arguments
for `!hint_location`/`!missing`/`!checked`. Other parameters remain free text.
Prefix matches precede substring, ordered word-gap and single-typo matches.
Suggestions preserve exact canonical spelling and Latin accents; control-bearing
and oversized names cannot become drafts.

Command descriptions reuse PR #2's parameter help, checked against the current
`MultiServer.ClientMessageProcessor`: square brackets denote optional arguments,
angle brackets required ones. In particular, hint and hint_location accept no-name
invocations, while getitem requires an item name. Parameter help is literal label
text only; completion still inserts the canonical command and a trailing space.

The native popup, popup layout, key interception and selection model are adapted
from the implementation in PR #2. It shows up to six literal-text candidates and
the selected description above the input. Mouse hover/wheel and Up/Down select;
click, Tab/Enter or controller Select inserts. Selection stops at either end and
scrolls longer lists. Escape/Back dismisses until the draft/caret changes. Input
recall stays available with the list closed and does not immediately reopen it.
An accepted command can immediately offer its arguments; accepting a complete
argument dismisses the list. Accepting a suggestion does not send it. Enter with
the list closed sends through the same validated composer as the Send button.
Only a collapsed caret at the text end allows a replacement. Because NGUI's public
selection getters return the text end after focus loss, NativeTextInput reads its
preserved native selection fields when a popup row takes focus. Choosing
a suggestion moves the caret to the new end.

Cached results belong to a specific completion source and draft/caret snapshot.
Callbacks revalidate the composer, draft, source and displayed candidate before
applying. Scope loss clears suggestions and the draft; an invalidated composer
cannot retain text from a late UI update. No suggestion issues a network request,
publishes a hint or sends text. Tests cover matching, all DLC settings, namespace
isolation, selections, stale sources/drafts/offered objects, popup bounds, keyboard
routing, completion-only acceptance and explicit submission. The popup is rebuilt for viewport changes, with
callbacks bound to the exact composer and popup instance. OnKey interception
prevents NGUI's duplicate Tab delivery from also moving focus; ProcessEvent runs
before input-history handling. A submit-frame guard prevents duplicate delivery
through native onSubmit, key interception and controller handling; Return and
KeypadEnter share that guard. Modified completion shortcuts keep native behavior.
Native caret, focus, popup appearance and Harmony wiring remain untested.

## NPC relation preview position

NpcResearchIconPlacement and TechnologyNpcIconPatch reuse the implementation from
PR #2. Character artwork moves down by Round(iconHeight / 5) / 2 in native widget
coordinates. The patch snapshots the icon's original local position and direct
children's local positions. Moving the icon restores children's world positions
so their frames/widgets stay in place. Each redraw restores the snapshot first;
feed changes, save cleanup and plugin teardown restore and release it.

The current data-based Draw overload uses RewardPreviewIcons metadata from the
exact active TechnologyRewardPreviews feed. Only enabled local relation grants
with a resolved native char_ sprite beneath TechTreeGUIItem qualify. AP fallback
icons, unknown/foreign/disabled rewards, vanilla rows and book/quest reward dialogs
retain their native positions. NPC and permanent-buff markers are separate; both
patches restore their snapshots before a reused row is drawn. No placement
requests, checks, gameplay changes or asset generation are added.

Tests carry over the reference position/invalid-size/nonaccumulation cases and
cover current grant eligibility, exact native IDs, separate buff/NPC metadata,
fallbacks and replacement feeds. Actual Unity child/frame positioning, widget
reuse/cleanup and native appearance are not exercised by these unit tests.

## Permanent buff preview size

BuffResearchIconGeometry and TechnologyBuffIconPatch reuse the implementation from
PR #2. The geometry scales native sprite dimensions by pixelSize, caps them to
the existing icon box without enlargement, and preserves the center for the
widget's pivot. The native CraftItemPerkGUI.DrawBuff path uses MakePixelPerfect;
the preview applies the reference's bounded sizing without changing assets.

The patch targets the current data-based TechTreeGUIUnlockItem.Draw overload.
RewardPreviewIcons records whether an enabled local permanent_buff grant actually
resolved a native icon and which TechnologyRewardPreviews feed created the data.
Only data from the exact current feed and rows beneath TechTreeGUIItem are fitted.
Foreign/unknown/disabled rewards, AP fallback icons, vanilla rows and book/quest
reward dialogs keep their existing sizing. No placement requests or checks are
added. The existing aspect-ratio patch remains in use.

Each reused row restores its captured width, height and position before drawing.
Feed changes and clearing save checks restore affected tree rows and release
their sizing snapshots; plugin teardown follows the same cleanup before unpatching.
Tests cover reference geometry, pivots, invalid dimensions, grant eligibility,
disabled definitions, fallback metadata and replacement feeds. Actual native
rendering and widget reuse/cleanup are not exercised by these unit tests.

## Connection-loss HUD notice

`ConnectionLossMonitor` reuses PR #2's connected-to-disconnected edge detection.
`ConnectionLossNotifications` owns a separate HUD queue, scoped to the current
manually entered, bound AP save. It emits one notice per outage after a connected
observation. Reconnection clears pending and visible notices; changing or leaving
the bound save resets the monitor and queue. Connection notices take priority over
item receipts and can render offline through the existing HUD and visibility
guards. No reconnect is initiated by the notice. Item delivery, receipt cleanup
and HUD error recovery retain their existing behavior.

Tests cover duplicate frames, repeated outages, reconnection, pending/visible
cleanup, save changes and hidden-message timing. Native HUD display and actual
network interruption are not exercised in-game.

## Reward category badges

Tree, recipe-book and quest reward rows use the native `quality_icon` field.
`RewardPreviewPresentation.CategorySpriteName` reuses PR #2's priority and native
IDs: advancement (`item_star_3`), useful (`item_star_2`), trap (`i_skull`), then
known filler (`item_star_1`). Unknown flags and unavailable assets leave it empty.
This uses the existing placement flags, including foreign-game rewards, without
additional scouts, hints or checks.

`TrapQualityBadgePatch` reuses PR #2's rendered-bounds fit to the native star,
restricted to preview data belonging to the current validated feed. It restores
the original widget geometry before redraw and on feed/save cleanup across tree
and dialog rows. Temporary sprite substitution is restored even if native lookup
or sizing fails. No textures are generated. Tests cover category priority, missing
assets, feed identity and packed-sprite geometry; native rendering and row reuse
are not exercised in-game.

## Technology tree reward previews

Item names reuse PR #2's light-background AP coloring through ApItemPresentation.
RewardPlacement carries optional item flags read from the same existing no-hint
scout result. Advancement takes precedence over useful, trap and filler; unknown
flags remain plain instead of implying filler. Network names are escaped before
constant balanced color scopes are added, preserving Latin accents and raw item
identity. The shared name formatter also serves book/quest reward rows. Recipient,
game and location text, icons and native dialog actions are unchanged. Tests cover
all flag combinations, unknown/known filler, markup and flags crossing the strict
no-hint/no-check adapter. Native color contrast/rendering is not exercised in-game.

The tree uses the shared technology catalog and only the validated slot's active
locations from enabled DLCs. Each technology has three research checks. Quest
technologies with a catalogued quest reward show it alongside those checks.
Native hidden-technology visibility is preserved.
Native reward icons and native mouse/gamepad tooltips show item, recipient, game
and location, with a placeholder until placement data is available.

Only `TechTreeGUIItem.Draw` scopes replacement of `GetVisibleUnlocksList`. Preview
objects never enter technology definitions or saves. Purchases and unlock/check
hooks are unchanged. The network adapter explicitly calls
`ScoutLocationsAsync(HintCreationPolicy.None, ids)` and has no check-writing path.
Requests are batched and cached per validated session and save binding. Missing,
faulted or incomplete responses retry after five seconds; requests time out after
twenty seconds. Timed-out or replaced-session tasks cannot publish into a newer
feed. Session changes refresh the visible tree and clear its cached tooltip text.

Tests cover all eight DLC settings, active filtering, scoped list selection,
timeouts/retries, stale results and a strict no-hint/no-check network mock. Native
Harmony installation and mouse/gamepad rendering are not executed in these tests.

## Book and quest technology reward dialogs

Forced technology-unlock dialogs show AP placements when the shared catalog maps
the technology to a quest reward or to the exact recipe book currently being used.
The same validated feed, DLC/active-location filtering and no-hint scouting as the
tree are reused. Only visible reward rows and their captions change; native OK,
on-hide and show-tree callbacks, book consumption and check timing are preserved.
Purchase confirmation dialogs, reveal-only windows, pseudotechnologies, ordinary item
lists and dialogs triggered by received AP grants retain their native display.

Opening a reward dialog renders cached placements or placeholders. Visible tracked
dialogs keep the feed updating even with the tree closed. Result arrival, loss of
connection or a changed binding refreshes their rows, using the native table and
deferred resize. A stale dialog shows `Preview unavailable` rather than another
session's placements. Closing, opening a different dialog/item list, or leaving a
save clears the tracking state. Presentation failures stop dialog previews without
changing native dialog actions.

Tests cover dialog selection, all eight DLC combinations, excluded locations,
delayed results, close/reopen, stale bindings and the existing book/quest check
timing. Native rendering, resize and Harmony installation are not exercised.

## Native reward preview icons

The tree and book/quest reward rows share a presentation-only icon resolver.
Exact AP item names and game names select grants from enabled shared data. Recipes,
blueprints, work, perks, items, buffs, NPC relations and technology unlocks resolve
through native definitions and sprite collections. Research-point gem sprites and
monster animation-frame icons reuse the mappings from PR #2. The resolver never
constructs items, grants rewards, runs scripts or changes technology definitions.
Technology fallback icons read preserved native unlocks, never randomized previews.

Progressive rewards use their first stage as a fixed representative, independent
of received counts, except Progressive Anvil uses the more recognizable native
iron-anvil blueprint icon. Hidden unlock metadata is preserved. Organ-workbench recipes
may use the paired normal recipe's icon, derived from shared item keys, when their
own icon is unavailable. Native IDs retain exact spelling; no legacy-ID aliases
are introduced. Casual Prayer uses the native empty-symbol prayer-book sprite.
Foreign-game, unknown, disabled-DLC and unresolved rewards keep the approved AP
icon. Preview rows preserve sprite aspect ratio through NGUI and restore the row's
original setting when reused for ordinary content. No artwork or category badges
are generated.

Tests cover source selection, unchanged grants, exact names/IDs, first-stage
selection, all eight DLC combinations, recipe pairs and failure fallback. Actual
sprite availability, NGUI aspect rendering and Harmony wiring require the native
runtime and are not exercised by these tests.

## Embedded AP icon

The client embeds the human-authored 32×32 Archipelago icon with
[permission from MJB20077](evidence/archipelago-icon-permission.md).
`APSpriteLoader` centers its unchanged pixels on a transparent 48×48 runtime
canvas for native UI sizing. Point filtering, clamped edges, no mipmaps and a
full-rectangle sprite preserve the pixel-art layout. The menu button retains its
native connection-state tint.

Resource streams are disposed after reading. Failed loads are not cached;
destroyed Unity sprites or textures are reloaded. Temporary source textures and
failed canvas allocations are released; successful textures belong to the cached
sprite for reuse. Unit tests cover resource bytes, cache/retry behavior and stream
cleanup. Native Unity texture creation and rendering require the game runtime
and are not exercised by these tests.

## Received-item HUD

Confirmed item receipts appear in a separate native UI panel so dialogue and
cinematic HUD transitions leave the list visible. The grant still waits for
the game to be ready to apply it. Receipts stay queued in order for the bound
save, and a temporary UI failure triggers another display attempt.

Existing HUD messages follow their own receipt identity across pooled labels as
the stack changes. Position tracking and the exponential factor
1 - exp(-12 * max(0, elapsed)) come from PR #2's ItemNotificationHud.Draw, extracted
into ItemNotificationMotion for Unity-free testing. New receipts start at their
target position; existing receipts interpolate from their last displayed position.
Identity snapshots are updated only after all positions have been computed.
An empty feed releases the snapshots; replacement receipts cannot inherit another
receipt's position. Native labels are measured before positioning, so changed text
wrapping adjusts targets without changing notification lifetime or queue pacing.
Movement uses the current unscaled frame delta only while the HUD is drawn;
hidden frames do not accumulate. Tests cover equal-text identities, row movement,
removal, reflow, empty/replacement feeds and frame-rate-independent interpolation.
Actual Unity animation and perceived readability are not exercised in-game.

The notification HUD uses the color/name formatting and source-text cases from
PR #2. The heading is You found for the local sender, The server sent you for
nonpositive sender IDs, or the sending player's alias. A missing/failed alias
lookup uses Another player sent you. The alias lookup captures the receiving
manager's original session, and presentation failures do not interrupt delivery.

After the existing successful receipt-store boundary, the manager snapshots the
source heading and the original indexed NetworkItem flags into an immutable HUD
notification. Pending/retried/failed storage does not publish it; confirmed replay
does not recreate it. No receipt identity or save schema changes are involved.
The queue retains its existing ownership, limits, pacing and visibility guards.

ApItemPresentation reuses the reference AP palette/precedence and balanced color
scopes. Journal colors delegate to the same palette. Both heading and item text
are escaped before local markup is added; the HUD enables encoding only for that
formatted output and keeps the native label gradient disabled. Native fonts and
assets are reused. Tests cover palette flags, all heading cases, markup, metadata
snapshots, lookup failure and final-store failure alongside existing queue/replay
tests. Actual native contrast, wrapping and live sender lookup are not exercised
in-game by the unit tests.


Each versioned item receiver owns its notification queue. A notification is queued only
after the receipt and any pending trap have been stored successfully. Replayed
receipts, pending grants, retries and failed writes do not enqueue messages.
The HUD uses cloned native NGUI bitmap labels with escaped network text, local AP color scopes and no input.
It shows at most four messages; up to 128 pending messages are retained, with
older pending messages discarded if a larger batch arrives. The persistent item
receipt history is unaffected by this presentation limit.

Visibility requires the current validated connection and bound save. Invalid
binding or connection loss clears the feed; menus, dialogue, cinematics and other
gameplay interruptions hide it and pause its timers. Save teardown clears the
queue and disposes the HUD. A HUD error disables presentation for that save
without interrupting item delivery. Tests cover confirmation ordering, replay,
reload, failures, queue bounds and timing; they do not execute native rendering.

## Save startup validation

`SaveStartupGuard` and `SaveSlotEligibility` provide startup validation without
Unity or network calls. Native load/new-game callbacks and the save-slot menu use
the guard. Only a current validated connection can authorize AP startup.

Without a connection, vanilla records are accepted and every AP progress namespace
is rejected, including corrupt or future versions. A connected guard validates the
existing progress record against authenticated seed/team/slot without rewriting it.
Only the new-game path creates a record, before invoking the first-save callback;
any existing AP binding is rejected. The current progress format is unchanged.

Loading validates the deserialized record before the native continuation assigns
the active save and restores its world. New-game completion rechecks the selected
connection and stores the binding before the first native save. The creation
postfix captures the new save object; binding waits for native initialization.
Pending/unvalidated connections cannot authorize startup. Rejection clears AP
runtime state, restores the previous selected slot on load, and returns to the
title screen through the native error dialog; it never invokes the rejected
loading/first-save continuation.

Save-slot rows are dimmed and cannot be selected when their AP binding, connection
or stored data is unsuitable. A native tooltip explains why with mouse or gamepad
focus; native deletion remains available. The new-game row never reads a file.
Binary inspection projects only the phrase list from SmartSerializer v1; unknown
versions/types fall back to native deserialization, and JSON uses GameSave.FromJSON.
Inspection never invokes PlatformSpecific.LoadGame or writes the save. The actual
load callback still validates again, including after a connection change.

## Slot data contract

The title-screen connection form owns manual login. Its settings use the existing
BepInEx configuration section `Archipelago` (`ServerHost`, `ServerPort`, `SlotName`,
`Password`); host and slot have empty defaults. Passwords are stored locally as
plain text. A connection logger redacts configured host, slot and password from
all log levels, retaining redactions for late callbacks from earlier connections.
DeathLink remains off and is not offered in this form.

An explicit successful menu login is required before save activation. The active
save is tracked by reference: repeated load callbacks do not initialize it twice.
Selecting another save, stopping play and destroying the plugin revoke the active
save state and clear its item grants, pending traps, checks and goal manager.
Game logic patches are installed once rather than duplicated on reload. Automatic
and pause-menu reconnect use the current receiver's validation path; no menu action
skips the contract, authenticated identity or game-thread DLC checks. Returning to
the title screen permits changing connections; a socket loss within an AP save
keeps its connection settings locked.

Initial connection, reconnect and save binding share the same rejection path.
All slots require these fields; there is no fallback for unreleased older seeds:

| Field | Accepted value |
| --- | --- |
| `graveyard_keeper_data_version` | Integer 1–2147483647, exactly matching the DLL's embedded manifest |
| `client_version` | Nonempty string identifying the APWorld package version; diagnostic metadata, not a second compatibility version |
| `stranger_sins`, `game_of_crone`, `better_save_soul` | Each required; boolean or integer 0/1 |
| `goal` | Integer 0 (Portal) or 1 (Graveyard) |
| `graveyard_goal_rating` | Required for Graveyard: integer 0–2488; ignored for Portal |

JSON integer representations (`int` and `long`) are checked before narrowing.
Strings, floating-point values, nulls and overflows do not coerce to integers or
toggles. Missing/invalid DLC fields never default to enabled. Parsed fields and
the DLC selection are snapshots, so later dictionary/list mutations cannot
change validated settings. Goal and DLC settings must remain unchanged on a
reconnect to a bound save; diagnostic APWorld version text and an unused Portal
rating do not change runtime settings. Save identity still comes from the
authenticated seed/team/slot, not from slot-data defaults.

Slots with the embedded manifest's data version can connect when the full slot
contract and native DLC checks pass. Initial login and reconnect use the same
contract rejection path. Missing or mismatched versions cannot select the retained
old implementation path; there is no compatibility override.
Trap weights/percentage are generation settings, not additional client runtime
requirements. DeathLink is not emitted by this APWorld and remains off.

Enabled DLCs must also be installed. The initial check uses the native DLC
availability API. Reconnect repeats it on the next game-thread update before
check synchronization or item/trap processing, including when no save is bound.
The network callback reads immutable slot metadata and replaces the item receiver
with an unvalidated receiver. It may buffer item packets, but delivery, queued
traps, check synchronization and goals require a validated current receiver.
UpdateSaveChecks repeats contract and native DLC validation on the game thread,
then enables that receiver only if its session and slot are still current.
Disposal revokes readiness permanently. Pending validation belongs to the
receiver rather than a one-shot success flag, so clearing/changing a save cannot
discard the required native check. The initial login enables its receiver only
after its existing contract and native DLC checks have succeeded.

Tests cover all eight enabled combinations, all 64 enabled/installed combinations,
invalid and missing fields, numeric boundaries, immutable snapshots, changed
reconnect settings and acceptance of matching contracts. Native availability is injected
in unit tests; live connection/Unity DLC validation remains an in-game check.

## Single-DLL package

```powershell
./scripts/package-client.ps1 -GameDirectory $game
./scripts/verify-single-dll.ps1 -PluginPath <path-reported-by-package-client> -GameDirectory $game
```

If you omit `-GameDirectory` from the packaging command, it uses the same
`GamePath` resolution as a normal build.

Packaging builds in a fresh staging directory under `out/` and puts the merged
`GraveyardKeepelago.dll` under `out/releases/`. It bundles the Archipelago client
library and both KaitoKid libraries. BepInEx, Harmony, and the game assemblies come
from the game installation. If testing the packaged DLL in BepInEx, use a plugin
directory free of the loose development DLLs.

The Windows smoke test copies only the packaged client to an isolated directory.
It checks type discovery, BepInEx metadata, merged dependencies, and initialization
of the local ID cache without sidecar tables. It does not start Unity or connect to
a multiworld. Use matching APWorld/client shared data and valid slot settings.

## Shared grants and native IDs

Both consumers pin the same shared-data revision. The client embeds its source
files and reads compatibility from `manifest.json`. Generate development seeds
with matching data; the slot must pass contract and native DLC validation.

AP item and location names use Latin letters, including Latin accents. Native
craft, item, technology and phrase IDs retain their exact game spelling, including
Cyrillic characters. Never transliterate them. Shared validation checks public
names separately from native identifiers.

## AP unlock ownership

`UnlockOwnership` adapts PR #2's controlled/owned distinction to the current
confirmed `SaveProgress.Receipts` ledger. It derives ownership from exact item
names and confirmed occurrence counts; no second ownership record or archive
format is introduced. Pending/interrupted attempts do not count as receipt.
`ItemGrantFactory.Unlocks/AllUnlocks` share the direct, composite and progressive
payload mapping between delivery, technology filtering and ownership. Only the
validated slot's enabled items define controlled IDs. Native IDs retain exact
spelling; only the existing `@` presentation prefix is canonicalized.

On binding, `NativeUnlockOwnership` snapshots and enables native `needs_unlock`
and `need_unlock_work` flags for controlled definitions, removes unreceived native
recipe/work pre-unlocks and restores confirmed recipe/work IDs. Flag changes are
restored on save cleanup or partial setup failure. Native definition flags matter
because RefugeesCampEngine also reads recipe unlock flags directly, without
calling CraftDefinition.IsLocked. The setup failure path restores native lists
and reports an InvalidDataException through the existing binding rejection path.

Craft IsLocked and work IsWorkAvailible checks enforce ownership while preserving
other native restrictions. Craft/Perk unlock prefixes block unreceived controlled
unlocks but allow current item-application calls; existing craft-location checks
still run before the ownership guard. Ownership remains active offline for the
same bound save, and disappears for another or cleared save. New confirmed
receipts update the ownership cache on its next access. Denied unlock attempts and
recipe/work reconciliation use the protected Info diagnostics.

Existing unconfirmed perk stat effects are not
reversed or reapplied; reconciliation handles recipe/work lists, while the perk
guard prevents subsequent unauthorized native UnlockPerk calls. Tests cover pure
ownership, receipt reload/interruption, DLC combinations and native flag field
restoration using uninitialized definition fixtures. They do not execute Unity,
install Harmony, or validate live tutorial progression.

`MorgueAccessPolicy` and `TutorialAccessPolicy` reuse PR #2's exact flag, graph,
object and quest IDs. They activate with the same bound-save ownership scope,
including offline use, and require no fabricated quest completions or saved flag
changes. Player GetParam reads ignore `in_tutorial`, the two morgue-specific
teleport flags, and general `lock_tp` only for morgue reason 1. Only the two
blocked bed/script pairs are redirected to `sleep`; first-sleep story remains
native. The `Teleport` flow can take the cellar-key pass branch; other reads of
that key still preserve Gerry's introduction/rewards. Home-exit reason 0 is
bypassed only after get_out_from_house and before the first donkey conversation.

Door dispatch runs inside the existing current-slot Flow wrapper, after stale
route rejection and outside received-item application. It carries the slot token
into its continuation, so delayed old-save flows cannot unlock a new slot's
doors. A handled access read does not publish checks or suppress quest rewards;
unhandled nodes continue normal tracking. Policy tests cover vanilla/non-player
reads, both beds, other locks/reasons and saved-quest home-return cases. Wrapper
tests cover stale slots, item application and absence of access-generated checks.

Received grants and native technology filtering use the same enabled shared
item definitions. Native research must not grant controlled recipes, works or
perks early. Regression tests cover filtering, receipt stages and disabled DLCs.
The shared `audit_native_targets.py` tool checks exact native targets against
local game exports. Its results are reproducible; change history and individual
validation results belong in Git and PRs.
