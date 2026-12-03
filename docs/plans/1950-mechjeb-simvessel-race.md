# 1950: MechJeb RunSimulation NullReferenceException, the SimVessel race hypothesis (not supported; cause not named)

Branch `1950-mechjeb-simvessel-race`, from `origin/experimental-native-modssupport` (d9bb0fe7, the plan 1945 diagnostic). Committed locally, not pushed.

## Goal and result

Goal: 4 consecutive Kerbal X ascents pass (both mod-exception digests 0, orbit reached), fuel-flow max-steps 0.

**Not met.** 1 of 4 ascents passed. The `MechJebModuleStageStats.RunSimulation` NullReferenceException occurred in 3 of 4 runs. The
threading hypothesis (a SimVessel shared with, or released under, MechJeb's background job) is **not supported** by these runs: the
fault is on the main thread, raised in `RunSimulation`'s own frame, while no job is running. The null itself is still not named, so no
fix is made.

## Setup (all runs)

`editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`, the
55-entry mod list of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` the same list, `PERIAPSIS_MJ_DIAG=1`,
`PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`, fresh
`-saves` and `-content-settings` per run, install `<install>` (read only). Runs one at a time, under `C:/tmp/p1950-runs/r1` to `r4`.
Head: `godot/Periapsis.Godot.csproj` from this branch (0 warnings).

## Per-run table

| Run | Passed | `modExceptions` | First-chance NRE in a MechJeb frame (`[1950]`), IL offset | Thread (dispatch / fault) | `hit max steps` | Apoapsis / periapsis (m) |
|---|---|---|---|---|---|---|
| r1 | **yes** | 0 | none | - | 0 | 80,095.6 / 79,436.9 |
| r2 | no | 1 | RunSimulation +496 (0x1F0) | 2 / 2 | 0 | 80,155.8 / 79,461.7 |
| r3 | no | 2 | RunSimulation +496 and +643 (0x283) | 2 / 2 | 0 | 80,092.2 / 79,425.7 |
| r4 | no | 1 | RunSimulation +643 | 2 / 2 | 0 | 80,089.6 / 79,379.0 |

Every run reached orbit (apsides above 79 km). Max-steps lines are 0 in all four. Plan 1945 reproduced the NRE in 5 of 5 runs; this plan
reproduced it in 3 of 4 with the same code path, so the rate is not stable across sessions. The diagnostic in this branch only adds a weak
reference per dispatched core and reads state when a fault occurs; it does not change the simulation.

## What the diagnostic shows

- **The fault is on the main thread.** Thread 2 is the first and last dispatch thread in every run, and the faulting thread. No background
  job thread is on the stack.
- **The stack is one frame.** The unfiltered trace (`[1950] unfiltered frames`) holds only `MuMech.MechJebModuleStageStats.RunSimulation`.
  No `SimVesselManager`, `SimVessel`, `BackgroundJob` or `WorldToV3Rotated` frame appears. So the NRE is raised by `RunSimulation`'s own IL,
  or by a callee the JIT inlined into it (the frame is then absent). It is not raised inside any job or any MechJebLib method that is not inlined.
- **All stated reads are non-null at fault time.** The dispatched core, its `VesselState`, its part, `Planetarium.fetch`, both stage-stats
  managers, each manager's `_vessel` and `FuelFlowSimulation`, and each job's `_task` (null: no job running) are set or null-as-expected on
  every core seen (2 in each run).
- **Jobs are idle when the fault happens.** `_task` is null on both managers of both cores in r2 and r3, so `SimulationIsRunning` was false
  and `RunSimulation` was entered by `StartSimulation` from `TryStartSimulation` as the IL requires.

## What this rules out, from the IL (MechJeb2.dll, MechJebLib.dll, MechJebLibBindings.dll read with `docs/analysis-tools/modil`, no decompiling)

- **A `SimVessel` released while a job uses it** (the leading suspect). The job runs on a thread-pool worker
  (`BackgroundJob.StartJob`: `Task.Factory.StartNew` on `TaskScheduler.Default`, continuations on the pool). A released `SimVessel` would
  surface as an exception on the worker (caught by `OnTaskFaulted`, which does not rethrow), never as a main-thread NRE in `RunSimulation`.
  Also no job is running at the fault.
- **`ObjectPool` returning null.** `ObjectPoolBase.UseGlobal` is a static `true` (its `.cctor`), so `Borrow` takes from one global
  `ConcurrentBag`. `Borrow` returns `TryTake`'s item or `_create()` (`new SimVessel`), and `Release` calls `_reset` (`SimVessel.Clear`) before
  `Add`, so a null cannot enter the bag through `Release`.
- **`Planetarium.fetch` racing.** `WorldToV3Rotated` reads `Planetarium.fetch.rotation` (a field). `fetch` is set once in `NativeWorld`
  (`NativeWorld.cs:137`) and not written by any other stand-in path.
- **`SimVesselManager._vessel` null.** Its only writers are the constructor (`SimVessel.Borrow()`) and `SimVesselBuilder.BuildVessel`
  (`Borrow()` after `Dispose`), and `Borrow` cannot return null (above). Describe reads it as set in every core.

## What is not ruled out

- The NRE's `this`. `RunSimulation` runs on a stage-stats module of some core. Describe reads the stats of the cores dispatched through `Before`
  (2 per run). A third core, a module that never receives a dispatch, or a module on a part whose core is not the dispatched one, is not read.
  If the faulting `this` is such a module and its managers or its `VesselState` are null, all of the above holds and the probe would not show it.
- The IL offset is approximate. The JIT's offset maps to the nearest preceding IL offset. The candidate reads near +496 (0x1F0) are the
  `get_VesselState` chain, `WorldToV3Rotated` (three calls to `Planetarium.fetch`), `SimVesselManager.SetInitial` (inlined into
  `RunSimulation`) and `StartFuelFlowSimulationJob`; the candidate near +643 (0x283) is the atmosphere set-up's `SetInitial`/`StartFuelFlowSimulationJob`
  pair. None is confirmed as the null.
- A `BackgroundJob.StartJob` race exists in MechJebLib: `StartJob` reads `_task` twice (for `ContinueWith`), and `OnTaskCompleted` sets `_task = null` on a
  pool thread. It would fault inside `StartJob`, which is a MechJebLib frame and absent from the trace, so it is not what these runs show, but it is a real
  race in MechJeb's own code that a stand-in cannot fix.

## Next steps (not done)

- Probe the faulting `this`: at the first-chance fault, read every `MechJebModuleStageStats` reachable from the editor's and the flight's parts,
  not only the dispatched cores (`FlightGlobals.Vessels` parts' modules, as the `MechJebStateProbe` reflection in `NativeModuleProvider` does
  for the GUI dump). That names the null or clears this branch of the hypothesis.
- Check the stage-stats module's `Core` and `VesselState` for the faulting core, not the dispatched one.
- A fix is written only after a reading names the null.

## Verification

- Head `godot/Periapsis.Godot.csproj`: `dotnet build`, 0 warnings (run after the diagnostic change).
- Quick tier (`PERIAPSIS_KSP_INSTALL` set, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, 0 failed:
  Data 1347 passed, ModHost.Native 365 passed (7 skipped), Sim 6214 passed (1 skipped).
- `--no-incremental` builds, 0 warnings and 0 errors each: modhost runtime, modhost tests, sim, godot.
- No targeted test: no fix was made, so there is no behaviour to pin.
- Licence headers: `MechJebStateProbe.cs` and `MechJebFaultSites.cs` carry the Apache-2.0 header (unchanged).
- Scratch runs: `C:/tmp/p1950-runs/r1` to `r4`, deleted at the end of the plan.
