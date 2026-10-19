# Task 386 - SAS free roll, Up hold, landing aids, radar-altitude box, RCS translation check

Read `docs/plans/386-sas-landing-aids.md` for the context. Shared `sim/`, `data/` and the Godot head; Unity is frozen.

## Read first

- `sim/Physics/StabilityHold.cs`, `StabilityHoldMode.cs`, `sim/Presentation/DemoFreePlaySession.cs` (`MaintainHoldAttitude`, `BuildFlightHudSnapshot`), `sim/Presentation/NavReference.cs`
- `sim/Orbit/ForwardOrbitPath.cs`, `sim/Presentation/OrbitLines.cs` (`ComputePlanHash`), `sim/Vessel/ManoeuvrePlan.cs` (`GetChainedStates`), `sim/Bodies/SurfaceQuery.cs`
- `godot/Scripts/Ui/NavballView.cs`, `Hud.cs`, `Ui/FlightReadouts.cs`, `Map/MapView.cs`, `Map/MapMarkers.cs`

## Blocks

1. **Holds** (`StabilityHold`, session): every direction mode through `PointNoseAt`; `Up`; surface retrograde blend; touchdown switch; the UP button; `HudText.HoldButton` knows Up.
2. **Prediction** (`LandingPrediction`, `ForwardOrbitPath.Result.NextElements`, `DemoFreePlaySession.Landing.cs`, snapshot fields, `HudText` lines).
3. **Box** (`HudText.HeadingBoxMode`, `GodotGraphicsSettings.HeadingBoxMode`, `UiKit` icons, `NavballView`, `Boot` hookup).
4. **Godot aids** (`MapLandingMarkers`, `MapView.Landing`, `LandingReadout`, navball tick, theme colours).
5. **RCS test** (`TurnDirection278Tests`: compare with the fired nozzles' force over mass).
6. **Harness** (`LandingCheck`, `landing` scenario).

## Acceptance

- [x] A direction hold leaves the roll about the nose unchanged; roll keys still roll while it is on.
- [x] Up works with no orbital basis; surface retrograde is the vertical under 1 m/s and plain retrograde from 3 m/s, smooth between, and only in the surface views.
- [x] A descent with retrograde hold to touchdown stays upright and the hold becomes stability assist at touchdown.
- [x] The landing point agrees with a flown descent (3.8 m, same second) with rotation and terrain; node paths and a moon's sphere of influence are covered; atmospheres hide it.
- [x] The suicide burn started at the reported time stops the craft just over the ground (flown by an independent integrator).
- [x] The navball box defaults to radar altitude, clicks through sea level and heading, shows the icons, remembers the choice.
- [x] The RCS translation is explained and the test pins force over mass.
- [x] Harness `landing` passes; pictures looked at.

## Notes

- Sim code is netstandard2.1 as well as net8.0: build `sim` for all targets and `godot` before pushing. The Unity head is not touched or synced.
- New files carry the licence header. The Godot head draws only through `UiKit` and `UiTheme`.
- Tests: `PERIAPSIS_KSP_INSTALL` set for the install-backed ones (without it they return early and read as passed).
