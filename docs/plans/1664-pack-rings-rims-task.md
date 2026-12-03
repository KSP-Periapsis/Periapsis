# 1664 task: pack rings shaded, rim ramps, small-moon seams

Plan: `1664-pack-rings-rims.md`. Worktree from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `BodyRing` shading keys and `BodyRim` (data); `KopernicusSurfaces` reads them (`ReadRim`, `ColourAlpha`).
- [x] Ring shader (lit from either face, body shadow with penumbra, alpha from strip times colour; unlit as emission).
- [x] Rim pass (`NextPass` on a pack globe's material, added, lit).
- [x] Hale: tone mismatch traced to the ring (picture with the ring left out); lon 0 line seen on a stock moon too, so noted in `known-bugs.md`.
- [x] Tests: `PlanetPackTests.A_rim_ramp_and_a_colour_alpha_are_read` (new), the corpus surfaces test extended (ring keys, 5 rim bodies).

## Verification
- Targeted: `PlanetPackTests` 13 of 13 with `PERIAPSIS_MOD_CORPUS` set (the corpus test ran, 49 s).
- Quick tier: see Outcome.
- Harness (`--max-fps 30 --audio-driver Dummy`, temp saves/settings, the copy `C:/tmp/modcorpus-copy-1641`): `bodylook` Sarnus (22) at 0.3, 3,
  12 Mm with the sun 80 up and at 20 Mm with the sun 20 up (the body's shadow on the ring, planet seen through the ring, limb glow); Hale (25)
  at 2 m, 1 km, 40 km, and at 40 km with the ring left out by a temporary switch (removed); the stock small moon (4) at the same heights. All exit 0.
- Builds `--no-incremental`: `Periapsis.sln` and Godot 0 warnings, 0 errors.

## Outcome (2026-11-14)
Done as above. Not verified: the `tracking` scenario (not run; the map view takes the same material and ring node), shading against the original
game, the rim on the three moons with ramps (Tekto, Thatmo) in pictures.
