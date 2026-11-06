# Plan 1505: loading time

**Branch:** `1505-loading-time`. Task doc: `1505-loading-time-task.md`. Owner approved implementing directly (2026-11-06).

## Goal

Shorten the waits between start, main menu, space centre, editor and flight on the stock install and on a heavily modded one, without changing behaviour and without a larger memory peak. Ideas came from a loading-time mod for the original game (read ahead on background workers, decode off the main thread, no fixed waits, per-file work in parallel); no code was taken from it.

## Measurement (nothing guessed)

`-harness loading -loading-menu-wait 10` (15 for the modded copy), quality 0, `--max-fps 30 --audio-driver Dummy`, fresh temp saves and settings, 8-core laptop shared with other agents (runs differ by seconds). New log lines: `start menu shown N ms after the engine started` and, per phase of the part-model read, `part models: <phase> done at N ms (files decoded so far, thread-ms)`. `LoadTimeline` already splits each load into steps.

Findings, before:

- Start to menu: 2.2 to 3.8 s on both installs (the menu does not wait for the data; the install reads run on workers behind it).
- Menu to hub: the step "Loading the game's data" is the wait for the preloaded install data. Stock 3.5 and 5.3 s, modded 35 s. The cause is `BootstrapData`'s `part models` read: stock 8 to 10 s, modded 57 to 67 s.
  - In it, `PartHullPoints.Build` took 8.2 s of the stock 9.1 s: one core, every part model, 600 directions per vertex.
  - Modded only: `ComputedDragCube.AddForModParts` rasterised 700 third-party parts on one core: 15 s of the 25 s between the part catalogue and the drag-cube table, and `PartModelData` waited for that table before it began (plan 420 ordered it so for the mesh boxes alone).
  - 8.4 million triangles went through one 9-double array each (800 MB of garbage) and every vertex was carried to the model frame once per triangle that shares it (about six times).
- Hub to editor: 3 to 5 s, of which the catalogue's first page of part pictures, drawn one a frame (a pool of one stage).
- Editor to flight: 1.6 to 3 s (mostly the first frame); unchanged.
- Space-centre build, planet and terrain settle (6 to 11 s of a hub load on this machine) are engine work (first-frame shader compile, JIT) and chunk generation; a larger terrain upload budget was tried (2 to 12 ms behind the screen) and measured no better than noise, so it was removed.

## Changes

1. `PartHullPoints.Build(parts, root, parallel)`: parts on all cores (entries joined in part order: the same dictionary), vertices deduplicated, direction table as plain arrays, and the scan skips a block of 32 vertices for a direction when the block's bounding box cannot reach the best dot so far (by more than 1e-9); the points are exactly the plain scan's (test `PartHullPointsTests`, including ties).
2. `PartModelData.Build` starts the hull points first on their own task, and takes the mesh-box rule lazily (`meshBoxSource`), so the ladder, hatch, RCS, node and robotic reads no longer wait for the drag-cube table.
3. `ComputedDragCube`: parts rasterised in parallel (joined in part order), triangles in one flat array; `PartMeshBounds.ForEachTriangle` carries each vertex once.
4. `PartPreviewRenderer`: a pool of 4 stages and a settable time budget; the editor gives 30 ms a frame while its loading screen is up and puts the 5 ms back when the first frame is ready.
5. Instruments: `ModelExtractCache.ReadStats`, the phase log lines above, the menu time line.

Not done: a read-ahead of texture files on I/O workers (the install's texture reads are already on a worker with a bounded cache, plans 420 and 461; they were not the cost measured); the config database parse (4.9 s modded, 0.8 s stock) and the part catalogue build (1.7 s modded) stay serial per file group; the first-frame shader compile.

## Outcome

Seconds, `-harness loading`, two runs of the baseline (a worktree of `origin/main`) and of the branch per install, run alternately on a shared 8-core laptop (spread between runs 2 to 5 s, so read the ratios of the big items, not the small ones). Quality 0, 1280x720, 30 fps cap. Stock install / modded copy (`KSP-modtest`, 1,500 model files):

| Transition | Stock before | Stock after | Modded before | Modded after |
|---|---|---|---|---|
| Engine start to start menu | 2.2 to 2.7 | 2.2 to 3.8 (unchanged) | 2.6 to 3.0 | 2.6 to 3.4 (unchanged) |
| Install data read ahead (part models, wall from menu) | 9.1, 10.7, 16.7 | 3.2, 3.8 | 66.9, 56.8 | 13.5, 13.7 |
| Menu to space centre, whole load (new game) | 15.5, 20.5 | 16.2, 11.4 | 61.5, 48.7 | 15.4, 14.4 |
| of which "Loading the game's data" (wait for the read) | 3.5, 5.3 | 1.9, 1.2 | 34.8 | 2.5 |
| Space centre to editor | 5.0, 5.4 | 3.2, 4.5 | 8.6, 7.5 | 4.0, 4.1 |
| Editor to flight (launch) | 1.8, 1.6 | 1.8, 1.7 | 4.7, 3.2 | 3.3, 2.7 |
| Saved game (Continue) to flight | 10.9, 9.8 | 9.7, 10.0 | 13.2, 13.2 | 10.7, 11.7 |

What did not move: the first-frame stall of the hub ("Preparing the planet" 3.6 to 4.7 s, one frame of shader compile and JIT in the editor build), the space-centre build (3.3 to 6.1 s) and the terrain settle (2.2 to 4.3 s); they are the whole of a stock hub load once the data wait is gone, so the stock whole-load figure moves less than the read-ahead does (and when the player sits in the menu for more than 3 s, as the stock read now allows, the data wait is already zero). The modded install gains most because its part-model read, which the hub waited for, was 57 to 67 s and is now 13 to 14 s (the drag cubes of 700 mod parts and the hull points were single-core).

Memory: the extraction cache, as before, holds the models of one read until it ends; the added parallelism only decodes models sooner. Sampling the largest Godot process's working set once a second over a whole run (other agents' Godot runs share the name, so the figure is an upper bound and noisy): stock 8,643 MiB before, 8,684 after; modded 8,233 before, 8,813 after (the difference is within what two runs of the same build differ by here, but it is not shown to be zero; a clean managed-heap figure needs a quiet machine).

Verification: `PartHullPointsTests` (3: block-skipping scan equals the plain scan on a random cloud with repeats, on a cylinder and grid with ties, empty); quick tier Data 1,297 and Sim 5,679 passed (1 skipped); install-backed hull, drag-cube, bootstrap, extent, attach tests (23 Data, 64 Sim) passed; `-harness loading` `failures: []` on both installs; build 0 warnings.
