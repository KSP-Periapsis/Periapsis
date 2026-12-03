# 1941: the 55-mod frame cost with the configs loaded, and the harness mod-set footgun

**Status:** branch `1941-mod-frame-cost-with-configs` (worktree from `origin/experimental-native-modssupport` at `e172c43f`). Two code changes and one measurement. Not pushed. The launch goal is **not met**: see section 3.

## Goal (from the brief)

1. A harness run that names the native mods (`PERIAPSIS_MODHOST_NATIVE_MODS`) without `-mods` loaded the mods' DLLs and none of their configs, and nothing said so (plans 1927 and 1932 measured it; plan 1938 found it). Make the head use the native list as the mod set when `-mods` is absent, and log which list it used; refuse the start when the two lists name different mods.
2. With the configs loaded (plan 1938), 55 mods cost 22.3 ms a frame on the pad and 39.0 ms in a launch (59 of 750 frames over 50 ms). Split the cost per mod and per host phase, fix what is ours without changing what the mods see, and name what is the mods' own work. Goal: launch uncapped mean under 25 ms and 0 frames over 50 ms after warm-up; mod exceptions 0 in pad and launch; MechJeb ascent still reaches orbit.

## 1. The footgun (done)

- **Selection (`data/Content/ModSelectionSource.cs`, pure).** `Choose(-mods, PERIAPSIS_MODHOST_NATIVE_MODS, enabled set)`:
  - `-mods` and the native list equal (as sets, case-insensitive): the set, source `-mods (the same list as PERIAPSIS_MODHOST_NATIVE_MODS)`.
  - `-mods` and the native list differ: refused (`Error` names both lists).
  - only `-mods`: that set. Only the native list: that set, source `PERIAPSIS_MODHOST_NATIVE_MODS (no -mods)`. Neither: the enabled set the player left.
  - a blank native list is the same as unset.
- **Head (`godot/Scripts/Boot/BootFlow.Mods.cs`, `BootFlow.cs`).** `ApplyModsArgument` returns false on a refusal; the boot quits with exit 2 and the error text in the log. The boot line now reads `Mods loaded: <set> (from <source>)`.
- **Tests.** `tests/Periapsis.Data.Tests/ModSelectionSourceTests.cs`: 8 tests (native list alone, `-mods` alone, equal lists in another order and case, different lists refused with both names, neither given, blank native list, `-mods ""` with a native list, the enabled set not read when a list is given). Data tests `ModSelectionSource` + `ModSet`: 19 of 19 passed.
- **README.** `godot/README.md`, Harness section: "Mod set of a run (plan 1941)".

## 2. Measurements

