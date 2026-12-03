# Plan 1997: triage of the scene and space-centre failures of the modhost corpus suite

**Status:** triage done; the RasterPropMonitor polluter is named, not fixed. No host behaviour changed.

## Problem

The full modhost corpus suite at `0923ef7b` gave 26 failed of 584 (log kept outside the repo). This plan covers the nine
classes of the scene and space-centre group: AlarmClockModTests (2), CustomBarnKitFromDllTests (1), ContractConfiguratorTests (1),
ModScenesTests (1), ModuleManagerLoaderTests (1), RasterPropMonitorTests (1), TerrainStandInTests (1), ModAutopilotTests (1),
ModWriteOverlayHarnessTests (1). The editor/B9 group, MechJeb (plan 1965) and DMagic (parked) are other work.

The branch was checked out at `9724aba0` (the suite ran at `0923ef7b`), so the suite's failures were re-measured on this branch.

## Method

1. Every class run alone against the corpus (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod-test install,
   read only). Built once with `dotnet build` of `modhost/Tests` (0 warnings).
2. The nine classes run together in one process (the suite's order effect, without the 48-minute suite).
3. Pairs of classes, to find the polluter of each failure.
4. One attempted fix of the suspected polluter's teardown, re-run against the pairs.

## Results

Alone: every test of the nine classes passes (or is skipped, as the suite had it) on this branch. So every suite failure in this
group is an order effect, not a host defect that shows on its own.

Together (nine classes, one process): 37 tests, 33 passed, 3 failed, 1 skipped. The three failures:
ModuleManagerLoaderTests (`Last` finds no ModuleManager assembly), ModScenesTests (the TestMod assembly is not loaded, `Assemblies[0]`
out of range), ModAutopilotTests.A_fly_by_wire (the callback command is null).

| Test | Alone | Together / pairs | Cause | Fix |
|---|---|---|---|---|
| AlarmClockModTests.The_alarm_clock_runs_in_flight_and_its_window_opens | pass (53 s) | pass in group | not reproduced; suite-only order effect (polluter outside this group) | none (not reproduced) |
| AlarmClockModTests.The_alarm_clock_runs_in_the_space_centre_and_its_window_opens | pass (6 s) | pass in group | as above | none |
| AlarmClockModTests.The_stock_alarm_clock_disabler_turns_ours_off | skipped (plan 1807 owner decision) | skipped | not a failure | none |
| CustomBarnKitFromDllTests.The_space_centre_buildings_take_the_mods_prices | pass (4 s) | pass in group | not reproduced; suite-only | none |
| ContractConfiguratorTests.Contract_types_load_and_contracts_are_offered_in_the_space_centre | pass (31 s) | pass in group | not reproduced; suite-only | none |
| ModScenesTests.An_addon_and_its_toolbar_button_follow_the_scenes_and_a_scenario_keeps_its_node | pass (4 s) | **fails after RasterPropMonitorTests** (pair) and in the group | RasterPropMonitorTests leaves state that stops the TestMod DLL from loading into the next provider | polluter named; not fixed |
| ModuleManagerLoaderTests.Module_manager_starts_through_the_layer_and_its_patching_thread_ends_cleanly | pass (5 s) | **fails after RasterPropMonitorTests** (pair) and in the group | RasterPropMonitorTests leaves state in which no ModuleManager assembly is in `AppDomain.GetAssemblies()` | polluter named; not fixed |
| RasterPropMonitorTests.Prop_modules_of_an_internal_space_start_and_run | pass (28 s) | pass; **the polluter** | its flight state (active vessel, current body, its cockpit objects) is not the leaked state (clearing them did not help) | teardown tried and reverted; its diagnostic PNG moved from `Path.GetTempPath()` to the test temp root (AGENTS rule) |
| TerrainStandInTests.Planetarium_camera_has_an_empty_target_list_and_its_own_transform | pass (12 of 12 in class) | pass in group and with ModuleManagerLoader | not reproduced; the suite run had map objects in the camera list from an earlier world | none (not reproduced) |
| ModAutopilotTests.A_fly_by_wire_callback_commands_the_session_from_the_pilots_controls | pass (8 of 8 in class) | **fails after RasterPropMonitorTests** (pair) and in the group | same leaked state as ModScenes / ModuleManager | polluter named; not fixed |
| ModWriteOverlayHarnessTests.Plan_1930_a_fresh_overlay_resolves_the_game_assembly_to_an_existing_file | pass (2 s) | pass in group and with ModuleManagerLoader | not reproduced. The suite saw the real stand-in DLL's bytes where the test's 5 bytes were written: `ModWriteOverlay.ReadThrough` copies the install file only when the overlay target is missing, so an earlier test in the process that copied the real DLL into the overlay wins | none (not reproduced); a host fix is possible (see below) |

Pair results, all with the same two classes in one process:

- TerrainStandInTests + ModuleManagerLoaderTests: 14 of 14 pass.
- ModWriteOverlayHarnessTests + ModuleManagerLoaderTests: 7 of 7 pass.
- ModScenesTests + ModAutopilotTests: 10 of 10 pass.
- RasterPropMonitorTests + ModuleManagerLoaderTests: ModuleManagerLoader fails.
- RasterPropMonitorTests + ModScenesTests: ModScenes fails.
- RasterPropMonitorTests + ModAutopilotTests: ModAutopilot A_fly_by_wire fails.

## Polluter

RasterPropMonitorTests is the polluter of the three reproducible failures. Its own test passes in every run.

Attempt: its `Dispose` set `FlightGlobals.fetch.activeVessel` and `FlightGlobals.currentMainBody` to null and destroyed its
`B9_Cockpit_M27` and RasterPropMonitor/JSI objects. The three pairs still failed, so the leaked state is not those. It was reverted
to keep the change minimal. The next step is to find the state by diffing the process's static state before and after the RPM test
(the stand-in provider's registries, `NativeLoadContext` or the `AppDomain` assemblies); not done here.

## Host-side option (not implemented)

`ModWriteOverlay.ReadThrough` copies the install's game assembly into the overlay only when the target is missing. Refreshing the copy
when the file differs in length (once per process per target) would make the overlay follow the install and remove the
Plan_1930 order effect. Not done: the group does not reproduce it and the polluter of the other failures is not yet known.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: Periapsis.Data.Tests 1347 passed; Periapsis.Sim.Tests 6210 passed, 1 skipped, 0 failed; Periapsis.ModHost.Native.Tests 414 passed, 7 skipped, 0 failed (`--filter "Tier!=Install&Tier!=Slow"`). The Sim run wrote into the worktree's ignored `bin/q` folder because a leftover test host from another run held the default bin folder.
- RasterPropMonitorTests alone after the PNG path change: pass.

## Not done

- The polluter's mechanism (above) and a fix for ModuleManagerLoader / ModScenes / ModAutopilot.
- The full suite was not run (48 minutes; by instruction).
- The other 16 failures of the suite belong to other agents (editor/B9, MechJeb, DMagic).
