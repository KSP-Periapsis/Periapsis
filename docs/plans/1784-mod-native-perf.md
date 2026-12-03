# Plan 1784: the native mod layer's per-frame cost and the flight freeze

**Status:** done on branch `mod-native-perf`, squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.
**Follows:** plan 1781 (the native layer on by default). Its Outcome measured 69 ms against 6 ms of frame CPU with the layer on, and an intermittent freeze.

## Problem

Pad-idle, all 51 mod folders of `KSP-modtest` (a copy), Kerbal X, `--max-fps 30`, `PERIAPSIS_FRAME_PROF=1`:
the layer on cost far more per frame than the layer off. The target was under 2x of the off run.

## Findings (measured with the per-mod profile of this plan)

- **The biggest cost was not the mods' code.** `tick.science` (the step that runs the mod layer) was 18 ms of a frame. The per-mod message scopes
  (`mod <assembly> <message>`, added here) summed to about 2 to 3 ms: the mods' `Update`, `FixedUpdate`, `OnGUI` bodies are cheap.
- **Flat terrain was re-measured every frame.** `NativeWorld.EnsureTerrainCore` re-ran `PQS.PeriapsisMeasureRange` whenever the stand-in's
  `radiusMax == radiusMin` (every body with no terrain). That method samples the host's height on a 1-degree grid, 360 x 180 = 64,800 calls, each
  boxing a `double`. With the stock bodies this was the frame's 2.4 MB of allocation and about 4.4 ms of `np.bodies`.
- **Per-message overhead in `EngineRuntime.Send`.** Each call concatenated `type.FullName + "." + name` twice, read `Assembly.GetName()` (an
  `AssemblyName` allocated per call), and `_failing.Remove` ran on every successful call. With 955 behaviours and four messages a frame that is
  several thousand small allocations per frame.
- **Tick scans.** Every behaviour was tested with `activeInHierarchy` (a walk of its parents) for every message, including messages it does not
  have; the `Start` test built a string per behaviour per frame; the `IEngineTickable` pass scanned the components of all 4,513 objects each frame.
- **Freeze.** Not reproduced in this plan's runs (see the table). A parent cycle is the likely shape (plan 1781's freeze spun in `Live` ->
  `activeInHierarchy`). Nothing found that writes a cycle on this path; a depth guard was added instead.

Object and behaviour counts in pad-idle (constant over the run, `mod.gameobjects` mean equals worst): 4,513 GameObjects, 955 behaviours,
3 to 4 coroutines. They did not grow, so the 6.4 GB working set is not a growing hierarchy in this scenario (the layer-off run has the same 6.4 GB).

## Change

- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`:
  - `MessageCache.Slot(type, name)`: the method, the `type.name` phase string and the assembly name, made once per (type, message). `Send` uses it.
  - `Send`: `_failing.Remove` only when `_failing` is not empty.
  - `Tick`: the `Start` activity test runs only for a behaviour not yet started; `FixedUpdate`, `Update`, `LateUpdate` test the message first
    (`MessageCache.Find`) and the activity after it; the phase string is a constant.
  - The `IEngineTickable` pass iterates the components attached as tickable (`Attached` -> `_tickables`, pruned of destroyed ones) instead of
    scanning every object's components. Order is the attach order, not the object order (no test depended on the old order).
  - `SendToAll` (OnGUI): the message test before the activity test.
  - Profile only (`PeriapsisScopeSink`, set by `NativeWorld` while the frame profiler runs): the time of each message per mod, one
    `mod <assembly> <message>` scope per frame, and `mod.gameobjects`, `mod.behaviours`, `mod.routines`, `mod.destroy-queue` counts.
- `modhost/Stubs/Assembly-CSharp/World.cs` (`PQS`): `PeriapsisMeasuredWith`, the terrain hook the range was measured with. `PeriapsisMeasureRange`
  records it.
- `modhost/Runtime/NativeWorld.cs`:
  - `EnsureTerrainCore` measures a flat stand-in once per hook (`!ReferenceEquals(pqs.PeriapsisMeasuredWith, hook)`), not every frame.
  - The profile sink is set in the constructor when the frame profiler is enabled.
- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `GameObject.activeInHierarchy` stops after `MaxHierarchyDepth` (512) parents, reports the
  object once (`Debug.LogError`) and returns false. This is the freeze's guard: a parent cycle no longer spins the main thread.
- `modhost/Runtime/NativeModuleProvider.cs` `Step`: `np.*` profile sections (links, bodies, vessel poses/state, resources, temps, mass,
  engines, scene events, world tick, aero, autopilot, contracts, heat, gui). Profile only: a Mark is zero and a Lap does nothing while the profiler is off.

## Measurements

Pad-idle, all mods (51 folders, `-mods`), Kerbal X, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`, temp saves and settings, one run each.
`frameTimeMeanMs` includes the loading frames (the first frames take seconds while the mods load: `frameTimeMaxMs` 8,600 and 10,800 ms in the two layer-on runs read), so the steady figures are the uncapped wall mean and the profile's after-warm-up scopes.

