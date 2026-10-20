# Plan 450: the hub leak after a flight, and the segfault at exit

**Fixes:** "Harness `tour`: the hub after the tour holds 121 % of the fresh hub's 3D nodes and costs more per frame" (plan 431) and
"Harness: a segfault at exit remains in `report`" (plan 431). Both removed from `known-bugs.md`.

## The leak

`tour` now records, for every step, the Node3D count by class (`nodes3DByType`) and by path of the first five levels
(`nodes3DByPath`). Comparing the fresh hub with the hub after the tour: the only large difference was 344 Node3D under the HUD's
panels, the Crew window's portrait tiles (each a `SubViewport` with a world of its own and the in-cockpit figure). They were built
for the flight's crew, kept when the craft was terminated in the tracking station, and drawn by the hub for ever. (The map's 44
extra nodes are its orbit lines, built on first use and kept; 2 % of the hub, left.)

Fix: `CrewPanel.ReleaseTiles()` frees the tiles; the hub's per-frame pose calls it when the frame holds no vessel
(`Boot.PoseHub`). The next launch makes them again through the crew warm-up.

Measured (`-harness tour -tour-bodies 1 -tour-quality 0`, 1152x648, same machine, before then after):

| | before | after |
|---|---|---|
| hub after tour, Node3D (fresh hub 1,850) | 2,239 (121 %) | 1,895 (102 %) |
| hub after tour, median frame | 20.4 ms (122 % of fresh) | 16.7 ms (100 % of fresh) |
| hub after tour, CPU render time | 6.2 ms | 4.6 ms |

`tour` passes.

## The exit segfault

The entry guessed a busy worker. At exit of `-harness report` no worker was busy (pool empty, crew warm-up and prefetch done), and
`JitWarmup` (which can run 30 s) now stops and is joined in `Boot._ExitTree` anyway. The cause was the crew portrait tiles: the
log showed 3 leaked `Framebuffer` and 3 `Canvas` RIDs and "3 framebuffer cache instance(s) still in use" (the three tiles of the
crew relaunched by Revert to pad), and `vessels`, which builds no tiles, exits 0 with the other leak warnings. Tiles still alive
when the renderer shuts down segfault the engine. `Boot._ExitTree` now frees them at once (`ReleaseTiles(immediate: true)`).
`report` exits 0 (was 139) and its leak warnings for framebuffers and canvases are gone.

Not fixed, noticed: once, with two Godot processes sharing the machine, `report` threw `ObjectDisposedException` in
`VesselNodes.Update` (a stale part node) in the frame after Revert to pad; it did not recur in five solo runs.
