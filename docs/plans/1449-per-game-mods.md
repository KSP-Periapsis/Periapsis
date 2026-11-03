# Plan 1449: per-game mod lists and a mod menu

**Branch:** `1449-per-game-mods`
**Task doc:** `1449-per-game-mods-task.md`

## Problem

Every mod folder in `GameData` is read for every game (plans 623-625). The owner wants what Rimworld has (owner, 2026-11-03): a list of mods per game, a menu to pick them, and a stern warning when a
game is loaded and its mods are missing or differ from what is loaded.

## Change

- `data/Content/ModSet.cs`: `ModSet` (enabled mod folders; stock folders always on; text, argument and `mods.txt` forms), `ModSelection.Loaded` (the set this process reads, null = all) and `ModSetDiff`
  (missing / installed but not loaded / loaded but not in the game). `ConfigDatabase.Build(..., mods)` and `ForInstall` read only the enabled folders; `PatchApplier` takes the set so a disabled mod is not
  "present" for `:NEEDS`. Every catalogue already reads the database, so parts, resources, tech, contracts, localisation follow.
- `data/Content/ModRelaunch.cs`: the restart command line (`-mods`, `-open-game`, `-open-point`). `ModFolderReport.ScanMods`/`ModsOf`: the switchable folders with part counts.
- `GameFolder.ReadMods/WriteMods`: `<game>/mods.txt`.
- Head: `StartMenu` Mods page and New Game Mods button (`ModListPanel`), `ModChoiceDialog` (the warning and the new-game restart question), `BootFlow.Mods.cs` (guard on every load, restart, `-open-game`),
  `GameRelauncher` (no shell, stub in a scripted run), harness `modlist`.
- `docs/42` section 2.1.

## Decisions

- Runtime reload is not possible (data is built once per process), so a differing set restarts the game (owner allowed it). Load anyway keeps the loaded set and never rewrites the game's list.
- A game with no list is given the loaded set when first opened. The hidden-parts list was optional and is not done.

## Outcome

See the task doc.
