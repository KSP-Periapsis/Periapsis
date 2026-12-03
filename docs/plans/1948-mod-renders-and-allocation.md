# 1948: the mod renders and the allocation (launch, 55 mods, configs loaded)

**Status:** branch `1948-mod-renders-and-allocation` (worktree from `origin/experimental-native-modssupport` at `fe53147f`). Committed on the branch, not pushed. Two of the four goals are not met (section 4).

## Goal (from the brief)

Continue plan 1944's list: (1) the mod renders read every renderer on every step; give them a change signal so an unchanged scene costs near nothing, and prove the head gets the same list. (2) Attribute the allocation (1.65 MB a frame) and cut it. (3) Find the frame over 50 ms per launch. Goal: launch uncapped mean under 18 ms, 0 frames over 50 ms after warm-up, allocation under 1 MB a frame, 0 mod exceptions in pad and launch, MechJeb ascent to orbit.

## 1. Changes

1. **Change signal for transforms (`modhost/Stubs/UnityEngine.CoreModule/Objects.cs`).** `Transform.localPosition`, `localRotation` and `localScale` are explicit properties; each set counts `Transform.Revision` (scale also `ScaleRevision`). `SetParentKeeping` counts a reparent. `position`, `rotation` and `Translate` write through the local properties, so they are covered.
2. **Render read split (`modhost/Runtime/NativeModuleProvider.cs`).** `RenderObjects()` now collects the owner table and calls `ReadRenders(renderers, ownerByPart, activeKey)` (internal, testable). For a mesh renderer, `RenderEntryUnchanged` keeps the record without the pose or mesh read when: the owner's part, vessel and active state are unchanged; the chain from the renderer up to its part has the same transforms at the same revisions (the part counts by `ScaleRevision` only, since the object's numbers are in the part's frame and the part's position and turn cancel); `enabled` is unchanged; the mesh and its arrays are the same references; the texture file and transform and the colour are the same bits. Lines are always read in full (their points are world positions). `RenderReadCache` switches the cache off. Counters: `RenderGateHits`, `RenderFullReads`, `RenderCandidates`, `RenderOwned`, also in the harness JSON as `modRenderGateHits`, `modRenderFullReads`, `modRenderCandidates`, `modRenderOwned`.
3. **Message dispatch (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`).** A message's method is called through a delegate made once per (type, message) (`MessageCache.InvokerOf`, `MessageSlot.Invoker`) instead of `MethodInfo.Invoke`. Methods with arguments or static methods keep the reflection path. The tick's behaviour list is copied into a buffer kept between ticks (`_tickSnapshot`), not a new array each tick.

## 2. Tests

- `modhost/Tests/RenderReadCacheTests.cs` (2 tests): a scripted scene of 14 steps (a rigid move of the part, a move of its parent, a local move, a part scale, a turn, a colour change, a mesh change, enable and disable, a reparent, an owner change). After each step the cached read and a full read (`RenderReadCache = false`) must give the same records, and the number of kept renderers must be the expected one (0 to 2). A second test: a rigid move of a part keeps the same record object and runs no full read.
- `modhost/Tests/MessageInvokerTests.cs` (3 tests): a private message and an inherited one are called through the delegate; methods with arguments and static methods have no delegate form; an exception through the delegate is the method's own.
- Targeted run: `ModHost.Native.Tests` filter `RenderReadCache|MessageInvoker|MessageFlags|RenderObjectStandIn|CanvasUi|NativeModDefault`: 27 of 27 passed before the counters were added, and the two new classes 8 of 8 after.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install: Data.Tests 1,347 passed; ModHost.Native.Tests 370 passed, 7 skipped; Sim.Tests 6,213 passed, 1 skipped, 1 failed: `SolarPanelShadeTests.One_measurement_on_a_600_part_craft_costs_well_under_a_millisecond_per_cast_set`, a timing assertion that ran while a MechJeb ascent and other Godot processes loaded the machine. Rerun alone: 22 of 22 passed. Sim code is not changed by this plan.
- Warnings, each `--no-incremental`: `modhost/Runtime` 0, `modhost/Tests` 0, `sim/Periapsis.Sim.csproj` 0, `godot/Periapsis.Godot.csproj` 0 (0 errors). The first Godot build failed with copy errors (MSB3021) only because a running Godot process held the same DLLs in the worktree; it passed after that run exited.
- Licence headers: `RenderReadCacheTests.cs` and `MessageInvokerTests.cs` carry the two SPDX lines.

## 3. Measurements

Uncapped (`vsync` false, `maxFps` 0 in the run's game settings, `--max-fps 0`), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, 55-mod list of plan 1891 with `PERIAPSIS_MODHOST_NATIVE=1` and the same list in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, install `KSP-modtest` (read only), fresh `-saves` and `-content-settings` per run, `--audio-driver Dummy`, one run at a time. Base = `origin/experimental-native-modssupport` (`fe53147f`), built with the same command. Other Godot processes were running on the machine during every run (2 to 4 counted by `Get-Process`); the machine was loaded, so absolute frame times are higher than in plan 1944 and only the ratios within a pair mean anything.

### 3.1 Pad-idle (`PERIAPSIS_FRAME_PROF=1`, 150 warm-up frames, 150 frames measured)

| Run | Session step | np.world-tick | mod-renders | Wall mean | Frames over 50 ms |
|---|---|---|---|---|---|
| base, r1 | 15.28 | 7.98 | 4.57 | 43.0 | 2 of 150 |
| branch, r1 | 13.74 | 7.15 | 3.77 | 38.7 | 0 of 150 |
| branch, r2 (with counters) | 12.24 | 6.38 | 3.44 | 35.3 | 0 of 150 |

Base pad r2 was not run (time). Ms a frame, mean after warm-up.

### 3.2 Launch (`PERIAPSIS_FRAME_PROF=1`, 150 warm-up, 750 frames measured)

| Run | Session step | np.world-tick | mod-renders | Wall mean | Frames over 50 ms | Max |
|---|---|---|---|---|---|---|
| base, r1 | 17.34 | 9.45 | 4.20 | 49.0 | 9 of 750 | 87.7 |
| branch, r1 | 13.53 | 7.37 | 3.50 | 39.4 | 2 of 750 | 50.6 |

Base r2 and branch r2 not run (time). Mod exceptions (`modExceptions.total`) 0 in every pad and launch run.

### 3.3 Allocation (`PERIAPSIS_FRAME_PROF=alloc`, launch, one run each)

| Scope (KiB a frame) | Base | Branch |
|---|---|---|
| total (`alloc.KiB-per-frame`, mean after warm-up) | 1,670.5 | 1,632.7 |
| `np.world-tick` | 704.6 | 676.0 |
| `session-step` | 1,417.4 | 1,388.7 |
| `np.gui` | 175.7 | 175.7 |
| `mod-renders` | (not in the base listing) | 12.2 |

The message-dispatch change removed about 38 KiB a frame (np.world-tick 704.6 to 676.0). The remaining ~0.68 MB of `np.world-tick` is not attributed by this plan: the reflection call was not its main part. Save-state field reflection (`BaseFieldList.Save`, `ext.host.save-state`) was not changed.

### 3.4 Hitch frames (branch launch, the profile's 50 ms list)

Three frames in the branch launch profile are over 50 ms (172 at 55.9 ms, 208 at 61.2 ms, 241 at 66.0 ms; `framesOver50msAfterWarmup` reads 2 for the run). None has one mod cause. Frame 208: `hud-update` 20.9 ms of which `hud.build-snapshot` 20.2 (`an.analyse` 10.6, `landing.predict` 9.1) and a GC pause of 9.2 ms: the head's own flight analysis, ours. Frame 241: `session-step` 24.3 ms with `np.world-tick` 16.6 and a GC pause of 7.2 ms. Frame 172: spread over the session step (19.9) and the mods' FixedUpdate and OnGUI (1.8 and 0.8), no GC: unattributed. The GC pauses are allocation-driven; the allocation goal (section 4) is the lever for them.

### 3.5 Gate counters (pad, branch r2)

| Counter | Value |
|---|---|
| `modRenderCandidates` (renderers looked at) | 462,900 |
| `modRenderOwned` (renderers with a part of a vessel) | 144,300 |
| `modRenderGateHits` | 0 |
| `modRenderFullReads` | 0 |

The pad scene's owned renderers are all part model renderers, none mod-made: `ModMadeBelow` skips them before the gate. So in the pad the read itself costs nothing; the 3.4 ms of `mod-renders` is the scan of about 440 renderers per step (`GetComponentInParent<Part>` and the owner lookup per renderer), plus `PeriapsisHolding`. The gate does not reach the scene where the cost is.

### 3.6 MechJeb ascent (branch, `-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, one run)

