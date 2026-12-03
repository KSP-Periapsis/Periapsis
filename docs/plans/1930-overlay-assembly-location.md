# 1930: the overlay's game assembly is a file that exists (regression of plan 1925)

**Branch:** `1930-overlay-assembly-location`, from `origin/experimental-native-modssupport` (2dde1afb). Committed locally, not pushed.
**Builds on:** plan 1925 (`AssemblyLocation` answers the overlay path), plan 1912 (`ModWriteOverlay`).

## Problem

Plan 1925 made `Assembly-CSharp`'s `Assembly.Location` point into the run's write overlay
(`<saves>-mod-overlay\KSP_x64_Data\Managed\Assembly-CSharp.dll`), so that KSPe and KSP Recall see the overlay as their origin. The overlay
holds only the mod folders' non-content files and `Physics.cfg`, so on a fresh run that file does not exist. ModuleManager's
`ModListGenerator.GenerateModList` reads the game's version with `FileVersionInfo.GetVersionInfo(Assembly.Location)`, which threw
`FileNotFoundException` on the patch thread. The head then showed a `ModuleManagerFatalError` dialog over the screen.

Reproduction: `-harness map -site orbit`, the full 55-folder mod list of plan 1891, fresh `-saves` and `-content-settings`, on 2dde1afb.
`godot.log` has the warning `[ModuleManager] The patching thread threw an exception: System.IO.FileNotFoundException:
<run>\saves-mod-overlay\KSP_x64_Data\Managed\Assembly-CSharp.dll`.

### Second finding: KerbalAlarmClock OnGUI NullReferences (a stand-in gap)

The same run muted `KerbalAlarmClock.KACFlight.OnGUI` after ten frames of `NullReferenceException`. The stack's top frame was
`KerbalAlarmClock.KerbalAlarmClock.DrawNodeWarpButton`. Its IL (read with `docs/analysis-tools/modil`, metadata and IL bytes only) projects a
point through `PlanetariumCamera.Camera` (`call PlanetariumCamera::get_Camera`, then `callvirt UnityEngine.Camera::WorldToScreenPoint`). The
stand-in's `PlanetariumCamera.Camera` was `=> null`; the game's is never null in the map view. The stand-in `UnityEngine.Camera` already
implements `WorldToScreenPoint` from a projection, so the fix returns one.

## Fix

1. **A read-through for the one file a stub hands out** (`modhost/Stubs/Assembly-CSharp/ModWriteOverlay.cs`, `ReadThrough`). A mod's
   `System.IO` reads cannot be intercepted one by one (plan 1912), so the redirect happens where a stub names a path. `ReadThrough(install,
   relativePath)` returns the overlay's path for that file under a protected install, and copies the install's own bytes into the overlay the
   first time (only when the overlay does not hold it; the install is only read). Without a protected install, or when the mods see the install,
   it returns the install's path. Writes still go to the overlay (`ModsRootOr` is unchanged).
2. **`Assembly-CSharp`'s location goes through it** (`modhost/Stubs/Assembly-CSharp/AssemblyLocation.cs`). The walk up from it still finds the
   overlay's `GameData` (KSPe's origin check, plan 1925's change 3), and now the file is there.
3. **`PlanetariumCamera.Camera` is a camera the layer makes** (`modhost/Stubs/Assembly-CSharp/World.cs`), not null. Its pose is the origin: the
   map's own pose is not modelled, so the node buttons' screen positions are not the game's, but nothing throws.

Nothing else changes.

## Tests

- `modhost/Tests/ModWriteOverlayHarnessTests.cs`:
  - `Plan_1930_a_fresh_overlay_resolves_the_game_assembly_to_an_existing_file`: a fake install under `CorpusCopy.RunRoot`; the location exists,
    is not under the install, and holds the install's bytes.
  - `Plan_1930_the_map_camera_is_never_null_so_the_node_buttons_can_project_through_it`.
  - `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter ModWriteOverlayHarnessTests`: 5 passed (the 3 earlier tests too).
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install:
  three `Passed!` lines, 0 failed: Data 1335; ModHost 345 passed, 7 skipped; Sim 6207 passed, 1 skipped.
- Builds with `--no-incremental`: `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Harness evidence

All runs: `-harness map -site orbit`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the same 55-folder list,
`--max-fps 30 --audio-driver Dummy --log-file <run>/godot.log`, fresh `-saves` and `-content-settings` per run, run folders under
`C:\tmp\p1930-runs`, `PERIAPSIS_HARNESS_STALL_S=600`. The install is `KSP-modtest` (read only).

| Run | Code | `FileNotFoundException` on the overlay's Assembly-CSharp | `ModuleManagerFatalError` | ModuleManager logs (MMPatch.log + ModuleManager.log lines) | `modExceptions` total | `NullReferenceException` lines (all mods) |
|---|---|---|---|---|---|---|
| base2 | 61ef05e3 (before plan 1925) | 0 (its one `FileNotFoundException` is the known `PartDatabase.cfg` warning) | not in the log | 395 + 948 = 1343 | 14 | 15 (KerbalAlarmClock and TweakScale) |
| repro | 2dde1afb (plan 1925) | **1** (on the overlay path; plus the `PartDatabase.cfg` warning) | not in the log | not counted | not counted | yes (KerbalAlarmClock muted) |
| fix1 | this branch | 0 (only the `PartDatabase.cfg` warning) | not in the log | 395 + 948 = 1343 | 4 | 4 (all TweakScale) |

"Not in the log" means the string `ModuleManagerFatal` does not appear in `godot.log`; the dialog itself was not seen (the run is headless).

The four exceptions of fix1 are all TweakScale's coroutines (`PrefabDryCostWriter`, `TweakScaleCompanion` `SanityCheck` for Waterfall, FS and
KIAS): the plan 1917 open list, not a stand-in gap this plan touched. The baseline's 14 include the KerbalAlarmClock ones.

**KSP-modtest snapshot** (size and mtime of all 13,042 files before the first run, after the map runs and after the partial ascent run): 0 changed, 0 added, 0 removed.

## MechJeb ascent check (not complete)

`-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent`, the full list, this branch (`ascent1`). The run was stopped by its
PID at UT 12305 (about 630 s into the ascent sample; the scenario ran far slower than real time on the shared machine and would have taken
hours more). Its harness JSON was therefore not written, so the exception count is read from the log:

- No `FileNotFoundException` on the overlay's Assembly-CSharp, no `ModuleManagerFatal`, no KerbalAlarmClock NullReference.
- **Not 0 mod exceptions.** Two `MechJebModuleCustomInfoWindow` NullReferenceExceptions in `DrawGUI` (`MuMech.MechJebModuleStageStats.RunSimulation`,
  called from `StageDeltaVAtmosphereAndVac`), and the plan 1917 list (TweakScale). The 1925 doc recorded 6 to 7 exceptions for this ascent on
  its code; this plan does not change MechJeb code, and the stand-in cause of the `RunSimulation` null is not identified (not investigated).

## Open

- The MechJeb ascent check is not finished: 0 mod exceptions is not met (the `RunSimulation` null above). Its cause is open.
- The TweakScale exceptions (the map run's four) are the plan 1917 open list, not in this plan.
- Baseline (61ef05e3) ascent not run, so the MechJeb exception is not compared with the pre-1925 code.
