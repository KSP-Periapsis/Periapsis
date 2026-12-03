# 1927: the MechJeb ascent with no exception (plan 1922 confirmed), and what the native mod host costs per frame

Branch `1927-mod-ascent-perf`, from `origin/experimental-native-modssupport` (61ef05e3). Committed locally, not pushed.

## Goal

Part A: run the MechJeb ascent of plan 1917 on the branch head and confirm the exception count (expected 0 after plans 1921 to 1926), in
particular that the KSPCommunityFixes `HasModuleImplementingFast` NRE of plan 1922 is gone through staging.

Part B: measure what the native mod host costs per frame (pad and launch, with and without the mod list), name the expensive mods, and write the
numbers and suspects here as the basis for follow-up plans. No optimisation in this plan.

Conditions: install `<install>` (the read-only reference copy, `KSP-modtest`), one harness run at a time, run folder `<runs>` (outside the repo,
deleted at the end), fresh `-saves` and `-content-settings` per run, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=1`.

## Part A: the MechJeb ascent on 61ef05e3

Command as plan 1917 (`editor-part-mods -mods-flight-computers -mods-autopilot ascent`, `-craft "<install>/Ships/VAB/Kerbal X.craft"`, `-ascent-until 12400`),
`--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=<list>`, `PERIAPSIS_HARNESS_STALL_S=600`. The
list is the one of plan 1891 (`grep` of its code line; it has **55** entries, not the 60 its text says; the harness's own `EnabledMods` setting
lists the same set).

| Run | Code | Apoapsis | Periapsis | `modExceptions` | Check | Groups | `HasModuleImplementingFast` NRE in log |
|---|---|---|---|---|---|---|---|
| 1917 base | `970dc586` | 80,117 m | 79,441 m | 43 | failed | 5 | 1 (1917's table, not traced there) |
| 1917 after3 | (its branch) | 80,086 m | 79,385 m | 23 | failed | 5 | 1 (1917's table) |
| 1927 A | `61ef05e3` | 80,081 m | 79,433 m | **0** | **passed** | **none** | **0** (log: 0 `NullReferenceException` lines in total) |

The run ended after its check passed (`harness-editor-part-mods.json`, `passed: true`), exit 0. Denominator: one run; the whole flight
from the pad to the closed orbit, with the staging and the debris vessels. Plan 1922's fix (`60fbc53b`) is in this head, and the NRE does not
appear. The 1922 doc's Outcome has the number.

## Part B: the mod host's cost per frame

Four runs, each one process, uncapped (no `--max-fps`), vsync off (`vsync: false` and `maxFps: 0` in the run's `-game-settings` file),
`PERIAPSIS_FRAME_PROF=1`, `PERIAPSIS_QUALITY=0`, `--audio-driver Dummy`. "Mods" is the 55-entry list with `PERIAPSIS_MODHOST_NATIVE=1`.
The frame statistics are the harness's, after the 150-frame warm-up (`FrameProfiler.WarmupFrames`).

### Frame time and memory

| Scenario | Mods | Frames (after warm-up) | Mean frame (ms) | Worst frame (ms) | Frames over 50 ms | Working set (MiB) | Allocation (KiB/frame, profile) |
|---|---|---|---|---|---|---|---|
| pad-idle (10 s) | none | 300 (150) | 7.11 | 32.58 | 0 of 150 | 4,532 | 129.5 |
| pad-idle (10 s) | 55 | 300 (150) | 78.36 | 148.47 | 147 of 150 | 7,904 | 1,239.5 |
| launch (to 30 s) | none | 900 (750) | 7.14 | 41.71 | 0 of 750 | 4,506 | 283.5 |
| launch (to 30 s) | 55 | 900 (750) | 107.15 | 222.12 | 750 of 750 | 8,372 | 1,615.2 |

The launch with mods, the laps run (below): mean scope `session-step` 82.6 ms, `tick.science` 81.5 ms per frame (the laps run is slower than the
plain run because of the lap overhead; compare within it only).

Not measured: the load time to the flight (the harness JSON does not record a boot-to-flight time, and the plain runs were not timed from the
process start); the managed heap after a full collection (`managedLiveMB` is not in these scenarios' JSON). Working set is the process total.

### Where the frame goes: the top scopes (mean ms per frame, after warm-up)

Scopes with a time unit only (the counts and the render primitive counts are not times and are left out):

| Scope | pad none | pad 55 | launch none | launch 55 | launch 55 + laps |
|---|---|---|---|---|---|
| `tick.science` (the sim's science tick; it brackets `TickExternalModules`, the mod host's step) | 0.005 | **71.59** | 0.003 | **95.35** | **81.48** |
| `session-step` (the whole sim step) | 2.82 | 72.40 | 2.21 | 96.67 | 82.65 |
| `engine.process-time` | 34.17 | 136.70 | 32.78 | 162.77 | 143.17 |
| `np.world-tick` (the provider's tick, measured inside) | - | 4.18 | - | 6.37 | 5.21 |
| `alloc.KiB-per-frame` | 129.5 | 1,239.5 | 283.5 | 1,615.2 | 1,597.1 |

The mod cost is the external-module tick: `tick.science` goes from 0.005 ms to 71.6 ms (pad) and 95.4 ms (launch) with the mods, and
`session-step` rises by the same amount. Nothing else in the scope list changes by more than a few ms.

### What is inside the external-module tick (the laps run, `PERIAPSIS_MOD_LAPS=1`)

Laps added in this plan (behind `PERIAPSIS_MOD_LAPS=1`, the profiler must run too): the phases of `EngineRuntime.Tick`
(`mod.phase.*`), the time of each `IEngineTickable.EngineTick` per mod (`mod <assembly> EngineTick`), and the two vessel-module steps of
`NativeWorld.Tick` (`mod.tick.*`). Each is a `Stopwatch` read per phase, so it costs something; the laps run is compared with itself only.

| Lap | Mean ms per frame |
|---|---|
| `mod.phase.fixed-update-loop` (stages and every `FixedUpdate` message) | 2.31 |
| `mod.phase.update-loop` (every `Update` message) | 1.66 |
| `mod.phase.late-update-loop` | 0.42 |
| `mod.phase.start-check` | 0.41 |
| `mod.phase.frame-coroutines` | 0.17 |
| `mod.phase.engine-tickables` (all `EngineTick` calls, see below) | 0.14 |
| `mod.phase.fixed-coroutines`, `scheduled`, `destroy-queue` | under 0.01 each |
| `mod.tick.refresh-activation`, `mod.tick.sync-rootless` | under 0.01 each |
| **Sum of the mod host's own laps** | **about 5.2** |
| `np.world-tick` (inside `TickExternalModules`, measured already) | 5.21 |
| `tick.science` (the whole external-module call) | 81.48 |

So the mod host's own tick accounts for about 5 ms, and its provider's measured part for about 5 ms more. **About 70 ms of the 81 ms
(about 85 %) is inside `TickExternalModules` and not in any scope yet.** It sits between the start of the call and `provider.Step`, or in the
parts after it that have no lap: `ExternalVesselView` for each loaded vessel, `MirrorUnloadedExternal`, `EnsureExternalHosts`,
`LoadVesselState`, the `Take*` calls (`TakeAeroForces`, `TakePartLoad`, `TakeExternalAutopilot`, `TakeExternalHiddenObjects`) and
`ApplyExternalResources` per host, and `SupplyVesselLinks`/`SupplyAtmosphere` on the first step. Next step (a follow-up plan): laps around
each of those in `DemoFreePlaySession.ExternalModules.cs`, the same way. The denominator for the claim is the whole frame of the launch with mods
(81.5 ms of the 107 ms frame sits in `tick.science`; the rest is the other sim and render scopes).

### The per-mod scopes: five most expensive mods

Per-mod totals are the sum of the mod's message scopes (`FixedUpdate`, `Update`, `OnGUI`, `LateUpdate`, `Awake`, `Start`) plus its
`EngineTick`, per frame after warm-up. The message scopes cover only the message's own time, so they add up to about 3 ms of the 107 ms frame.

Launch, with the laps (55 `mod` scopes, 8 mods; the list is the 8 largest):

| Rank | Mod | Mean ms per frame | Scopes | Largest single scope (worst frame, ms) |
|---|---|---|---|---|
| 1 | FerramAerospaceResearch | 1.36 | 4 (`FixedUpdate` 1.22, `OnGUI` 0.08, `Update` 0.05 ...) | `FixedUpdate` worst 10.0 |
| 2 | MechJeb2 | 1.05 | 3 (`OnGUI` 0.60, `FixedUpdate` 0.42, `Update` 0.03) | `OnGUI` worst 8.7 |
| 3 | KerbalEngineer | 0.76 | 4 (`Update` 0.63, `OnGUI` 0.12 ...) | `Update` worst 12.9 |
| 4 | SCANsat | 0.27 | 2 (`Update` 0.27) | worst 2.8 |
| 5 | ContractConfigurator | 0.13 | 3 | worst 1.0 |

Pad, without the laps (the same five mods, in a different order): MechJeb2 0.78, KerbalEngineer 0.71, FerramAerospaceResearch 0.59,
SCANsat 0.35, ContractConfigurator 0.12.

So the top five per frame: **FerramAerospaceResearch, MechJeb2, KerbalEngineer, SCANsat, ContractConfigurator**. Together their message
time is about 3.5 ms of the 107 ms frame. Their share of the 70 ms unexplained part is not known; it is not a message's own time.

Kopernicus (`LateUpdate` 0.07) and the stock stand-ins (`Assembly-CSharp`) are below 0.1 ms per frame each.

### Warnings in the runs

- `999_Scale_Redist.dll: not loaded: the host's stand-in answers assembly Scale_Redist` (both mod runs). The mod is not in the native host; no
  exception from it.
