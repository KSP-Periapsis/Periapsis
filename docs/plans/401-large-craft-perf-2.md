# 401-large-craft-perf-2.md - a 600-part craft, part two: the stage press, debris, allocation, nodes (shared `sim/` and the Godot head)

**Status:** DONE (2026-10-20). Shared `sim/` and the Godot head (the Unity head is frozen, ADR-017). Branch `401-perf-2`.
**Fixes:** the "Large craft: what is left after plan 391" entry of `known-bugs.md`, rewritten to what is still open (the stage-press frame of 100 to 200 ms, the per-piece cost of debris, the 2.4 MB a frame idle and 4 MB in flight, and the 3.5 s build as a loaded-machine number are out of it).

## Problem (owner)

Plan 391 took the 600-part CPU benchmark craft from 8 to 30 to 40 fps but left five costs (its "Not done"): a stage press of 100 to 200 ms, debris stepped and posed every frame, about 9,400 scene nodes, 2.4 MB of garbage a frame, a first build of 3.5 s. Goal here: the 600-part craft at 45 fps or better on this laptop (an AMD Ryzen AI 7 PRO 360, Radeon 880M) at Low on the pad and 37 or better in the launch, no stage press over 50 ms, physics results identical.

## Method

Same instruments as plan 391 (`PERIAPSIS_FRAME_PROF=1|alloc`, `-harness pad-idle`, `-harness launch` with `PERIAPSIS_LAUNCH_STAGE_EVERY=2`, `PERIAPSIS_QUALITY=0`, 1280x720, `PERIAPSIS_ASYNC_ANALYSIS=1` so the player's analysis path is measured), plus new ones:

- `FrameProfiler.Hitches` / harness JSON `profileHitches`: every frame after the warm-up whose wall time is at least `PERIAPSIS_HITCH_MS` (default 50) with its 34 largest scopes. This is what found the stage press's parts: the list of a press frame is a few ms of ten different things, not one big one.
- Harness JSON `frameTimeMaxAfterWarmupMs` and `framesOver50msAfterWarmup` (our own work per frame, after loading and the first build), `jit.compile-ms-this-frame` and `jit.methods-this-frame` (main-thread JIT), `gc.gen0/1/2-collections-total`, `gc.pause-ms-of-last-collection`, `workingSetMiB`, `jitWarmup`.
- `PERIAPSIS_DUMP_TREE=1` logs every part template's node count (and so which parts have what trees).
- `PERIAPSIS_FLATTEN_PARTS=0`, `PERIAPSIS_JIT_WARMUP=0`: switch the two behaviour changes off for a before and after in one build.

The baseline is `origin/main` with only the profiler additions (a worktree), measured alternately with the branch on the same laptop. **Other agents' runs shared the machine** (CPU 30 to 60 % busy before a run in the first hours; a minute's difference moves a run by 20 to 40 %), so every number below is the one of two to four runs that were not disturbed, and the ratios and the profile shapes are the finding, not the last digit. The laptop was quiet for the last measurements: the pad frame of the baseline there is already 17.4 ms wall (the "24 to 31 ms" of plan 391 was a loaded machine).

## Diagnosis: what a stage press cost (the CPU Test 600, 15 stages in 30 s, laptop, Low, script ms of the press frame)

