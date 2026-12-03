# 1709: modhost one-way latch across save and load, and the sweep's single-press rows

**Branch:** `1709-modhost-oneway-latch-and-sweep-rows` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
**Task doc:** `1709-modhost-oneway-latch-and-sweep-rows-task.md`. **Follows:** plan 1706 (its "Not done": the one-way latch is lost on save and load; the single-press rows).

## Problem
1. **The latch is lost on save and load.** Plan 1706 made a one-way clip (DMagic's surface laser) count as open from the moment its clip starts, latched in
   `NativePart._oneWayStarted`. The latch is not in the DLL's own state (`IsDeployed` stays False for a one-way clip), and the session's saved text
   (`NativePart.SaveState`) did not carry it. After a save and load the recreated part reads closed, so the laser that was open closes again.
2. **Single-press rows that show nothing** in the part sweep (`-mods-part-sweep`): Near Future and Firespitter "TransferResources", and a SystemHeat
   slider. The owner asked for each to be checked: dead or misread.

## Cause
1. `NativePart.SaveState` wrote only the DLL's module nodes. Nothing carried the latch, so the constructor of a reloaded part started with an empty latch.
2. **TransferResources is misread, not dead.** The session's `ExecuteAction` only checks the press (`PartActions.cs`: a transfer action returns the
   controlled-vessel refusal or null); the head's `PartWindows.Run` opens the resource transfer panel beside the part window. The sweep called
   `session.ExecuteAction` directly and read the part's state, which the panel does not change, so every transfer press read "nothing visible".
   The same is true of the crew transfer buttons.
3. **SystemHeat slider: see Outcome** (the sweep set every slider to its middle; where the middle is the value the slider already has, the press
   changes nothing and reads as dead).

## Fix
- `modhost/Runtime/NativeModuleProvider.cs`: `NativePart.SaveState` writes `periapsisOneWayStarted = True` on the MODULE node of each latched experiment
  module (the host's module order); the constructor reads it back from `ExternalPartRequest.SavedState` and seeds `_oneWayStarted`. The latch is then a
  property of the part's saved state, like the rest of the part's modules.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (part sweep):
  - A transfer button press also presses the window's own button (`PartWindow.ButtonFor`, the player's path), so the head opens the panel. The panel
    is part of the compared state (`transfer panel`), read at 0.3 s, and closed after the read.
  - A slider is set to its middle, or to three quarters of its range when the middle is already the value (`PartSweepSliderTarget`); the row
    names the value set.

## Harness
Part sweep, install copy of `KSP-modtest` (`C:/tmp/mc1709`, the owner's install; Kerbal Actuators' sample arm left out, owner decision).
`-harness editor-part-mods -mods-part-sweep 1 -mods-part-list dmmagBoom,dmscope,dmsurfacelaser,nfe-reactor-0625-1,nfe-rtg-mmrtg-1,nfs-panel-deploying-blanket-arm-1,systemheat-sink-1,systemheat-exchanger-1,FSnoseEngine,FSapacheLandingGear,B9_Body_Mk1_Fuselage_100m,B9_Engine_VS1`.

## Tests
- `modhost/Tests/DMagicLaserFlightTests.cs`, `Opened_laser_stays_open_after_save_and_load` (corpus, Install tier): after Systems Check and 15 s the laser
  is open; its saved text carries `periapsisOneWayStarted`; a part recreated from that text counts itself deployed; a laser created with no saved text
  counts itself closed. The existing two laser tests still pass.

## Outcome
- **Latch:** the new corpus test passes (the saved text carries the latch, the recreated part reads open, a part with no saved state reads closed).
- **Transfer rows: misread, now read.** Near Future reactor, Firespitter engine and the stock fuselage: "Transfer resources" opens the panel
  (`transfer panel: resource transfer`); before, every such row read "nothing visible".
- **SystemHeat slider: misread.** The exchanger's `OutletAdjustement` (range -1000 to 1000) was set to its middle, 0, which was its value already;
  the press changed nothing. It is now set to 500 and the field reads 500 (`slider ... to 500 | fields: 2:f:OutletAdjustement=500`).
- **Sweep rerun** (`-mods-part-sweep`, without the Near Future blanket arm, see Not done): `passed: true`, 33 presses, 0 threw, 1 refused (the
  telescope in atmosphere, correct), 2 nothing visible (the refusal's row and the reactor's "Jettison").

## Not done
- A session-level save and load round trip with the window open (the test recreates the part through `CreatePart`, not a whole session reload).
- **The sweep could not include `nfs-panel-deploying-blanket-arm-1`:** the craft is destroyed at launch, before a press (known-bugs, "A Near Future
  deploying blanket arm destroys the craft at launch"). The rerun was made without it.
- Near Future reactor's "Jettison" (`External:4:e:Jettison`) reads "nothing visible"; not checked (not on the owner's list).
- Kerbal Actuators' sample arm (owner decision) is not in this plan.