| | layer off | layer on, plan 1781 build | layer on, this plan |
|---|---|---|---|
| `frameTimeMeanMs` (incl. load frames) | 4.75 | 61.5 (69.2 in 1781) | 57.8 (`--max-fps 30`); 36.8 uncapped |
| steady wall mean, uncapped (`wallFrameMeanMs`) | 16.7 | not measured | 23.7 |
| `session-step` (ms per frame, after warm-up) | 1.1 (1.7 uncapped) | 19.4 | 11.5 |
| `tick.science` (the mod layer's step) | 0 | 18.4 | 11.5 |
| `np.bodies` (body mirroring) | - | - | 4.4 to 0.1 |
| `np.world-tick` (the mods' messages, the engine tick) | - | 5.9 | 1.9 |
| `alloc.KiB-per-frame` | 112 | 2,331 | 1,671 |
| `gc.gen0` collections per frame | 0.03 | 0.6 | 0.47 |
| `frameTimeMaxAfterWarmupMs` (uncapped) | 7.8 | 36.6 (capped) | 33.5 |
| `framesOver50msAfterWarmup` | 0 | 0 to 1 | 0 |
| `modExceptions.total` | none | 1,489 to 2,190 | 1,489 |

Steady wall time with the layer on is 1.42x the off run (23.7 against 16.7 ms, uncapped), inside the 2x target.
The layer-on CPU frame figure is not inside 2x. The CPU frame figure of the
layer on is not yet under 2x: about 11.5 ms of step, 3.6 ms of pose nodes, 2.1 ms of mod renders, 1.9 ms of the mods' messages, 1.7 ms of aero,
1.6 ms of GUI, and the rest in the unmeasured parts of the frame. Off is 1.7 ms of step.

Load: the first frames of a layer-on run take seconds (the mods' loading and their JIT: `jit.compile-ms` 2,286 to 2,616 ms over the run against 733
ms off; the warm-up of `JitWarmup` 25.7 to 30 s of background time against 16.4 s off). This plan did not change loading.

Per-mod top costs (ms per frame, mean, after warm-up, layer on, before this plan's fixes unless noted; `mod <assembly> <message>`):
SCANsat Update 0.22, KerbalEngineer Update 0.21, MechJeb2 FixedUpdate 0.19, Assembly-CSharp (stock) Update 0.17 and FixedUpdate 0.16,
Scale Update 0.15, KerbalEngineer OnGUI 0.13, ContractConfigurator Update 0.11, ModularFlightIntegrator FixedUpdate 0.06, MechJeb2 OnGUI 0.05.
Sum of all `mod` scopes is about 2 to 3 ms per frame: the mods' own code is not the cost.

Exceptions (not fixed here): `TweakScale.Update` (480 in the run), `Kopernicus SinkingBugFix.FixedUpdate` (240), `ModuleRestockLaunchClamp.LateUpdate`
(180), and several Kopernicus `Update`s with `TypeLoadException` or `MissingFieldException`. Each is muted after 60 frames per behaviour; with
hundreds of parts the mute is per instance, so the exception count stays in the thousands. Its cost is small now (counted, logged 20 times per key).

## Freeze

Five layer-on pad-idle runs completed (300 frames each, the scenario's length; a 3,000-frame run needs a harness change, not done here): four
with the hot-path fixes at various stages, the last uncapped and after the depth guard. None froze. Only the last one ran after the guard; the
"three runs x 3,000 frames" of the brief was not done. The 1781 freeze was not reproduced, so its cause is
not confirmed. The guard turns a parent cycle into one logged error and an inactive object; the cycle would still be a bug, and the error names it.

## Tests

- `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` quick tier: 106 passed, 0 failed.
- Solution quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) on the rebased tree: Data 1318 passed, ModHost.Native 106
  passed, Sim 6187 passed and 1 skipped (three `Passed!` lines, 0 failed).
- Build warnings: `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Outcome

Steady wall time with the native layer on is 1.42x the off run (uncapped, 23.7 against 16.7 ms), inside the 2x target. Frame CPU is not
yet inside 2x: the layer's step still costs about 11.5 ms (1.7 ms off) and the frame's allocation is 1.7 MB (112 KB off). The first frames of
a layer-on run take seconds while the mods load (not changed here). The freeze was not reproduced (four 300-frame runs); a depth guard on the
parent walk turns a cycle into one logged error. Causes found: the flat terrain re-measured every frame (64,800 hook calls per flat body per
frame; `np.bodies` 4.4 ms and most of the allocation), per-call string and `AssemblyName` building in `Send`, and the per-frame scan of every
object's components for `IEngineTickable`. The mods' own code is 2 to 3 ms of the frame.
