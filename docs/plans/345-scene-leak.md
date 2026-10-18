# 345-scene-leak.md — free other bodies' terrain and removed vessels after scene changes; hub cost on an integrated GPU (Godot head)

**Status:** DONE (2026-10-18). Godot head; shared `data/` rules (the Unity head is frozen, ADR-017).
**Fixes:** nothing in `known-bugs.md` (the symptom was never logged there).

## Problem (owner)

1. After debug-landing on several bodies, terminating the craft in the tracking station and going back to the space centre, the hub ran at about 12 fps and the process held about 3.9 GB.
2. (Added in the thread.) After restarting and loading the same save the hub still ran at about 13 fps; a brand-new clean save ran at about 16 fps. The machine is an AMD Ryzen with integrated graphics.
3. (Added.) The grass was too glossy at a low sun.
4. (Added.) Terrain chunks should be built starting where the camera looks.

## Diagnosis

Three separate things were behind the report.

**A. What survives a scene or body change** (a leak: nodes, memory, a few draw calls; not the main cause of the low frame rate). The `tour` harness scenario (new, below) reproduces the session and records every step. Numbers are means over 150 frames at 1152x648, vsync off. **Other agents' Godot processes were running on the same GPU for most runs** (up to 6), so absolute times moved by 2x or more from run to run; compare inside one run.

Before (`run2`, unfixed code, 5 other processes):

| step | frame ms | GPU ms | draw calls | nodes | vessel nodes | terrain schedulers | chunks drawn/cached | memory MB |
|---|---|---|---|---|---|---|---|---|
| 1 fresh hub | 67.9 | 35.8 | 442 | 1474 | 1 | 1 | 204/46 | 3399 |
| 2 flight on the pad | 80.4 | 20.6 | 301 | 2420 | 822 | 1 | 231/23 | 3693 |
| 3.1 to 3.5 landed on 5 bodies | 60 to 43 | 27 to 22 | 156 to 187 | 2483 to 3078 | 756 | 2 to 6 | 363/23 to 954/35 | 3699 to 3712 |
| 4 hub, craft kept | 52.3 | 35.5 | **552** | 3044 | 756 | 6 | 927/62 | 3714 |
| 5 tracking station | 16.0 | 1.0 | 7 | 3126 | 756 | 6 | 927/62 | 3716 |
| 6 hub after the tour | 58.8 | 35.2 | **552** | **3117** | **756** | **6** | 927/62 | 3717 |

What survived, all read from the tree and the schedulers:

- **Terrain of every body landed on.** `BodyNodes.UpdateTerrain` hid a body's terrain when the camera left it (`Visible = false`) and never freed it: scheduler, build workers, every drawn chunk node and the LRU of built meshes stayed (5 bodies: 723 chunk nodes, 6 schedulers instead of 1). Hidden nodes do not draw, so this is nodes and memory.
- **The terminated craft's nodes.** The tracking station removes the vessel from the session, but `VesselNodes` kept its 756 part nodes and, because `LeaveHub` had set the root visible, kept **drawing them** in the hub at the pad origin: 110 more draw calls (552 against 442) and two shadow cascades of them.
- **A craft kept in the session on another body** was posed and drawn in the hub millions of metres away (the hub frame is about the pad): 110 draw calls for nothing (step 4).
- **Other vessels and flags** were not freed or hidden on entering the hub (`PoseHub` never updates them): they stayed at the poses of the flight's last frame.
- **Memory.** The 3.9 GB is mostly not a leak: a fresh hub already holds **3.4 GB** of working set (1.36 GB managed, the rest native: textures and meshes of the space centre, the install's detail textures, the driver's shared memory on an integrated GPU). The tour added about 0.3 GB.

**B. The save is not the cause.** The owner's saves `test-1` (the played one: no vessel, a revert record) and `test` (one craft), copied read-only into the scratchpad and loaded in the hub with `-tour-load`: `test-1` has exactly a new game's hub (1474 nodes, 439 draw calls); `test` adds 279 nodes and 30 draw calls for its craft. Nothing a save holds makes the hub slower than a new game's. The 13 fps after a restart is the hub itself.

