# 388 task: planted flag and EVA fixes

Done in one pass; see `388-eva-flag-fixes.md` for the causes, numbers and what is left.

- [x] Flag cloth over white (planted flag, craft decals, pole): `FlagLibrary.OverWhite`, `ClothTexture`, `DecalTexture`.
- [x] No text on the flag; plaque only when it has text, at the foot: `FlagNodes`, `CrewFigureNodes.BuildFlag`.
- [x] Flag collider: `DemoFreePlaySession.CollisionBoxesOf` (pole + base).
- [x] Jump: fixed impulse (`EvaMotion.JumpImpulseNewtonSeconds`).
- [x] Walking: standing test on the ground normal (`StepEva`).
- [x] Tests: `tests/Periapsis.Sim.Tests/EvaFlagAndJump388Tests.cs`.
