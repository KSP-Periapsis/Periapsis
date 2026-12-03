# Plan 2162: modded start-up log, levels and two stand-ins

**Status:** done on branch `2162-modded-log-levels-standins` (not pushed). **Fixes:** rows 1, 2 and 4 of
`backlog/modded-startup-log-clean.md` (deleted there); rows 5 and 7 were checked and stay, with what was found written into the rows.

## Problem

The owner's goal is a modded start-up log (all mods of the standard list, clean save, space centre) with no `WARNING`/`ERROR` line our side
can fix. Five of the ten kinds of line in the backlog stub were small.

## What changed

1. **Site flatten lines (row 1).** `FlightSessionBootstrap` logged the six `site flatten registered for '<site>'` lines and the
   `KSC site flatten registered on body ...` line with `log.Warn`; both are `log.Info` now (a diagnostic, not a problem).
2. **"not loaded:" lines (row 2).** `NativeModuleProvider` reported every `NativeModLoader.Failures` entry as kind `Error`. A failure whose reason starts with
   `not loaded:` is a DLL held back on purpose (a dependency that is not installed, a second copy of an assembly name, a name the host answers
   with its stand-in): the original's loader does the same, and these are kind `Info` now. Every other failure (a type that did not load)
   stays `Error`. The bug report's list (`ReportedFailures`) is unchanged.
3. **FAR `Could not find SaveUpgradePipeline` (row 4).** Found with `modil --type ModuleControlSurfaceUpgradeFix` on FerramAerospaceResearch.dll
   (names only): `Awake` reads, by reflection with a null instance, a public static property `Pipeline` of the game's `KSPUpgradePipeline`
   (binding flags IgnoreCase, Static, Public, FlattenHierarchy), casts it to `SaveUpgradePipeline.SaveUpgradePipeline`, and calls `RemoveAll` on its
   `upgradeScripts`. The stand-in `KSPUpgradePipeline` (`modhost/Stubs/Assembly-CSharp/Aerodynamics.cs`) has the property now: one instance, an empty
   step list, so the removal does nothing. FAR logs its info line instead of the error.
4. **KSPTextureLoader `Failed to initialize DebugUIManager` (row 5): kept.** `modil --type DebugUIManager` on KSPTextureLoader.dll shows `Initialize`
   returns true only if `DebugScreenSpawner.Instance` holds a screen list with screens named `Debug`, `Database` and `Debugging`, and the clones of
   `BottomBar/InputField`, `BottomBar/Button`, `TotalLabel`, `PrintErrorsToScreen` (with a `DebugScreenToggle`), and a scroll view's `Scrollbar` were found
   (then a window prefab from `UIWindowArea`, TMP text and layout groups is built). A spawner with no screens still returns false, so a small stand-in
   cannot make the line go; it needs the stock debug toolbar's prefab hierarchy for a developer menu the host draws nowhere (plan 2017 said the same).
5. **Kopernicus `No main menu object!` (row 7): kept.** `MainMenuFixer` is a main-menu addon; `Awake` and `Start` each find `MainMenu` by
   `FindObjectOfType`. The host starts the menu's addons at load, with no menu scene. A stand-in `MainMenu` with two areas would send `Start` on into the
   menu scenery (`Kerbin` and `MunPivot` transforms, the stock system prefab's scaled body cloned, stripped and turned, a `Rotato`, a layer): work nobody
   sees and a new source of errors. Left as a decision for the owner (accept the line, or hold that addon back).

Test: `FarStandInTests.The_save_upgrade_pipeline_is_found_by_the_reflection_lookup_the_control_surface_fix_makes_and_lists_no_steps` makes the
mod's own reflection lookup.

## Outcome

`-harness hub` with the standard 60-entry list (`PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, the modded install, temp saves), log lines:

| Line | Before (owner's baseline, build 96bc90a) | After |
|---|---|---|
| `site flatten registered ...` | 6 warnings (7 with the KSC line) | 7 plain lines |
| `<dll>: not loaded: ...` | 9 lines logged as kind `Error` (shown as warnings in the owner's baseline) | 9 plain lines (6 "needs", 2 zRetooled "already loaded", 1 `Scale_Redist` answered by the host) |
| `[FAR]: Could not find SaveUpgradePipeline` | 1 error | gone; FAR's `Removing ModuleControlSurface upgrade script from SaveUpgradePipeline` info line |
| `Failed to initialize DebugUIManager` | 1 warning | 1 warning (kept, see 4) |
| `[Kopernicus] No main menu object!` | 2 | 2 (kept, see 5) |

The run's log has 0 `ERROR:` lines and 54 `WARNING:` lines; the rest are other rows of the stub (patch engine, config blocks, Kopernicus loaders,
object lifecycle) and other plans'. The base of the comparison is the owner's list, not a second run of the old build.