| part of the press | before | what it was |
|---|---|---|
| decode of the first press's sound | 400 to 500 on the first press (plan 399's Vorbis clips) | the clips of the engines lit by a stage were read and decoded on the main thread when their sound first played |
| `pose-nodes` (the part nodes) | 25 to 40 | **vessel-layout 20 to 28**: a layout change moved all 600 part nodes into a stash and 450 back; then every part not yet in the new vessel was taken again (`rb.take` 11 to 15) |
| `session-step` | 20 to 115 | the world split (`DecouplerSplit`) 13 to 35: **four partitions (activated ids, chutes, temperatures, crew) searched the part list of every piece for every record** (600 records x 40 pieces); `stage.engines-chutes` 5 to 28: **each activated engine and chute copied the activated set, scanned the part list and rebuilt the thruster** (95 parachutes in one stage); the first JIT of everything (20 to 37 ms of compiling on the main thread in the first press, 178 methods); code that runs a few times a game ran as unoptimised tier-0 (the hull's support points 10 ms, each new piece's drag occlusion, the stage stack) |
| HUD | 8 to 35 | `hud.twr` and `tg.sections` 16 to 35 on the frames after a burn's live-mass refresh: **the feed graph was keyed by the part list, and a refresh (every 0.1 % of the mass, every few frames of a burn) makes a new list**, so the graph was built again; `hudr.stack` 12 to 20: the stage stack's cards were all built again for one stage fewer |
| launch clamps | 35 every 30 frames while held | eight ground probes of 3 ms in one frame whenever the up vector had turned by a hundredth of a degree (the planet turns) |

Debris in flight: `pw.nearby` 2.3 ms and 995 KiB a frame with 35 to 50 pieces; of that 853 KiB was `ResolveUnpackedCollisions` building every part box of the primary and of every piece to learn that most of them are 2 km apart. Idle allocation: the render parts (`BuildRenderParts`: the rebased part list, a dictionary of every part, the stack-child set, 600 poses, a list that is on the large object heap) 889 KiB, the thermal step 485, the body-frame conversion twice 340, the collision shape 104.

## Change

Shared `sim/` (physics results unchanged; nothing that decides a number was reordered):
- **Per-list caches** for what depends only on the part list: `SimPresentationAdapter.BuildRenderParts` (rebased list, body-frame poses, which parts have a stack child below), `DemoFreePlaySession.ToBodyFrameAboutCom` (same list and bit-identical centre of mass give the same answer; the aero, the thermal step and the debris all asked every frame), the thermal index and conduction links, the collision spheres, the collision reach of a list.
- **`PartListLineage`**: a live-mass refresh (`LiveMassRefresh.Refresh`) records that its new list is the old one with other masses; the caches that do not read masses (`ActiveEngines.FeedGraph`, `StageWalk` children index, `StageStack` feed sets, the thermal index) are keyed by `PartListLineage.RootOf(list)` and are no longer built again every few frames of a burn.
- **`World.DecouplerSplit`**: one piece-of-part map and one stay-set instead of four searches; the parent's centre of mass computed once.
- **Staging activation**: `ActivatePartsTogether`: one copy of the activated set, one thruster recompute for the stage's engines, chutes and fairings (the single path `ActivateThisPart` is unchanged).
- **Debris**: a piece is written back to the world once per step instead of twice (a piece that touched down still gets its early write); `TryComputeVesselCollision` leaves at once when the two reaches do not meet (the box broad phase and the sphere test both say no then, and the part boxes of both vessels were built to find that out).
- **Tiering**: `[MethodImpl(AggressiveOptimization)]` (as the constant 512: netstandard2.1 does not name it) on the heavy methods a game calls a few times (`VesselCollisionShape.SupportPoints` and `Derive`, `DragOcclusion.Compute`, `StageStack.BuildStageStack` and `FindFeed`, the three feed-graph builders, `DecouplerSplit`): the runtime compiles a method at tier 0 and re-compiles it after 30 calls, and the stage press is the first call of all of them.
- `SampleExposure` presizes its dictionary.
- `FrameProfiler` hitch log; `data/Audio/InstallAudioLoader`'s cache is concurrent (a worker decodes clips).

