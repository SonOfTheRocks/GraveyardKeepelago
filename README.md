# Graveyard Keepelago

Archipelago Client for Graveyard Keeper

The apworld can be found [here] (Not yet available)

## Setup
* On Windows, download BepInEx **5.x x86 (32-bit)** from their [releases page](https://github.com/BepInEx/BepInEx/releases). The Windows version of Graveyard Keeper is 32-bit, even on 64-bit Windows.
* Extract the BepInEx folder to be located in the root folder of Graveyard Keeper
    * For example: `C:\Program Files (x86)\Steam\steamapps\common\Graveyard Keeper\`
* Start the game once for BepInEx to generate the necessary files
* Close the game again
* Download this mod from the [releases page](https://github.com/SonOfTheRocks/GraveyardKeepelago/releases)
* Put this mod (the .dll file) in the BepInEx/plugins folder

## Sleeping

You can go to bed at full energy and sanity in both regular and Archipelago saves.
When energy and health are already full, the game wakes you automatically and
saves as usual.

Meditation advances game time four times faster than vanilla meditation
(40 times normal gameplay speed). Getting up restores normal speed.

## Connection

Open the Archipelago button on the title screen, enter the server as `host:port`,
your slot name and optional room password, then select **Connect** before loading
the matching AP save. Loading a save alone does not connect or activate AP.
Settings are stored in the local BepInEx configuration, including the password in
plain text; the password field is masked in the dialog and credentials are redacted
from client logs. Server and slot start empty.

The pause menu's **Connection** entry offers **Reconnect** after connection loss.
Server and slot remain fixed while an AP save is active. Return to the title screen
to disconnect or change them. Connections require the same shared-data version as
the client and valid slot settings. Start a new game for a new AP slot; existing
AP saves must match the connected seed, team and slot.

Newly confirmed AP items appear briefly at the bottom right during gameplay.
Messages wait while menus, dialogue or cinematics are open. Loading or reconnecting
does not repeat items already confirmed in the save.
HUD item names use AP classification colors. The heading distinguishes items you
found, items sent by another player, and server deliveries. Missing sender names
use a neutral heading.
Existing messages move smoothly to their new positions as the visible stack changes.

The technology tree shows AP reward items and their recipients in native tooltips.
AP-controlled recipes, work and perk unlocks require confirmed item receipts,
including recipes that vanilla normally makes available without an unlock.
AP saves bypass the tutorial's morgue, blocked-bed and cellar/home-exit restrictions
while retaining quest progress and AP recipe ownership. Other story locks remain native.
Previews show AP item colors from the placement flags; unknown classifications
remain uncolored. They read placements without creating hints or checking locations
and require the matching connected AP save. Recipe-book and quest technology reward dialogs
show the same placements in their native reward rows. Their OK actions and book
consumption retain the existing behavior.
Known Graveyard Keeper rewards use native game icons; other games and unavailable
icons use the AP icon. Progressive rewards use their first stage as a fixed symbol.
Permanent buff previews in the technology tree keep their native pixel size,
capped by the existing icon field.
NPC relation previews in the technology tree lower the character artwork slightly
while keeping its frame and child widgets in place.
Reward rows show native category badges: a gold star for progression, silver for
useful, copper for filler and a skull for traps. Unknown categories have no badge.
The skull fits the native star field without enlarging its artwork.
If the connection drops during an AP save, a HUD message points to **Connection**
in the pause menu. Reconnecting clears the notice.

For bug reports, keep the full client log from startup through the problem.
Info-level `AP diagnostic` entries identify the actual client DLL and embedded
data and trace the bound slot, item delivery, native check triggers and sends.
AP messages also go to the log. The journal history is optional reading material;
it is not a substitute for the client log.

Open the **Journal** tab next to **Map** in the player menu to read received chat,
item and system messages. Messages run oldest to newest, grouped under local-date
headings with a separate time column. Filters group only their visible messages.
Scroll with the mouse wheel, drag the history or its scrollbar, or use Up/Down
outside the Message field. Page Up/Down moves by a viewport; **Latest** or End
returns to new messages at the bottom. The bottom follows incoming messages;
reading earlier messages keeps your position. If the read message leaves the
retained history, the reader shows the oldest available message with a notice.
On a controller, Up/Down scrolls, Left/Right selects actions, Select activates the
focused action, Option1 edits Message and Option2 goes to Latest. Shoulder buttons
cycle native tabs. Back leaves editing first, then closes the menu.
The latest 2,000 messages are stored per seed/team/slot in
`BepInEx/config/GraveyardKeepelago/Journal`.
Received journal messages retain up to 4,096 characters each.
Type a single-line message (up to 500 characters) and press **Enter** or select
**Send** to submit it. With the suggestion list open, Enter inserts the selected
suggestion first. The same field accepts explicitly typed AP commands.
With the suggestion list closed, **Up/Down** recalls submitted text and restores
the unfinished draft. Submit recalled text with **Enter** or **Send**. The last
100 distinct consecutive submissions stay in memory across journal reopening;
disconnecting or leaving/changing the save clears them. They are never stored on disk.
Unsent drafts are not stored and are discarded on close or connection/save changes.
Server responses appear in the open journal. If delivery is uncertain, check
the history, then reopen before retrying; messages are never retried automatically.
At the end of a command, a popup lists matching commands or names with a description.
Command descriptions show parameter syntax: `[parameter]` is optional and
`<parameter>` is required. These hints are not inserted into the message.
Use **Up/Down**, mouse hover/wheel, or controller Up/Down to select a result.
Click, **Tab/Enter**, or controller Select inserts it into the draft.
**Esc** or controller Back dismisses the list first. Outside the open list, Tab
keeps normal focus navigation. Selections and edits in the middle are left alone.
Choosing a suggestion does not send it; press Enter again with the list closed
or select **Send**. Controller Select follows the same rule while editing Message.
Select **All**, **My Items**, **Chat**, or **System** above the history. Incoming
messages retain the selected filter and draft. Switching filters returns to Latest
and keeps the message draft.
Hints and command replies appear under System. Entries without a recorded
category remain visible under All. Reopening starts with All again.
**Other items** shows or hides transfers between other players in All and My Items.
The choice is saved in the client configuration and survives reopening the journal,
changing saves and restarting the game. It defaults to off.
Changing it returns to Latest and keeps the draft.
Your incoming/outgoing transfers remain visible. Older entries without recorded
transfer ownership also remain visible. Hints and command replies stay under System.
Player names and item categories use AP colors from the server's typed message
parts. Progression items are purple, useful items blue, traps salmon and filler
cyan. Older entries without color metadata remain plain.

## Building from source

Run `git submodule update --init` before building. The client embeds the shared data in its DLL.
The embedded data version is declared in the shared manifest. Use matching APWorld and client data; compatible slots can connect after contract and native DLC validation.
Saved monster traps execute on the game thread. See [saved monster trap behavior](docs/saved-monster-traps.md).
Portal and Graveyard goal completion use native save state and safe save binding. A zero Graveyard target requires actual quality at least zero. See [goal completion](docs/goal-completion.md).
The six world reward checks use ground-collection and chest-transfer hooks with persistent protection for received AP items. See [world reward checks](docs/world-reward-checks.md).
Connections require explicit valid goal, DLC and version fields; missing data versions have no legacy fallback. See [slot data contract](docs/development.md#slot-data-contract).

## Features

This mod can (depending on your chosen settings for the .apworld)

## AI Usage Disclosure

- Both the apworld and the client uses AI-generated code.
- No AI-generated art was used
- Both started as handwritten for month before AI was used, but nowadays I don't write code directly anymore
- All code generated by AI used in the project has been reviewed and tested by me