**C. The hub is GPU bound, and one thing in the terrain shader made it much worse.** Quieter runs (`run15`: two other Godot processes; `run16`: none) with one feature switched off against the same scene, alternating on and off four times (`-tour-ab`; the share of the baseline's GPU time that goes when it is off):

| feature | share of GPU time (before the shader fix, run 11) | after (run 16, 1920x1200) |
|---|---|---|
| terrain ground noise and procedural dressing (shader) | 42 % | 34 % (12 % at 1152x648, run 15) |
| the picture's pixels (render scale 50 % takes off) | 59 % | 61 % |
| water | 3 to 14 % | 9 % |
| terrain detail textures, colour-map smoothing, facilities, sky shells, other bodies, the craft, sun shadows (default Low) | each under 8 % and not consistent between runs | each under 4 % |

The noise in the ground shader (`ground_noise`, 8 octaves, 8 corner hashes each) wrapped each lattice coordinate with `((p % cells) + cells) % cells`: two integer modulos per component per corner, 192 per pixel, which an integrated GPU does very slowly. `cells` is a power of two, so the wrap is a mask. Measured on the same scene with a switch between the two (`run15`, quiet GPU): the old wrap costs 1.53 times the GPU time of the new, so the hub's GPU time fell by a third at an identical picture.

## Change

Leaks:
- `BodyNodes.UpdateTerrain`: a body's terrain that has not been wanted for 8 s is **freed** (`TerrainNodes.FreeAll`: `TerrainChunkScheduler.ReleaseAll` hides and releases every drawn and cached mesh and stops the workers, the root node is freed, the material is dropped, the body's sphere shows again). It is built again, a few seconds' work, if the camera comes back. Only the current body's terrain exists after a settling time.
- `Boot.EnterHub`: `OtherVesselNodes.ReleaseAll`, `FlagNodes.HideAll`, and `VesselNodes.Clear` when the session holds no vessel. `PoseHub`: the craft is drawn and posed only within 50 km of the pad (`HubVesselRangeMetres`); a removed craft's nodes are freed when the frame holds no vessel.

Look and cost:
- Terrain shader: **integer wrap by mask** (above; identical output). Ground roughness 1 and specular 0.02 for grass, soil and sand; rock 0.95 and 0.08; snow 0.8 and 0.30 (from the `fam` weights); `matte_on` switches back to the old values for the before and after pictures. The fine and coarse detail layers are looked up only while they have not faded out. Water shader: the same mask, the slope from two samples along the tangents instead of three along the axes, octaves retired by the preset's bias.
- **Quality preset** (`data/Settings/GraphicsQualityRules`, shared and tested; `GodotGraphicsSettings.Quality` and `RenderScale`; `Quality preset` and `Render scale` rows on the settings Graphics page): Low = shadows off, 59 % render scale, octave bias 14, one detail lookup; Medium = shadows Low (as before), 77 %, bias 6, the turned lookup only within 1.5 km; High = shadows Medium, 100 %, bias 1.5, both lookups. The render scale is the window's 3D scale, upscaled by FSR below 100 %; the UI is not scaled. A game that never chose a preset starts on Medium on an integrated GPU, High on a discrete one, Medium when the adapter kind is unknown (`DisplayApplier.DefaultQualityForThisMachine`); a scripted run keeps its own options, so no harness baseline moves.
- **Terrain build order** (`TerrainChunkScheduler.RequestScore`, `Update(camera, forward)`): requests are ordered by distance times a weight from 1 (straight ahead) to 4 (straight behind). Only the order changes, never which chunks are wanted, so the no-holes, no-overlap invariants hold (tested). `BodyNodes.CameraForwardWorld` carries the camera's forward from the head.

Harness:
- `tour` scenario (`Tracking/TourCheck.cs`, `Boot.Tour.cs`; README): the table above; `-tour-probes`, `-tour-ab`, `-tour-body-probes`, `-tour-shots`, `-tour-load`, `-tour-size`. Held: the hub after the tour within 10 % of the fresh hub in median frame time and scene (`Node3D`) nodes.
- `SettingsCheck`: its shadow-distance expectation was a literal 1290 m from before plan 329 raised the range to 50 km (it failed on `main`); it now reads the shared rule. New checks for the three presets (file, window scale and FSR mode, sun, terrain shader levels).

