# 1944: the mod host's frame costs (launch, 55 mods, configs loaded)

**Status:** branch `1944-mod-host-frame-costs` (worktree from `origin/experimental-native-modssupport` at `312d8694`). Code changed and measured; committed on the branch, not pushed. The allocation goal and the zero-frames-over-50-ms goal are not met (section 4).

## Goal (from the brief)

Continue plan 1941's frame work on the host side. Launch uncapped mean under 25 ms with 0 frames over 50 ms after warm-up, allocation under 1 MB a frame, mod exceptions 0 in pad and launch, MechJeb ascent reaches orbit. Fix our own costs without changing what the mods see or what the head draws.

## 1. What the measurements showed before the changes (base = `312d8694`, laps on)

Launch, 55 mods (the list of plan 1891), uncapped (`vsync` false, `maxFps` 0 in the run's game settings), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MOD_LAPS=1`. Frame mean after the 150-frame warm-up: **23.37 ms**, 5 frames over 50 ms.

| Scope (ms a frame, mean) | Base | Notes |
|---|---|---|
| `np.world-tick` | 8.23 | the mod tick: phase loops plus the world's own tick |
| `mod-renders` | 3.76 | the head's `ModRenderNodes.Update` (`RenderObjects` rebuilt on every step) |
| `ext.host.save-state` | 1.15 | 70 hosts a frame |
| `np.gui` | 1.57 | of which `np.gui.end-pass` 0.063 |
| `np.gui.end-pass` | 0.063 | the canvas scan: already small after plan 1941's canvas candidate cache (1941's 2.35 ms is no longer current) |
| `session-step` | 14.69 | the sim step |
| `ext.provider-step` | 11.01 | contains `np.world-tick` |
| mod message scopes (sum of every `mod <asm> <msg>`) | 4.93 | FixedUpdate, Update, LateUpdate, OnGUI, EngineTick |

Allocation (`PERIAPSIS_FRAME_PROF=alloc`, launch, base): **2,144.6 KiB a frame**; `np.world-tick` 982 KiB; `session-step` 1,878 KiB; `np.gui` 178 KiB; the mods' own message scopes about 7 KiB.

## 2. The changes (what the mods see and what the head draws is unchanged)

