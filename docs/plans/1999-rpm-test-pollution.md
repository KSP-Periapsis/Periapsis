# Plan 1999: RasterPropMonitorTests pollutes later tests in the same process

**Status:** fixed on branch `1999-rpm-test-pollution`. The polluter's leaked state is named and the host no longer reads it.

## Problem

Plan 1997 found that `RasterPropMonitorTests` passes alone but makes three later tests in the same process fail when it runs first:

- `ModuleManagerLoaderTests.Module_manager_starts_through_the_layer...`: no ModuleManager assembly in the domain's list (`Last` finds nothing).
- `ModScenesTests.An_addon_and_its_toolbar_button...`: the TestMod assembly is not loaded (`Assemblies[0]` out of range).
- `ModAutopilotTests.A_fly_by_wire_callback...`: the callback is null.

Plan 1997 had cleared the RPM test's flight state (active vessel, current body, cockpit objects) in teardown; that did not help.

## Method

1. Static-state diff. A temporary test (`modhost/Tests/Plan1999StaticDiagTests.cs`, not committed) snapshots every static field of the
   host and stand-in assemblies (`Periapsis.*`, `Assembly-CSharp`, `UnityEngine*`, the mod stand-ins), plus the load contexts and their
   assemblies. It runs the RPM test body in-process, takes a second snapshot, and writes the differences to the run folder.
2. The differences that persist into a later world were checked against the three failing loads.
3. Reproduced the failure with `RasterPropMonitorTests` then `ModuleManagerLoaderTests` in one process.

## Leaked state

`ModWriteOverlay.ModsRoot` (the mods' root) and `_modsRootInstall` changed during RPM: the root became RPM's copy folder
(`periapsis-tests\run-…\…\`) and stayed that way after the test. The stale value came in through `ModWriteOverlay.ModsRootFor`, which
returns the last root it made when a call makes none. `NativeModuleProvider`'s constructor used that return value as its own plugin root:

    var modsRoot = ModWriteOverlay.ModsRootFor(installRoot, pluginRoot, _folders);   // stale ModsRoot when no root is made
    _pluginGameData = modsRoot is null ? _gameData : Path.Combine(modsRoot, "GameData");

So a provider with no plugin root (ModuleManager's, TestMod's, the autopilot's) read the mod DLLs from RPM's copy, which holds only the
RPM mods (`000_Harmony`, `B9_Aerospace`, `JSI`). ModuleManager, TestMod and MechJeb were not there, so their loads found nothing.

## Fix

`modhost/Runtime/NativeModuleProvider.cs`, constructor: the root is taken from `ModWriteOverlay.ModsRootOr(installRoot)`, which returns
the mods' root only when it was made for this install, and otherwise the install itself. Behaviour is unchanged for a provider that makes
its own root (a plugin root, or the protected corpus), since `ModsRootOr` then returns the root just made.

`ModWriteOverlay.cs` (plan 1998's file) is not changed. `NativeWorld` keeps calling `ModsRootFor` as before.

Other leftovers the diff shows (`GuiRecorder.Contributors` with one entry, `Renderer.Live` and `Camera.Live`, `GameHooks.AssemblyPaths`,
`FlightGlobals.ready`, `AlarmClockScenario._started`) also persist after RPM. None of them broke the three pairs, so they are not changed here.

## Verification

Test runs in `modhost/Tests/Periapsis.ModHost.Native.Tests` with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the mod-test
install (read only).

- RPM then each of ModuleManagerLoader, ModScenes, ModAutopilot, one process per pair: 3/3, 3/3 and 9/9 pass (ModuleManager 2 of 2, ModScenes 2 of 2, ModAutopilot 8 of 8 with RPM's 1).
- The three pairs in one process: 13 of 13 pass.
- The nine plan 1997 classes together: 37 tests, 36 passed, 1 skipped (`AlarmClockModTests.The_stock_alarm_clock_disabler_turns_ours_off`, plan 1807 owner decision).
- Each of the nine classes alone: RasterPropMonitor 1/1, ModuleManagerLoader 2/2, ModScenes 2/2, ModAutopilot 8/8, AlarmClock 3 passed + 1 skipped, CustomBarnKit 2/2, ContractConfigurator 1/1, TerrainStand 12/12, ModWriteOverlayHarness 5/5.
- Quick tier, `dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`: Data 1347 passed, 0 failed; ModHost.Native 414 passed, 7 skipped, 0 failed; Sim 6209 passed, 1 skipped, 1 failed. The failure was `SolarPanelShadeTests.One_measurement_on_a_600_part_craft_costs_well_under_a_millisecond_per_cast_set` (644 ms against a sub-millisecond budget, under machine load). The class passes on rerun (22/22). Not caused by this change, which touches only the modhost provider.
- Builds with `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Not done

- The other leftovers listed above are not cleared. They have not caused a failure yet.
- Plan 1997's "polluter named, not fixed" lines are now resolved by this plan.
