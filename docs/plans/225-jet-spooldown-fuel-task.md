# 225 task — spool-down coasts without propellant

Read `docs/plans/225-jet-spooldown-fuel.md` first, then `AGENTS.md`. Do not commit. Stay inside the repository.

## Context files

- `sim/Resources/EngineSpool.cs`, `sim/Craft/ActiveEngines.cs` (`ThrusterGroup`)
- `sim/Presentation/DemoFreePlaySession.cs`: spool stamping (search `EffectiveThrottle = effective`), `WithStepEcCost`
  (search `EcRequiredForStep = g.Thruster.ElectricChargePerKg`), `gateThrottle`
- `sim/Physics/PoweredPhysics.cs`: `StepWithThrusterGroups`, `GroupThrottle`, `GroupsThrustN`, the plan-153 re-step
- `tests/Periapsis.Sim.Tests/EngineSpool092Tests.cs` for test style and existing fixtures

## Block — sim (milestone 2)

- [x] `FuelThrottle` (nullable double, init) on `ThrusterGroup`, documented like `EffectiveThrottle`.
- [x] Spool stamping: compute per engine `min(next, target)`, weight exactly like `effective`, stamp `FuelThrottle`.
      Groups without spool keys, when any group spools, get `EffectiveThrottle` = clamped vessel throttle (and the
      same `FuelThrottle`). Update the comment that says they keep null.
- [x] `WithStepEcCost`: EC cost uses `FuelThrottle ?? EffectiveThrottle ?? throttle`; carry `FuelThrottle` through.
- [x] Any other place that rebuilds a `ThrusterGroup` from another (grep `new ActiveEngines.ThrusterGroup(`) carries
      `FuelThrottle` through.
- [x] `PoweredPhysics`: a helper for the fuel throttle (`FuelThrottle ?? GroupThrottle`) used for every group mass-flow
      computation (burn-time limit and drain) and anything else that bills propellant per group; thrust unchanged.
      Make sure a group with zero mass flow but positive thrust is not treated as dead/unfed anywhere
      (check `ActiveEngines.LiveGroups` and the session's `IsThrusting`).
- [x] Tests (plan §Verification, three unit cases). Existing spool tests must stay green; if one asserted flow on
      spool-down, update it and say so.
- [x] `docs/09-simulation-core.md` rule text as in plan §Solution 5.
- [x] Run `dotnet test Periapsis.sln` and report the counts; then `powershell -File unity/sync-plugins.ps1`.

Report files changed and test counts.
