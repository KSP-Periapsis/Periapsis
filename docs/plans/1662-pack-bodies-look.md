# 1662: pack bodies close up (gas giants, Hale, low orbit, tracking halo)

**Branch:** `experimental-native-modssupport` only (never main). **Fixes:** nothing in known-bugs.

## Goal
Breadth, no performance work, from plan 1661's open list: (1) the outer planets pack's three gas giants (no terrain) shown close up by `bodylook`,
checked from low orbit with the sun high (colour map, air, rings); (2) whether stock bodies with air draw a halo in the tracking view, and the pack's
if so; (3) the `tracking` run with `PERIAPSIS_TRACKING_BODY_SHOTS` ends with only the known pad-click timeout; (4) low-orbit pictures of the other
terrain pack bodies, and why Hale (6 km radius) drew no usable view.

## Provenance
The pack's config files in the mod corpus copy (`C:/tmp/modcorpus-copy-1641`) and our own harness pictures. No decompiled source, no mod DLL opened.

## Findings and changes
- **Hale: the camera, not the moon [C].** The ground was there (`ground snap hit at 3287 m, sampled 3287 m`), but every `bodylook` frame on Hale logged
  Godot's "origin and target are in the same position, look_at() failed" (157 times in one run, 0 on Gilly and on the gas giants): `LookAt` compares
  the two points with a tolerance relative to their size, and Hale is far enough from the scene origin that a target 100 m ahead counted as equal,
  so the camera kept an old turn and looked into space. `OrbitCamera`'s free view now builds its basis from the direction (`Basis.LookingAt`), no
  equality test: Hale's ground at 2 m, 1 km and the capped 20 km height is drawn (0 such errors in all 13 runs after the change). The free view is only
  used by harness scenarios.
- **Gas giants in `bodylook` [C for the pictures].** A body with no terrain (`HasTerrain` false) never settled (the check waited for terrain). It is now
  drawn as a far globe from 0.05, 0.4 and 2.5 radii above the datum (`BodyLookCheck.GlobeHeightsRadii`), looking at the centre. Neidon (20), Sarnus (22)
  and Urlum (23) at lat 20, sun 80 degrees up: colour maps drawn, an air limb on all three, Sarnus's ring (1.25 to 2.25 radii) in front of and behind
  the globe correctly, Urlum's ring (3.5 to 4.75 radii) seen from inside its inner edge at 3.5 radii, so only its far half shows (right for that place).
  Neidon draws purple: its colour map, biome colours and orbit colour are all purple in the config; the config's scaled `Gradient` (rim colours) is not
  read [P].
- **Pitch on rough small bodies.** The default pitches (20, 25, 40 degrees) are now steepened by the ground's slope along the heading and kept 8 degrees
  below the horizon's dip at the picture height (`BodyLookCheck.GroundPitch`); on large bodies this is a fraction of a degree.
- **Tracking-view halo: none on stock either [C].** `AtmosphereNodes` draws the air shell on the flight layer only; the map and the tracking station
  draw on another layer and show no shell for any body. The stock home body in `tracking-target-body-1280x720.png` has no halo, like the pack bodies.
  Nothing to fix to match stock; a map halo for every body would be a new feature.
- **Tracking run [C].** `tracking` at 1280x720 with `PERIAPSIS_TRACKING_BODY_SHOTS=17` on the pack copy: 16 body pictures, the run's only failure
  "timed out waiting for the flight from the pad click" (backlog `tracking-pad-click-timeout.md`). Exit 1 from that alone.
- **Low-orbit pictures of the remaining terrain bodies.** `bodylook -look-heights 2,5000,80000 -look-lat 20 -look-lon 0 -look-sun 80` on 17 (the
  moved stock dwarf), 18, 21, 24, 25, 26, 29, 30, 31, 32: all exit 0, ground and globe drawn with their colour maps. Not compared texel by texel with the configs.
- **Seen, not fixed.** Hale at 2 m shows a straight shading line down the picture at lon 0 (a chunk or map seam) [H]. Seen from 40 km, Hale's near
  side draws as terrain and the rest as the far globe in a different tone (the switch distance on a body whose relief exceeds its radius) [H].
  Sarnus's ring is drawn as an opaque unlit annulus, so from Hale (inside the ring, 1 degree above its plane) it fills half the sky in grey.

## Outcome (2026-11-14)
See the task doc. Not done: the cloud map's true layout (1661); a halo in the map view (no body has one); the config's ring shading and scaled
`Gradient`; the two Hale seams above; a powered landing on a pack moon.
