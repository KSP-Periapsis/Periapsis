# 1526: terrain ground-bake pool, 160 to 192 layers

**Owner decision (2026-11-07):** plans 1516 and 1524 left chunks on the full ground shader because the bake pool held 160 layers: 6 of 166 eligible chunks of
the badlands view at 300 m (home body), 17 of 177 of the moon's at 300 m. Raise the capacity to 192 (+12.8 MiB a body, as costed there).

## Change

`TerrainBakeSystem.LayerCapacity` 160 to 192 (`godot/Scripts/TerrainBakeSystem.cs`). Both arrays (ground 256 x 256, snow or crater 128 x 128) take it; nothing else reads the number
(`ArrayBytes`, the harness report's `bakeLayerCapacity`).

## Measurements

`-harness bodylook`, `PERIAPSIS_LOOK_MEASURE=1`, `PERIAPSIS_HUD=off`, base = `origin/main` in its own worktree, one Godot process at a time, base and branch in turn, two runs each; GPU
median over 90 frames from the viewport.

| View | base chunks baked / eligible (dropped for layers) | branch | GPU ms base | GPU ms branch |
|---|---|---|---|---|
| home badlands 300 m, pitch 30, sun 80 (`-look-body 5 -look-find Badlands`, 1920 x 1080, Medium) | 160 / 166 (6) | **166 / 166 (0)** | 12.32, 12.33 | 12.27, 12.33 |
| moon 300 m, pitch 30, sun 80 (`-look-body 6 -look-lat 10 -look-lon 20`, 1152 x 648, Low) | 160 / 177 (17) | **177 / 177 (0)** | 2.83, 2.74 | 2.77, 2.72 |

(At Low and 1920 x 1080 the badlands view draws 151 eligible chunks, under both capacities: the 166 is the Medium view.) The ratios are 1.00 and 0.98 to 1.01: the chunks that
were left over are the coarse ones, a small share of the pixels, so the frame time does not move; what changes is that no chunk of these views is on the full shader.

### Memory

| | before | after |
|---|---|---|
| ground array (256 x 256, mips) | 53.3 MiB | 64.0 MiB |
| snow / crater array (128 x 128, mips) | 13.3 MiB | 16.0 MiB |
| both, a body with its terrain up | 66.7 MiB | **80.0 MiB** (+13.3) |

From the bake's log line (`ArrayBytes`). The process working set was not measured (plan 502: the driver pads array layers, run-to-run noise about 100 MB).

## Not done

No picture (nothing about the colour changes: a baked chunk equals the full shader to plan 1516's and 1524's measured differences). No test: it is a constant.
