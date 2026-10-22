# 502-terrain-colour-bake.md - the home terrain's ground colour baked per chunk (Godot head)

**Status:** DONE (2026-10-22). Branch `502-terrain-colour-bake` (written as plan 501: the jet-glow plan took that number first, so code comments and the harness switch names say "plan 501" for this work).
**Fixes:** the lever of `known-bugs.md` "Godot hub: the GPU takes 22 ms ..." (plan 466): its "bake the ground colour" item is deleted; the entry stays open for what is left.

## Problem
Plan 466: the terrain's per-pixel ground block (coarse noise octaves, biome dressing, shore sand, colour tint) is a large share of the hub's GPU time.

## Change
- `data/Geometry/TerrainGroundBake.cs`: the shader's ground block in C# (float32, the same hashes and constants), run per chunk on 1 to 3 background threads into a 256 x 256 RGBA8 texture with mips (sRGB code of colour / 1.5, coarse noise in alpha). Left to the GPU: the four fine octaves, the sea-floor mix (per-pixel depth, so the coast stays pixel sharp), detail textures, light, haze. A chunk with snow is rejected by the bake (the fine noise moves snow patch edges); a chunk of level 9 or shallower with a shore keeps the full shader (the sand band is thinner than its texel).
- `TerrainShader`: one template, two programs (`Strip` of marked parts): the full one unchanged except the colour map is not read where the ground replaces it, and a baked variant without the ground functions (a branch around them leaves the registers of the heavy path; a separate program is what saves time). The baked material follows the full one's uniforms (`SyncBaked`, every 4th frame).
- `TerrainBakeSystem`: fixed 160-layer array on the RenderingDevice (an `ImageTextureLayered` of 192 layers cost 450 MB more working set), per-instance `bake_layer`, nearest chunks first, hidden chunks give layers back, a preset or biome change re-bakes with the old layers showing. `PERIAPSIS_TERRAIN_BAKE=off` for the before picture.
- Harness: tour switches `terrain baked ground off` and `terrain as before plan 501`, `PERIAPSIS_TOUR_BAKE_DIFF=1` (tour) and `PERIAPSIS_TERRAIN_BAKE_DIFF=1` (terrain scenario) save the view with and without and report the difference (`ImageCompare`); the tour reports GPU ratios as median and ratio of sums, and video memory.

## Outcome (laptop, shared GPU)
- Quality, baked against full shader, same view: hub (Low) mean 0.69 of 255, p99 5, 0.2 % of pixels over 8; terrain scenario Low/Medium west 0.11/0.08, 20 km up 0.001, low ridge view 0.21/0.16 (p99 8/7). Pictures: `scratchpad/o40` (hub Low), `o41` (hub Medium), `o50`, `o51` (terrain: `terrain-*.png`, `-nobake.png`, `-diff-x16.png`). No seam in the x16 differences; the differences are 8-bit quantisation contours and the grain's scale.
- GPU, baked against before (ratio of sums, pairs 12 to 20): 1080p Low 1.07, Medium 1.07 (60 Hz capped, GPU clocks drop: understated); 3840x2160 (GPU bound) Low 1.18 (12.1 to 14.3 ms), Medium 1.2 to 1.31 (17.9 to 23.4 ms). The full ground block is about 12 % of a 1080p hub frame now, not the 28 % plan 466 measured.
- Hub: 116 of 213 chunks baked, 9 rejected for snow, the rest shore or deeper than the cache; bake 3.8 to 8.3 s of worker time, main thread under 0.1 s in total.
- Memory: 341 KiB a chunk, 53.3 MiB the array (160 layers); the renderer reports +72 MiB video texture; the process working set rises by 300 to 500 MB on the AMD integrated GPU (driver padding of array layers; a run-to-run noise of about 100 MB).
- Pre-existing, not from this plan: the default `tour` fails "hub after the tour takes 366 to 400 % of the fresh hub's frame time" with or without the bake (the fresh hub runs uncapped, the later ones at 60 Hz).