Machine shared with other agents: 0 to 4 other Godot processes were running during the runs (`tasklist`, counted before each run; the note is per run in section 2.3). Uncapped: `--max-fps 0` (Godot's own zero, no cap) and `vsync: false`, `maxFps: 0` in the run's `-game-settings`. `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` both the 55 names of plan 1891 (55 items: 54 commas), install `KSP-modtest` (read only), fresh `-saves` and `-content-settings` per run, all runs under `C:\tmp\p1941-runs`, one at a time. Base = `origin/experimental-native-modssupport` (`e172c43f`), branch = this branch. The branch differs from the base only in the footgun change and the two performance changes of section 3.

### 2.1 Frame time (mean after the 150-frame warm-up; frames over 50 ms after warm-up; mod exceptions)

| Scenario | Run | Base `e172c43f` | Branch (after 3) |
|---|---|---|---|
| pad-idle (150 frames after warm-up) | r1 | 23.59 ms, 0 of 150 over 50 ms, 0 exc | 21.26 ms, 0 of 150, 0 exc |
| pad-idle | r2 | not run (time) | not run (time) |
| launch (750 frames after warm-up) | r1 | 27.69 ms, 9 of 750, 0 exc | 24.82 ms, 1 of 750, 0 exc |
| launch | r2 | 34.16 ms, 87 of 750, 0 exc | 29.04 ms, 18 of 750, 0 exc |
| launch, mean of 2 | | **31.0 ms**, 48 of 750 over 50 ms | **26.9 ms**, 9.5 of 750 over 50 ms |

Pad run with the branch before the changes (`branch-pad-r1`, same code as base): 33.10 ms, 5 of 150 over 50 ms. Launch before the changes (`branch-launch-r1`): 27.03 ms, 2 of 750. These show the run-to-run spread on this machine (base launch 27.7 to 34.2 ms). Compare ratios only, within one pair of runs.

Denominators: pad-idle is 300 frames (150 after warm-up); launch is 900 frames (750 after warm-up).

**Pad r2 and base pad r2 were not run:** the time for the pad pair went to the launch profile runs below. The pad figure above is one run per side.

### 2.2 Profile: where the launch frame goes (branch before the changes, `PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_FRAME_PROF=1`)

Laps are a wall-clock cost of their own, so these numbers are for ranking. Frame mean with the laps on: 22.6 ms. Means per frame after warm-up.

| Lap (ms a frame) | Mean | What it is |
|---|---|---|
| `session-step` | 15.37 | the sim step |
| `tick.science` (the external-module tick) | 14.31 | the whole mod host step |
| `ext.provider-step` | 12.05 | the provider's step (contains `np.world-tick`) |
| `np.world-tick` | 7.32 | the mods' messages and the part tick |
| `mod.phase.fixed-update-loop` | 3.50 | every `FixedUpdate` (stage and message dispatch) |
| `mod.phase.update-loop` | 2.43 | every `Update` |
| `mod.phase.late-update-loop` | 0.60 | every `LateUpdate` |
| `mod.phase.start-check` | 0.55 | `Start` for behaviours not yet started |
| `pose-nodes` | 5.32 | the head's pose writes (not the mods) |
| `mod-renders` | 3.03 | `ModRenderNodes.Update`: `RenderObjects()` rebuilt on every step |
| `np.gui` (the GUI pass) | 3.69 | `np.gui.end-pass` 2.35 (the canvas scan), `np.gui.onGUI-send` 1.18 |
| `ext.host.save-state` | 1.05 | 70 hosts a frame, 15 us each |
| `hud-update` | 1.44 | the head's HUD (not the mods) |
| `gc.pause-ms-of-last-collection` | 1.95 | GC pauses, the allocation below |

**Per mod (the message scopes, the sum of every `mod<Assembly><Message>` scope):** 4.17 ms a frame across 68 keys. The top mods, ms a frame:

| Mod (scope) | Mean ms a frame | Note |
|---|---|---|
| FerramAerospaceResearch `FixedUpdate` | 1.04 | the mod's own work |
| MechJeb2 `OnGUI` | 0.46 | the mod's own work |
| MechJeb2 `FixedUpdate` | 0.37 | the mod's own work |
| KerbalEngineer `Update` | 0.22 | the mod's own work |
| SCANsat `Update` | 0.16 | the mod's own work |
| KerbalEngineer `OnGUI` | 0.11 | the mod's own work |

Most of the 14.3 ms is not a per-mod message: the four phase loops hold about 7 ms of dispatch, and the named per-mod messages are 4.2 ms of it. The rest of the dispatch is ours.

**Allocation (`PERIAPSIS_FRAME_PROF=alloc`, same run shape):** 2,180 KiB a frame in a launch with the mods (1,615 KiB in plan 1927's run). `tick.science` 1,854 KiB, `ext.provider-step` 1,283 KiB, `np.world-tick` 989 KiB, `ext.host.save-state` 511 KiB, `np.gui` 234 KiB, `hud-update` 140 KiB (not the mods).

### 2.3 Per run notes

- Other Godot processes were running before most runs (0 to 4). No run was stopped by pattern; each was a foreground launch of one PID that exited with exit 0.
- The branch runs before the changes were with the footgun fix only (so they used `-mods` and the native list, same as the base).

## 3. The changes (what the mods see is unchanged)

1. **The message lookup per behaviour (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`).** The tick's `FixedUpdate`, `Update` and `LateUpdate` loops asked `MessageCache.Find(type, name)` for every started behaviour in each loop: a locked lookup on a `(Type, string)` key, about 12,000 a frame with 2,916 behaviours. `MessageCache.FlagsOf(type)` answers the same three (and `OnGUI`) questions once per type, keyed by the type. The method search is the same `Find`. Test: `modhost/Tests/MessageFlagsTests.cs` (2 tests; the flags equal `Find` for four types including an inherited method, and repeat calls return the same object).
2. **The canvas scan (`modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`, `Objects.cs`, `EngineRuntime.cs`).** The GUI pass copied the object list (7,034 objects) and asked each for its `Canvas` every pass. `CanvasCandidates` keeps the objects that carry a Canvas, rebuilt only when `GameObject.ComponentVersion` changes (bumped on every object made or dropped and every component added, replaced or detached). The pass still checks each candidate's own state (active, enabled, root canvas) as before. The version counter is public, because the UI stub is another assembly.

Targeted tests: `Periapsis.ModHost.Native.Tests` filter `MessageFlagsTests|CanvasLayoutTests|CanvasUiTests|WrapCacheTests|NativeModDefaultTests`: 22 of 22 passed.

### 3.1 Before and after (the changes only; ms a frame, launch)

The laps run was not repeated after the changes, so the size of what they removed is not measured (the targets were the canvas scan, `np.gui.end-pass` 2.35 ms, and the per-behaviour lookups inside the phase loops). The frame means in section 2.1 are the measured result: launch 26.9 ms mean over two runs against 31.0 ms for the base, 0.87 times. That is one pair of runs on a shared machine; it is not a clean before/after of each change.

## 4. The goal, and what is left

- **Launch uncapped mean under 25 ms: not met.** Two runs: 24.8 ms and 29.0 ms. **0 frames over 50 ms after warm-up: not met** (1 and 18 frames). The base is 27.7 and 34.2 ms with 9 and 87 frames over 50 ms.
- **Mod exceptions 0 in pad and launch: met** (`modExceptions.total` 0 in every run).
- **MechJeb ascent reaches orbit: met. Zero mod exceptions in the ascent: not met, on base as well.** `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, the same run on both builds, one each (`mechjeb-ascent-2`, `base-mechjeb-ascent`):

  | Build | Apoapsis | Periapsis | Mod exceptions | Check |
  |---|---|---|---|---|
  | base `e172c43f` | 80,115 m | 79,394 m | 1 (`MechJebModuleNodeExecutor` `OnFixedUpdate` NullReferenceException) | failed on the exception |
  | branch | 80,119 m | 79,420 m | 2 (`MechJebModuleCustomInfoWindow` `DrawGUI` to `MechJebModuleStageStats.RunSimulation`, NullReferenceException) | failed on the exception |

  Both are MechJeb's own code throwing inside its NullReference paths (the stage delta-v readout is `remainingDv=NaN` in the samples). The exception's site differs between the two runs, which says the timing of the window that reads it differs run to run; one run each is not enough to say whether the branch adds one. Plan 1927's ascent was 0 exceptions on an older base, so this is a MechJeb-side issue the harness now shows, not a fix in this plan. Not investigated further.

Remaining cost, named (ms a frame, the laps run; the changes above were not measured after they landed):

1. **`mod-renders` 3.03 ms (ours).** `ExternalModules.Provider.RenderObjects()` is rebuilt on every provider step (`_rendersDirty = true` in the step, `NativeModuleProvider.cs` near line 1985), so `ModRenderNodes.Update` never sees the same list. Each rebuild calls `GetComponentInParent<Part>()` and `mesh.vertices` for every renderer of the world. Next step: keep the owner of each renderer across steps (its parent does not change) and re-read only the transforms, or dirty the list only when a renderer's transform or mesh changed.
2. **`ext.host.save-state` 1.05 ms and 511 KiB a frame (ours).** `NativePartHost.SaveState` builds the field text of every module of every host (`FieldsText`, a `ConfigFile` and `ConfigWriter` per host per frame) to see whether the saved state changed (plan 1867). Cheaper: compare the fields without the text (same answer, no allocation). Not done here.
3. **The dispatch remainder (ours).** `mod.phase.fixed-update-loop` 3.50 ms of which the named `FixedUpdate` messages are about 1.6 ms, `mod.phase.update-loop` 2.43 ms of which the named `Update` messages are about 0.6 ms. The rest is the per-behaviour loop, `_started` and `Live` checks and the part host's stage and message calls. Not split further.
4. **The provider's step residual, about 4.7 ms (ours, not named by a lap).** `ext.provider-step` 12.05 minus `np.world-tick` 7.32. Not named: a lap around each of the provider's `Step` sections is the next measurement.
5. **`np.gui.onGUI-send` 1.18 ms and the OnGUI sends (mostly the mods').** MechJeb2 `OnGUI` 0.46 ms, KerbalEngineer `OnGUI` 0.11 ms; the rest is the send loop over 2,916 behaviours.
6. **The mods' own work:** FerramAerospaceResearch `FixedUpdate` 1.04 ms, MechJeb2 `FixedUpdate` 0.37 ms and `OnGUI` 0.46 ms, KerbalEngineer `Update` 0.22 ms, SCANsat `Update` 0.16 ms. These are the mods' messages; they run as the mods wrote them.

## 5. Verification

- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install): ModHost.Native.Tests 363 passed, 7 skipped; Data.Tests 1,343 passed; Sim.Tests 6,210 passed, 1 skipped; 0 failed.
- Warnings, each with `--no-incremental`: `modhost/Runtime/Periapsis.ModHost.Native.csproj` 0, `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` 0, `sim/Periapsis.Sim.csproj` 0, `godot/Periapsis.Godot.csproj` 0 (0 errors).
- Licence headers: `data/Content/ModSelectionSource.cs`, `tests/Periapsis.Data.Tests/ModSelectionSourceTests.cs`, `modhost/Tests/MessageFlagsTests.cs` carry them.
- Run folders: `C:\tmp\p1941-runs` (deleted at the end).
