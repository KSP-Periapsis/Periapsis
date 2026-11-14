# Plan 1655: stacked laps, repeated laps and the direction of a long path

**Status:** done. **Branch:** `1655-orbit-line-fixes`.

## Problem (owner, 2026-11-14, while playing)

1. "Warp here" on a path where several laps lie on top of each other sometimes took the next lap and overshot: the click took the nearest point on screen, and stacked laps are equally near.
2. A later lap that is the same as the one before it (an encounter that barely bends the path) was drawn again on top.
3. A long path (a transfer, a path through several encounters) gave no hint of which way it runs.

## Design

`sim/Presentation/OrbitLapRules.cs` (pure, tested):

- `ChooseLap`: of the pick candidates within `OverlapPixels` (6 px) of the nearest, the earliest whose time is still ahead of now; the nearest when none is. `ManoeuvreEditor.TryFindOnLines` collects every path's candidate inside the pick distance and asks it (a retime keeps the nearest, on its own path). The hover dot uses the same pick, so it shows where the click will go.
- `MaxDeviation`: the largest distance from a later lap's points to an earlier polyline about the same body (local edge search, first point scanned in full). `OrbitLines.AddPatchChain` leaves out the line of a later patch about the starting body whose deviation from the first segment (or an earlier such patch) is within `DuplicateLapPixels` (3 px) times the metres per pixel at the camera's orbit distance. The deviation is worked out once per pair of sampled point lists (they are replaced when the path is sampled again) and cached, so a frame compares one number against the zoom's margin. The pick path stays.
- `ApplyGradient`/`SegmentFade`: the open lines of one path (vessel or planned orbit: current, patches, transfer, in the order travelled) get a brightness from 1 at the craft to `GradientEndBrightness` (0.4) at the end, shared by their drawn points. A closed whole orbit stays at 1. `OrbitLine.FadeStart`/`FadeEnd` carry it; `OrbitLineNodes.Build` bakes it into the ribbon's vertex colours (the material multiplies them with the line's own colour, so each segment keeps its colour family), and the ribbon signature includes the fades so a still line is not rebuilt.

## Outcome

- Tests: `OrbitLapRulesTests` (6). Harness `-harness map -site orbit` passes; `map-transfer.png` shows the gradient along the transfer and its patch.
- Frame cost (`PERIAPSIS_MAP_PERF=1`, two runs each, branch against an `origin/main` worktree, mean map update ms): vessel 0.70/0.94 against 1.02/0.99; two nodes 1.04/0.99 against 1.73/0.88; transfer 0.65/0.52 against 0.52/0.50; system 0.96/0.74 against 0.71/0.65. Within run-to-run noise; frame wall time 16.5 to 17.4 ms in both (vsync).
- Not verified in a harness: a real flyby whose later lap is hidden (the unit test covers the rule; no stock scenario sets one up).
