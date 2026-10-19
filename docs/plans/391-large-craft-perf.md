# 391-large-craft-perf.md - a 600-part craft at 8 fps: per-part cost made to scale (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-20). Shared `sim/` and the Godot head (the Unity head is frozen, ADR-017). Branch `391-large-craft-perf`.
**Fixes:** nothing in `known-bugs.md` (the symptom was reported by the owner, never logged there).

## Problem (owner)

A 600-part craft (the community "CPU Test 600" benchmark craft, about ten years old; the best CPUs of its day ran it at about 37 fps in the original) ran at **8 fps on the pad and 4 fps after launch** on the owner's desktop (Ryzen 5800X3D, 32 GB, Radeon 9070 XT, High preset). That is CPU-bound, per-part cost, and it must scale. Floor from the owner: 37 fps or better on this laptop too (an AMD Ryzen AI 7 PRO 360, Radeon 880M iGPU) on the pad, close to it in flight, at Low; "well above" on the desktop.

## Method

**Test craft.** The owner's `CPU Test 600 v23_5.craft` (600 parts: 95 radial parachutes, 94 strut connectors, 68 separation motors, 48 nose cones, 38+ radial decouplers, 36 solid boosters, 32 liquid engines, 20 winglets, 8 launch clamps, 15 stages) as the primary benchmark, copied into the scratchpad and not committed. For scaling, `tools/gen-big-craft.py <install> <out.craft> [copies] [extra]` builds a one-vessel craft of `copies` Kerbal X (73 parts each) plus a Kerbal 2 on a grid on the pad: 90, 163, 309 and 601 parts.

**Machine and settings.** This laptop, 1280x720, Low preset (`PERIAPSIS_QUALITY=0`), vsync off, `-harness pad-idle` (10 s on the pad) and `-harness launch` with `PERIAPSIS_LAUNCH_STAGE_EVERY=2` (throttle 1, a stage press at 1 s and every 2 s after: the 15 stages of the craft are fired and 600 parts become a primary and dozens of debris vessels over 30 s). **Other agents' Godot runs, builds and test runs shared the laptop for the whole session** (CPU 30 to 60 % busy before a run started), so a single number moves by 20 to 40 % from run to run; the before and after are many times apart, but compare the ratios and the profiles, not the last digit. "wall" is the time from the start of one frame to the start of the next (what the player sees), "script" the main thread's own work in the frame (sim step, node poses, HUD), "gpu" the renderer's GPU time.

**Instruments (new, all off unless asked):**
- `sim/Diagnostics/FrameProfiler` (shared, no engine types): `Begin(name)` scopes and `Mark()`/`Lap(name, ref t)` laps by name on the thread that enabled it; `PERIAPSIS_FRAME_PROF=1` puts the mean ms and calls per frame (after 150 warm-up frames) and the worst single frame of every scope into the harness JSON as `profileMsPerFrame`, and the whole-run totals as `profileTotalMs`; `PERIAPSIS_FRAME_PROF=alloc` measures KiB allocated per scope instead of milliseconds. `PerfLog.Begin` scopes (plan 367) feed it too. Off, a scope is a static flag test.
- The harness JSON now also holds `wallFrameMeanMs`/`wallFrameP95Ms` (after 150 frames), `drawCalls`, `renderObjects`, `treeNodes`; `PERIAPSIS_QUALITY=0|1|2` forces the graphics preset of a run; `PERIAPSIS_LAUNCH_STAGE_EVERY=<s>` repeats the stage press in the `launch` scenario.

No dotnet profiler tool was installed (and none was downloaded): the scopes above are the profiler.

## Diagnosis: the frame of the 600-part craft on the pad, before

(`pad-idle`, 1920x1080, default preset, ms per frame, the same run with finer scopes added in steps; sum 105 to 112 ms, wall about 100 to 120.)

