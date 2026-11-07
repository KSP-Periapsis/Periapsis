# Plan 1537: the hub uses the terrain's on-screen detail rule

**Branch:** `1537-hub-terrain-detail-rule`. Task doc: `1537-hub-terrain-detail-rule-task.md`. Status: **implemented**.

## Problem

Plan 1508 found that the hub (space-centre scene) never gives the terrain its camera's field of view and viewport height (`BodyNodes.CameraFovDegrees`, `ViewportHeightPixels` were set only in `Boot.PoseNodes`, the flight's path, not in `PoseHub`). The hub therefore kept plan 1499's legacy distance rule and whole index grids; the pixel split rule and the index decimation acted in flight only. Owner rule (2026-11-07): anything that helps performance without lowering fidelity is a go.

## Change

`Boot.PoseHub` sets `_bodies.CameraFovDegrees` and `ViewportHeightPixels` exactly as `PoseNodes` does, before `_bodies.Update`. Nothing else in the hub changes. Harness: `PERIAPSIS_TOUR_COMPARE="a.png|b.png;..."` makes `-harness tour` write the picture difference (`ImageCompare`) of existing pictures, so two builds' `hub-view.png` can be compared with a noise floor.

## Outcome (2026-11-07)

Method: `-harness tour -tour-ab-only zzzz -tour-quality 1 -tour-size 1920x1080 -tour-shadow-distance 5000` (plan 1508's), vsync off by the tour (plan 1497), baseline worktree of `origin/main` (`022fd4e4`) against the branch, run alternately, four pairs (the first run of each had no `-tour-size`, listed apart). The GPU is shared and drifted by up to 5 ms between identical runs, so read the pairs, not the absolute values.

| Pair | gpu median base / branch (ms) | render CPU base / branch (ms) | primitives base / branch |
|---|---|---|---|
| 2 | 19.29 / 12.50 | 3.40 / 2.86 | 694 433 / 651 169 |
| 3 | 16.37 / 17.12 | 3.19 / 3.18 | same |
| 4 | 18.57 / 18.15 | 6.39 / 4.90 | same |
| 5 | 19.24 / 17.18 | 6.99 / 4.69 | same |

- Triangles of the main viewport: **-6.2 %** (694 k to 651 k; the chunks drawn stay 213, the decimation takes whole-grid chunks to every 2nd or 4th vertex).
- GPU median: mean of the pair ratios 0.89 (0.65, 1.05, 0.98, 0.89); render CPU: ratios 0.84, 1.00, 0.77, 0.67; never worse than the noise.
- Vertex spacing on screen: median 16.2 to 20.9 px, worst 29.3 to 31.9 px: inside the Medium preset's 32 px target (plan 1499), i.e. what flight already draws.
- **Picture** (`hub-view.png`, same scene, 1920x1080, Medium): base against base 0.000 to 0.002 mean absolute difference, 1 of 255 at the 99.9th percentile, 0.001 to 0.003 % of pixels over 8 (the noise floor); base against branch (two pairs) **0.006 and 0.007 mean, 99.9th percentile 1, 0.023 and 0.024 % of pixels over 8** (about 500 pixels of 2 M; the version label in the corner reads `-dirty` on the branch). The 99th percentile channel difference is 0 in both. One branch run (the first, `new1`) differed from the other branch runs by 3.8 mean in shadows (the run after a fresh build; the base-against-new1 difference equals new1-against-new2): it is an outlier of that run, not of the rule, and the three later branch runs are pixel-equal to base within the figures above.

Fidelity is unchanged within plan 1499's and 1516's tolerances (no visible change; spacing at or under the preset target).
