# 316-godot-terrain-shading.md — terrain colour from the body map, with install detail textures (Godot head)

**Status:** DONE (2026-10-16).

## Goal

Close-up terrain colour must match the body's colour map (the map seen from orbit). Low-frequency colour comes from the map; high-frequency detail comes from install detail textures as a mean-preserving brightness modulation; slope and height choose only which detail texture is used; far terrain converges to the map exactly. Owner direction, 2026-10-16.

## Change

- `data/Geometry/TerrainShadingRules.cs` (shared, no engine types): family weights by slope/height/body (grass, rock, sand, snow), tile sizes, layer strengths, fade distances, the modulation formula `1 + strength * fade * (d - 1)`, and the install texture names to look for. 16 tests in `TerrainShadingRulesTests.cs`.
- `godot/Scripts/TerrainShader.cs`: the surface shader (cubic-filtered map colour times fine and coarse detail; family weights per vertex in `CUSTOM0`, tiling position modulo 4096 m in `CUSTOM1`). `TerrainNodes.cs` / `BodyNodes.cs` build the meshes and load the detail textures (high-pass luminance over a 32-texel block, divided by its mean, so each averages 1).
- `godot/Scripts/TerrainShadingCheck.cs`: the `terrain` harness measurements below.

## Measured (harness `terrain`, 1600x900, Vulkan)

| Distance | Albedo mean vs map (4 headings, mean error R,G,B) | Sharpness (fraction of mean) before -> after |
|---|---|---|
| 2 m | -1.9 %, -2.2 %, -1.6 % (single headings +2.0 % to -8.7 %) | 0.0003 -> 0.0084 lit (0.011-0.013 albedo only) |
| 50 m | 0.0 %, -0.4 %, 0.4 % | 0.0002 -> 0.022 |
| 2000 m | 0.0 %, -0.2 %, 0.1 % | 0.0001 -> 0.0086 |

The albedo-only smooth and plain views equal the map (0.0 % error). The 2 m single-heading spread is the finite sample of a 16 m tile at that range, averaging out over headings.

Frame cost, `terrain` scenario, baseline (main `c38686f9`) and new run alternately, three runs each:

| | frame mean (ms) | GPU mean (ms) | CPU render mean (ms) |
|---|---|---|---|
| baseline | 19.5, 15.1, 14.9 (mean 16.5) | 6.42, 6.24, 6.27 (mean 6.31) | 1.76, 1.31, 1.32 |
| new | 14.6, 19.0, 19.6 (mean 17.7) | 6.65, 6.69, 6.67 (mean 6.67) | 1.31, 1.62, 1.64 |

The wall frame mean swings 14.6 to 19.6 ms in both arms (machine load, not the change); the steadier GPU mean rises 0.36 ms (+5.7 %), inside the 10 % band.

## Regression (Godot harness, before vs after)

`site` ground up vs site up 0.000 deg, ok. `grass` identical (green 54.8 %, grey 34.7 %, 29 of 29 splat masks). `atmosphere` sky samples identical; only ground-bearing "middle" samples move (0.406,0.453,0.479 -> 0.384,0.428,0.464 at 15 m), the intended colour change. `launch` reaches 3895 m at 265 m/s. `dotnet test Periapsis.sln` with the install: Data 1029 passed, Sim 2866 passed, 0 failed.
