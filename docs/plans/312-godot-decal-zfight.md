# 312 - Facility decals z-fight in the Godot head

**Status:** DONE (2026-10-16).

## Cause

Plan 287 drew the facility decals (pad scorch, building footprints) as unshaded, alpha-blended `StandardMaterial3D`s with depth write off. They
still depth-test, and a decal lies exactly in the ground's plane: the two surfaces have the same depth up to interpolation error, so the winner
changed pixel by pixel and frame to frame, worse with distance. The original scenery decal shaders avoid this with a shader `Offset` (a depth bias)
and a later render queue; the Godot material had only the render priority.

## Fix

`godot/Scripts/DecalShader.cs`: the decal is a `ShaderMaterial` (unshaded, alpha blend, no depth write, render priority 1, same texture) whose
vertex stage moves each vertex toward the camera along its own view ray by 2 cm plus 0.06 % of its view distance (20 cm at 300 m, 1.2 m at 2 km).
A move along the view ray keeps the vertex on the same pixel, so the decal does not rise off the ground, it only wins the depth test.
`FacilityTreeBuild.Build` returns it for every material named `decal`. The bias constants can be overridden by `PERIAPSIS_DECAL_BIAS_METRES` and
`PERIAPSIS_DECAL_BIAS_PER_METRE` (0 and 0 gives the old look, used for the "before" numbers).

## Check

Harness scenario `decalfight` (`LookCheck`, `-site pad`): the camera looks at the decal vertex nearest the vessel from 20 degrees above the horizon
at 2, 60, 400 and 2000 m, drifts sideways 0.05 % of the distance per frame for 60 frames, and counts pixels of the central ninth of the picture whose
luminance changes by more than 0.06 between frames. The same drift is run with the decal hidden; the excess over that is the decal's flicker,
held under 0.2 % of the pixels.

| Distance | Excess flips before | Excess flips after |
|---|---|---|
| 2 m | 0.070 % | 0.005 % |
| 60 m | 0.957 % (fails) | 0.022 % |
| 400 m | 0.006 % | 0.001 % |
| 2000 m | 0.000 % | 0.000 % |

Screenshots `decalfight-<d>m-decal.png` show the decal edges without lift. `site`, `hub` and `grass` pass.
