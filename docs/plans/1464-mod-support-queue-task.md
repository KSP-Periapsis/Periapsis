# Task 1464: mod support queue

- [x] `WBIHoverController` (`HoverControllerDefinition`, `DemoFreePlaySession.Hover.cs`, `StampEngineSpool`, runtime values, stand-still and lift-off gates).
- [x] `WBIPropSpinner` (`PropSpinSpec`, `PropSpinRules`, `PartSpinNodes`, session scalars `EngineRunning` and `EngineThrust`, `FlattenTemplate`).
- [x] `SCANresourceDisplay` (`ScanResourceDisplayDefinition`, `ScanReadout` additions, `ScanReadoutOf` landed).
- [x] `AnimatedIntake` accepted (no intake switch).
- [x] Notes in `ModdingSurfaceDoc`, `docs/42-modding-surface.md` regenerated (`tools/modding-doc.sh --write`).
- [x] Tests: `AeronauticsModuleTests` (9: registration, rotor config and rule, hover rule and actions, resource display rule and altitude limit, hover end to end, modded census).
- [x] Harness: `glow` reports `spinRotors`, `spinMovedAtRest`, `spinTurnedDegrees`, `spinBlurredMax`.
- [x] Stub, backlog README and `docs/00-project-plan.md` updated.
- Not built (stub): `ModuleMultiJettison`, the WBI sample arm and crane servos, the legacy NF Electrical reactors.
