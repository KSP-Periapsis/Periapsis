# Plan 1498: what limits the hub's frame time at Medium, and a settings window that keeps its width

**Branch:** `1498-hub-perf-settings-width`. Task doc: `1498-hub-perf-settings-width-task.md`.

## Problem

1. The owner asked what limits performance in the hub at the Medium preset, shadow distance 5000 m, 1920x1080.
2. Settings > General was "very wide": 1740 px at 1920x1080 and wider than the screen at 1152x648 (the right half cut off).

## Part A: measurement (hub, `-harness tour -tour-ab-only zzzz`, vsync off, `PERIAPSIS_FRAME_PROF=1`, window 1920x1080, Medium, shadow distance 5000 m, shared machine, 3 runs each, medians)

The hub is **GPU-bound**. Wall frame 9.3 to 9.5 ms (about 105 fps); renderer GPU 7.0 to 7.6 ms; renderer CPU 2.4 to 2.9 ms; our own scopes (`hub.pose` and the rest) 0.75 ms in all; draw calls 883, objects 883, primitives 964 k, 1856 Node3D.

| Config (3 runs) | wall median | GPU median | render CPU |
|---|---|---|---|
| Medium, shadows 5000 m | 9.31 / 9.52 / 9.52 | 7.5 / 7.6 / 7.0 | 2.4 to 2.9 |
| Medium, shadows 1000 m | 10.0 / 9.1 / 8.3 | 8.3 / 6.6 / 6.7 | 2.2 to 2.7 |
| Low (no shadows, 59 % scale), 5000 m | 7.6 / 7.6 / (15.3, a foreign GPU load) | 5.2 / 5.0 / (12.0) | 2.2 to 2.6 |

Shadow distance 5000 against 1000 m is inside the run-to-run noise: the cascades are not what costs.

GPU time by renderer pass (`--gpu-profile`, median over the printed frames, ms; the profile's own total runs about 1.3 ms above the viewport's GPU time):

| Pass | ms | share |
|---|---|---|
| Opaque pass (terrain, facilities, buildings) | 4.3 to 6.0 | about 60 % |
| Depth pre-pass | 0.85 to 1.05 | 11 % |
| 3D transparent pass (water, atmosphere shells) | 1.2 to 1.3 | 14 % |
| Tonemap | 1.0 to 1.2 | 12 % |
| Directional shadow maps | 0.17 to 0.21 | 2 % |
| Sky, canvas, copy depth | 0.1 each | 3 % |

Features switched off against the same scene, alternating on and off (3 pairs, two runs, GPU time of the off side over the on side; the first run's first half sat on a disturbed GPU, the ratios agree between runs):

| Switch | GPU after / before |
|---|---|
| Home body hidden (terrain and water) | 0.20 |
| Terrain with a plain material | 0.67 |
| Terrain unshaded | 0.57 |
| 3D resolution 50 % | 0.62 |
| Terrain detail and procedural off | 0.78 to 0.82 |
| Home water hidden | 0.87 to 0.93 |
| Atmosphere shells off | 0.84 to 0.95 |
| Facilities hidden | 0.90 to 0.91 |
| Sun shadows off | 0.93 to 0.95 |
| Stars off | 0.88 to 0.97 |
| Baked ground off | 1.10 to 1.17 (the bake pays) |
| Anisotropic filtering, 2D interface, haze, biome dressing, vessel, other bodies | within 0.9 to 1.05 |

(The three "quality preset" switches read 1.07 to 1.7 because a preset change re-runs the terrain bake inside the window; use the config table above for presets.)

### Top limiters and what to do

1. **Terrain geometry and raster, 80 % of the GPU (home body hidden: 0.20).** 964 k primitives; unshaded terrain still costs 57 %, so about 43 % is vertex and raster floor, not the fragment shader. Suggest: coarser chunk levels toward the horizon (lower the LOD triangle budget at the hub's camera distance), skip chunks behind the camera and under the hub's tilt, and a depth pre-pass only for the buildings (the terrain's pre-pass is 1 ms and doubles its vertex work).
2. **Resolution-bound fragment work (50 % scale: 0.62).** About 38 % of the frame scales with pixels. The Medium preset's 77 % scale and the Low 59 % scale are the lever; FSR 1 at 77 % did not save more than plain bilinear in the hub.
3. **Transparent pass 1.2 ms (water 7 to 13 %, atmosphere shells 5 to 16 %).** Suggest: draw the water as opaque with the sky reflection while the camera is above it, and one atmosphere shell instead of several in the hub.
4. **Terrain ground shader detail (0.78 to 0.82).** Fine and coarse detail textures cost 8 %, the procedural ground another 3 %; fade them out at hub distances (the bake already covers distant chunks).
5. **Facilities 9 to 10 %** (883 draw calls, mostly buildings): merge static building meshes per facility, or a distance LOD.
6. **Not limiters:** shadow cascades and distance (5000 vs 1000 m equal, the shadow maps cost 0.2 ms; switching the sun shadows off saves 5 to 7 %, the cost being the lookups in the terrain and building shaders), the 2D interface, vessel, other bodies, anisotropic filtering, our CPU scopes (0.75 ms), render CPU (2.5 ms, hidden under the GPU).

Tonemap at 1.0 to 1.2 ms is high for one full-screen pass: tonemapping at the 77 % scaled size would be free; check that glow or an auto-exposure pass is not enabled in the hub.

## Part B: the settings window

Measured with `-harness settings-menu` at 1152x648 and 1920x1080: the General page's notes (UI scale, throttle keys, physics rate, and the updates note) were labels without word wrap, and an unwrapped label's minimum width is its whole text. The longest (the updates note) pushed the column to about 1740 px. Every other page already wraps its notes.

### Fix

`SettingsGeneralPage.Note` makes these captions wrap (`WordSmart`, expand-fill) at the page's width, like the other pages. The window is 700 px again. `SettingsMenuCheck` now fails when the General page is wider than the window's width plus 40 px.

### Outcome

General page width 692 px at both sizes (was about 1700 px; at 1152x648 it overflowed the screen). Photos: before `settings-menu-general.png` in the harness output at both sizes, after the same; the harness JSON holds `generalWidth`.

## Harness additions

`-tour-shadow-distance <metres>` on the `tour` scenario stores the shadow distance before the measurement (with `-tour-quality` and `-tour-size`, this is the owner's hub setting from the command line).
