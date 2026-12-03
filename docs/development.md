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

## Slot data contract

Initial connection, reconnect and save binding share the same rejection path.
All slots require these fields; there is no fallback for unreleased older seeds:

| Field | Accepted value |
| --- | --- |
| `graveyard_keeper_data_version` | Integer 1–2147483647, exactly matching the DLL's embedded manifest |
| `client_version` | Nonempty string identifying the APWorld package version; diagnostic metadata, not a second compatibility version |
| `stranger_sins`, `game_of_crone`, `better_save_soul` | Each required; boolean or integer 0/1 |
| `goal` | Integer 0 (Portal) or 1 (Graveyard) |
| `graveyard_goal_rating` | Required for Graveyard: integer 0–2484; ignored for Portal |

JSON integer representations (`int` and `long`) are checked before narrowing.
Strings, floating-point values, nulls and overflows do not coerce to integers or
toggles. Missing/invalid DLC fields never default to enabled. Parsed fields and
the DLC selection are snapshots, so later dictionary/list mutations cannot
change validated settings. Goal and DLC settings must remain unchanged on a
reconnect to a bound save; diagnostic APWorld version text and an unused Portal
rating do not change runtime settings. Save identity still comes from the
authenticated seed/team/slot, not from slot-data defaults.

The manifest version matches the shared APWorld data pin. Structural validity
is tested independently from the runtime gate: **even a valid matching slot is
still rejected while versioned gameplay is disabled**. The gate has no bypass
parameter. Missing versions cannot select the retained old implementation path.
This changes the former unversioned-fallback expectation deliberately; there
are no released slots requiring that compatibility. The APWorld already emits
the required fields, so no APWorld or shared-data version change is necessary.
Trap weights/percentage are generation settings, not additional client runtime
requirements. DeathLink is not emitted by this APWorld and remains off.

Data version 10 corrects native grant targets for clean paper (two separate
recipes), the beehive, lantern network, water pump, organ-workbench book and
Miss Chain's relationship. The corrected native recipe IDs are controlled by
the same technology filtering and receipt code; native research cannot grant
them early. AP item names, network IDs and counts are unchanged. Both consumers
pin the same shared revision. Version 11 additionally removes the negative
Berserk reward; the current build requires newly generated version-13 seeds.
NativeGrantRegressionTests covers the recipe-filter/receipt boundary and the
literal NPC ID. This data update does not enable versioned gameplay.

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
reconnect settings and the continued runtime gate. Native availability is injected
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
a multiworld. The package is for testing the existing client runtime. Use a client
with matching shared-data runtime support; the current v13 gameplay gate remains closed.

Data version 11 removes the standalone Berserk (Poison) definition, grant and
legacy registry entry. The surviving Berserk (Damage) grant targets only
buff_pot_berserk_damage. Native potions still apply their ordinary temporary
poison. Removing the blanket PlayerBuff.CustomUpdate prefix restores native
periodic effects, including buff_pot_heal_long healing; float.MaxValue on the
saved buff still provides permanent duration. No development-save migration is
provided; regenerate seeds with matching version-11 data. The login gate stays closed.

Version 12 corrects Cheese Patty's native craft ID: `сheese_patty` begins with
U+0441 CYRILLIC SMALL LETTER ES. Its AP name remains `Create: Cheese patty`.
AP item and location names use Latin letters, including existing Latin accents.
Native craft/item/technology/phrase IDs must retain their exact game spelling;
never transliterate them. Shared validation checks item labels, authored location
labels and technology research location names, while leaving native IDs intact.
Regression tests cover native recipe filtering and receipt, disabled Game of Crone,
the legacy registry and native `Сomfort of faith` (U+0421) versus its AP names.
The local audit checked 251 tracked project files, 34 native table exports and
793 FlowGraphs; the only incorrect lookalikes found were the two Cheese Patty
references corrected here. This is not a complete native-reference validator.

Version 13 corrects three native grave material-recovery recipe IDs and removes
five nonexistent secondary craft tokens. Progressive counts and AP names/IDs are
unchanged. See [the audit and game-test checklist](runtime-contract-audit.md).
