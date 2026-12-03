# 1661 task: config-read mods look right

Plan: `1661-mod-config-looks.md`. Worktree from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Sky colour from `Atmosphere { lightColor }` (`KopernicusBodies.ApplyAtmosphere`).
- [x] Pack walk against the configs (`PlanetPackTests.The_outer_planets_pack_builds_from_the_corpus`: 16 bodies, 115 values, 0 mismatches, 5 skies).
- [x] Cloud map radial-map measurement per channel (`EveOverlayTests.Two_half_radial_map_is_measured`): negative result, bake unchanged.
- [x] Harness: `PERIAPSIS_TRACKING_BODY_SHOTS` in `TrackingCheck` (map pictures of every pack body); `bodylook` sun 80 on 28, 27, 19; `atmosphere` on the clouds copy.

## Verification
- Targeted with corpus and install: `PlanetPackTests` 13 of 13 (`PERIAPSIS_MOD_CORPUS=C:/tmp/modcorpus-copy-1641`), `Two_half_radial_map_is_measured` passes
  (`C:/tmp/modcorpus-copy-eve`).
- Quick tier: ModHost 36 of 36, Data 1,332 of 1,332, Sim 6,078 of 6,079 (1 skipped).
- Builds `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; Godot 0 warnings.
