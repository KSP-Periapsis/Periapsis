# Plan 1516: bake snowy terrain chunks too

**Branch:** `1516-snow-ground-bake`. Task doc: `1516-snow-ground-bake-task.md`. Status: implemented. Owner approved ("improve without perceptible fidelity loss"; memory: modest PCs).

## Problem

The plan-501 ground bake (`TerrainGroundBake`) rejected every chunk with a family snow share above `SnowShareThreshold` (0.02) at any texel, and those chunks drew with the full per-pixel ground block (about 80 integer-hash evaluations a pixel). Plan 1502 measured 131 of 160 eligible chunks rejected in the badlands 300 m view (138 of 166 in this plan's run); plan 1503 found 9 of 126 in the hub. In a mountain view most of the ground ran the full shader. The reason for the rejection: the shader's snow cover is `smoothstep(-0.15, 0.25, n_mid + 0.5 n_fine + (snow share - 0.5) * 0.8)`. It takes half of the fine noise in, and that is per pixel, so the cover's patch edges cannot be a texture.

## Change

The ground colour is almost linear in the snow cover (the snow share of the family mix and the rock share that takes what the cover gives back, then the beach, the tone and the tint, all multiplications and sums; the rock share's clamp is the only bend). So a snowy chunk bakes two colours and the cover's argument, and the pixel makes the cover:

- **Ground texture** (256 x 256, unchanged format): the ground at cover **0**, alpha the coarse noise as before. For a chunk with no snow it is what it was (the cover there was 0 to within the 0.02 share).
- **Snow texture** (new, only a snowy chunk's, same layer index in a second array): **128 x 128** texels, RGB the ground at cover **1** (sRGB code over `SnowColourScale` 2.5, snow under a bright noise passes the ground's 1.5), alpha the cover's argument without the fine noise, `n_mid + (snow share - 0.5) * 0.8`, coded over -0.8..0.8 (one code step 0.006, the cover's ramp is 0.4 wide).
- **Shader** (`TerrainShader` baked variant): for an instance with `bake_snow` set, `cover = smoothstep(-0.15, 0.25, argument + 0.5 * n_fine)` with the pixel's own fine noise (the one the ratio already makes), `ground = mix(ground at 0, ground at 1, cover) * ratio`. An instance with no snow reads one texture as before (a uniform branch).
- **Cover argument footprint.** The patches are the far tail of the coarse noise (a share of a few per cent needs the sum to reach 0.2 or more). With the ground texture's per-texel octave retirement the 128 m and 256 m octaves were gone in the coarse chunks and most small patches with them (first picture: mean difference 1.2 / 255 against the full shader at the mountains 10 km view and visibly fewer patches). The argument is baked with 0.4 of the texel footprint (`SnowArgumentFootprintScale`; a facing pixel covers 0.3 to 0.65 of a texel at the quadtree's 20 px vertex spacing): difference 1.0 / 255, patches back.
- `TerrainBakeSystem`: no rejection path any more (`RejectedForSnow` is `SnowyBaked`, a count of snowy bakes); a slot keeps `Snowy`, written with the layer and applied to the instance uniform.

## Memory

| | before | after |
|---|---|---|
| ground array (160 layers x 256 x 256, mips) | 53.3 MiB | 53.3 MiB |
| snow array (160 layers x 128 x 128, mips) | none | 13.3 MiB |
| total video memory of the bake | **53.3 MiB** | **66.7 MiB** (+25 %) |