## After

`run14` (the full tour, two other Godot processes; the held numbers are medians):

| step | frame ms (median) | GPU ms | draw calls | nodes | scene nodes | vessel nodes | schedulers | chunks drawn/cached | memory MB |
|---|---|---|---|---|---|---|---|---|---|
| 1 fresh hub | 13.6 (13.6) | 11.7 | 442 | 1474 | 1184 | 1 | 1 | 204/46 | 3399 |
| 2 flight on the pad | 26.2 (25.0) | 5.0 | 301 | 2420 | 2047 | 822 | 1 | 231/23 | 3698 |
| 3.1 to 3.5 landed on 5 bodies | 16.7 to 20.4 | 11.5 to 14.2 | 148 to 187 | 2058 to 2190 | 1691 to 1823 | 756 | **1** | 96/0 to 228/8 | 3708 to 3721 |
| 4 hub, craft kept | 13.7 (13.6) | 11.8 | **442** | 2476 | 2110 | 756 | 2 | 363/33 | 3721 |
| 5 tracking station | 2.6 (2.8) | 0.9 | 7 | 2558 | 2144 | 756 | 2 | 363/33 | 3722 |
| 6 hub after the tour | 13.7 (13.4) | 11.9 | **442** | **1624** | **1219** | **1** | **1** | 204/29 | 3722 |

The hub after the tour over the fresh hub: median frame time **0.98**, scene nodes **1.03**, all nodes 1.10 (the 150 extra are the tracking station's rows and the map's markers, built the first time the station is opened), draw calls 442 against 442. Before: scene nodes 2.1, draw calls 1.25, terrain schedulers 6. (Step 4 shows 2 schedulers because the hub comes back 4 s after the last landing; the freed body goes after 8 s.)

**The owner's hub at 1920x1200 with no other process on the GPU** (`run16`, a saved game's hub, mean over the alternating windows, vsync off):

| | frame ms | fps | GPU ms |
|---|---|---|---|
| default (no preset chosen: full detail, shadows Low) | 23.0 | 43 | 21.6 |
| High | 24.7 | 40 | 23.5 |
| **Medium** | **18.4** | **54** | 16.7 |
| Low | 16.7 | 60 | 10.8 |

Before the shader fix the default's GPU time would have been 1.5 times higher (about 33 ms, 28 fps). The goal of 50 to 60 fps at Medium is met on a quiet GPU; with other processes on the GPU (the usual state of this machine while agents run) everything is 2 to 3 times slower and no preset reaches it. Low is held at 60 by the CPU (16 ms of render-thread and script work: 442 draw calls of buildings, culling, the hub's overlay).

Pictures (scratchpad `_tmp/run4/out/hub-sheen-before.png` and `-after.png`, the hub at 08:00 local, low sun): the sheen band across the grass in the lower left is gone in the second; the buildings are unchanged. They show install content and are not committed.

Tests: `TerrainChunkSchedulerTests` (request score, coverage with a forward, `ReleaseAll`), `GraphicsQualityRulesTests`; harness `hub`, `tracking`, `settings`, `terrain`, `bodylook` pass; `tour` passes. The full `dotnet test`: Sim 3046 of 3046; Data 1109 of 1110 in that run, the failure `TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache` being a timing test that ran 22 s under the load of the test run and the Godot runs beside it; Data alone afterwards 1110 of 1110.

## Not done

- The CPU side of the hub (about 16 ms with the GPU out of the way: 442 draw calls, mostly the space centre's buildings, none batched) now limits Low; batching the facilities is its own plan.
- The 3.4 GB baseline working set of a fresh hub is not examined.
- The scene node count includes 150 UI nodes that the first visit to the tracking station builds and keeps.
- Medium's look against High was judged on the sheen pictures and the settings harness only; no side-by-side of the ground at 77 % FSR.
