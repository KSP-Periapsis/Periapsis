# Plan 1502: terrain ground shader cost

**Branch:** `1502-terrain-shader-cost`. Task doc: `1502-terrain-shader-cost-task.md`. Status: implemented in part (cheaper detail lookups); the rest measured and deferred below. Owner approved ("improve everything we can without losing fidelity; distant fidelity that is not perceivable is fine; optimise shader usage first").

## Problem

Plan 1499 measured the mountain and airless views at 300 m as shader-bound: badlands 22.3 ms GPU, airless body 26.9, against 8.3 and 7.3 with a plain material. Switching `detail_on` off took them to 10.7 and 9.0, which read as "the detail textures are half of the GPU". That conclusion mixed two things: `detail_on=0` also skips the whole procedural ground block (the noise octaves, biome dressing, craters and macro field).

## What the measurements say

Harness: `-harness bodylook` on the home body (id 5) at badlands lat -29.5, lon 22.5, 300 m, pitch 30, sun 80 degrees, Medium (`PERIAPSIS_QUALITY=1`), 1920x1080. New switches (all uniforms, harness only): `fine_on`, `coarse_on`, `ground_on` (fine detail layer, coarse detail layer, procedural ground block), and `PERIAPSIS_LOOK_VARIANTS="a=0,b=1|c=2||"` which measures several parameter sets in turn inside one process, four rounds of 12 settling and 48 measured frames, and reports the 20th percentile of each slot's frames (the GPU is shared with other agents; other work only ever adds time to a frame, so the median drifted 8 to 15 ms for the same shader within one run, the 20th percentile much less).

| Variant (badlands 300 m, p20 ms, median of four rounds; min round in brackets) | ms |
|---|---|
| unchanged | 9.3 (7.8) |
| fine layer off | 10.0 (7.7) |
| coarse layer off | 7.7 (6.5) |
| fine and coarse off | 9.4 (5.6) |
| procedural ground block off | 8.6 (4.8) |
| `detail_on=0` (both) | 3.6 (3.4) |
| one lookup instead of two (`detail_quality=0`) | 10.2 (8.7) |

Findings:

1. The cost is split: the **ground block's ALU** (about 80 integer-hash evaluations a pixel on the home body, 170 more on the other bodies' macro field) and the **detail lookups** (up to 24 anisotropic `textureGrad` fetches a pixel: 2 families x 2 layers x 2 lookups x 3 planes) each cost a few ms, and removing both takes the view down to the 3.5 ms of the plain material. The coarse layer costs more than the fine one (it is on at 300 to 3,500 m, the fine layer only to 700 m, and most pixels of a 300 m view are beyond 300 m).
2. The distance fades are already tight (fine 60 to 700 m, coarse 300 to 3,500 m): a per-pixel footprint cut would remove almost nothing the fade does not already remove.
3. The ground bake (plan 501) covers all levels but **rejects any chunk with snow in it** (`TerrainGroundBake.SnowShareThreshold`): in the badlands view 131 of 160 eligible drawn chunks were rejected, 29 baked, 0 dropped for layers. In mountain views most chunks therefore run the full ground block. The bake is not what is slow; its coverage is.
4. Tonemap (1.1 to 1.7 ms of every frame) is not controllable by the environment: `Boot` sets only the background and ambient (no glow, no adjustment, no auto-exposure, default tonemap mode). It is Godot's final resolve pass (it includes the MSAA resolve at the Medium preset), a cost that scales with the resolution and the MSAA setting; nothing in our environment is switched on to turn off.

## Change (kept)

`TerrainShader` detail lookups, switchable by `opt_detail` (1, default) for the A/B:

- a triplanar plane under `plane_min` = 0.08 weight (was 0.02) is not fetched (the other planes are renormalised by the weights that were used, as before);
- the fine layer's turned second lookup only within 400 m (its strength is under half there; before: everywhere inside 1,500 m on Medium);
- the coarse layer has one lookup (the second turned lookup hid the 256 m repeat, which the slow strength noise `dmod` already breaks).

Result, same view, A/B interleaved in one process (p20 ms, four rounds, old / new / old / new): old 9.7 and 10.2 (min rounds), new 8.8 and 8.5; medians 12.5 / 12.2 old against 9.7 / 11.7 new. About 1.0 to 1.4 ms (10 to 15 %) of the 9 ms on the shared GPU. Picture diff against the old lookups (`opt_detail=0,plane_min=0.02`): mean absolute difference 2.4 to 2.6 of 255 per channel, a different grain pattern at the same strength (a pixel-wise diff of two noise patterns); pictures `docs`-free, at `<scratch>/m1502/pOld` and `pNew`: badlands 300 m and 20 m look the same (same colour, same patches, same grain strength).

## Not done, and why (for the next plan)

| Idea | State |
|---|---|
| Evaluate the six non-periodic coarse noise octaves of the ground block in the vertex shader (they are smooth at pixel scale; per vertex they cost about 1/8 as much) | Sketched: interpolation error is 1.5 (spacing / cell)^2 of an octave, under 1 % at levels 10 to 12 but 8 % at level 9 for the 128 m cell, so it needs a per-chunk spacing (an instance uniform) to choose per octave; touches `TerrainNodes`, which plan 1499 is changing. |
| Bake snowy chunks (bake two colours, snow cover 0 and 1, the colour is linear in the cover) | Doubles the array (53 to 106 MiB) and changes `TerrainGroundBake`; would move most of the 131 rejected chunks to a texture read. |
| Pre-bake the airless bodies (macro field, craters) | Needs a CPU port of `macro_noise` and `body_look`; the biggest lever there (26.9 to 9.0 ms was the ground block). |
| Pack the four detail textures into one RGBA/BC texture (the fine tile is 16 m for all four, so one fetch would give every family) | Not measured to matter: fetches are not the whole cost; also the detail images are R16F today, BC4 would halve bandwidth. |
| Lower anisotropy for the coarse layer | Not measured. |

## Harness and process notes

- Each harness process takes 2 to 8 minutes to start on the shared machine; a variants run is the only way to compare cheaply.
- `-harness bodylook` with `PERIAPSIS_LOOK_MEASURE=1` now waits for the ground bake to be idle before measuring, reports `bakedDrawn`, `bakeEligible`, `bakeRejectedForSnow`, `bakeDroppedForLayers`, and takes the measurement frames before the normal-step statistics (those walked every chunk on every measured frame). It carries plan 1499's measurement hooks (cherry-picked from `f03ed17e`; plan 1499 keeps them too: when it merges, take either copy).

## Outcome

See the table above. No fidelity change outside the grain pattern; no new shaders (no `AlwaysIncludedShadersTests` change).
