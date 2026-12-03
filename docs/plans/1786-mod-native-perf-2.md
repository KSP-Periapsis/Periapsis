# Plan 1786: the native mod layer's steady frame cost, second pass

**Status:** done on branch `mod-native-perf-2`, squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.
**Follows:** plan 1784 (its Outcome: steady wall time 1.42x the layer-off run, frame CPU not yet inside 2x).

## Goal

Steady frame CPU with all mods on within 2x of the layer off, pad-idle, Kerbal X, measured after the warm-up only.

## Harness

- `-frames N` (`Boot.cs`, `Harness.UseFrameLimit`): the scenario runs N rendered frames instead of its simulated seconds (3,000 frames is about
  100 s at 30 Hz). The seconds limit is lifted.
- `frameTimeMeanAfterWarmupMs` in every scenario report: the mean of the frames after `FrameProfiler.WarmupFrames` (150).
- `wallFrameMeanMs` (already in the report) is the uncapped wall mean after the same 150 frames: the steady figure used below.

## Measurements

Pad-idle, Kerbal X, all 51 mod folders of the mod-test copy (`-mods`, a copy of the install, `C:/tmp/nat3-modtest`, `registry.locked` skipped: a
CKAN lock file the copy could not read), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`, no `--max-fps`, temp saves and settings. Vsync was asked
off through the game settings (`Graphics.VSyncCount` 0); the JSON does not show whether it applied. Off = `PERIAPSIS_MODHOST_NATIVE=0`.

| | layer off (3 runs, 300 frames) | layer on, plan 1784 build (3 runs, 300 frames) | layer on, this plan (3 runs, 600 frames) |
|---|---|---|---|
| steady wall mean, uncapped (`wallFrameMeanMs`), per run | 23.1, 16.7, 16.7 | 80.0, 69.6, 48.1 | 61.3, 50.0, 34.9 |
| median of the 3 | 16.7 | 69.6 | 50.0 (3.0x off) |
| `frameTimeMaxAfterWarmupMs`, per run | 16.8, 7.6, 8.1 | 107.8, 91.9, 67.8 | 74.5, 84.7, 68.9 |
| `framesOver50msAfterWarmup`, per run | 0, 0, 0 | 104, 57, 1 | 34, 4, 1 |
| `alloc.KiB-per-frame` (mean) | 113 | 1,804, 1,767, 1,719 | 1,574, 1,550, 1,505 |
| `session-step` (ms, mean, after warm-up), per run | 2.2, 1.2, 1.5 | 40.5, 36.1, 23.9 | 30.0, 24.0, 16.8 |
| `modExceptions.total` | none | 1,489 each | 1,324 (run 1, a build with the 60-frame mute), 349, 349 |

The "this plan" runs 2 and 3 are the final build. Run 1 was built before the mute change (60-frame type mute) and had the other fixes.
The layer-off runs were on the plan 1784 build; the layer-off path runs none of the changed code.

Steady wall time with the layer on is now 2.1x to 3.0x the layer off (best run 34.9 against 16.7). **The 2x target is not met**: the median
is 3.0x. The machine was shared with other agents, so single runs moved by up to 30 %; the ratios within a batch are the usable figure.

Freeze check (final build, layer on, 3,000 frames each, `-frames 3000`): three runs, all 3,000 frames, all wrote their JSON. No freeze. Their
steady wall means were 26.4, 43.6 and 49.8 ms; runs 2 and 3 overlapped the solution test run on this machine. Exceptions 349 each.

Per-scope cost, one run each, the first is the plan 1784 build (`bo-r2`), the second the final build (`ao-r3`), both after warm-up:

| scope (ms per frame) | 1784 build | this plan |
|---|---|---|
| `session-step` | 36.1 | 16.8 |
| `tick.science` (the layer's step) | 33.8 | 15.3 |
| `pose-nodes` | 10.2 | 5.2 |
| `np.world-tick` (the mods' messages, engine tick) | 6.8 | 3.1 |
| `mod-renders` | 6.3 | 3.0 |
| `np.gui` | 5.3 | 2.8 |
| `np.aero` | 4.6 | 0.04 |
| `mod.routines` | 3.4 | 1.8 |

The `np.gui` and `mod-renders` drops are larger than their own code changed (the GUI pass changed not at all), so part of the drop is run-to-run
noise; the `np.aero` drop is the one measured cause.

## Change

- `modhost/Runtime/NativeModuleProvider.cs`:
  - `CollectAeroForces`: the parts of a vessel come from `vessel.parts` (with the same filter: this vessel, active), not from
    `FindObjectsOfType<Part>()`, which walked all 4,500 objects for each vessel each step. `np.aero` 4.6 to 0.04 ms.
  - `RenderObjects`: the owner part of each renderer is found in a table built once per read (the first part of the list with that host part, as
    the scan took it), not by a scan of every part for every renderer. The read runs once per step (`_rendersDirty`).
- `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`: the exception mute is per (behaviour type, message), not per behaviour instance. Parts
  of one type fail in the same frames, so a per-instance streak of 60 frames muted each part in turn after 60 calls of its own (TweakScale: 8
  parts by 60 = 473). The type is now muted after `TypeMuteAfterFrames` (10) frames in a row for one instance. **Trade-off:** a method that
  fails 10 frames in a row for one part is not called for any part of that type for the session. The exceptions per run went from 1,489 to 349.
- `modhost/Tests/ModExceptionCapTests.cs`: follows the new threshold (three calls a frame, so the cap's message still appears).
- Harness: `godot/Scripts/Boot.cs` (`-frames`), `godot/Scripts/Harness/Harness.cs` (`UseFrameLimit`, `frameTimeMeanAfterWarmupMs`).

## Remaining costs (not changed here)

- `pose-nodes` about 5.2 ms (the head's `PoseNodes`, not broken down).
- `np.world-tick` about 3.1 ms: the mods' messages (the per-mod scopes sum to about 3.7 ms with `np.gui`) and the engine tick.
- `mod-renders` about 3.0 ms: `RenderObjects` still reads every renderer each step, and rebuilds when the owner or a transform moved beyond
  the tolerance. The number of recomputes at rest (1783 counted 31 to 61 a second) was not re-counted here.
- `np.gui` about 2.8 ms: the GUI pass sends `OnGUI` to every started behaviour and converts the recorded windows each pass. Not split further.
- `mod.routines` about 1.8 ms, `pn.bodies` about 1.2 ms.
- The 349 exceptions per run are the first 10 frames of each failing type (load time), not steady-state cost.

## Tests

- `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` quick tier: 106 passed, 0 failed (after the test update; one failure before it, the
  cap test's threshold).
- Solution quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) before the test update: Data 1,318 passed; Sim 6,187
  passed, 1 skipped; ModHost.Native one failure (fixed above).
- Warnings: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors. `dotnet build modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental`: 0 warnings, 0 errors.

## Outcome

Layer on, pad-idle, steady wall time: median 50.0 ms against 16.7 ms layer off (3.0x), down from 69.6 ms (4.2x) on the plan 1784 build; best run
34.9 ms (2.1x). The 2x target is not met. Frame CPU, allocation and exceptions all fell (`session-step` 36 to 17 ms; 1.5 to 1.6 MB a frame
allocated; 1,489 to 349 exceptions a run). The aerodynamics scan and the owner lookup were the measured causes fixed; the rest of the layer's
per-frame cost is listed above. Three freeze-check runs of 3,000 frames finished with no freeze.