1. **`RenderObjects` (`modhost/Runtime/NativeModuleProvider.cs`).** The seen set, the owner table and the per-read pose tables are kept between reads and cleared, not rebuilt. Each part's pose and each renderer's pose are read once per read by a `PoseRead` struct: the transform's own formulas (`TransformPoint`, `InverseTransformPoint`) on the values read, in the same order, so the numbers are the same bits. A transform's world read walks its parent chain (a position read recurses into the parent's position and rotation), so one `TransformPoint` costs the depth squared; the 8 point maps per renderer each paid that. The owner is compared by its three fields (`OwnerPart`, `OwnerVessel`, `OwnerActive`) instead of a string joined per renderer per read. The "entries not seen" scan runs only when some entry was not seen this read (counted during the loop; the set of entries is the same).
2. **Save state (`NativePartHost.SaveState`).** The persistent field set is kept as config nodes and compared structurally (`data/Config/ConfigNodeEquality.cs`, `SameNodes`/`SameNode`) instead of being written to text every step. The full save (`OnSave`) still runs only on a field change or the first save, as before (plan 1867). Two field sets with the same nodes write the same text; the comparison is therefore the same answer. Tests: `tests/Periapsis.Data.Tests/ConfigNodeEqualityTests.cs` (4).
3. **Message flags per object (`modhost/Stubs/UnityEngine.CoreModule/Objects.cs`, `EngineRuntime.cs`).** `MonoBehaviour` keeps its `MessageFlags` (`PeriapsisFlags`, filled once per object from `MessageCache.FlagsOf`). The tick's four loops and `SendToAll` read it through `BehaviourFlags(b)` instead of taking the per-type lock and a dictionary lookup for every behaviour in each loop. The method search (`Find`) is unchanged.
4. **Profiler key (`EngineRuntime.cs`).** `MessageSlot.ScopeKey` (`"mod <asm> <message>"`) is built once per (type, message). `AddScope` takes the key. This removes a string concatenation per message call while the frame profiler runs (it was part of the profiler's own allocation). Test: `modhost/Tests/MessageFlagsTests.cs`, the slot test.

Not changed (named for later, section 5): the mod-renders scan itself (`Renderer.PeriapsisHolding` and the per-renderer owner/texture work), the `Fields.Save` reflection in save state, the reflection `MethodInfo.Invoke` used for every message call, and the tick's `_behaviours.ToArray()` snapshot.

## 3. Measurements after the changes

All runs: 55-mod list of plan 1891, `PERIAPSIS_MODHOST_NATIVE=1` with the list in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, uncapped (`vsync` false, `maxFps` 0), install `KSP-modtest` (read only), fresh `-saves` and `-content-settings` per run, `--audio-driver Dummy`, runs one at a time. The base is a detached worktree of `origin/experimental-native-modssupport` at `312d8694`, built with the same command; base and branch runs alternated. Other Godot processes were present on the machine during the runs (2 to 4 at the times counted), so compare ratios, not absolute figures.

### 3.1 Launch, frame mean after the 150-frame warm-up (frames over 50 ms after warm-up, mod exceptions)

| Run | Base `312d8694` | Branch | Denominator |
|---|---|---|---|
| launch, FRAME_PROF=1, r1 | 27.72 ms (13 over 50), 0 exc | 20.63 ms (1 over 50), 0 exc | 750 after warm-up |
| launch, FRAME_PROF=1, r2 | 20.99 ms (1 over 50), 0 exc | 21.33 ms (1 over 50), 0 exc | 750 after warm-up |
| **mean of 2** | **24.35 ms** | **20.98 ms** | |
| launch, laps on (MOD_LAPS=1), r1 | 23.37 ms (5 over 50) | 20.71 ms (0 over 50) | 750 after warm-up |

### 3.2 Pad-idle

| Run | Base | Branch | Denominator |
|---|---|---|---|
| pad-idle, FRAME_PROF=1, r1 | 20.53 ms (0 over 50), 0 exc | 21.42 ms (0 over 50), 0 exc | 150 after warm-up |

Pad: one run each. The branch is 0.9 ms higher in that single pair, within the run-to-run spread seen here (launch base 21.0 to 27.7 ms). This is not a measured regression; it is not a measured win either.

### 3.3 Per-scope (laps on, launch, ms a frame, mean after warm-up)

| Scope | Base | Branch |
|---|---|---|
| `np.world-tick` | 8.23 | 7.12 |
| `mod-renders` | 3.76 | 3.21 |
| `ext.host.save-state` | 1.15 | 0.99 |
| `np.gui` | 1.57 | 1.22 |
| `np.gui.end-pass` | 0.063 | 0.051 |
| `session-step` | 14.69 | 12.84 |
| `ext.provider-step` | 11.01 | 9.46 |
| `mod.phase.fixed-update-loop` | 3.95 | 3.56 |
| `mod.phase.update-loop` | 2.77 | 2.37 |
| `mod.phase.late-update-loop` | 0.62 | 0.36 |

One run each side with laps on: indicative only.

### 3.4 Allocation (`PERIAPSIS_FRAME_PROF=alloc`, launch, one run each)

| Scope (KiB a frame) | Base | Branch |
|---|---|---|
| total (`alloc.KiB-per-frame`) | 2,144.6 | 1,650.9 |
| `session-step` | 1,878.5 | 1,410.6 |
| `tick.science` | 1,790.8 | 1,321.5 |
| `np.world-tick` | 982.4 | 697.4 |
| `np.gui` | 177.9 | 175.6 |
| `mod-renders` | 17.0 | 12.3 |

The mods' own message scopes allocate about 7 KiB a frame (the 6.7 KiB sum of the `mod <asm> <msg>` allocation rows) in both builds. The remaining `np.world-tick` allocation (about 0.69 MiB a frame on the branch) is not attributed: the likely candidate is the reflection `MethodInfo.Invoke` per message call in `EngineRuntime.Send`, but that is not measured.

### 3.5 Mod exceptions and MechJeb ascent

- `modExceptions.total` 0 in every run (8 frame and profile runs, base and branch).
- MechJeb ascent, branch: `editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, one run. The ascent reached orbit: apoapsis 80,093.6 m, periapsis 79,406.3 m, `modExceptions` 0, `exceptionGroups` []. The harness still reports `passed: false`: "the ascent raised no mod exception: 0 digested, 4 logged by a mod". The log holds 4 logged mod entries but none digested. This is the scenario's own check, which asks for a digested exception; the orbit is the part that the brief asks for. The base ascent was not re-run in this plan, so it is not compared here. The run took about 45 minutes of wall time at the low physics rate (`hz=10`).

## 4. The goal, and what is left

- **Launch uncapped mean under 25 ms: met** (branch 20.6 and 21.3 ms; base 27.7 and 21.0 ms). Two runs each, on a shared machine: a ratio, not a clean before/after.
- **0 frames over 50 ms after warm-up: not met.** Branch: 1 frame in each of the two frame runs; 0 in the laps run. Base: 13 and 1 in the frame runs.
- **Allocation under 1 MB a frame: not met.** 1.65 MB a frame (base 2.14 MB).
- **Mod exceptions 0 in pad and launch: met.**
- **MechJeb ascent reaches orbit: met** (orbit reached; the harness verdict is `passed: false` on its digested-exception check, see 3.5).

## 5. What is left, named

1. **`mod-renders` 3.2 ms (ours).** `RenderObjects` still reads every holding renderer each step (`Renderer.PeriapsisHolding` walks all live renderers and each one's active state, then the per-renderer owner, mesh and texture reads). The brief's "rebuild only on a real change" needs a change signal from the scene (a transform, mesh or material revision), which this plan did not add.
2. **`ext.host.save-state` 1.0 ms (ours).** `Fields.Save` reflects over each module's fields every step; the comparison is now structural, but the reads remain.
3. **Message dispatch.** `np.world-tick` 7.1 ms; the named mod messages are about 4.9 ms of it. The rest is the phase loops, the `_behaviours` snapshot and the reflection `Invoke` in `Send`. Allocation of ~0.69 MB a frame is in this scope.
4. **MechJeb's exception digest** and the scenario's digested-exception check: a MechJeb-side issue (plan 1940's), not chased here.

## 6. Verification

- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (`PERIAPSIS_KSP_INSTALL` was not set for this run): ModHost.Native.Tests 364 passed, 7 skipped; Data.Tests 1,347 passed; Sim.Tests 6,210 passed, 1 skipped; 0 failed.
- Warnings, each with `dotnet build --no-incremental`: `godot/Periapsis.Godot.csproj` 0, `modhost/Runtime/Periapsis.ModHost.Native.csproj` 0, `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` 0, `sim/Periapsis.Sim.csproj` 0 (0 errors each). An earlier nullable warning (CS8632 in `Objects.cs`) was fixed in the branch before these builds.
- Licence headers on the new file `data/Config/ConfigNodeEquality.cs` and the new test file `tests/Periapsis.Data.Tests/ConfigNodeEqualityTests.cs`.
- Run folder `C:\tmp\p1944-runs` holds the run outputs and logs; deleted at the end of the plan.
