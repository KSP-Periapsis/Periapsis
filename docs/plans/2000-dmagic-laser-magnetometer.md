# Plan 2000: DMagic laser and magnetometer failures in the full modhost corpus suite

**Status:** fixed on branch `2000-dmagic-laser-magnetometer` (from `origin/experimental-native-modssupport`, head `6b92c352`). Not pushed.

## Problem

The full modhost corpus suite at `0923ef7b` gave 26 failed of 584. Three of them are DMagic tests that pass when their class runs alone:

- `DMagicLaserFlightTests.Surface_laser_systems_check_opens_the_part_and_collect_files_the_result_after_the_clip`: `Sequence contains no matching element` in `Fly` (the `dmsurfacelaser` part is not in the craft).
- `DMagicLaserFlightTests.Opened_laser_stays_open_after_save_and_load`: the same failure in `Fly`.
- `DMagicFromDllTests.Dmagic_magnetometer_from_its_own_dll_matches_its_config`: `Nullable object must have a value` on `CurrentScienceSubject("magScan")`, so the session has no `magScan` subject.

Every other suite failure of the editor, B9, deployable-engine and scene groups at the same run had the same shape: a part or experiment of a mod missing from the catalogue (`capacitor-0625`, `dmmagBoom`, the tank of the B9 switch). Plans 1996, 1997 and 1999 found the same catalogue symptoms as order effects.

## Method

1. Each class alone, against the mod corpus (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod-test install, read only): `DMagicLaserFlightTests` 2/2, `DMagicFromDllTests` 1/1. The suite's failures do not reproduce alone.
2. The catalogue read is `ConfigDatabase.ForInstall(root)`, which filters the mods by `ModSelection.Loaded` (`data/Content/ConfigDatabase.cs`, `data/Content/ModSet.cs`). `ModSelection.Loaded` is a process-wide static. Grep for its assignments in the modhost tests found three test classes that set it and never restore it: `FirespitterWheelFromDllTests` (1 site), `FirespitterPartsFromDllTests` (2 sites) and `FirespitterFromDllTests` (2 sites), each to `ModSet.ParseArgument("Firespitter")`.
3. Pair: `FirespitterWheelFromDllTests` and the two DMagic classes in one process. Result before the fix: Firespitter 1/1 pass, then all three DMagic tests fail with the suite's messages. The polluter is named.

## Leaked state

`ModSelection.Loaded` is left as `Firespitter`. A later `ConfigDatabase.ForInstall` then builds the catalogue for that mod set only, so the DMagic folder is left out: `dmsurfacelaser` and `dmmagBoom` and the `magScan` experiment do not exist for the rest of the process. The same mechanism explains the editor and B9 catalogue misses of the suite.

## Fix

The leak is set by test code, not by the host runtime, so the fix is in the tests that set the static, not in the host:

- `modhost/Tests/ModSelectionScope.cs` (new): `ModSelectionScope.Set(set)` sets `ModSelection.Loaded` and returns an `IDisposable` that puts the previous value back.
- `FirespitterWheelFromDllTests.cs`, `FirespitterPartsFromDllTests.cs` (2 tests), `FirespitterFromDllTests.cs` (2 tests): each `ModSelection.Loaded = ...` is now `using var _mods = ModSelectionScope.Set(...)`.

No host or data code changed. `ConfigDatabase` and `ModWriteOverlay`, `CorpusCopy` and `CorpusGuard` are not touched (plan 1998's files, and plan 1965's MechJeb files are left alone).

## Per-test table

Suite column: the suite's failure at `0923ef7b`. Alone: the class run alone on this branch before the fix. Pair: Firespitter wheel then the DMagic classes, before the fix. After: the same pair and the Firespitter classes after the fix.

| Class | Test | Suite (0923ef7b) | Alone (before fix) | Pair with Firespitter (before fix) | After fix |
|---|---|---|---|---|---|
| DMagicLaserFlightTests | Surface_laser_systems_check_opens_the_part_and_collect_files_the_result_after_the_clip | Fail: no matching element in `Fly` | Pass (53 s) | Fail | Pass (39 s) |
| DMagicLaserFlightTests | Opened_laser_stays_open_after_save_and_load | Fail: no matching element in `Fly` | Pass (28 s) | Fail | Pass (42 s) |
| DMagicFromDllTests | Dmagic_magnetometer_from_its_own_dll_matches_its_config | Fail: nullable has no value (`magScan` subject) | Pass (22 s) | Fail | Pass (21 s) |
| FirespitterWheelFromDllTests | Biplane_gear_wheel_collider_gives_its_wheel_spec | not in the suite's failures | n/a | Pass | Pass (5 s) |
| FirespitterPartsFromDllTests | Tail_gear_steers_from_the_wheel_steer_input | not in the suite's failures | n/a | n/a | Pass (20 s) |
| FirespitterPartsFromDllTests | Propeller_spins_and_alternator_charges_from_the_dll | not in the suite's failures | n/a | n/a | Pass (9 s) |
| FirespitterFromDllTests | Biplane_engine_modules_run_from_the_dll_without_exceptions | not in the suite's failures | n/a | n/a | Pass (11 s) |
| FirespitterFromDllTests | Biplane_engine_thrust_accelerates_the_craft_and_burns_fuel | not in the suite's failures | n/a | n/a | Pass (11 s) |

Totals, after the fix, the eight tests above in one process (`FirespitterWheel`, `FirespitterParts`, `FirespitterFromDll`, `DMagicFromDll`, `DMagicLaserFlight`): 8 passed, 0 failed. Before the fix, the pair (Firespitter wheel and the DMagic classes): 1 passed, 3 failed.

## Verification

- Pair run before the fix: 1 pass, 3 fail (the polluter reproduces).
- Pair run after the fix, with a rebuild: 8/8 pass.
- Quick tier, `dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`: Data 1347 passed, 0 failed; ModHost.Native 414 passed, 7 skipped, 0 failed; Sim 6210 passed, 1 skipped, 0 failed (6211 total).
- Builds with `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Not done

- `DMagicSeismicTests` (plan 1994, parked) was not touched. Its failures in the suite are not checked here.
- Other leftovers of the static state listed in plan 1999 are not changed.
- The full suite was not re-run (by instruction: delegated agents run the quick tier and targeted tests).
- Whether other test classes set `ModSelection.Loaded` in a way that leaks was checked by grep only: the five sites above are the only assignments in `modhost/Tests`.
