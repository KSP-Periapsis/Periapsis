# 367-crew-freeze-real.md - The Crew window and EVA no longer freeze the game in normal play

**Status:** DONE (2026-10-19). Godot head (Unity frozen, ADR-017); one project setting in `data/`. **Branch:** `367-crew-freeze-real`. Follows plan 362, whose numbers came only from the harness `portraits` script (a flight started with `-craft`, the prefetch already done).

## Goal

The owner still saw seconds-long freezes on **Crew** and on **EVA** in normal play. Reproduce the owner's flow exactly (new game, hub, click the runway, Stock tab, Aeris 4A, Crew in the first seconds and again later, EVA), find what runs on the main thread, fix it, and leave a timing log the owner can switch on and share.

## The timing log (`-perf-log <file>` or `PERIAPSIS_PERF_LOG=<file>`)

`godot/Scripts/PerfLog.cs`. One line per frame that took over 50 ms **and** more than 1.5 times the ordinary frame (median of the last 31; a machine whose ordinary frame is over 50 ms would otherwise log every frame, those are only counted in the last line). A stall line gives the frame time, the instrumented main-thread work that ran in it (`PerfLog.Begin("phase")` scopes, inclusive: `prefab-read`, `prefab-lock-wait`, `texture-decode-wait`, `texture-upload`, `material`, `figure-build`, `portrait-build`, `portrait-viewport`, `warmup-step`, `crew-toggle`, `eva-press`, `vessel-layout`/`vessel-rebuild`, `session-step`, `pose-nodes`, `hud-update`, `hub-launch`, ...), the rest (draw, JIT, shader compile: not instrumentable from C#), and whether the prefetch or the warm-up was running. Background-thread work over 5 ms is a `bg` line with its start time (`prefab-read`, `texture-decode`, `prefetch-all`), and presses, scene changes and the prefetch start are `event` lines. Off, a scope costs one static flag test.

The flow as a script: `PERIAPSIS_CREWFLOW="a,b,c" -harness hub` (`Hub/HubCheck.CrewFlow.cs`): through the real boot flow (start menu, new game, hub, a click on the runway, the picker, Aeris 4A), press Crew `a` s after the launch, close it, press it again at `b`, press the first person's EVA button at `c`. `run`: `godot --path godot -- -install <install> -harness hub -saves <tmp> -content-settings <tmp>/cs.json -game-settings <tmp>/gs.json -out <tmp>/out` with `PERIAPSIS_PERF_LOG=<tmp>/perf.log` and `PERIAPSIS_CREWFLOW=1.5,30,35`. `PERIAPSIS_CREW_PREFETCH=off` and `PERIAPSIS_CREW_WARMUP=off` switch the eager parts off to measure the on-demand path.

## Problem (measured, the owner's flow, Aeris 4A, Debug build as the editor binary runs it)

Before (`run1`): the hub path never started the crew prefetch (`Boot._Ready` prefetched the crew *aboard*, and a new game's hub has none) and never started the warm-up (`warmSexes.Count == 0`). `CrewFigureLibrary.Ready` answered **true** when no prefetch was running ("the caller builds, and waits"), so every press built on the frame.

| Press | Frame | Where it went |
|---|---|---|
| Crew, 1.5 s after launch | **7,479 ms** | `portrait-tile-build` 7,412 ms: `material` 6,762 ms x11, of it `texture-decode-wait` 6,741 ms x2 (the BC7 suit textures decoded on the main thread), `prefab-read` 561 ms |
| Crew again at 30 s | no stall (everything cached by the first press) | |
| EVA | **14,425 ms** | `eva-figure` 14,263 ms: `figure-build` 12,891 ms: `material` 12,827 ms x43, `texture-decode-wait` 12,801 ms x4, `prefab-read` 1,370 ms |

Whole run: 266 frames over 50 ms, worst 28,225 ms (the hub's own start included).

A second finding, from the background lines: **the Debug build decodes a 2048 x 2048 BC7 texture in 3 to 7 s, the Release build in 0.3 to 0.5 s.** The prefetch took 24 s in Debug (`prefetch-all`) against 4.0 s in Release. A player who launches a craft within 25 s of starting the game therefore always reached the press with the prefetch unfinished. The cause: the editor binary loads the Debug assemblies, and `BlockDecoders.DecodeBC7` is a per-block loop that the unoptimised JIT runs 10 to 20 times slower (an `AggressiveOptimization` attribute on the methods did not help: the JIT still treats the module as debuggable).

## Solution

- **Prefetch as early as there is an install** (`CrewFigureLibrary.PrefetchEarly`): the start menu asks as soon as the install is valid (`BootFlow.ShowMenu`), `Boot._Ready` asks again for **both sexes** whoever is aboard (a hub has no crew). `Prefetch` is idempotent (a `Requested` set), so asking from the menu, the hub, a launch and a tile reads each prefab once. A prefab the install lacks, or a failed read, is marked done so nothing waits for ever.
- **Ready never says "go and wait".** `Ready` is true only when the prefab is read and its textures decoded. Not asked yet: it **starts the prefetch** and says false; asked and running: false. Portrait tiles already wait on it (empty framed slots meanwhile).
- **Warm-up from the hub** (`CrewWarmup`, one per `Boot`): it starts in the hub for both sexes (textures and materials one per step, the walking figure of each sex built and drawn once in a throwaway viewport), waits on `Ready` for every figure it builds (the planning reads the prefabs, which must never be on a frame), and a launch asks it for the crew's tiles (`RequestTiles`, called from `LaunchFromHub`). When a person takes the held figure out, the warm-up (idle, one second later) builds the next so the second EVA also finds one.
- **EVA never builds the figure on the press.** `CrewFigureLibrary.Create` returns the held figure, or null: when the figure is not built (the prefab still being read, or the warm-up still at it) `VesselNodes.BuildCrew` draws the project's stand-in person and `SwapCrewFigure` (every `Update`, a flag test when nothing waits) puts the install's figure in when the warm-up has built it (two node moves). With `PERIAPSIS_CREW_WARMUP=off` the figure is still built on a press, but only once its prefab and textures are ready.
- **Decoding stays off the main thread, and Debug is no longer 10 x slower.** `data/Periapsis.Data.csproj` sets `<Optimize>true</Optimize>` (symbols kept): the data layer is compiled optimised in Debug too. This is the cause of the long prefetch; nothing about the decode itself changed.

## Verification (same machine, shared with other Godot runs, so frame times carry noise; Debug build)

The owner's flow, `PERIAPSIS_CREWFLOW=1.5,30,35` (Crew 1.5 s after launch, again at 30 s, EVA at 35 s):

| | before (`run1`) | after (`run10`) |
|---|---|---|
| Crew press 1.5 s after launch | 7,479 ms | **no stall** (the portraits were built by the warm-up in the frame after the launch: one 59 ms frame, ordinary 16) |
| Crew press again | none | none |
| EVA press | 14,425 ms | **70 ms** (ordinary 21): `eva-press` 26 ms (the sim's `GoEva`: hatch exit and part boxes, new vessel), `session-step` 16, `pose-nodes` 9, `hud-update` 9, the rest draw |
| Next figure refill | n/a | one warm-up step of 27 to 31 ms, a second after the press |
| Prefetch (`prefetch-all`, background) | 24,000 ms | **2,600 ms**, done 3 s after the menu |
| Frames over 50 ms and over 1.5 x ordinary, whole run | 266 (worst 28 s) | 17 (worst 9.3 s, all the hub's own start and the launch frame) |

On-demand path (`PERIAPSIS_CREW_PREFETCH=off PERIAPSIS_CREW_WARMUP=off`, `1.5,4,6`, nothing read before the first press): Crew press shows empty slots, the prefetch starts on the press and takes 2.1 s in background, the portraits then build one per frame (87 ms frame, ordinary 27); EVA at 6 s after launch is 129 ms (figure built once ready: 39 ms), never seconds.

**Debug against Release** (Release assemblies copied over the Debug ones for one run, `run5rel`): the press frames are the same (EVA 92 ms against 94 ms; crew window no stall in both; the launch frame 1,219 against 1,079 ms): the head's own code is not slower in Debug in a way the presses show. What Debug cost was the decoders (24 s against 4 s prefetch), now fixed by optimising the data layer. The hub's `hub-launch` frame (about 1 s: the craft's 73 parts, `vessel-rebuild` 230 to 300 ms, the first `session-step` 120 to 220 ms) is a separate cost, not a Crew or EVA press, and is not changed here.

Not at 50 ms: the EVA press frame is 70 to 98 ms on this machine, where an ordinary frame is 21 to 37 ms. What is left is the sim's `GoEva` (26 to 35 ms, real work, the same in Release) plus the new vessel's first step and pose; making it smaller means splitting `GoEva` in `sim/`, which is a separate plan.

Checks run: `eva -site pad -eva-script portraits` (Kerbal X, three crew): all steps pass (`coldOpenHitch` stall 31.7 ms, `openHitch` 20.4 ms, `evaHitch` 68.2 ms against its 100 ms limit, `evaFigure` one person). Tests: see the task list.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `godot/Scripts/PerfLog.cs` | New | The stall log (`-perf-log`, scopes, `PerfLogNode`) |
| `godot/Scripts/CrewFigureLibrary.cs` | Modify | Idempotent `Prefetch`/`PrefetchEarly`, `Ready` starts and never waits, `RequestPrebuild`/`TakePrebuildRequest`, `Create` never builds on the press, scopes |
| `godot/Scripts/CrewWarmup.cs` | Modify | Starts in the hub for both sexes, waits on `Ready`, `RequestTiles`, idle refill of the held figure |
| `godot/Scripts/VesselNodes.cs` | Modify | Stand-in then `SwapCrewFigure`; layout scopes |
| `godot/Scripts/Boot.cs`, `Hub/Boot.Hub.cs`, `Boot/BootFlow.cs`, `Hud.cs`, `Ui/CrewPanel.cs`, `Ui/CrewPortraitTile.cs`, `FacilityTextures.cs` | Modify | Prefetch from the menu and the boot, warm-up wiring, `-perf-log`, scopes, scene tags |
| `godot/Scripts/Hub/HubCheck.cs`, `HubCheck.CrewFlow.cs` | Modify / new | The owner's flow as `PERIAPSIS_CREWFLOW` |
| `data/Periapsis.Data.csproj` | Modify | `<Optimize>true</Optimize>` (Debug decoders were 10 x slower) |
| `godot/README.md`, `docs/00-project-plan.md` | Modify | The log and the flow; the row |

## Not done

- The EVA press is 70 to 98 ms here (see above): the sim's `GoEva` is real work and a plan of its own.
- The hub launch frame (about 1 s) is untouched; plan 366 works on save and load time.
- A person who goes outside before the warm-up has built the walking figure sees the stand-in for a moment (the install's figure replaces it when built); the portraits show empty slots until their figures are built.
