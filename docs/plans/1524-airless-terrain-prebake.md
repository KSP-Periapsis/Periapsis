# Plan 1524: bake the ground of the map-based bodies (airless moons and the rest)

**Branch:** `1524-airless-terrain-prebake`. Task doc: `1524-airless-terrain-prebake-task.md`. Status: implemented, but for the coarse octaves per vertex (not done, see below). Owner pre-approved ("pre-bake the airless bodies' macro field and craters, move the coarse octaves to per vertex; lower GPU ms on airless bodies, picture unchanged within the tolerances of plans 1499 to 1503 and 1516").

## Problem

Plan 1502 split the terrain shader's cost and left "pre-bake the airless bodies" for a next plan: every body but the home one (`UsesMapAsBase`) draws its own colour map as the ground, dressed per pixel by `macro_noise` (three fields of seven value-noise octaves: 21 lookups of 8 hashes), the two finest coarse octaves, the biome dressing, `body_look` (highland, slope, dust) and four crater lattices. None of it was baked (plan 501's bake was the home body's). On the moon (body 6) at 300 m the ground block was about half the frame (7.3 ms with it, 3.6 without, Low preset).

## Change

`TerrainGroundBake` is now a `partial` class; `TerrainGroundBake.Airless.cs` is the CPU port of the map-based ground block (`BakeAirlessChunk`), used by the same `TerrainBakeSystem` (same arrays, same worker threads, same layer pool: 53.3 MiB ground array and a 13.3 MiB second array).

