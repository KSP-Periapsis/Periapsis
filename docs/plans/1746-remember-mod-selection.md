# Plan 1746: remember the enabled mods between starts

**Status:** implemented on branch `1746-remember-mod-selection` (owner's request, 2026-11-17).

## Problem

Every start loaded every installed mod. The mods page (plan 1449, select all and select none from plan 1731) could untick a mod, but the
choice was lost at the next start, so a player who left a mod off had to untick it again each time.

## Decisions

- **Where it is kept:** the Godot head's section of the shared settings file (`HeadSettings`, key `EnabledMods`, the comma-joined folder
  names of `ModSet.ToArgument`). It rides the existing head-section machinery, so unknown keys and other heads' sections are carried across.
- **Which page writes it:** the main menu's mods page only. Its ticks are the set the next start loads. The New Game page's ticks stay the
  new game's own list (plan 1449).
- **First run (no saved key):** nothing is enabled, so every mod starts disabled.
- **A mod installed since the save (not in the saved set):** starts disabled, the player enables it.
- **An empty saved set** is a choice ("everything off") and is saved as an empty value, distinct from no saved set. Both give no mods at start,
  and a new mod is disabled in both cases.
- **`-mods` still wins:** a restart passes its set on the command line; the saved set is only the default for a normal start.
- **Load order:** `BootFlow.ApplyModsArgument` reads the file (path from `SettingsService.PathFor`, the same rule `SettingsService.Open` uses)
  and sets `ModSelection.Loaded` before anything reads `GameData`.
- **Main menu count:** the Mods button reads `Mods n/m` (enabled of detected, in all 7 locales, key `#PERI_menu_mods_short`), updating as
  the ticks change and on closing the page. With no mod detected it reads plain `Mods`.

## Files

- `data/Settings/EnabledModsSettings.cs` (new): read and write the key.
- `godot/Scripts/Settings/SettingsService.cs`: `PathFor` (the path `Open` uses).
- `godot/Scripts/Boot/BootFlow.Mods.cs`, `BootFlow.cs`: load at start, save on change.
- `godot/Scripts/Boot/StartMenu.cs`: `EnabledModsChanged`, the main menu's count.
- `data/Strings/*.cfg`: `#PERI_menu_mods_short` in all 7 locales.
- `godot/Scripts/Harness/Boot/ModListCheck.cs`: `-remember first|second` (and `-remember-add-mod`).
- `tests/Periapsis.Data.Tests/EnabledModsSettingsTests.cs` (new): round trip and the other cases.

## Verification

See the task doc `docs/plans/1746-remember-mod-selection-task.md` for the runs and their numbers.

## Consequence for other harness scenarios

A harness run without `-game-settings` pointing at a file with a saved set now loads no mods (it used to load all). A scenario that needs
mods must pass `-mods`, as the modlist scenario now does for its full run.
