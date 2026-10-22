# Plan 523: space-centre buildings take the terrain's distance haze

**Status:** done (owner report 2026-10-22; not in known-bugs).

## Problem

Seen from afar the space centre's buildings looked too clear against the terrain around them. The terrain, water and far globe shaders apply the aerial-perspective haze themselves (`HazeShader.Chunk`: the lit colour times one minus the haze, the haze colour as emission). Buildings are `StandardMaterial3D`s, which cannot carry shader code, so they skipped it (plan 351 left them out as "a few per cent within a few kilometres"; at the 4 to 6 km of the hub's overview it is 6 to 7 per cent and shows).

## Change

- `HazeShader.Overlay()`: one shared `ShaderMaterial`, set as `NextPass` of a building's material. It blends the haze colour over the lit surface by the haze opacity (unshaded, alpha blend, no depth write, depth test against the pass before), so the result is the terrain's: `lit * (1 - h) + haze_colour * h`, from the same GLSL functions and global parameters (one source, no copy). A pixel with haze under 0.002 is discarded.
- `FacilityTreeBuild`: opaque materials (not glow, cutout, alpha-blended, decal or flare) and the ground splat get the pass.
- Left out on purpose: cutout and alpha-blended building materials (the pass has no texture to follow their holes), decals (a thin overlay on a hazed ground), and craft (the second draw of every part of a 600-part craft is not worth a haze of a few per cent within a few km; revisit if craft seen from 10+ km look clear).
- Harness knobs: `HazeShader.SetOverlayEnabled` and `PERIAPSIS_HAZE_OVERLAY=0` (build without the pass, the "before" of a measurement); `AtmosphereNodes.LastHaze`.
- `-harness hub` gets a haze step (`HubCheck.Haze.cs`) after the overview.

## Outcome

Measured by `-harness hub` at Low quality: the hub is photographed at four camera distances with haze off, haze on without the pass, haze on with it. The haze fraction at each building pixel (linear light, the tone map is linear) is compared point by point with the terrain rule (`AerialPerspectiveRules`, the CPU twin of the terrain shader) at the point's real distance and angle (picker hit position).

| camera distance | usable points | covered by the pass | median haze, building pixel | median rule (terrain) | ratio |
|---|---|---|---|---|---|
| 1500 m | 126 | 0.90 | 0.0223 | 0.0229 | 1.031 |
| 3000 m | 43 | 0.79 | 0.0328 | 0.0464 | 0.961 (per point) |
| 4500 m (the orbit's maximum) | 30 | 0.93 | 0.0601 | 0.0703 | 0.951 |

All within 10 per cent (the harness asserts it, and that the pass reaches at least 60 per cent of the picked points; the rest are collision-mesh pick points that are ground or sky in the picture). Without the pass the building pixels read 0 to 0.003 haze. Ground pixels beside the points, a cross-check at a different true distance, read 0.020, 0.008 and 0.069.

Frame time, `-harness pad-idle`, Low, mean of the run: without the pass 2.90 and 2.52 ms, with it 2.58 ms; the difference is inside the run-to-run noise (the pad scene is CPU-bound at this size).

Screenshots: `hub-haze-1500.png` ... `hub-haze-4500.png` in the harness out folder.
