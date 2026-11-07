# Task 1535: comet geysers and near dust

Plan: [`1535-comet-geysers-near-dust.md`](1535-comet-geysers-near-dust.md). Done (2026-11-07).

- [x] `sim/SpaceObjects/CometDetail.cs`: curves, counts, scales, visibility, emitters; `CometVfx.Hermite` shared.
- [x] `godot/Scripts/CometNodes.cs`: geyser mesh and dust points per comet in range; `AsteroidNodes.TurnOf` internal.
- [x] `CometTests`: install keys and curves, counts, emitters, visibility limits.
- [x] `-harness comets` step `detail`.
- [x] `docs/41` section 9 (drill row) and section 11 (geysers and near dust); stub and README updated to what is left.
- [x] Quick tier: Data 1306 passed; Sim 5771 passed, 1 skipped. Targeted `Comet`/`Asteroids`: 87 passed. `godot/` builds with 0 warnings.
