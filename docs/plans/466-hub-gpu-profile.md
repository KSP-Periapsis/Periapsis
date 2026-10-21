# 466-hub-gpu-profile.md - what the hub's GPU time goes to, measured per feature at Low and Medium (Godot head, harness only)

**Status:** DONE (2026-10-21). Godot head harness (`tour` scenario) and docs; no shader or scene change landed (see "Tried"). Branch `466-hub-gpu` (first numbered 465; renumbered when the helicopter plan took it).
**Fixes:** nothing is removed from `known-bugs.md`; the hub CPU entry is corrected (the buildings cost the GPU nothing) and a GPU entry with this plan's numbers is added.

## Problem

Plan 461 and the hub CPU entry of `known-bugs.md` say the hub is GPU-bound on the integrated-graphics laptop ("17 of 19.9 ms at Low") and that its 500 draw calls are the lever. Neither was measured per feature.

## Method

`-harness tour -tour-ab-only " " -tour-quality <0|1> -tour-size 1920x1080`: for every switch of `Boot.TourToggles`, four (now `PERIAPSIS_AB_REPS`) times a window with the feature on, then one with it off, a few seconds apart (the laptop's GPU is shared with other processes: the same build read 17.6 ms at Low in one run and 12 to 14 ms in the next, so only ratios inside one run mean anything). The table is the mean of GPU ms off over GPU ms on (the renderer's own GPU timing, `ViewportGetMeasuredRenderTimeGpu`). New switches: the home body hidden (the old "home terrain hidden" did nothing: the body update rewrites the terrain's visibility every frame), the terrain drawn with a plain lit and a plain unshaded material (the raster and vertex floor), the 2D interface, the stars, the buildings' shadows, anisotropic filtering off and 16x. The switch list had been cut at 18 of 20 (the colour-map smoothing was never run); `ToggleCount` is now an upper bound. The tour also saves `hub-view.png` and reports `homeChunkLevels` (drawn terrain chunks per quadtree level).

## Result: GPU time of the fresh hub, a feature switched off (share of the whole = 1 - ratio)

Fresh hub, 1920x1080 window, GPU ms: Medium 22.5 (a second run 23.9), Low 17.6 (12 to 14 in later runs). Draw calls 528, primitives 742k, 213 terrain chunks (levels `0:1 1:13 2:21 3:21 4:21 5:21 6:21 7:21 8:22 9:19 10:17 11:11 12:4`).

| switched off | Low | Medium |
|---|---|---|
| home body (terrain, water, sky shell, buildings: all under its node) | 0.21 | 0.15 |
| terrain pixel shader replaced by a plain lit material | 0.56 | 0.50 to 0.54 |
| terrain plain and unshaded (raster and vertex floor) | 0.48 | 0.42 to 0.43 |
| terrain ground noise and procedural dressing | 0.74 | 0.72 |
| terrain detail and procedural both | 0.62 | 0.62 |
| terrain detail textures | 0.89 | 0.91 |
| biome dressing | 0.97 | 0.97 |
| colour-map smoothing | 0.95 | 0.99 |
| home water | 0.92 | 0.94 |
| atmosphere shells (the sky) | 0.92 | 0.94 |
| distance haze | 0.99 | 1.06 (noise) |
| sun shadows (off at Low already) | 1.02 | 0.96 |
| the buildings' shadows | 1.00 | 0.98 |
| the buildings (303 of the 528 draw calls, 178k primitives) | 1.00 | 1.02 |
| 2D interface | 0.94 | 0.99 |
| stars background | 1.04 | 0.99 |
| other bodies, primary vessel | 0.98, 1.00 | 0.99, 1.01 |
| anisotropic filtering off / 16x | - | 0.98 / 1.05 |
| 3D render scale 50 % | 0.78 | 0.58 |
| quality preset Low / Medium / High instead | 1.08 / 1.58 / 2.05 | 0.64 / 1.00 / 1.49 |

Medium in milliseconds (of 22.5): the terrain pixel shader 10.6 (ground noise 5.0, detail textures 2.0, biome 1.4, the rest 2.2), its lighting and shadow reception 2.4, its triangles and raster 3.4, the water 1.4, the sky shell 1.4, FSR 2.4 (77 % bilinear: 0.89), everything else 3.3 less those. About 75 % of the GPU time follows the pixel count. The ground noise's lookup itself (a function with no hash: 0.86) is 14 of the 24 %. With the depth prepass off in `project.godot` the hub takes 46 ms: the prepass is what keeps the terrain shader to one run per pixel. The buildings cost the GPU nothing, so the 500 draw calls are a CPU matter only. The tour's wall-clock columns stop at 16.65 ms even with the vertical sync set to disabled (the background window is held at 60 Hz): only the GPU column shows what a change saves.

## Tried, and not kept

- **Hash and octave rewrite.** The noise cell's eight corners share their coordinate products (6 multiplies, not 24: 22 integer multiplies a lookup instead of 40, same values), the ground noise's six coarse and four fine octaves written out instead of looped over constant arrays with a matrix picked by `k % 3` (same values), and the same hash change in the water shader. A/B inside one run (old code against new, 12 pairs): GPU ratio **0.994** (0.93 to 1.06). The driver already did both; removed again.
- **Anisotropic filtering** off: 0.98; 16x: 1.05. The terrain's textures are not what costs.
- **A far-sea shortcut and a skip of the terrain under opaque far water** (about 2 % each at the hub's framing, the sea being a tenth of the pixels) and **horizon culling of chunks** (about 2 %): not built, below what the shared GPU's run-to-run noise (about 5 %) can show.

## What is left (in `known-bugs.md`)

Fewer pixels or fewer noise lookups per pixel: the ground colour of mid and far chunks baked into a texture when the chunk is built (the largest, and needs the colour function in C#), the coarsest octaves per vertex, a cheaper upscale than FSR (visible), culling beyond the horizon.

## Tests

No `sim/` or `data/` change. `dotnet build` of `godot/`, `sim/` (net8.0 and netstandard2.1) clean. Harness `tour` runs listed above (Low and Medium, A/B of 22 to 26 switches).
