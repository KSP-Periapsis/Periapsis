# 324-pause-menu-revert.md — Godot: revert from the pause menu, a revert record in the save, save prompts on Quit, Main menu

**Status:** DONE (2026-10-16), Godot head and the shared `sim/` rules. Unity is frozen (ADR-017) and was not touched: it ignores the new save node.

## Goal

The Esc menu of the Godot head can **Revert to launch** and **Revert to VAB / Revert to SPH** (the building the craft came from), using the shared `RevertRule`. What a revert needs is **saved in the save file**, so a loaded save can still be reverted; a save written before this plan has no record and its revert entries are hidden. **Quit** asks "Save and quit / Quit without saving / Cancel" and a **Main menu** entry returns to the start menu with the same prompt.

## Problem

- Plan 286's flight report could revert, but from the craft *file* (`session.CraftSource`): a file edited or deleted since the launch gave another craft or "Cannot revert", the editor's launch file is overwritten by the next launch, and nothing survived a save and load except the launch site per vessel.
- The pause menu (plan 279) had Resume, Settings, Space Centre and Quit; Quit saved and exited at once, and there was no way back to the start menu from a flight.

## Solution

- **`sim/Save/RevertRecord`** (new): craft name and path, `Facility` (`VAB` or `SPH`), `Site` (`Pad` or `Runway`), `LaunchUt`, the craft file's whole text (base64, one line), the editor's crew manifest (by part index) and the roster as it stood before the launch seated anyone. `ToNode` / `FromNode` / `FromSaveFile`; a node with an unknown `version`, a bad site or building, a negative or unreadable UT or an undecodable craft reads as no record.
- **Where it lives in the save**: a file-scope `PERIAPSIS_REVERT` node beside `ROSTER` (`World.ToFlightSaveText` writes it, `World.FromFlightSave` reads it into `World.Revert`, `FlightResume.Apply` hands it to the session, and clears it when the save has none). The roster nested inside it is not read as the game's roster (`TryFindRosterNode` looks only at file scope and under `GAME`). Unity's loaders ignore the unknown node.
- **`sim/Presentation/RevertRule`** (extended): `CanRevert(record)`, `RevertToLaunchLabel`, `RevertToEditorLabel(record)` ("Revert to VAB" / "Revert to SPH"), `SiteOf(record)`, `UtAfterRevert(record)`. **The rule for the clock: both reverts put UT back at the launch UT** (the flight since is undone, so is the time it took); the craft is spawned after the clock is set.
- **`DemoFreePlaySession` (`.Revert.cs`)**: `Revert`, `RecordLaunch` (after the spawn and the crew seating; the roster before is the roster with the seated crew made available again), `RestoreLaunchClock`, `RestoreLaunchCrew`, `DiscardFlightForEditor` (no vessel, clock back, roster back, record cleared).
- **`sim/Craft/EditorCraftFiles`**: `ShipNameOf(text)` and `WriteRevertFile(text, dir)` (`revert.craft`).
- **Godot**: `Boot.LaunchFromHub` records every hub and editor launch (`RecordLaunchForRevert`); a launch that is itself a revert keeps its record. **Revert to launch** writes `revert.craft` into the game's `Editor/` folder (the temp folder for a flight that belongs to no game), sets the clock back and launches it at the recorded site with the recorded crew. **Revert to VAB/SPH** drops the flight, writes the game's save (no vessel, clock at the launch), enters the hub and opens the building with `revert.craft` loaded (`VesselEditor.LoadFile(path, shipName)`; the draft is replaced whatever the building held). The flight report's two revert buttons use the record too when the flight has one, else the old craft-file path (a run started from the command line has no record).
- **`Ui/PauseMenu`** takes a `PauseMenuActions` record: Resume, Settings, [Revert to launch, Revert to VAB/SPH], Space Centre, [Main menu], Quit. Quit and Main menu swap the entries for a prompt page in the kit style: "Save and quit" / "Quit without saving" / "Cancel" (for the main menu "Save and go to the main menu" / "Go without saving" / "Cancel"). "Without saving" writes nothing at all. Main menu is shown only when the boot flow owns the flight (`Boot.MainMenuRequested`, set by `BootFlow`; it frees the flight and shows the start menu). `Boot.QuitAction` lets the harness count a quit instead of performing it.
- **Harness `pause`** (`Scripts/Hub/PauseCheck.cs`), temp roots only.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Save/RevertRecord.cs` | New | The record and its node |
| `sim/World/World.cs`, `sim/Presentation/FlightResume.cs` | Modify | Write, read and hand over the record |
| `sim/Presentation/RevertRule.cs`, `DemoFreePlaySession.Revert.cs` | Modify / New | Labels, site, clock; record, restore |
| `sim/Craft/EditorCraftFiles.cs` | Modify | `ShipNameOf`, `WriteRevertFile` |
| `godot/Scripts/Ui/PauseMenu.cs` | Modify | The new entries and the prompt page |
| `godot/Scripts/Hub/Boot.Hub.cs`, `Boot.Vessels.cs`, `Boot/BootFlow.cs`, `Editor/VesselEditor.cs` | Modify | Record on launch, the reverts, save-on-quit, main menu, `LoadFile(path, shipName)` |
| `godot/Scripts/Hub/PauseCheck.cs` | New | Harness `pause` |
| `tests/Periapsis.Sim.Tests/Revert324Tests.cs` | New | Record and save round trip, rule, session |
| `godot/README.md` | Modify | Pause menu and the `pause` scenario |

## Verification

Unit tests with hand values (round trip of the node and of a whole save, an old save, unusable records, labels, clock, roster and manifest); harness `pause` plus `quicksave`, `boot`, `hub` and `input` with temp roots; screenshots read. Numbers in the task doc's report.

## Outcome

See the task doc's report block.

## Open

- A revert restores the roster to its pre-launch state and refills the seats the player chose; other game state a launch could have changed (funds, science, contracts) does not exist in this head yet.
- A flight with several vessels reverts to the primary craft's launch only (as in the stock game).