Godot head:
- **Stash in place** (`VesselNodes.StashOutgoing`, `Settle`): a layout change leaves the part nodes under the root; only a part another vessel takes moves, and what nobody took is moved into the stash at the end of the frame (`HideUnclaimedHandovers`). 600 + 450 moves of a 15-node subtree became the debris's parts only.
- **JIT warm-up** (`JitWarmup`, started in `Boot._Ready`): `RuntimeHelpers.PrepareMethod` for every method of the sim, the data layer and this head (about 25,000), then for the generic instantiations their bodies call, by reading the call tokens of the IL and resolving them with the generic arguments of the caller (about 46,000 more: a `List` of one of our structs, a LINQ operator over them and the iterator classes they make). A low-priority background thread, 4.5 to 5.5 s; nothing is run. `PERIAPSIS_JIT_WARMUP=0` turns it off.
- **Stage stack view** keeps the cards of the stages still there and reuses the tiles of a card (a staging built 15 cards of 5 tiles again).
- **Launch clamps**: the redo tolerance on the up vector is 2.5e-7 of a unit (0.03 degrees, 15 mm at the foot of a 30 m tower; was 1e-8) and at most two clamps redo their ground probe a frame; the anchor's top is measured once.
- **Sound**: the clips a craft can play (its engines', RCS', chutes', the staging and wind clips) are read and decoded on a worker thread from the first flight frame; the staging clip is played once at -80 dB so the first real one-shot has nothing left to initialise. (On `origin/main` the first press that lit a second kind of engine stalled for 400 to 500 ms here.)
- **Part templates** (`FlattenTemplate`, `CaptureMasks`): per part definition, once, on a throwaway copy of the template, which of the captures (gimbal and wheel poses, clamps, linked mesh, deploy, chute, lights, glow, plumes, flag decals, the catalogue picture's path) find anything; a part without variants skips the ones that find nothing. A part that none finds anything in, with no shroud, no hidden object, no variant that shows or hides an object and a tree of plain transforms and meshes only, is collapsed to its meshes under the model root (each with the transform of its old chain; the model's own catalogue picture, hidden for every part, goes too). Pictures of the Kerbal X close up and of the benchmark craft are the same pixels with and without it.
- **Root writes** (`RootMoved`): the vessel root is rewritten when it has moved by half a millimetre or turned by 1e-5 in a basis element (0.6 mm at the end of a 60 m stack) against the transform last written; a craft standing on a turning planet changed by a millionth of a radian every frame and notified all its nodes for it.
- **Layout key**: the layout string (every part's name joined; 10 KB a frame for 600 parts, on every vessel) is only built when the part-name list the snapshot carries is not the one the layout was settled for.
- `ShroudNames` cached per definition.

## After

Laptop, Low, 1280x720, the CPU Test 600, `PERIAPSIS_ASYNC_ANALYSIS=1`; "script" is our own work in the frame, "wall" the time between two frame starts; the baseline is `origin/main` (bbe22816) with the profiler additions only.

| | before | after |
|---|---|---|
| **pad, wall (script)** | 17.4 (10.9) = 57 fps; **a loaded machine: 22 to 31** | **16.8 (9.0) = 60 fps** |
| **launch, wall (script)** | 22.2 to 27.5 (12.3 to 15.6) = 36 to 45 fps | **19.5 to 21 (10.3 to 11.5) = 48 to 51 fps** |
| first stage press, script (wall) | **530 to 680**, of it 400 to 500 sound decode | **60 to 75 (69 to 83)** |
| later stage presses, script (wall) | 60 to 115 (wall) | **15 to 52 (47 to 63)** |
| frames over 50 ms of our own work after the warm-up, 30 s launch | 6 to 8 | **1 to 2** (the first press; 0 on the later ones in half the runs) |
| allocated per frame, pad / launch | 1,970 / 3,686 KiB, worst frame 83 MB | **668 / 1,714 KiB, worst 12.9 MB** |
| gen 0 collections per frame, pad / launch | 0.28 / 0.74 | 0.20 / 0.38 (gen 2: none in the run) |
| `pw.nearby` (debris, the launch) | 2.3 ms, 995 KiB | 0.87 ms, 81 KiB |
| scene nodes, 600-part pad / launch end | 9,408 / 6,337 | 8,944 / 6,080 |
| first build of the 600 parts | 1.4 to 2.2 s (3.5 s measured under load in plan 391) | 1.4 to 1.9 s |

**The laptop meets the goal on the numbers it can make:** 60 fps on the pad (45 asked), 48 to 51 in the launch (37 asked); the stage presses after the first stay under 50 ms of script; the first press is 60 to 75 ms, above the 50 asked for. Its remaining 60 to 75 ms is ten to fifteen things of 2 to 10 ms (the split 4, the drag occlusion of each new piece 5 to 10, the node layout 8 to 9, a HUD refresh 6, 100 methods the warm-up did not reach 10 to 13 ms of JIT, a collection) and no one of them is the one to take.

**Physics did not change.** `launch` of the Kerbal X: altitude 3896.5029 m, vertical speed 265.0219 m/s, stage 6, 70 parts, UT 11730.7031 s; `ascent` to 84,134.7908 m at 218.6 s (stage 3, 28 parts, vertical speed 59.4503 m/s); `launch` of the CPU Test 600 (stage every 2 s): altitude 2587.3252 m; its pad altitude 18.3909 m. All identical to the figures plan 391 recorded (and to the baseline build) to every printed digit.

**Expected on the owner's desktop** (5800X3D, 9070 XT): the work that was 10 ms or more in the profile above is CPU and is the same code, so the script times carry over roughly; the GPU part is a fifth of the iGPU's. The desktop ran 8 fps and 4 fps before plan 391; this plan lowers the launch frame by about 10 to 15 %, the first stage press by about 8 times and the later presses by 1.5 to 2 times. The measurement on the desktop is still the one that settles it.

## Not done, and why

- **Merging each part's meshes (item 3 of the request).** The trees of the parts that nothing looks nodes up in are collapsed (464 nodes of 9,408), but a part that gimbals, deploys, opens a chute, lights, glows, links or burns keeps its tree because the code that animates it holds nodes of it by name; those parts are about 60 % of the 600 (struts, parachutes, engines, separation motors) and a merge would have to rewrite every capture. A `MultiMesh` per repeated part was not tried: the parts are posed one by one. The 9,000 nodes cost 1 ms of the root's notification a frame (0.3 after the root-write tolerance) and some of the renderer's 8 to 9 ms; the frame is at 60 fps without it.
- **Debris posing every frame (item 2, second half).** Debris in the bubble is within 2.5 km and drawn only for the nearest 24 within 100 km, so "far debris" does not exist as a case; the per-piece posing costs 1.4 ms with 20 pieces and the per-part state calls are 2 to 3 microseconds each. What did cost was the sim side (the collision boxes, the double write, the allocation), which is fixed.
- **First build (item 5).** The profile of the 1.4 s: the 44 part templates 0.55 s (a texture upload per texture 4 ms, 0.35 ms to duplicate a part's tree), the plumes of 142 engines 0.25 s (each measures its bells from the model's vertices), the rest per-part captures (0.1 s less with the masks). A worker thread cannot make nodes, and decoding the textures and parsing the `.mu` files off the main thread is 0.1 s of it. The plume measure per part definition (variants and shrouds decide the nozzles, so the cache needs a key that was not worth the risk here) is the next 0.2 s.
- The owner's desktop has not been measured.

## Tests

`LargeCraft401Tests` (Sim, 6): the profiler's hitch log (a slow frame is logged with its largest scope first, none before the warm-up); `PartListLineage` (a derived list shares the root of its source, a chain keeps one root, an unrelated list is its own); `LiveMassRefresh` results are derived from the list they refreshed; the body-frame conversion is kept for the same list and centre of mass and redone for another (and back); the render parts follow the list and its centre of mass through the cache (a second list with other masses moves every rebased position by the centre-of-mass shift, the first list still answers as it did); a split into 12 pieces gives every activated id, chute, temperature and crew record to the piece that holds the part and loses none (the activated, chute, temperature and crew maps' union is the vessel's). `LargeCraft391Tests` and `LargeCraft401Tests` share an xUnit collection (the profiler is static). Harness: the Kerbal X `launch`, `ascent`, `staging` (framesWithMismatch 0, the stage cards against the session), `variants` (13 of 13 objects), `linked` (6 of 6 within 1 cm), `chute` (0 mismatches), `iva` (plan 403, passes) and the benchmark craft's `pad-idle` and `launch`. Full `dotnet test` once at the end (below).
