# 1945: MechJeb RunSimulation NullReferenceException on the Kerbal X ascent (diagnosed to the instruction; not fixed)

Branch `1945-mechjeb-runsimulation-null`, from `origin/experimental-native-modssupport` (f273c9ce, the 1e-8 threshold of plan 1946).

## Goal and result

Goal: 4 consecutive Kerbal X ascents pass (both mod-exception digests 0, orbit reached).

**Not met.** 0 of 5 ascents passed. The `MechJebModuleStageStats.RunSimulation` NullReferenceException reproduced in 5 of 5 runs (one
per run, plus one extra in r4). The null is located to one instruction of `RunSimulation` (the `SetInitial` call) and every reference that
call chain reads was non-null in the instrumented runs. The null itself is not identified, so no fix is made.

## Setup (all runs)

`editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`, the
55-entry mod list of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1` with `PERIAPSIS_MODHOST_NATIVE_MODS` the same list, `PERIAPSIS_FAULT_SITES=1`,
`PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`, fresh `-saves` and `-content-settings` per
run, install `<install>` (read only), `-mod-log info`. All runs under one scratch folder, one at a time. The head is `godot/Periapsis.Godot.csproj`,
0 warnings after each diagnostic change.

## Per-run table

`PERIAPSIS_MJ_DIAG=1` is set in every run (it is the diagnostic). Threshold: r1 was built before the rebase, so it ran the plan 1940 value (1e-12);
r2 to r5 ran f273c9ce (1e-8). Counts are from `godot.log` (`hit max steps`, `threw an exception`, `[1945] first-chance` lines) and
`harness-editor-part-mods.json`.

| Run | Threshold | Passed | `modExceptions` | MechJeb-logged (`threw an exception`) | `hit max steps` | First-chance NRE in a MechJeb frame, IL | Apoapsis / periapsis (m) |
|---|---|---|---|---|---|---|---|
| r1 | 1e-12 | no | 1 | 1 (DrawGUI, `RunSimulation`) | 0 | not logged (hook added after r1) | 80,110.9 / 79,391.8 |
| r2 | 1e-8 | no | 1 | 1 | 0 | `RunSimulation` +643 (0x283) | 80,091.4 / 79,386.0 |
| r3 | 1e-8 | no | 1 | 1 | 0 | `RunSimulation` +496 (0x1F0) | 80,093.6 / 79,384.7 |
| r4 | 1e-8 | no | 2 | 2 | 0 | `RunSimulation` +496 (twice) | 80,164.6 / 79,469.5 |
| r5 | 1e-8 | no | 1 | 1 | 0 | `RunSimulation` +496 | 80,095.8 / 79,411.3 |

Every run reached orbit (apsides above 79 km, the ascent's apoapsis well above the atmosphere); the failure is the exception digest alone.
The `hit max steps` count is 0 in all five, so the plan 1940 FuelFlowSimulation issue did not recur at 1e-8 or 1e-12 here (4 runs per arm
of plan 1940 is still the evidence for the threshold change; this run adds 4 more at 1e-8, all with 0 max-steps lines).

## What the diagnostic shows

Two diagnostics were added (both env-gated, read only, changing no state):

- `modhost/Stubs/Assembly-CSharp/MechJebStateProbe.cs` (`PERIAPSIS_MJ_DIAG=1`): before each MechJeb module call (`OnFixedUpdate`/`OnUpdate` in
  `World.ForModules`, and the `OnGUI` send in `NativeModuleProvider.GuiPass`), it records the module's part, the part's vessel, the vessel's main
  body and atmosphere flag, the vessel's part count and any null part entries, and logs one `[1945]` line when one is null. **In no run did it
  log a null**: at every MechJeb dispatch the core's part, vessel, main body and part list were set. So the plan 1940 candidates
  (`ComputerModule.get_Vessel`, `Vessel.mainBody` at 0x18, `CelestialBody.atmosphere` at 0x43) are not what fails in this build.
- `modhost/Runtime/MechJebFaultSites.cs` (first-chance hook, installed in `NativeModuleProvider.EnsureWorld` under the same variable): on
  `AppDomain.FirstChanceException`, a `NullReferenceException` with a MechJeb frame is logged with its faulting instruction
  (`NativeModuleProvider.FaultSite`) and `MechJebStateProbe.Describe()`. This runs before MechJeb's own catch, so it sees the IL offset the
  logged text hides.

The first-chance line names `MuMech.MechJebModuleStageStats.RunSimulation` at IL 0x1F0 in r3 to r5 (the offset after the call at 0x1EB,
`callvirt MechJebLibBindings.FuelFlowSimulation.SimVesselManager::SetInitial`; the arguments are `WorldToV3Rotated` of `VesselState` fields).
r2 named 0x283 (after the `WorldToV3Rotated` call at 0x279, the `StartFuelFlowSimulationJob` chain's argument). Both are reads of
`VesselState` and `Planetarium.fetch` through `MathExtensions.WorldToV3Rotated` (inlined into `RunSimulation`, so its frame is absent).

`Describe()` at each fault, all **set**: the last dispatched `MechJebCore`, its `VesselState`, its `part`, `Planetarium.fetch`, the stage stats
module's `Core`, `_vesselManagerVac` and its `_vessel`, and `_vesselManagerAtmo`.

Reads checked against the IL (MechJeb2.dll, MechJebLib.dll, MechJebLibBindings.dll, via `docs/analysis-tools/modil`, IL only, no decompiling):

- `WorldToV3Rotated`: `Planetarium.fetch.rotation` then `QuaternionD` and `Vector3d` value-type operations. No other reference.
- `SimVesselManager.SetInitial`: `this._vessel.SetInitial(...)`; `SimVessel.SetInitial` stores four fields into `this`.
- `_vessel` is written only in the manager constructor (`SimVessel.Borrow()`) and in `SimVesselBuilder.BuildVessel` (dispose, then `Borrow()`).
  `ObjectPool.Borrow` (`ConcurrentBag` per thread, else `_create`) cannot return null under the IL.
- `_vesselManagerVac`/`_vesselManagerAtmo` are written only in the `MechJebModuleStageStats` constructor.
- No mod DLL in the install writes `Planetarium::fetch` (a scan of all 116 DLLs under `GameData`; the stand-in writes it once in `NativeWorld`).

So the null is not one of the reads the trace names, although each was checked at fault time. Open possibilities, none tested:
(a) the fault is not at the callvirt but inside an inlined callee whose frame the stack walk drops (the mapping of native to IL offset in an
inlined region is approximate); (b) a read in the stand-in's own `VesselState` or `Planetarium` implementation (`GameHooks` paths reached through
the stubs) that the IL of MechJeb does not show; (c) a race between the BackgroundJob worker (`StartFuelFlowSimulationJob`) and the main thread
over `SimVessel` pooling (`ObjectPool` is per thread, `SimVessel.Dispose` returns an object another manager may still reference).

## Next steps (not done)

- (c) first: a probe that checks `SimVessel` identity and pool ownership at `SetInitial` (whether the vessel object was disposed by
  `BuildVessel` or `Release` while the same manager still holds it), since the job runs on another thread.
- Then read the stand-in's `VesselState` and `Planetarium` paths that `RunSimulation` reaches, for a value that can be null.
- A fix is written only after a reading names the null.

## Verification

- Godot head `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors after the last change (`dotnet build`).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`), modhost tests, and `--no-incremental` builds: **not run** in
  this plan (no fix; the diagnostic is env-gated and changes no state). A targeted test for the fix was not written for the same reason.
- Licence headers: `MechJebStateProbe.cs` and `MechJebFaultSites.cs` carry the Apache-2.0 header.
- Scratch runs: `C:/tmp/p1945-runs/r1` to `r5`, deleted at the end of the plan.
