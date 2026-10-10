# 112 task — control surfaces lift and deflect

Read `docs/plans/112-control-surfaces.md` and `AGENTS.md` ("Review the seams": frames and signs; "Writing a flight
test": `physicsConfig`, `spawnOnPad`, real fuel mass).

Read: `data/Parts/LiftingSurfaceData.cs` (whole), `sim/Aero/VesselAeroSampler.cs` (the lifting-surface block),
`sim/Aero/LiftingSurfaceSampler.cs`, `sim/Aero/DragOcclusion.cs`, `data/Parts/DragCubeSet.cs` (faces: XA/XB, YA/YB, ZA/ZB),
tests that cover lifting surfaces (grep `LiftingSurface` in `tests/`).

## Milestone 1 — passive lift (this hand-off)

1. `LiftingSurfaceEntry` gains optional `ControlRangeDegrees`, `ControlAreaFraction`, `ActuatorSpeedDegreesPerSecond`,
   `ControlTransformName` (null for wings). `LiftingSurfaceData.TryParse` accepts `ModuleControlSurface` as well as
   `ModuleLiftingSurface` (first match wins; no part has both), with the same area, curve, axis and sign rules, and
   fills the new fields from `ctrlSurfaceRange`, `ctrlSurfaceArea`, `actuatorSpeed`, `transformName`. Keep the
   `ModuleName` constant and add one for the control module; check every reader of `ModuleName`/`TotalModuleParts`.
2. Corpus test (`ControlSurfaces112Tests.cs` in the data tests, guarded): 15 control-surface entries with the plan's
   values; for each, the entry's normal axis is the axis of the part's broad drag-cube face (largest of the X, Y, Z face
   pairs) — print the table and assert it; report any part where it is not.
3. Sim test: an elevon entry sampled at 5° AoA through `VesselAeroSampler` gives lift perpendicular to the flow with the
   expected sign (compare against a wing of the same area: equal lift).
4. `dotnet test Periapsis.sln`; report any existing test whose numbers moved (fins now lift: ascent tests may move) and
   why. Then `powershell -File unity/sync-plugins.ps1`.

Stop after Milestone 1 and report. Do not commit, do not touch `unity/`.

## Milestone 2 — deflection (next hand-off; details in the plan)

## Acceptance (M1)

- [x] 15 control-surface entries; axis census; sampler test
- [x] `dotnet test` green (moved tests explained)
