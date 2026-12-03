# Plan 2048: "Apply and restart" on the mods page

**Status:** built on `2048-mods-apply-restart`, not committed by the agent (see the report).

## Problem

Owner, 2026-11-25: when the player changes which mods are active on the mods page, there must be an "Apply and restart" button
that saves the selection and restarts the game so it takes effect.

## What already existed

The behaviour was built by earlier plans; this plan checked it and reused it (owner note, same day: loading a save whose mod set
differs from the applied one already restarts the game, so the restart logic is not written a second time).

- **The button** is `StartMenu._modsRestart` (`godot/Scripts/Boot/StartMenu.cs`), exposed as `ModsRestartButton`. It is visible only
  when the ticks (or the order, plan 2008) differ from `ModInfo.Loaded` (`UpdateModsNote`), so it is hidden while the selection is the
  loaded set.
- **Saving the selection** happens when a tick changes, not at the press: `EnabledModsChanged` is wired to `SaveEnabledMods`
  (`godot/Scripts/Boot/BootFlow.cs`, plan 1746), and the order arrows save through `ModOrderChanged` (plan 2008). The press therefore
  restarts with a selection that is already saved.
- **The restart** is `BootFlow.RestartWith` (`godot/Scripts/Boot/BootFlow.Mods.cs`): `ModRelaunch.Arguments` builds the line from the
  process's own command line (`GameRelauncher.CurrentArguments`), replacing `-mods`, and `GameRelauncher.Start` starts the same
  executable (`OS.GetExecutablePath()`) with that line, no shell, the working folder kept. The caller then calls `GetTree().Quit()`.
- **Pure, tested part:** `ModRelaunch.Arguments` (`data/Content/ModRelaunch.cs`), covered by `ModSetTests` in
  `tests/Periapsis.Data.Tests/ModSetTests.cs` (argument replacement, separator added, scripted run keeps its hidden/silent flags).
- **Scripted runs:** `GameRelauncher.Stub` (set from `-harness` in `BootFlow.cs`) makes `Start` record the line in
  `GameRelauncher.Launched` and print it instead of starting anything; the same pattern as `ExternalOpen.Stub`.
- **Harness:** the `modlist` scenario (`godot/Scripts/Harness/Boot/ModListCheck.cs`) already toggles a mod on the main menu's mods
  page, checks the button is visible, takes `modlist-main-page.png`, presses it and reads the recorded line.

## Change

- The button's label is now `#PERI_menu_mods_apply_restart` ("Apply and restart"), replacing `#PERI_menu_mods_restart`
  ("Restart with these mods"), which had no other user. The key is renamed in all seven `data/Strings/*.cfg` files, with the
  translations: de-de "Übernehmen und neu starten", es-es "Aplicar y reiniciar", fr-fr "Appliquer et redémarrer", pt-br
  "Aplicar e reiniciar", ru "Применить и перезапустить", zh-cn "应用并重启".
- No new restart code. No change to the external GUI layer or the modhost click paths.

## Per-OS restart (ADR-015)

`GameRelauncher.Start` uses `ProcessStartInfo` with `UseShellExecute = false` and an argument list, so the same code runs on
Windows, macOS and Linux. The executable is `OS.GetExecutablePath()`: the `.exe` on Windows, the binary inside the `.app` bundle on
macOS, the binary on Linux. The arguments are not quoted by hand, so spaces in paths are safe on every platform.

## Outcome

- Builds: `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`, 0 warnings,
  0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1388 passed, ModHost.Native 494 passed (8 skipped),
  Sim 6222 passed (1 skipped), all three `Passed!` lines, 0 failed.
- Harness `modlist` (`--max-fps 30`, `-harness-stall 900`, temp `-saves` and settings, run folder `C:\tmp\p2048-runs\modlist-3`):
  the main menu's mods page toggles ModBeta, `ModsRestartButton` is visible and reads "Apply and restart" (new check), the press
  records the restart line (`-mods`, `restartsRecorded` 3). The run reports `passed: false` with two failures about the loaded set
  (the scenario expects a loaded set of its own; no `-mods` was given), not about the button.

### Second pass: bundled mods (owner, 2026-11-25)

The owner did not see the button for a change of a bundled mod (Alarm clock, Flight readouts, Scan map). Those switches take
effect on the next start, and the first pass compared only the external ticks and the order with the loaded set.

- `BundledModsSettings.Differs` (`data/Settings/BundledModsSettings.cs`, pure, tested in `BundledModsTests.cs`): a bundled id is
  different when it is switched off in one of the two sets and on in the other. `loaded` is `ModInfo.DisabledBundled` (what this
  process started with), `shown` is the page's ticks.
- `StartMenu.UpdateModsNote` adds that difference to the existing "same as loaded" test, so the button shows for a bundled switch
  too. The bundled tick's handler now calls `UpdateModsNote`. The press still goes through `BootFlow.RestartWith`; the new process
  reads the saved switch at start (`BundledModsSettings.Read`), as before.
- The New Game page's ticks keep their own restart question; this button is on the main menu's mods page only.
- Harness `modlist` (`-mods ModAlpha,ModBeta,ModGamma`, run folder `C:\tmp\p2048-runs\modlist-5`): `passed: true`, 0 failures.
  Steps: a real click on ModBeta and back (no button), a real click on Scan map (button visible, reading "Apply and restart"),
  picture `modlist-bundled-restart.png` taken on the next step (the button and the note are in it), the press records the restart
  line and the saved switch lists ScanMap. The earlier picture `modlist-main-page.png` showed the old note because its loaded set
  was the one the ticks already matched; that was the setup, not a stale frame.
- `-mods ModAlpha,ModBeta` (run `modlist-2`) entered a flight after creating "Restarted game" (the same set as the loaded one) and
  stopped there, because the fake install has no stock bodies. The three-mod setup avoids that path.