- The laps run's `godot.log` has the usual `modhost-native` start-up lines; no `NullReferenceException` in the laps run, the same as Part A.

## Suspects, for the follow-up plans

1. **The 70 ms inside `TickExternalModules` with no lap** (about 85 % of the mod cost). First step: laps around each call listed above. This is
   the biggest item by a factor of about 15 over the sum of the named scopes.
2. **Per-frame allocation**: 1.2 to 1.6 MB a frame with mods against 0.13 to 0.28 MB without (4.4 to 5.7 times). Find which of the message and
   tick paths allocate (`=alloc` profile mode, `PERIAPSIS_FRAME_PROF=alloc`) before touching the time.
3. **The message scopes**: FerramAerospaceResearch `FixedUpdate` (1.2 ms mean, 10 ms worst) and MechJeb2 `OnGUI` (0.6 ms, 8.7 ms worst) are
   the single largest message costs. They are small against the 70 ms, so they are second.

## Verification

- Part A: `harness-editor-part-mods.json` of the 1927 run (`passed: true`, `modExceptions: 0`).
- Part B: the eight `harness-*.json` files and their `godot.log` (run folders `<runs>/perf/*`, outside the repo).
- Code: the mod laps (`PERIAPSIS_MOD_LAPS=1`) in `modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs` and `modhost/Runtime/NativeWorld.cs`.
  `dotnet build modhost/Runtime/Periapsis.ModHost.Native.csproj --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings,
  0 errors. The quick tier is in the commit message (below).
- The laps are off by default (no change to the frame without `PERIAPSIS_MOD_LAPS=1`).
