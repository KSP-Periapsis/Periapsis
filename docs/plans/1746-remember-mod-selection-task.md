# Task 1746: remember the enabled mods between starts

Plan: `docs/plans/1746-remember-mod-selection.md`.

## Done

1. `EnabledModsSettings` (read and write the `EnabledMods` key in the Godot head section); `SettingsService.PathFor`.
2. Start: `ApplyModsArgument` reads the saved set when there is no `-mods`; no saved key gives the empty set.
3. Persist: the main menu's mods page saves its ticks on each change (`StartMenu.EnabledModsChanged` to `BootFlow.SaveEnabledMods`).
4. Main menu Mods button: `Mods n/m` from `#PERI_menu_mods_short` (7 locales), plain `Mods` when no mod is detected; refreshed on change and when the page closes.
5. Harness `-remember first|second [-remember-add-mod]` in `ModListCheck`.
6. Unit tests in `EnabledModsSettingsTests`.

## Runs

- Targeted data tests (`EnabledModsSettingsTests`, `ModSetTests`, `GameSettingsStoreTests`): 55 passed, 0 failed.
- Harness, first run (fresh `-game-settings`, no saved set): passed. Main button `Mods 0/3`; every mod starts disabled; select all, untick ModGamma;
  page closes to `Mods 2/3`; the settings file holds `ModAlpha,ModBeta`.
  Output: `C:/tmp/p1746-run/out-1746-first/`.
- Harness, second run (same settings folder, plus `ModDelta` added to the install): passed. Main button `Mods 2/4`; ModAlpha and ModBeta
  ticked, ModGamma unticked (kept), ModDelta (not in the saved set) unticked.
  Screenshot: `C:/tmp/p1746-run/out-1746-second/modlist-remember-second-page.png`; main menu `C:/tmp/p1746-run/out-1746-second/modlist-remember-second-main.png`.
- Full `modlist` scenario with `-mods ModAlpha,ModBeta,ModGamma`: passed.
- Build `godot/Periapsis.Godot.csproj --no-incremental`: 0 errors, 0 warnings.

## Not verified here

- The "Mods" count hidden when no mod is detected (the code path exists; no harness run with an empty GameData).
- Other harness scenarios that relied on the old default of loading every mod; they now load none unless `-mods` is given.
