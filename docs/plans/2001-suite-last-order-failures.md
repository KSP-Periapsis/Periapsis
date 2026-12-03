# Plan 2001: the last four order failures of the modhost corpus suite

**Status:** partly fixed on branch `2001-suite-last-order-failures`. Three of the four are fixed; ModuleManagerLoaderTests is **not** fixed. Not pushed.

## Problem

The full modhost corpus suite at `6da746f0` gave 6 failed of 585 (down from 26 after plans 1996-2000). This plan covers four of the six. `DMagicSeismicTests` is parked (plan 1994) and was left alone.

| Test | Suite message |
|---|---|
| ModWriteOverlayHarnessTests.Plan_1930_a_fresh_overlay_resolves_the_game_assembly_to_an_existing_file | bytes differ: expected the test's 5 bytes, got the real stand-in DLL's bytes |
| ModuleManagerLoaderTests.Module_manager_starts_through_the_layer_and_its_patching_thread_ends_cleanly | `Filter not matched`: ModuleManager logs "Can't find LoadingScreen type. Aborting", so no "Patching started" line |
| RasterPropMonitorTests.Prop_modules_of_an_internal_space_start_and_run | line 168: `system resources known 0` (`Assert.True(sysr > 0)`) |
| TerrainStandInTests.Planetarium_camera_has_an_empty_target_list_and_its_own_transform | the camera's target list holds Sun, Kerbin, Mun, Minmus, Moho, ... |

## Method

Each class run alone passes (the suite's failures are order effects). The log only lists failing tests, so the run order is not in it. Polluters were looked for by code reading (which shared state each failure reads) and pair runs with the candidate classes in one process.

## Per-test table

Alone: the class run alone on this branch (before the fix, from the plan 1997 and 2000 runs and this session). Pair / group: the class run with candidates in one process. After: the same runs on the fixed build.

| Test | Polluter (named) | Fix | Pair result before | After |
|---|---|---|---|---|
| ModWriteOverlayHarnessTests.Plan_1930_... | `ModuleManagerLoaderTests` line 70 (and any test that calls `StandInAssemblyLocation.Location` under a corpus install): `ModWriteOverlay.ReadThrough` copies the install's `Assembly-CSharp.dll` into the process-wide overlay once, and the copy is keyed only by the relative path, so the next install's file is never copied in | **Host:** `ModWriteOverlay.ReadThrough` replaces the overlay copy when its length differs from the install's file (`IsStale`), instead of only when it is missing | Not reproduced as a pair (the polluter's order is not known). Passes in the combined run below | Pass (combined run) |
| TerrainStandInTests.Planetarium_camera_has_an_empty_target_list_... | The shared `NativeWorld` collection keeps the bodies earlier tests mirrored into `FlightGlobals.fetch.bodies` (for example `VesselModuleTests.The_editor_scene_lists_the_bodies_and_their_air` and the Kopernicus tests). `PlanetariumCamera.targets` is filled from those bodies when the camera is made | **Test:** the camera is made with `FlightGlobals.fetch.bodies` swapped for an empty list, restored in `finally` | Not reproduced as a pair | Pass (combined run) |
| RasterPropMonitorTests.Prop_modules_of_an_internal_space_start_and_run | Not identified. The test took the first `RasterPropMonitor` assembly of `AssemblyLoadContext.All`, which can be a copy another class made in an earlier, still listed context (`ModLoadCensusTests`' census context, `ModSetEditorTests`' provider). Its `RPMGlobals` never learnt this world's resources | **Test:** takes the assembly from this provider's own loader (`p.Loader.Assemblies`) | Not reproduced: RPM ran first in every pair tried (RPM + ModLoadCensus + ModSetEditor: 7 of 7 pass, before and after) | Pass (combined run) |
| ModuleManagerLoaderTests.Module_manager_starts_... | **Not identified.** Reproduced: `ProceduralPartsFromDllTests` (which loads its own `ModuleManager.4.2.3.dll` copy) then this class fails (9 of 10 pass). Bisection by class was started (TweakScale, RestrictedBinaryFormat and ProceduralParts ran before it in the 40-test candidate run; only ProceduralParts was tested alone with it) | Test change: takes ModuleManager from the provider's loader (`p.Loader.Assemblies`) instead of `GetAssemblies().Last(...)`. **This did not fix it** (still fails on the pair), so the change is kept only as the same loader-scoping as RPM | Fail (reproduced) | Fail (unchanged) |

## Verification

- Candidate run before any fix (40 tests: ModuleManagerLoader, CustomBarnKit, ProceduralParts, TweakScale, RestrictedBinaryFormat, FerramAerospace): 39 passed, 1 failed (ModuleManagerLoader).
- Pair ModuleManagerLoader + ProceduralParts before the fix: 9 passed, 1 failed. After the loader-scoping change: 9 passed, 1 failed.
- Combined run after the fixes (TerrainStandInTests, VesselModuleTests, KopernicusStandInTests, ModWriteOverlayHarnessTests, RasterPropMonitorTests, ModLoadCensusTests): 94 passed, 0 failed.
- Each of the four classes alone: not re-run after the fixes in this session (they were passing alone in the suite log).
- Quick tier, `dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`: ModHost.Native 414 passed, 7 skipped, 0 failed; Data 1347 passed, 0 failed; Sim 6210 passed, 1 skipped, 0 failed.
- Builds with `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Not done

- ModuleManagerLoaderTests is still failing after a ProceduralParts pair. The mechanism is not known. The "Can't find LoadingScreen type" abort is ModuleManager's own check and was not traced into its IL. The next step is an IL token scan of `ModuleManager.4.2.3.dll` for the LoadingScreen lookup, then a pair with the ProceduralParts test that touches that lookup.
- RasterPropMonitor and TerrainStand polluters were named by code reading, not by a pair that fails before the fix. A pair with the candidate class first would confirm them; the order xunit uses within a collection is not controllable from here.
- The full suite was not run (by instruction; the orchestrator runs it).