- Orbit reached: apoapsis 80,098.2 m, periapsis 79,364.0 m.
- `modExceptions` 2 digested, both `MechJebModuleCustomInfoWindow` `DrawGUI` to `MechJebModuleStageStats.RunSimulation` (MechJeb's own NullReferenceException; plan 1945's). Mod-logged exceptions 0.
- The scenario's own verdict is `passed: false` on its digested-exception check, as in plan 1944 and 1941.

## 4. Goals

- **Mod renders: a change signal in place; the head gets the same list (tested).** Met in the code and the test. **Measured cost reduction: not established.** The pad's read is not where the 3.4 ms goes (section 3.5). Next step: cache the owned-or-not decision per renderer (keyed by its chain revisions and its `PeriapsisModMade` state), and measure `GetComponentInParent` and `PeriapsisHolding` separately.
- **Allocation under 1 MB a frame: not met** (1.63 MB branch, 1.67 MB base). The attributed cut is 0.04 MB.
- **0 frames over 50 ms after warm-up: not met** (launch 2 of 750 on the branch, 9 on the base in one pair each; pad 0 on the branch).
- **Launch uncapped mean under 18 ms: not met** (39.4 ms branch, 49.0 ms base on the loaded machine; plan 1944's unloaded 20.6 to 21.3 ms is not comparable).
- **Mod exceptions 0 in pad and launch: met.**
- **MechJeb ascent reaches orbit: met** (2 digested MechJeb-side exceptions, plan 1945).

## 5. What is left, named

1. The owned-or-not decision per renderer in the pad (section 3.5): the scan costs most of `mod-renders`.
2. Allocation: about 0.68 MB a frame in `np.world-tick` not attributed; a per-scope allocation split inside the tick (the phase loops, `Guard` closures, `Live`) is the next measurement. `ext.host.save-state` (`BaseFieldList.Save` with `FieldInfo.GetValue` and `ConfigNode.Format` for every persistent field of every module, every step) is about 0.5 MB a frame in plan 1941's run.
3. The HUD flight analysis (`hud.flight-analysis`, `an.analyse`, `landing.predict`) reaches 10 to 20 ms in single frames: ours, outside this plan.
4. MechJeb's exception digest and the scenario's digested-exception check: plan 1945.