| phase | before | what it was |
|---|---|---|
| HUD update | 36 to 37 | `BuildFlightHudSnapshot` 33: the **stage stack** 15 (a feed-graph walk and thruster groups built for each of 15 stages every frame) and the **flight stage analysis** 12 (recomputed every 0.25 s, and every frame while burning; `CollectDescendants` rescanned all parts until nothing changed, quadratic); `Refresh` 3 (a dozen buttons rebuilt three style boxes each every frame, labels rewritten) |
| vessel node update | 32 to 34 | **launch clamps 21** (eight clamps unfolded to the ground every frame: a ground ray, a walk of every mesh, node writes, 2.6 ms each), 600 holder transforms written every frame 1.6 (and everything below them notified), 600 `PosePart` calls |
| sim step | 30 to 31 | per-part aero **14.5** (an RK4 step samples all 600 parts' drag cubes three or four times), the **facility probe 10** (`FacilityCollisionWorld.GetBoundingSphere` walked every triangle of the space centre every frame to pick the nearest world), thermal 3 |
| capture of the frame snapshot | 2.7 | |

And on top of that the whole of `sim/` and the Godot head ran **unoptimised**: the editor binary runs the Debug build, and only `data/` was compiled optimised (plan 367). With `<Optimize>true</Optimize>` the same sim step went from 24 to 6 ms on its own.

In flight (the launch scenario) the same costs repeated for every debris vessel plus: every staging **rebuilt every part node of the primary and of each debris piece from scratch** (2.1 ms a part: 9.4 s of rebuilds in 30 s, hitches of 1 s or more), measured the lowest point of each new vessel by walking all faces of all meshes (some 20 MB allocated and tens of ms per vessel; only the primary's ground calibration reads it), and the stage analysis stalled the HUD for 30 to 75 ms four times a second.

## Change

Shared `sim/` (physics results unchanged):
- **Optimised in Debug**: `sim/Periapsis.Sim.csproj` and `godot/Periapsis.Godot.csproj` get `<Optimize>true</Optimize>` (symbols kept), as `data/` has since plan 367.
- **Feed graph cached per part list** (`ActiveEngines.FeedGraph`: sections, part to section, fuel-line reach, drop stages; a part list is replaced, never edited, when the craft changes; the entry also remembers its decoupler set) and `BuildThruster` run over a group's own engines instead of scanning all parts per group.
- **`StageWalk.CollectDescendants`** walks a children index (cached per list) instead of rescanning until nothing changes.
- **HUD stage stack cached** in the session by what it reads (the part list, the lit and burning sets and the chute phases as order-free hashes, the tank amounts as a hash, the next stage): the inventory, the burning set and the chute dictionary are new objects every step, so the keys are contents, not references. `StageStack` keeps which tanks and propellants each stage's engines feed on per part list and stage (`FeedCache`, validated by the tank owners' hash, the decoupler set and the catalogue) and reads only the amounts live.
- **Flight stage analysis**: the propellant alone forces a recompute only when it moved by half a percent; and `DemoFreePlaySession.AsyncFlightAnalysis` (the Godot head sets it for the player's game, not for scripted runs unless `PERIAPSIS_ASYNC_ANALYSIS=1`) computes the refresh on a worker thread from immutable inputs (the part list, the inventory) and a copy of the lit set; the first answer is computed on the spot, an answer for a structure that is no longer the craft's is dropped and asked for again, and the rows of the craft before a staging stand for the few frames the worker needs.
- **Aero sample in fixed parallel chunks** (`VesselAeroSampler.SampleParallel`) for craft of 128 parts or more: 48 parts per chunk, one `SampleCore` per chunk, the chunk sums added in chunk order. The chunk edges depend only on the part count, so the answer is the same bits on every machine and every run (tested); it differs from one sequential sum only in the last bits of the additions, and a craft under the threshold, and any call with a breakdown sink, takes the sequential path and is **bit for bit** what it was. The two lazy curve caches (`DragCurves`, `LiftCurves`) use `GetValue` (two first calls from two threads must not both `Add`).
- `FacilityCollisionWorld.GetBoundingSphere` cached (triangles are only appended).

Godot head:
- **Launch clamps** unfold only when the head moved more than a centimetre or the up direction more than 0.01 degrees since the last unfold.
- **Writes only on change**: part holder transforms and the vessel root, gimbal nozzles (a part that is not burning is asked for the rest pose every frame), HUD label texts (`FlightReadouts.Put`), button looks (`UiKit.SetButtonLook`, keyed by look, UI scale and accent). A transform write notifies the node's whole subtree.
- **Part node hand-over**: `VesselNodes` already stashed the whole old layout on a change (plan 362); the stash is now also indexed by part instance id, and a rebuild takes each part's holder, plume tubes and every per-part state object (deploy, chute, lights, heat, glow, fairing, flag paint, poses) out of the stash by id when the part is still a part of some vessel, so a staging builds no part again: **88 rebuilds, 4,458 part builds and 9.4 s in a 30 s launch became 606 builds (the first, 2.3 s) and 3,852 takes of 0.044 ms**. A taken part keeps its state (a deployed panel stays deployed, a lit lamp lit).
- **Lowest point measured lazily** (`LowestPointMetres` getter), when the primary's ground calibration reads it.
- HUD readouts, the plain and the async analysis, the scene counts and the engine's own accounting go into the harness JSON (above).

## After

All at Low, 1280x720, this laptop, other processes running; wall ms (script ms in brackets), medians of the runs I made (the spread is 20 to 40 %):

| | before | after | ratio |
|---|---|---|---|
| **CPU Test 600, pad** | **122 (112)** = 8 fps | **24 to 31 (15 to 22)** = 32 to 42 fps | 4 to 5 |
| **CPU Test 600, launch (15 stages in 30 s)** | **143 (130)**, p95 337 = 7 fps | **23 to 30 (13 to 17)**, p95 33 to 44 = 33 to 43 fps | 5 to 6 |
| 601 parts (8 Kerbal X and a Kerbal 2), pad | 184 (181) | 27 to 32 (17 to 20) | 6 |
| 309 parts, pad | 110 (97) | 23 to 24 (13 to 14) | 4.6 |
| 163 parts, pad | 74 (71) | 20 to 26 (10 to 13) | 3.2 |
| 90 parts, pad | 56 (47) | 20 to 26 (9 to 12) | 2.5 |
| Kerbal X (73 parts), launch scenario | 37 (27) | 18 (7.5) | 2 |
| Kerbal X, ascent scenario to orbit height | 27 (16) | 17 (4.0) | 1.6 (script 4) |

**Cost per part** (the 601-part craft family, script ms): about **26 ms per 100 parts before, 1.6 after** (script), and the frame at 90 parts is now mostly the pad scene itself (the hub is 16 to 20 ms on this machine, plan 345): the part cost no longer decides the frame. The GPU did not change (5 to 6 ms at Low, 9.5 to 13 at High on the iGPU).

The 600-part pad frame, after (script ms, 1920x1080 default preset): session step 4.7 (aero 2.9 in chunks, thermal 0.9, probe 0.2), pose nodes 4.5 (vessel 3.7), HUD 3.2, capture 0.7. The remaining engine side of the frame (wall minus script, 8 to 9 ms here) is the renderer: GPU 5, renderer CPU 2, and the notification of some 9,400 tree nodes under the vessel root, which moves every frame (1.2 ms).

**At High** (same laptop and window, GPU 9.5 to 13 ms of the iGPU): pad 32 ms (31 fps), launch 41 ms. On the owner's desktop the GPU part is a fifth of that.

**Expected on the owner's desktop.** Its 8 fps pad frame (125 ms) equals this laptop's 122 ms before, so the CPU-time ratio carries over: the pad should be about 125 / 4.5 = **25 to 30 ms, 35 to 40 fps or more** (the GPU there is not the limit), and the flight (4 fps = 250 ms, a ratio of 1.75 to this laptop's 143 ms, which a High-preset plume, shadow and light load explains) about **45 ms or better, 20 to 25 fps**, with the debris and staging costs below the remaining ones. **That is short of the owner's floor in flight; the measurement on the desktop is needed.** The lists in "Not done" are the next costs in order.

**Physics did not change.** `launch` on the Kerbal X: altitude 3896.5029 m, vertical speed 265.0219 m/s, stage 6, 70 parts, UT 11730.7031 s, identical before and after to all printed digits; `ascent` to 84,134.7908 m at 218.6 s (stage 3, 28 parts, the gravity node and snapshot vectors): **0 differences in every field compared**; `launch` of the CPU Test 600 (stage every 2 s): altitude 2587.3252 m, vertical speed 114.7269 m/s, 35 parts at the end, identical.

## Rendering notes (for a follow-up)

The owner said this craft is not rendered fully correctly. At the pad at 1600x900 it looks plausible (a tall stack with clusters of boosters, decouplers, struts and chutes; no missing models, no placeholder boxes logged); I did not compare it part by part with the original. Things seen that may be what the owner means: the stage list shows rows with 0 m/s (stages 9 and 6 hold only decouplers), the Δv of the stack rows is for the craft as built, and the clusters overlap each other (it is a benchmark craft). Not examined: how its 95 radial parachutes, 94 struts and 48 nose cones look close up.

## Not done (next costs, in order)

- **Staging hitch**: a stage press still costs 100 to 200 ms on this craft (worst frame): the world split (`DecouplerSplit`, about 7 ms a stage on average, worse once), the first `JIT` of the staging code, 20 to 40 MB of garbage in that frame (new part lists and dictionaries for each piece), and the nodes' notification when 40 or 70 parts change parent. The hand-over removed the 1 s rebuilds, not this.
- **Debris**: every debris piece inside the bubble is stepped with its own aero sample (`pw.nearby` 3 ms a frame with 35 to 50 pieces in the launch) and its nodes are posed every frame (`others-update` 1.5 ms); only craft of 128 parts or more are sampled in parallel. Pieces far from the camera could be posed less often.
- **Per-part nodes**: 9,400 nodes for 600 parts (15 a part), written and notified through every frame the vessel root moves. Merging each part's static meshes into one mesh (or a `MultiMesh` per repeated part), or a node tree that is not rewritten, is a plan of its own.
- **Allocation**: 2.4 MB a frame idle, 4 MB in flight (the frame snapshot 0.9 MB, thermal 0.5, the analysis, `ToBodyFrameAboutCom`, the facility probe's spheres): about 0.3 to 0.8 gen-0 collections a frame; each is short, so this is a small part of the frame now.
- **First build of the craft**: 3.5 s for 600 parts (part templates 1.4 s, plumes 0.7 s), once per flight.
- The 3.4 GB working set and the hub's own CPU time are plan 345's.
- Plan 387's engine and flow code and plan 396's drag cubes were merged after the measurements above; their cost was re-profiled on the pad (no new per-part cost, same profile).

## Tests

`LargeCraft391Tests` (Sim, 11): the profiler's scopes, laps and thread rule; `CollectDescendants` against the old scan on three random trees of 240 parts; the cached feed graph follows the decoupler set and a new part list; the stage stack's fuel fraction follows the tank amounts through the cache; the parallel aero sample equals the sequential one to 1e-9 on 400 parts, is the same bits in 20 runs, equals it exactly under the threshold, and fails like the sequential one on bad arguments; the bounding sphere is cached and grows with new triangles. Full `dotnet test` once at the end (below). Harness: `launch` and `ascent` before and after (identical), `pad-idle` and `launch` with the CPU Test 600, the scaling family.
