# 1675 task: clouds over the sea

Plan: `1675-clouds-over-water.md`. Worktree from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Reproduce at 40 km (`atmosphere`, sun 70) on a corpus copy with the visual mod: clouds over land only.
- [x] Fix: the far-water shader writes no `ALPHA` (`WaterShader.OpaqueCode`).
- [x] Pictures after: 40, 20, 5 km, pad and limb.
- [x] Known-bugs: the map view's 40 fps report (not worked on).

## Verification
- Harness `atmosphere` before and after (exit 0 both).
- Quick tier: Data 1,332 of 1,332, ModHost 36 of 36, Sim 6,081 of 6,082 (1 skipped). No targeted test: the change is a Godot shader string, which no test project reaches; the harness pictures are the check.
- Build `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Second slice: detail textures
- [x] Read `_DetailTex`/`_DetailScale`/`_DetailDist` and `_CityLightOverlayDetailTex`; draw them in `BodyOverlayNodes`.
- [x] Pictures: `atmosphere` sun 70 and -40, before (the slice's base) and after.
- Targeted: `EveOverlayTests` 9 of 9 (`PERIAPSIS_MOD_CORPUS=C:/tmp/mc1675`). Quick tier: ModHost 36 of 36, Data 1,332 of 1,332, Sim 6,081 of 6,082 (1 skipped).
- Builds `--no-incremental`: `Periapsis.sln` and Godot 0 warnings, 0 errors.
