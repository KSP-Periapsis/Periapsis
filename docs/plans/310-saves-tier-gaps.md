# 310-saves-tier-gaps.md — Godot: interval autosave, facility tier from the game, start-menu delete and overwrite confirm

**Status:** DONE (2026-10-16). The Unity-side repointing (C# 9 offline compile only) and the Unity paths it touches (host autosave and quicksave, space-centre tier, start menu) were not run in the Editor. Open: tier 1 and 2 runway heading (see Open items; known-bugs). Closes parity-audit gaps 4, 7 and 8 and the duplicated rules 1, 2, 3 and 6 of its section 4 (stubs `godot-interval-autosave`, `godot-facility-tier`, `godot-start-menu-delete`, now removed from the backlog).

## Goal

The Godot head autosaves a flight every 300 s into the active game, builds the facility tier of the active game instead of a fixed 3, and its start menu can delete a game and asks before a new game replaces an existing one. Each rule the Unity head also had is moved into `sim/` first, so both heads call one copy and Unity behaves as before.

## Problem

- Unity's `DemoFreePlayHost` held the autosave cadence (`flightAutosaveIntervalSeconds = 300`), the find-or-create-sandbox step and the quicksave/quickload/autosave orchestration; Godot's `Boot/QuickSave.cs` carried its own copy and autosaved only on quit and on going to the hub.
- Which site a revert returns to (the saved site, else the last) was in Unity's `RevertToPad` / `CurrentLaunchSite` and again in Godot's `RevertToLaunch` / `FromRunway`.
- The facility tier read (`ActiveGameFacilityTier`) was in Unity's `SpaceCenterController`; Godot had `const int FacilityTier = 3`.
- The new-game-name check and the delete-then-create step were in Unity's `StartMenuUI`; the Godot menu had neither delete nor a name check (a second game of the same name got a numeric slug).

## Solution

- **`sim/Presentation/AutosavePolicy`**: the 300 s cadence (`Tick(seconds)` says when, zero disables), the reason names `interval` and `quit`.
- **`sim/Presentation/FlightSaveService`**: `Quicksave` (active game, or find-or-create the sandbox; the HUD line), `Quickload` (is there a quicksave, the lines), `Autosave` (persistent save point; `createSandboxIfNone` true for Unity, false for Godot, which never invents a game; `skipWhenNoVessels` for Unity). Built on `FlightSavePoint` (plan 272).
- **`sim/Presentation/RevertRule`**: `ResolveSite` (saved site text, case-insensitive, else the last site), `FromRunway`, `TryResolve` (craft path present and, when asked, existing; the reason line).
- **`sim/Save/GameFolder`**: `ReadFacilityTier(slug, fallback, out error)`, `FindGameByName` (trimmed, case-insensitive), `DeleteGameByName`.
- **Unity** calls them: autosave timer, quicksave/quickload, `RevertToPad` / `CurrentLaunchSite`, `ActiveGameFacilityTier`, the start menu's overwrite check. Behaviour unchanged (offline compile at C# 9; Unity was not run).
- **Godot**: `QuickSave` uses the service and owns an `AutosavePolicy`; `Boot` ticks it with the real (unwarped) frame time after each stepped flight frame; `Boot.FacilityTier` reads the active game on first use (highest tier when there is no game); `Boot.Vessels` reverts through `RevertRule`; `StartMenu` gets a delete button per game, a confirm page (Delete or Overwrite, Cancel) and `NewGameRequested(name, overwrite)`; `BootFlow` does the deleting.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/AutosavePolicy.cs`, `FlightSaveService.cs`, `RevertRule.cs` | New | The shared rules |
| `sim/Save/GameFolder.cs` | Modify | Tier read, name lookup, delete by name |
| `unity/.../DemoFreePlayHost.cs`, `GameSaveService.cs`, `SpaceCenter/SpaceCenterController.cs`, `StartMenuUI.cs` | Modify | Call the shared rules |
| `godot/Scripts/Boot/QuickSave.cs`, `QuickSaveCheck.cs`, `Boot.cs`, `Boot.Vessels.cs`, `SpaceCentreNodes.cs` | Modify | Interval autosave, tier from the game, revert rule, harness |
| `godot/Scripts/Boot/StartMenu.cs`, `BootFlow.cs`, `BootCheck.cs` | Modify | Delete, overwrite confirm, harness |
| `godot/Scripts/Hub/HubCheck.cs` | Modify | `-hub-tier` |
| `tests/Periapsis.Sim.Tests/SavesTierGaps310Tests.cs` | New | 27 hand-value tests |

## Verification

Unit tests with hand values; the Godot harness `quicksave` (autosave variant), `boot` (delete and overwrite) and `hub` (`-hub-tier`) with temp roots; screenshots read. Numbers in the Outcome below.

## Outcome

See the task doc's report block for the measurements.

## Open

- Sim runway launch uses the tier 3 strip (`DemoFreePlaySession.StockRunway*` constants). A tier 1 or 2 game has a different runway (End09 at x = -1153 and -1185 against -1303; End27 at 981 and 1006 against 1125), so a runway launch there stands off the strip (Godot hub run at tier 1: HUD heading 089.7, pitch -9.8). Not caused by this plan (Unity uses the same constants); the hub scenario checks the runway heading at tier 3 only. Needs its own plan if tier 1 or 2 games are to launch from the runway.
- A craft started from the command line belongs to no game, so the Godot interval autosave writes nothing there (as the quit autosave since plan 273).
