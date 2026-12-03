# 1662 task: pack bodies close up

Plan: `1662-pack-bodies-look.md`. Worktree from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `OrbitCamera` free view from the direction (`Basis.LookingAt`), not `LookAt` (Hale's refused turns).
- [x] `BodyLookCheck`: a body without terrain pictured as a globe at 0.05, 0.4, 2.5 radii; default pitch follows the slope and the horizon's dip; the ground snap logged.
- [x] Harness: `bodylook` on 20, 22, 23 (gas giants) and 17, 18, 21, 24, 25, 26, 29, 30, 31, 32 (sun 80); `tracking` with `PERIAPSIS_TRACKING_BODY_SHOTS=17`.
- [x] `godot/README.md` bodylook paragraph.

## Verification
- Quick tier: Data 1,332 of 1,332, ModHost 36 of 36, Sim 6,078 of 6,079 (1 skipped). No sim/data code changed, so no targeted unit tests; the change is checked by the harness runs.
- Harness: 13 `bodylook` runs exit 0, 0 `look_at() failed` lines after the fix (157 on Hale before); `tracking` fails only on the known pad-click timeout.
- Builds `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; Godot 0 warnings, 0 errors.