The proposal in plan 1502 was doubling to 106 MiB. The snow texture is a quarter of the ground one: what it holds (the full-snow colour and the cover's argument, no fine noise) is as smooth as the ground's coarse part, and a snowy chunk's second texture at 128 texels is 1.75 to 235 m a texel across the levels, no coarser than the 128 m noise octave it carries at the levels the quadtree draws at that distance. Both arrays are fixed; the layer capacity stays 160. In the badlands view the 166 eligible chunks now exceed it by 6 (6 draw with the full shader, "dropped for layers"; before, 138 were rejected and 37 baked); raising it to 192 costs 12.8 MiB more and is left to the owner.

## Measurements (1920x1080, Medium, vsync off, sun 80 degrees, `-harness bodylook` with `PERIAPSIS_LOOK_MEASURE=1`, one Godot process at a time, base and branch alternating; GPU median over 90 frames, ms)

| View | base (plan 1515's main) | this branch | chunks baked / eligible (base -> branch) |
|---|---|---|---|
| badlands 300 m | 10.06, 10.65 | 9.37, 9.79 | 37 -> 160 of 166 |
| badlands 10 km | 9.15, 9.41 | 7.89, 8.95 | 10 -> 67 of 73 |
| mountains 300 m | 10.33, 10.32 | 9.35, 9.47 | 44 -> 144 of 144 |
| mountains 10 km | 9.60, 9.49 | 9.07, 9.24 | 22 -> 47 of 47 |
| hub (`-harness tour -tour-ab-only zzzz`, fresh hub) | 7.09 (wall 10.69) | 7.05 (wall 9.4) | 117 -> 126 of 126 (9 snowy) |

The GPU is shared, so the pairs are the comparison, not the absolute value; the saving is 0.5 to 1.3 ms a frame (5 to 12 %) in the snow-bound views (100 to 120 chunks moved from the heavy path), and nothing measurable in the hub (7.09 to 7.05 ms: 9 chunks). The bake costs workers more: the hub run took 45.1 s of worker time for 138 bakes against 31.2 s for 131 (the snow texture adds a 128 x 128 pass and a second coarse-noise evaluation per snowy chunk; background threads, below normal priority). The baked path still runs the fine noise, the detail lookups, the lighting and the haze per pixel.

## Picture difference (sun 80 degrees, same views, 1920x1080)

Mean absolute difference over the three colour channels, of 255, against the picture the full ground shader draws (`PERIAPSIS_TERRAIN_BAKE=off`; the base build's badlands pictures equal it to 0.00, every visible chunk there was snowy and rejected):

| View | base | branch | channels differing by more than 16 (branch) |
|---|---|---|---|
| badlands 300 m | 0.00 | 3.92 | 0.01 % |
| badlands 10 km | 0.00 | 6.12 | 6.5 % |
| mountains 300 m | | 1.70 (against the base) | 0.06 % |
| mountains 10 km | | 1.02 (against the base) | 0.01 % |

What the numbers are: the 300 m badlands difference is a constant colour offset over the whole picture (signed mean, R +8.4, G +3.0, B -0.4 in 255, identical in every row band; the picture looks the same side by side) and it is **the same with the snow mixing switched off** (3.92 against 3.92): it comes from the plan-501 bake of the badlands' red soil (the baked colour is a few per cent redder than the live one), not from the snow, and it was invisible before only because every chunk of that view ran the full shader. The 10 km badlands view differs in the snow patches' fine edges (the baked argument is per texel, the live one per pixel); with the snow mixing off the mean is 5.61 but 12.3 % of channels are over 16, with it 6.12 and 6.5 %. The first version of the argument (texel footprint) left out most small patches (mountains 10 km 1.20, snow clearly thinner than the live picture); the 0.4 footprint brought them back (1.02). Pictures: `<scratchpad>/n4/out/look-5-new-*.png` (branch), `b3/out/look-5-old-*.png` (base), `f1/out/look-5-full-*.png` (full shader), mountains in `n3`, `b4`, `diff_bad300.png` (x20 difference).
## Tests

`TerrainGroundBake501Tests`: a bare chunk has no snow texture and a snowy one a 128 texel one with the full mip chain; the snow texture is as bright as the cover-0 ground and its argument varies; the exact colour at cover 0.25, 0.5 and 0.75 is within 6 % of the mix of the two ends (a test bound, not a measured worst case). Harness: `bodylook` and `tour` print `bakeSnowyBaked` where they printed `bakeRejectedForSnow`.

## Not done

- Layer capacity for the badlands case (see Memory).
- Snow in the airless bodies' bake (they have none yet: plan 1502's list).
