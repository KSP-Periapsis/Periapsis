# 2002: MechJeb NodeExecutor OnFixedUpdate null (not reproduced; the fault that did occur is an OnGUI RunSimulation null)

Branch `2002-mechjeb-node-executor-null`, from `origin/experimental-native-modssupport` (533d6164, plan 1965).

## Goal and result

Goal: find out whether the two `MechJebModuleNodeExecutor.OnFixedUpdate` NREs of one earlier ascent still happen on this head, and
if so fix the null on the host side with a targeted test, then 5 clean ascents.

**Not met.** Two ascents run. Run 1 passed. Run 2 failed its harness verdict on a `NullReferenceException`, so the fix path was
entered. The fault is **not** in `MechJebModuleNodeExecutor.OnFixedUpdate`: it is `MechJebModuleStageStats.RunSimulation` reached
through `MechJebModuleCustomInfoWindow.DrawGUI` (an `OnGUI` call). The null is not named, so no fix is made and no test is added.

## Runs (scenario of plan 1965/1945)

`editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`,
the standard `-mods` list (modhost/README.md), `PERIAPSIS_MODHOST_NATIVE=1` with `PERIAPSIS_MODHOST_NATIVE_MODS` the same list,
`PERIAPSIS_MJ_DIAG=1`, `PERIAPSIS_MOD_LOG=info`, `PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_HARNESS_STALL_S=600`,
`--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`, fresh `-saves` and `-content-settings` per run, install
`KSP-modtest` (read only). Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`, 0 warnings.

| Run | Harness verdict | `modExceptions` | MechJeb NRE in `godot.log` | Notes |
|---|---|---|---|---|
| r1 | passed | 0 | none | ascent-sample at t=12401: ap 80102 m, pe 79374 m; `modExc=0` |
| r2 | **FAILED**: "the ascent raised no mod exception: 1 digested, 0 logged by a mod" | 1 digested | 1: `MechJebModuleCustomInfoWindow.DrawGUI` threw NRE in `RunSimulation` (via `StageDeltaVAtmosphereAndVac`) | fault found; see below |

Run 3 to 5 were not run: the brief stops the run series at a fault and asks for a fix, and no fix was made (see below).

Other log output in r1 and r2, not MechJeb exceptions: `PartDatabase.cfg not loaded` (FileNotFoundException, the install has no
`PartDatabase.cfg` at its root) and `KerbalEngineer` asset bundle `serialized file version 15 not handled` (a bundle warning). The
`System.Exception` lines are stack traces of those warnings from `NativeModuleProvider.Emit`. No other mod exception.

## The fault (r2)

Stack (first frames):

```
MechJebModuleStageStats.RunSimulation()
MechJebModuleInfoItems.StageDeltaVAtmosphereAndVac()
MechJebModuleCustomInfoWindow.UpdateWindowItems()
MechJebModuleCustomInfoWindow.WindowGUI(Int32)
MechJebModuleCustomInfoWindow.DrawGUI(Boolean)
MechJebCore.OnGUI()
NativeModuleProvider.RunGuiPass -> EngineRuntime.SendToAll("OnGUI")
```

The first-chance hook (`PERIAPSIS_FAULT_SITES=1`) logged no `[1945]` line in r2, so no faulting IL offset was recorded for this fault.

Census at the caught NRE (`[1965] census`, `MechJebStateProbe`):

- Last dispatch `MechJebCore` has its core, `VesselState`, part and `Planetarium.fetch` set.
- Stage stats census: 1 flight vessel, 1 dispatched, **0 with a null field**.
- Two cores seen, both with `_vessel`, `FuelFlowSimulation` set and `_task` null.
  - The **faulting core**: part unnamed (`#58935984`), state IDLE, **not listed** among the live flight parts, and its vessel
    (`#55868235`) is **a different object** from the flight vessel (`#39185882`, the other core's).
  - The other core: part `mk1-3pod`, listed, state IDLE, flight vessel.

So the faulting core belongs to a stale vessel whose part left the flight (the plan 468 stash path). Every census field is set, so
the null is inside the call chain below `RunSimulation`'s own reads (the `SetInitial`/`WorldToV3Rotated` arguments or an inlined callee,
as plan 1965 found), not a field the census reads.

## Why this is not yet a fix

