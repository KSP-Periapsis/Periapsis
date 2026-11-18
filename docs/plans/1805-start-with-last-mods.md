# Plan 1805: the game starts with the mods that were loaded last time

**Status:** implemented on branch `1805-start-with-last-mods` (owner report on the mod branch, 2026-11-18: "Previous mod loaded does not work, still loads with no mods").

## Problem

A game with mods is picked by loading it or continuing it when its mod list differs from the loaded one. The head then restarts the process with the
game's mods (`-mods`, plan 1449). The restarted process loaded them, but the saved enabled set (`EnabledMods`, plan 1746) was only written from the main
menu's mods page. So the next start read the old saved set (here: empty), loaded no mods, and the player had to restart again.

## Rule

Whenever a set of mods is actually loaded, that set becomes the saved enabled set, whatever started the process (a restart with a game's mods, a restart
from the New Game list, a restart from the mods page, `-mods`). The next normal start loads it. A mod installed since the save is not in the set and starts
disabled (plan 1746, unchanged).

A start that loads the saved set writes nothing, so Continue stays smooth: the game's mod list is compared with the loaded set (plan 1449), and when they
are equal no restart is asked for.

## Decisions

- **Where:** `BootFlow.RecordLoadedMods`, right after the settings file is opened (`BootFlow.cs`), before anything else reads the set. It logs
  `[Periapsis.Godot] Mods loaded: <set>`.
- **Pure rule:** `EnabledModsSettings.RecordLoaded(file, loaded)`: returns the file unchanged when it already holds the loaded set (the same instance, so the
  head does not rewrite the file), when there is no saved set and nothing is loaded (the first run keeps no key), otherwise the file with `loaded` saved.
- **Other head sections and values** are carried across (as for plan 1746's writer).

## Files

- `data/Settings/EnabledModsSettings.cs`: `RecordLoaded`.
- `godot/Scripts/Boot/BootFlow.Mods.cs`: `RecordLoadedMods`.
- `godot/Scripts/Boot/BootFlow.cs`: the call at the settings open.
- `godot/Scripts/Harness/Boot/ModListCheck.cs`: `-last-mods first|second` (the game "Two mods" lists ModAlpha and ModBeta).
- `tests/Periapsis.Data.Tests/EnabledModsSettingsTests.cs`: the loaded set is saved and read back at the next start; replacing a saved set keeps other sections; a file that holds the set is unchanged; a first start that loads nothing keeps no key. Also the existing `Assert.Empty` on a filter, which raised xUnit2029.

## Verification

- Unit: `EnabledModsSettingsTests` 11 passed (data project).
- Harness, four runs on one temp `-saves`/`-game-settings` set (background, `--max-fps 30`, `--audio-driver Dummy`):
  1. `-last-mods first` with no saved set: no mod loaded, the Mods button reads 0/3, "Two mods" asks for a restart, the restart line loads
     `-mods ModAlpha,ModBeta -open-game two-mods`. Passed.
  2. The restarted process (the recorded line, run with `PERIAPSIS_RESTART_CHILD=1`): log `Mods loaded: ModAlpha, ModBeta`, 6 parts in the database
     (stock 2, ModAlpha 3, ModBeta 1), `savedEnabledMods` = `ModAlpha,ModBeta` in its report, and the settings file holds that key.
  3. `-last-mods second` (a normal start, same settings file): log `Mods loaded: ModAlpha, ModBeta`, the Mods button reads `Mods 2/3`, the saved set is
     `ModAlpha,ModBeta`, Continue on "Two mods" needs no restart (`ModSetDiff` empty), no restart was started. Passed.
     Screenshot: `modlist-last-second-main.png`.
- Build: `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Harness limit found

A real restart from the harness (`PERIAPSIS_REAL_RESTART=1`, the child's report in `harness-modlist-child.json`) did not complete while the parent still
held the same `--log-file` open: the child process stayed alive without writing its report. The restart line carries the parent's `--log-file`, so the
child cannot open its own log. The same child, started by hand with its own log file, passes. Run 2 above therefore starts the restart line by hand.
This is a harness limit (the parent of a real restart normally quits at once outside a harness run), not a change in the rule. Not fixed here.
