# 227 task — per-wheel steering mode

Read `docs/plans/227-wheel-steer-invert.md` first, then `AGENTS.md`. Do not commit. Stay inside the repository. Unity
scripts are C# 9.

The template for every layer is the existing **deploy state** setting (3-state, editor + craft + flight + save). Find
each of its touch points and add the steering mode beside it:

- `sim/Craft/PartLaunchSettings.cs` (field, `With…`, `IsEmpty`, `Equals`, `GetHashCode`)
- `sim/World/World.cs` (`WorldVessel` dictionary like `DeployStates`, setter like `SetDeployStates`/`SetThrustLimits`,
  every copy/split/merge site that carries `DeployStates`, flight-save write near `PERIAPSIS_THRUST_LIMITS`)
- `sim/Save/FlightSave.cs` (+ `FlightVesselSnapshot`) read
- `sim/Craft/EditorAssemblyDraftCraftWriter.cs` / `EditorAssemblyDraftCraftLoader.cs` (MODULE `ModuleWheelSteering`,
  key `steeringMode`, values `Auto|Normal|Inverted`, write only when not Auto)
- `sim/Craft/CraftDeployStates.cs` (reader for launch) and both launch blocks in `DemoFreePlaySession`
- `sim/Physics/GroundContactDynamics.cs` / the single `ContactElement.FromSpec` call in `DemoFreePlaySession`
- `sim/Presentation/PartActions.cs` (action id, describe, execute, state getter; only for wheels with steer range > 0)
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPartWindow.cs` (`m.Actions` cycle button)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (`DescribeWheelSteering`, `SetWheelSteering`), `docs/TESTING.md`

## Block 1 — sim, persistence, flight action, harness, tests (milestone 1)

- [x] Enum `WheelSteerMode { Auto, Normal, Inverted, Off }` in a sensible sim namespace.
- [x] Rule (plan §Solution 2, revised by the owner): Auto = +1 ahead of CoM; behind CoM −1 with `autoSteeringAdjust`, else 0 (no steering); Normal +1; Inverted −1; Off 0. Sign 0 must give a straight wheel in solver and visuals.
- [x] Editor model, flight model, all carry sites, craft write/read, flight save write/read, launch reader.
- [x] Flight action with label showing the Auto resolution, e.g. `Steering: Auto (inverted)`; cycles Auto → Normal →
      Inverted → Off → Auto. Takes effect on the next step (contact elements rebuilt or the sign re-applied).
- [x] Harness methods + TESTING lines.
- [x] Harness `TaxiTurnReport(double throttle, double steer, double seconds, double dt = 0.02)`: holds the vessel
      (engine) throttle and the yaw/steer command with brakes released, steps synchronously, and every 1 s reports
      ground speed, heading, heading change so far, and **crab angle** (angle between the ground-velocity direction
      projected on the ground plane and the nose heading). Ends with total heading change, mean crab angle while
      moving faster than 1 m/s, and turn radius (speed / yaw rate). Note: `Drive(...)` does not move the `Aeris 4A`
      (its "throttle" is the wheel-motor command and the plane has no motors); measured live 2026-10-14 with the
      engines spooled to 14.6 kN the plane rolled 0.05 m in 8 s — check whether a parking brake or the static-friction
      anchor holds it and say what you find.
- [x] Tests per plan §Verification (unit rule, overrides, craft round trip, flight-save round trip).
- [x] Update the doc section that describes `autoSteeringAdjust` (grep `docs/` for it) with the new rule, `[H]`
      owner design choice 2026-10-14.
- [x] `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

## Block 2 — editor button (milestone 2)

- [x] `EditorPartWindow.BuildModel`: steerable wheel parts get the same cycle button; writes through
      `SetLaunchSettings` then refreshes the window. Auto label resolves with the draft's CoM if one is available
      cheaply; otherwise show plain `Steering: Auto`.

Report files changed per block (so they can be committed separately) and the test counts.
