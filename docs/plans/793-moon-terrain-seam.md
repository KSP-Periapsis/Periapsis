# 793: the major moon's terrain seam (partly measured, entry stays open)

**Fixes:** nothing yet; the known-bugs entry "Terrain seam on the home body's major moon" stays, rewritten with what was measured.

## Problem

Owner, 2026-10-31: a straight shading seam at latitude -0.447, longitude -105.660 on the major moon, seen from a landed
craft, in the near-ground shader terrain.

## What was measured

Harness: `-harness bodylook -look-body 6 -look-lat -0.447 -look-lon -105.660 -look-sun <deg> -look-heading <deg> -look-heights <m> -look-pitches <deg>`
(camera 3 to 400 m up, sun 15 to 85 degrees, four headings, normal quality). No seam can be seen in any of those pictures.

1. **Chunk-edge normals** (new `TerrainNodes.NormalSteps`, logged and in the report as `chunkEdgeNormalSteps`): within 1 km of the
   point, 1,392 edge vertices shared by two chunks of the same level differ by 0.15 degrees on average (0.12 between neighbouring
   interior vertices, so no seam), 753 shared by chunks of different levels by 0.43 degrees on average and 2.4 at worst. A 2.4 degree step is a
   faint line at a low sun and nothing at a high one; it was not visible at a sun 15 degrees up either. Not the owner's seam as measured,
   and no fix made.
2. **A crater cut off at its cell face** (real, fixed): the shader's `crater_layer` puts a crater in a lattice cell, but its rings reach 2.2 radii
   while a radius up to a quarter of the cell and a centre as near as 0.35 cells from a face let them cross it, so the effect stopped dead at
   the face. `TerrainCraterLattice` (the CPU twin of the shader's crater code) finds an effect up to 0.139 (brightness change before the
   0.6 strength) within a thousandth of a cell of a face without the fade, 0 with it
   (`TerrainCraterLatticeTests`). The fix fades each crater's effect to nothing toward every face of its cell (`crater_edge`, 0.08 cells).
   In pictures the cut is under two display levels where it was looked for (picture of the reported place and the nearest cut blob 420 m
   away, the cut against the fade: mean difference 0, 99.9th percentile 0), so this too is a faint line, not what the owner photographed.

## Outcome

The crater cut is fixed (shader and twin, tested). The owner's seam is not reproduced: the entry stays open and asks for the screenshot's
sun and the craft's exact spot. `PERIAPSIS_CRATER_EDGE=0` draws the old cut, `=off` draws no craters, and `PERIAPSIS_LOOK_COMPARE=<picture>`
makes a bodylook run print how its picture differs from an earlier one (`ImageCompare`).
