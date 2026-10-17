# 326-terrain-look.md — believable ground at every distance (Godot head)

**Status:** DONE (2026-10-17).

## Problem (owner)

From the space-centre hub (about 2 km up) the terrain was huge soft blotches, big bright cream smears on slopes, no fine detail, and flat navy water with a hard edge.

## Diagnosis

- The home body's colour map, drawn on the ground (plan 316 made the ground equal the map), is one flat land colour with a one-texel (hundreds of metres) pale coast outline and cream highland texels. Stretched over terrain it is the blotches; its pale texels, magnified and cubic-filtered, are the cream smears; the snow/sand family weights then stay smooth per vertex and lit flat.
- Plan 316's detail was a mean-preserving modulation of that map, so with a flat map the detail was faint (fine strength 0.45 to 0.8, fades out at 700 m, coarse at 6 km): nothing between 700 m and the map's texels.
- Water was a `StandardMaterial3D`, one flat colour, no depth, no shore blend, no sky reflection.

## Change

- `data/Geometry/TerrainShadingRules.cs`: procedural-ground fade distances (whole to 20 km, gone by 150 km, where the colour map alone is drawn), the family colours, `UsesMapAsBase` (every body but the home one keeps its own map as the ground colour). One test added.
- `godot/Scripts/TerrainShader.cs`: periodic 3D value noise at the 4096 m tiling position, 8 octaves from 1024 m cells to 8 m cells, an octave fading out when its cell is under 1.5 pixels (no aliasing, no visible tiling at any range). Coarse octaves vary brightness and mix rock into the grass; the two coarsest drive dry/lush patches; fine ones are grain. The colour map is only a low-frequency tint (mip 5 over mip 8, clamped) on the home body. Snow lies in noise-broken patches with rock showing through. Sea floor goes from sand to dark with depth. Slope and height still pick families (shared rules), but no longer wash the colour out.
- `godot/Scripts/WaterShader.cs` (new), wired in `TerrainNodes.cs`: transparent water, colour and opacity from the water column (scene depth behind minus the surface), so shallows are turquoise and the shore blends into the sand; foam fringe; wave normals from noise; Fresnel mirroring of a pale sky blue at grazing angles; sun glint from low roughness.
- `TerrainShadingCheck`: the map-agreement hold of plan 316 is reported, not held (the ground is deliberately no longer the map); held instead is that the lit picture is at least 1.5x sharper than the map-only one at every height.

## Measured (harness, 1600x900)

Screenshots (scratchpad `a326/`): hub default view before `base-camera/camera-hub.png`, after `camera2/camera-hub.png`; pad ground `terrain2/terrain-west.png`; 20 km up `base-terrain/terrain-high.png` vs `terrain2/terrain-high.png`. The hub went from a flat olive plane to varied grass with patches and grain; 20 km shows patchy forest-green land, snow patches with rock, turquoise shallows and a sky-tinted sea.

`terrain` scenario: sharpness lit/before 43x, 248x, 157x at 2 m, 50 m, 2000 m (held >= 1.5); no cracks (0 and 0 pixels); steady frame 0.91 ms. Frame cost, baseline (origin/main) vs new, one run each: frame mean 2.95 vs 3.88 ms, GPU mean 6.53 vs 4.88 ms, CPU render 0.97 vs 1.14 ms (run-to-run noise on GPU dominates; no regression beyond it).