- **Ground texture (256 x 256, the plan-501 array):** rgb = the colour without the tone (`mix(palette, rocky palette, slope) x highland x biome tone x dust`, linear, over 2.5, sRGB-coded), alpha = the tone without the fine noise (`1 + look.Macro (1.7 macro.x + 0.7 coarse)` over 2.5). The palette is the colour map at mips 5 and 6 (`MapMip`, made once per body on a worker, `BodyNodes.MakeAirlessBake`). What the pixel still does: the fine noise (`tone = max(A + 0.3 look.Macro fine, 0.12)`), the detail textures, lighting, haze.
- **Crater texture (128 x 128, the slot the home body's snow texture has):** the four lattices' brightness change is `fresh + wall . sun`, and a crater's wall term depends on the sun only through the dot product of the wall's ground direction with the sun (`sun_strength x side = flat_away . sun`). So R holds the sun-independent part, G and B the summed wall direction's east and north parts (coded over +-1), all times the strength the shader applies (`look.Crater x biome crater tone x 0.6 x far fade`); the shader takes the dot product with the live sun in the body's frame: **the bake does not depend on the time of day** and is never redone for the sun. The test checks the pair against `TerrainCraterLattice.Sum` (the shader arithmetic on the CPU) for three suns: within 2e-3.
- **Shader:** a third program, `TerrainShader.BakedAirlessShader` (the baked block has `BAKEHOME` and `BAKEAIR` marker pairs; each baked program holds one), with no macro, crater or ground-noise function in it.
- **`ground_covers` (all variants):** the colour-map base reads (texture, smoothing, `moon_map`'s crater maths) are skipped inside 20 km on a map-based body too (the ground block replaces the colour whole there and the relief bump that needed it starts at 20 km). Measured alone (the branch with `bake=0` against the base, Low): 7.29 to 6.09 ms at 300 m, 5.05 to 5.00 ms at 3 km (see the table).
- **`TerrainBakeSystem`:** takes a `ChunkBaker` delegate and an `airless` flag: no shore rule (a body with a map as base has no shore sand), no `bake_snow` instance uniform, a chunk the baker refuses (a snow share over 2 %, from a biome's family image; none of the shipped bodies' meshes have one) keeps the full shader until the inputs change (`RejectedChunks`). `PERIAPSIS_TERRAIN_BAKE=home` bakes the home body only (the before state), `off` neither.
- **Harness:** `PERIAPSIS_LOOK_VARIANTS` takes `bake=0|1` (the baked against the full shader inside one process); the report has `bakeRejectedChunks` and `bakeWorkerSeconds`.
- **Not part of the plan but needed to measure:** `ModPlugins.Discover` (plan 1522) loaded the `Periapsis.Mod.*` assemblies into the default load context; under the Godot editor (every harness run) the game's assemblies are in the engine's context, the default one cannot find `Periapsis.Data`, and every run died building the part catalogue. It now uses the context `ModPlugins` itself is in.

## Measurements

`-harness bodylook -look-body 6 -look-lat 10 -look-lon 20 -look-sun <s> -look-heights <h> -look-pitches <p>`, `PERIAPSIS_LOOK_MEASURE=1`, base = origin/main (plus the `ModPlugins` line) in its own worktree, branch = this plan, one Godot process at a time. 1152 x 648 window. GPU ms from the viewport; "variants" rows are the 20th percentile of 48 frames, median of four rounds taken in turn inside one process (plan 1502's method); the other rows the median of 90 frames.

| View | preset | base | branch | branch, `bake=0` (full shader, in process) | ground block off (`ground_on=0`) |
|---|---|---|---|---|---|
| 300 m, sun 80, pitch 30 (variants) | Low | 7.29 (6.45 to 7.30) | **3.89** (3.81 to 3.90) | 6.09 | 3.61 base / 3.58 branch |
| 3 km, sun 25, pitch 20 (variants) | Low | 5.05 (4.91 to 5.11) | **2.25** (2.17 to 2.27) | 5.00 | 2.18 base / 2.23 branch |
| 300 m, sun 80 | Medium | 8.46 | **4.61** | | |
| 3 km, sun 25 | Medium | 6.53 | **3.94** | | |

At Low the branch is at the cost of the same view with the ground block switched off (3.89 against 3.58 to 3.61 at 300 m, of which 17 chunks are still on the full shader, below; 2.25 against 2.18 at 3 km, where every chunk is baked): the ground block's whole cost is gone, 47 % (300 m) and 55 % (3 km) of the frame; the ratio branch / base is 0.53 and 0.45 at Low, 0.54 and 0.60 at Medium. The home body is unchanged: badlands 300 m at Medium 5.58 base, 5.78 branch (noise; the picture is identical, below).

Chunks: 160 of 177 eligible at 300 m (the layer capacity of 160 is reached, 17 coarse chunks draw the full shader; raising it to 192 would cost 12.8 MiB), 78 of 78 at 3 km, none refused. Worker time: 21 to 29 s for 160 bakes at 300 m (about 0.15 to 0.18 s a bake on a below-normal-priority thread), 13 s for 78.

### Memory

| | before | after |
|---|---|---|
| home body's bake | 66.7 MiB | 66.7 MiB (unchanged) |
| a map-based body's bake | none | **66.7 MiB** (same arrays: 160 layers of 256 x 256 and 128 x 128, 427 KiB a chunk), only while that body's terrain is up |
| managed memory | | two small float images (mips 5 and 6 of the colour map) a body, kept for the run |

### Picture difference (Medium, same views, base against branch, mean absolute difference over the three colour channels of the whole 1152 x 648 screenshot, HUD included, of 255)

| View | mean | p99 channel | p99.9 channel | share of channels over 8 |
|---|---|---|---|---|
| moon 300 m, sun 80 | 0.47 | 5 | 7 | 0.04 % |
| moon 300 m, sun 25 | 0.37 | 3 | 6 | 0.005 % |
| moon 3 km, sun 25 | 0.67 | 4 | 7 | 0.03 % |
| home badlands 300 m, sun 80 | 0.00 | 0 | 0 | 0 |

Plan 1516's bake against the full shader was 1.0 to 3.9 on the home body; this is under 0.7. The macro field and tone are smooth at the texel; what the texel footprint costs is a slightly softer crater edge (the craters are baked at 128 texels for a pixel of half a ground texel, `CraterFootprintScale`). Pictures: `<scratchpad>` `C:/tmp/w1524out/pics/look-6-{h3kbase,h3knew}-3000m.png` and `look-6-{s25base,s25new}-300m.png`.

## Not done: the coarse octaves per vertex

Plan 1502 proposed evaluating the six coarse noise octaves of the ground block in the vertex shader. After this plan nothing on a map-based body runs them per pixel but the chunks the layer pool has no room for (17 of 177 at 300 m, 0 at 3 km; on a map-based body only the 256 m and 128 m octaves are made at all, the rest is retired), and on the home body only the shore chunks of levels 9 and shallower, where the planned interpolation error was 8 % of an octave. A per-vertex version would speed up a tenth of one view and add a per-chunk spacing uniform and a second interpolation path in a file other plans are changing; capacity (192 layers, 12.8 MiB) or nothing is the cheaper lever for those chunks, left to the owner.

## Tests

`TerrainAirlessBakeTests`: both textures with their full mip chains and deterministic; a body with no craters has no crater texture; a snowy chunk is refused; colour and tone sane; **the crater terms reproduce `TerrainCraterLattice.Sum` for three suns** (more than 5 places with a crater under them; worst difference under 2e-3); craters are gone at a 40 m footprint. The shader has no CPU test: the pictures above are its check.
