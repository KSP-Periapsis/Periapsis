# 1664: pack rings shaded, gas-giant rim ramps, the small-moon seams

**Branch:** `experimental-native-modssupport` only (never main). **Fixes:** nothing in known-bugs (adds the longitude-0 line entry).

## Goal
From plan 1662's open list, no performance work: (1) draw a planet pack's rings with the shading its config gives (lit, see-through, the body's
shadow) instead of an opaque unlit annulus; (2) read the gas giants' scaled `Gradient` (rim colours); (3) find the two Hale seams (the straight line
at lon 0 at 2 m, the near-terrain/far-globe tone mismatch from 40 km) and fix them or note them.

## Provenance
The pack's config files in the mod corpus (`KSP-modtest`, read only; harness runs on the copy `C:/tmp/modcorpus-copy-1641`) and our own harness
pictures. No decompiled source, no mod DLL opened. The meaning of each key is read from the configs and the pictures only; labels below.

## What the configs give
- Rings (2 in the corpus, Sarnus and Urlum): `angle`, `innerRadius`, `outerRadius`, `texture`, `color = 1,1,1,1`, `lockRotation`, `unlit = False`,
  `useNewShader = True`, `penumbraMultipler = 10.0`. No tiling, inner/outer shade texture or other shading key appears in the corpus, so none is read.
- Rim ramps (5 bodies: Neidon, Sarnus, Tekto, Thatmo, Urlum): `ScaledVersion { Material { Gradient { 0.0 = ... 0.6 = ... 1.0 = ... } } }`, two of
  them with `rimPower = 2.06` and `rimBlend = 0.3`. Every ramp runs from a bright body colour at 0 to near black at 1.

## Changes
- `data/Scene/BodySurfaces`: `BodyRing` gains `Alpha` (the colour's fourth channel), `Unlit`, `PenumbraMultiplier`, `BodyRadiusMetres`; new
  `BodyRim` (ramp keys, power, blend) on `BodySurface.Rim`.
- `mods/Kopernicus/Sim/KopernicusSurfaces`: reads those ring keys, `ReadRim` (keys sorted, defaults 2.06 / 0.3 when absent [H: the only stated
  values]), `ColourAlpha`.
- `godot/Scripts/BodyNodes`: the ring is a shader: strip times tint, alpha blended; lit, the sun lights it from either face (half as bright edge-on
  [H]) times the share not blocked by the body (a sphere at the ring's centre, soft edge 0.005 radii per penumbra unit [H]); unlit draws it as
  emission. The rim is a second, added pass over a pack body's globe: ramp position `1 - (1 - facing)^power`, `blend` parts added, lit like the
  globe [P: the near-black end at 1 adds nothing facing the viewer, so the ramp reads as a limb glow]. The map view takes both with the material.

## Findings
- **The 40 km tone mismatch on Hale was the ring [C].** With the ring left out of the scene the near terrain and the far globe draw in one tone;
  with it, the part of Hale seen through the ring plane (Hale orbits inside the ring) is veiled by the ring. That is the ring's geometry and is kept;
  the ring is now see-through so the moon shows through it. (A first version of this plan broke the colour-map branch and tinted Hale by its orbit
  colour; caught by the same pictures and fixed before commit.)
- **The lon 0 line is not Hale's [C for the picture].** The stock small moon (id 4) shows a thin black vertical line at 2 m too, so it is a general
  terrain seam; noted in `known-bugs.md`, not fixed (not small).

## Outcome (2026-11-14)
See the task doc. Not done: the line at lon 0 (known-bugs); ring shading keys the corpus does not use; the rim's default power and blend and the
ring's penumbra scale and edge-on brightness are [H], not compared with the original game.
