# 355-plane-handling-task.md — Task: plane trim, damping and weathervane

Read `docs/plans/355-plane-handling.md` for the measurements, causes and numbers. This task lists what was built and how it is checked. Shared `sim/` and the Godot head only (Unity frozen).

## Files to read

`sim/Physics/FlightControls.cs` (`ControlTorque`, hold block, `ControlTorqueResult`), `sim/Craft/ControlFrames.cs`, `sim/Physics/FlightSession.cs` (`AdvancePowered`, the control-law call), `sim/Aero/ControlSurfaces.cs`,
`sim/Aero/VesselAeroSampler.cs` (`Sample`, `SampleLiftingSurface`, `SampleBodyLift`), `sim/Presentation/DemoFreePlaySession.cs` (`MaintainHoldAttitude`), `tests/Periapsis.Sim.Tests/AerisPitchTrim297Tests.cs`, `ControlSurfaces112M2Tests.cs`.

## Blocks

1. **Local flow** (`VesselAeroSampler`): `LocalFlow(velocity, omega, lever)`; the cube path (lever = origin + `CoPOffset`), `SampleLiftingSurface` (lever = origin + `CoLOffset`, new `angularVelocityBody` argument) and `SampleBodyLift` (lever = cube centre) use it. The sampler's file is in a legacy 8-bit encoding: edit it byte-safe (Latin-1), ASCII only in new text.
2. **Trim integrator**: `ControlTorque(..., assistTrim)`; new `ControlTorqueResult.AssistIntegrand`; `FlightControls.AssistTrimIntegralSeconds`; `ControlSurfaceState.AssistTrim` / `IntegrateTrim` / `ResetTrim`; `AdvancePowered` integrates it each sub-step while assist is on and surfaces have authority, resets otherwise; `DemoFreePlaySession.AssistTrimTorque` readout.
3. **Yaw damper**: in the hold block the yaw hold rate is zero where `surfaceAuthority.Y > 0` (assist on, not grounded); the yaw axis takes no trim there.
4. **Horizon-following hold**: `DemoFreePlaySession.FollowHorizonWithHold` called from `MaintainHoldAttitude`'s hold-current branch.
5. **Hold capacity**: `totalCapacity` includes `surfaceAuthority`.
6. **Actuator lag** (`ControlSurfaces.Advance`): steering surfaces lerp, airbrakes keep the slew. Update `ControlSurfaces112M2Tests` (the surface test, the two flight tests read after two steps).
7. **Tests**: `LocalFlow355Tests`, `AssistTrim355Tests`, `PlaneHandling355Tests` (and the `Plane355` fixture).
8. **Docs**: plan, this file, known-bugs entry rewritten, `docs/09` stability-assist and centre-of-lift paragraphs, `docs/00-project-plan.md` item, an `AGENTS.md` line on testing assist.

## Acceptance

- [x] Assist on, stick centred, 300 m/s at 5.8 km, fuel 100 / 50 / 10 %: vertical speed within +-5 m/s over 60 s (measured -0.3..0.0, 0.7..0.9, 2.8..3.7).
- [x] Full back stick for 0.5 s, assist on: the nose passes the release attitude by under 3.5 degrees (2.5), the angle of attack settles monotonically.
- [x] 5 degree sideslip: inside 1 degree from 3.5 s with assist on and off; with assist on it does not swing through the airflow.
- [x] Assist off: free short period damped (zeta 0.26, above 0.2), hands-off trim and the stick needed are measured and documented (open item).
- [x] Geometry against the picture (centre of mass to canards 3.82 m, to the tail 2.94 m, centre of lift 0.87 m behind at AoA 0), whole-craft lift within 15 % of the readings.
- [x] A craft without surface authority runs the old law bit for bit (`AssistTrim355Tests.A_craft_without_surface_authority_is_untouched_by_the_trim`); zero angular velocity gives the old aero result exactly.
- [x] Kerbal X `launch`, `ascent`, `contacts` (pad), Aeris `turns`, `contacts` (runway), `surfaces`, `wheels` (Godot harness, temp saves and settings): all exit 0, numbers in the plan.

## Outcome

Full `dotnet test Periapsis.sln` with the install: see the merge note (Data and Sim `Passed!` lines). Harness runs used temp saves, content settings and game settings under the session scratchpad only; no game of the owner's was touched.