- `EngineRuntime.SendToAllUnderCulture` (the `OnGUI` path) gates on `Live(b)`: enabled, not destroyed, active in hierarchy. It does not
  check the part's flight membership. `ForModules` (`OnFixedUpdate`/`OnUpdate`) gates on `part.State == ACTIVE` only. So a module of a
  part that left the flight still gets `OnGUI`, and its window's `DrawGUI` reaches `RunSimulation` on a stale vessel.
- A host fix would skip `OnGUI` for PartModules whose part is not in the live flight. That is a hypothesis, not a measurement: the
  null's own instruction is still unnamed, and a skip in the editor (where the flight list is empty) would be a regression risk. It was
  not built, so no test and no 5-run series were run on it.

## Diagnostic runs (PERIAPSIS_MJ_DIAG=1, same scenario)

- r3 and r4: harness passed, `modExceptions` 0, no MechJeb NRE. The origin probe (`[1961]`) names the editor-ship core
  (`SupplyEditorCraft`, flight id 1, not listed while the editor is open), the expected pre-flight case.
- No run since r2 has faulted, so the creator of the unnamed, IDLE, unlisted part of r2 is not known (its `[1961]` origin line was
  not captured: r2's run folder was deleted before this check). No destroy/deactivate fix is made.

## After plan 2003 (rebased onto origin; the fault came back on most runs)

| Run | Harness | Fault | Notes |
|---|---|---|---|
| r1 | failed | NodeExecutor `OnFixedUpdate` NRE and `CustomInfoWindow` `DrawGUI` NRE (2 digested) | census: unlisted core #48751381 |
| r2 | failed | `DrawGUI` NRE (1 digested) | foreign-module probe logged nothing: the faulting core is reached by `OnGUI` only |
| r3 | passed | none | origin: editor-ship core #40241689 (`SupplyEditorCraft`), not listed, not destroyed, while the editor is open |
| r4 | failed | `DrawGUI` NRE (2 digested) | census core #58989288 is the editor-ship core (`SupplyEditorCraft`, not listed): the link is by hash |
| r5 | failed | `DrawGUI` NRE (1 digested) | removal probe: `RemoveEditorShip` destroys the editor-ship core (object destroyed, 1 MechJeb core, live 0) |

Findings:
- In r4 the census's "unlisted core" is the editor-ship core. In r5 that core was destroyed by `RemoveEditorShip`, yet it still appears
  in the census (the census walks every core the probe has seen, destroyed or not). So the unlisted core is not what faults in r5; the
  dispatching core is not identified (the census's "last dispatch" does not name it).
- Refuted: a module called by a part other than its own `module.part` (r2: no `[2002] foreign` line).
- Refuted for r5: a live editor-ship core reached by `OnGUI` after removal (its `Destroyed` is set).
- Not established: which core is the dispatcher at the NRE. The stage stats census reports 0 null fields in every run.

Diagnostics added (env-gated, `PERIAPSIS_MJ_DIAG=1`, changes nothing): `[1961]` lines carry the core and part hashes (linking census rows
to origins), `[2002] foreign module` (the module-part mismatch), `[2002] removed part` (`RemoveEditorShip`, object and modules destroyed).

Further runs r6 to r8 (with the dispatch probe `[2002] dispatched`, the hashes and destroyed flags of the dispatching module, core, part,
part transform, vessel and main body): all passed, 0 exceptions. The dispatch probe was therefore never exercised by a fault. Overall
after plan 2003: 4 faults in 8 runs (r1, r2, r4, r5, all before the dispatch probe existed), so the destroyed-but-referenced object is not
identified and no fix or test is made.

**IL mapping of the NRE (the current answer; the sections above are the earlier hypotheses).** `PERIAPSIS_FAULT_SITES=1` now logs every
MuMech and MechJebLib frame of a first-chance NRE with its IL offset (`WrappedExceptions.LogMechJebFrames`). Three post-rebase runs: r1 and
r2 passed; r3 faulted with `MechJebModuleStageStats.RunSimulation +IL 496` (0x1F0) and `+IL 643` (0x283), opcode `ldarg.0` at both.
Those offsets sit right after `callvirt SimVesselManager::SetInitial` (0x1EB, 0x27E) and before `callvirt StartFuelFlowSimulationJob`
(0x1F6, 0x289). `SetInitial` reads `_vessel`; `StartFuelFlowSimulationJob` reads `FuelFlowSimulation` and calls
`BackgroundJob.StartJob` (modil, MechJebLib.dll). `StartJob` (111 bytes) sets `_task = Task.Factory.StartNew(...)`, then reads `_task`
again for `ContinueWith` (0x29), again (0x41) and again (0x57). `OnTaskCompleted` and `OnTaskCancelled` set `_task = null` on a pool thread.
The census of r3 shows `_task null` on both managers' jobs. So the NRE is the second or third `_task` read in `StartJob`, after a short
job has completed on the pool and its continuation nulled `_task`. This is a race inside MechJeb's own code (plan 1965 named it as a
possible cause), not a host object that outlives its world. The dispatch chain (core, part, vessel, body) is live (r3), as before.
A host-side fix would have to stop the job completing before `StartJob` returns, which the host does not control (the job runs on
`TaskScheduler.Default`, `LongRunning`, inside MechJebLib). Not fixed; no test; no 5-run series.

Rebased onto origin 1f46fca1 (plan 2005, WithEditorPart with the flight flag off). Post-rebase runs: r1 failed on a FAR
`FARAeroData.LoadGlobals` "Collection was modified" exception during load (not MechJeb, 1 digested); r2 passed; r3 failed on the MechJeb
`RunSimulation` NRE in `DrawGUI`. The `[2002] dispatched` line of r3 names the dispatching core #48752092 (the flight core, listed,
part mk1-3pod, IDLE): its core, part, part transform, vessel and main body are all live (not destroyed). So the destroyed-but-referenced
hypothesis is refuted for the dispatch chain. The NRE is inside the stage stats (1 dispatched, 0 null fields by the census); whether one
of the stats' own references (a manager's `_vessel` or the `FuelFlowSimulation`'s parts) is destroyed is not checked by the census.

