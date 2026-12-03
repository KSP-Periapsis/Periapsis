# 1661: config-read mods look right (cloud seam, outer planets pack walk)

**Branch:** `experimental-native-modssupport` only (never main). **Fixes:** nothing in known-bugs.

## Goal
Breadth, no performance work: (1) the visual enhancements mod's cloud seam left by plans 1650 and 1653; (2) every body of the outer planets pack (via the
body-config mod) against its config: orbit, size, atmosphere, rings, terrain, textures, science and biomes; pictures from the map and from low orbit.

## Provenance
The packs' config files and textures in the mod corpus copies, our own bake and harness pictures. No decompiled source, no mod DLL opened. The meaning
of the body-config key `lightColor` is the mod's documented one (its wiki), not checked against its code [P].

## Findings and changes
- **Pack walk against the configs [C].** `PlanetPackTests.The_outer_planets_pack_builds_from_the_corpus` now reads every pack `Body` (16: the 15 new
  bodies and the moved stock dwarf planet) and compares radius, the orbit's parent, semi-major axis, eccentricity, inclination, ascending node, the
  atmosphere top and the sky colour with ours: **115 config values, 0 mismatches**; air on 5 bodies (Neidon, Sarnus, Urlum, Tekto, Thatmo), sky colour on 5 of 5.
  Science values (16 of 16), biomes (15 of 15), colour maps (15 of 15), terrain (12 of 15, the 3 gas giants have none) and rings (2) were already
  held by plans 1643 and 1645 and still pass (`PlanetPackTests` 13 of 13).
- **Sky colour (fixed) [P].** A pack body with air kept its template's scattering wavelengths (Tekto drew the large ocean moon's blue, the giants the
  stock giant's). `KopernicusBodies.ApplyAtmosphere` now writes the config's `Atmosphere { lightColor }` R, G, B to `atmWavelengthR/G/B` (the alpha
  is not read; a body whose block has no top or pressure, such as an ambient-only block, is untouched). Tekto's sky is now drawn from
  0.918, 0.635, 0.698 (a green-teal limb and sky in `look-28-*`); whether the original draws that hue is not checked [P].
- **Two-half cloud map: negative result [C for the measurement].** `EveOverlayTests.Two_half_radial_map_is_measured` per channel (the texture is three
  separate masks in R, G and B, not one grey map, which the earlier max-of-RGB measurements mixed): the step between P and N 0.5 degrees either side
  of the equator for five in-half maps (hemi-octahedral, azimuthal equidistant, equal-area, stereographic, orthographic), 8 symmetries x 360 turns:
  the best placement is barely below the mean of all placements for every map and channel (e.g. channel 0: octahedral 33.9 against 35.5, equal-area
  23.4 against 37.4, but with the best turn 208, 231 and 118 degrees in channels 0, 1 and 2), against 4 to 31 between rows 1 degree apart inside a half.
  **No pole-centred hemisphere reading makes the halves meet**, so the seam is not fixable by choosing the radial map, and the bake was left as plan
  1653 made it. The bake drawn out (`bake.png`, not kept) shows the clouds as north-south smears; with the meridian streak in `atmo-limb.png` this
  suggests the halves are not pole-centred at all [H]. Not fixed.

## Harness (copy `C:/tmp/modcorpus-copy-1641` for the pack, `C:/tmp/modcorpus-copy-eve` for the clouds; temp saves and settings)
- `tracking` with `PERIAPSIS_TRACKING_BODY_SHOTS=17` (new, `TrackingCheck.FrameBody`): every pack body focused at 4 radii, 16 pictures
  `tracking-body-<name>-1280x720.png`. The run's one other failure is the known pad-click timeout (backlog `tracking-pad-click-timeout.md`).
- `bodylook -look-sun 80` (sun high) on Tekto (28), Slate (27), Thatmo (19): ground at 2 m, low and orbit heights, exit 0.
- `atmosphere -sun-elevation 70` on the clouds copy: the home body's limb with clouds and lights (the meridian streak still shows).

## Outcome (2026-11-14)
See the task doc for the test counts. Not done: the cloud map's true layout; no atmosphere halo shows on the pack bodies in the tracking-station pictures
(not checked whether stock bodies draw one there); low-orbit pictures of the other 12 pack bodies (map pictures of all 16 were taken); a powered landing on a pack moon.
