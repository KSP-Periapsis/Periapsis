# 736 - Debug window: building levels and categories

## Goal
The owner can set any space-centre building to level 1, 2 or 3 from the debug window, in any game mode, and the drawn building and its colliders change at once, so level-specific buildings (the level-2 research building and its walkway) can be tested without a save that has them. The window gets a left-hand list of categories with the chosen category's controls on the right, as the original's debug window has.

## Solution
- `FacilityLevels.DebugSetLevel(building, level)` (sim): a career game goes through `SetLevel`, the state an upgrade writes (`career.json`, `Changed` event). A mode with no levels of its own (sandbox, science) stores a per-building override of the game's one tier (`GameInfo.FacilityLevelOverrides`, `game.json`), read back by `LevelOf`; limits and prices stay off there. The head hands the map and a save callback over in `Boot.CreateFacilityLevels`.
- `Changed` already rebuilds the drawn building, the site frame and the collision world (`Boot.OnFacilityLevelChanged`, plan 417), so the debug path reuses it.
- `DebugWindow` (Debug, Alt+F12, or Settings > General): categories Placement (set orbit, land, go to site), Science (subject), Communication, Career (research, funds, reputation, contracts cheats), Buildings (one level picker per building). Only the categories that apply are listed; the last one chosen is kept in the session. Built with `UiKit`/`UiTheme`.
- Debug level changes do not charge funds; the existing "Upgrade all buildings" button stays under Career.

## File changes
| File | Change |
|---|---|
| `sim/Career/FacilityLevels.cs` | `DebugSetLevel`, `UseDebugOverrides`, `DebugOverrides`, override read in `LevelOf` |
| `sim/Save/GameInfo.cs` | `FacilityLevelOverrides` |
| `godot/Scripts/Boot.cs`, `Boot.Debug.cs` | wire overrides and the facility actions |
| `godot/Scripts/Ui/DebugWindow.cs` | categories layout, Buildings page |
| `godot/Scripts/Boot/FacilitiesCheck.cs` | step H sets R&D level 2 through the window; pictures of the window |
| `tests/Periapsis.Sim.Tests/DebugFacilityLevels736Tests.cs` | new |

## Verification
`-harness facilities` at 1152x648, 1280x720 and 1600x900: R&D to level 2 through the window, `career.json` holds it, the level-2 walkway collider is loaded, pictures `facilities-debug-buildings`, `facilities-debug-placement`, `facilities-hub-rnd2-debug`. Unit tests for the setter in both modes. Early runway start (`-site runway` before the session exists) still reads the stored tier, not the debug overrides.