Run folders: `C:\tmp\p2002-runs` (r1 to r3 after the rebase, r1 to r8 before). Deleted only with `Remove-Item C:\tmp\p2002-runs -Recurse -Force` at the end.

## Verdict: host data does not make the job fast (MechJeb's own race)

Test `modhost/Tests/MechJebFuelFlowJobTests.cs` (`[ModCorpusFact]`, NativeWorld, Tier Install). It builds the stock Kerbal X flight on the
pad with the MechJeb folders (`000_Harmony`, `000_ClickThroughBlocker`, `001_ToolbarControl`, `MechJeb2`), waits for the stage stats' own
job to finish, runs `Build` once, then 20 vacuum jobs through the vacuum branch of `RunSimulation` (Update, SetConditions(0, 0, 0), DVLinearThrust,
SetInitial with the core's `VesselState` through `MathExtensions.WorldToV3Rotated`, `StartFuelFlowSimulationJob`). Each job is timed with a
Stopwatch from before the start until its `_task` is seen finished; the status is `Task.Status` (the task was observed in all 20 runs).

| Run set | Jobs | Status | Exceptions | Stages | Parts | min | median | max |
|---|---|---|---|---|---|---|---|---|
| Kerbal X, vacuum, after the flight's first 10 ticks | 20 | RanToCompletion 20 | 0 | 9 | 73 | 0.63 ms | 0.78 ms | 1.83 ms (first job, JIT) |

Reading: the job is not abnormally fast. Every job completes with the full result (9 stages for the 73 parts of the craft), and the
median is under 1 ms only because the Kerbal X is a small craft. No fault and no empty result comes from host data, so no host-side fix is
made. The NRE stays MechJeb's: `StartJob` reads `_task` after `Task.Factory.StartNew`, and its `ContinueWith` continuation (on the
pool, not synchronous) nulls `_task` when a job completes before that read. A job of this size did not hit that window in 20 runs (the
`LongRunning` thread start takes longer than the job), so the race needs a job that finishes in that window. The faults of the earlier runs
came from the game's own jobs: r2's faulting core was a stale vessel's, r3 (after the rebase) a live flight core's. Neither is this measurement,
and the exact window is not measured here.

No 3-ascent run: the brief runs ascents only after a fix, and none was made. The test stays as the documented measurement.

## Next steps (not done)

1. Name the faulting instruction in the stale-vessel case: run `Build` and the vacuum job on a vessel of 1 to 3 parts (the stale stash case) and
   check whether its job finishes inside the `StartJob` window; this test can take such a vessel.
2. Test the stale-part hypothesis directly: count `OnGUI` sends to PartModules not in the flight across a run before the fault.

## Verification

- Build: `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- No code change, so the quick tier and touched-class tests were not run.
- Run folders under `C:\tmp\p2002-runs` (r1, r2) deleted at the end of the work, as the brief asks.
