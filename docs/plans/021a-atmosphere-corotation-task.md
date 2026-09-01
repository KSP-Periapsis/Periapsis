# 021a-atmosphere-corotation-task.md — Implementation task doc

Read `docs/plans/021a-atmosphere-corotation.md` for full architectural context before starting. This
plan is independent of `021b`/`021c`/`021d` — implement, test, and commit-ready it on its own.

**Follow existing conventions strictly.** This codebase's `sim/`/`data/` types are pure functions over
explicit inputs wherever possible (no hidden `BodyRecord`/config lookups inside `sim/Aero`,
`sim/Physics` math types) — read `sim/Aero/DragForce.cs` in full before touching it, to match its
existing style, XML-doc density, and null/validation conventions exactly. **Stop before committing** —
this is Stage 3 of `docs/plans/how-to-implement-a-plan.md`; the user reviews the diff before anything
is committed.

**Run `unity/sync-plugins.ps1` (or `sync-plugins.sh`) before considering this done** — the Unity
Editor compiles against the precompiled plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not the
`sim/`/`data/` source, so a type or member added there is invisible to Unity until this resync runs.

## Context to read first

- `sim/Frames/BodyFixedFrame.cs` — `SurfaceVelocity(inertialPosition, rotationPeriodSeconds)` already
  does the math (`ω × r`); do not reimplement it. It needs no rotation phase, only position and
  period.
- `sim/Vessel/CraftSpawn.cs`'s `SurfacePhysicsState` — the one existing caller, for the calling
  convention (`body.RotationPeriod`, may be `null`).
- `sim/Physics/PhysicsIntegrator.cs` — `StepWithAero` and `StepWithAttitude`; both already loop
  per-RK4-stage `(r, v)` closures that sample atmosphere and call `DragForce`/`VesselAeroSampler`.
  `ComputeMach` is a `static internal` helper in the same file.
- `sim/Physics/PoweredPhysics.cs` — every method that calls into `PhysicsIntegrator`
  (`StepWithAero`/`StepWithAttitude`) or samples extra acceleration directly (`SampleExtra`,
  `SampleExtraVesselAero`), plus `StepCoastThermal`, which calls `ThermalModel.Step` once per step
  (Euler, not per-RK4-stage).
- `sim/Physics/FlightSession.cs` — `Advance` and both `AdvancePowered` overloads; both already call
  `FindBody(bodies, ...)` to resolve a `BodyRecord` for gravity's `mu` each sub-step. That same
  `BodyRecord` carries `RotationPeriod`.
- `sim/Thermal/ThermalModel.cs` — do **not** modify this file's own signatures; its caller applies the
  correction before calling in.
- Note: `sim/Aero/VesselAeroSampler.cs` and its callers are shared with `021b`/`021d`, which may land
  before or after this plan. If `VesselAeroSampler.Sample`'s signature has already changed when you
  start this work, adapt the call sites accordingly — the correction this plan makes (subtracting
  surface velocity before the call) is independent of whatever else those parameters carry.

## Implementation

1. **`PhysicsIntegrator`**: give `StepWithAero` and `StepWithAttitude` a new optional parameter
   carrying the body's rotation period (pick a name and placement consistent with the file's existing
   optional-parameter ordering conventions — look at how `atmosphere`/`aeroProfile` are already
   ordered). Inside each RK4 stage's closure, wherever the current code samples atmosphere density and
   calls `DragForce.Acceleration`/`VesselAeroSampler.Sample` and `ComputeMach`, compute
   `velocityRelativeToAtmosphere = v − BodyFixedFrame.SurfaceVelocity(r, rotationPeriodSeconds)` and
   pass that in place of the raw `v` to all three. When the new parameter is `null`, behaviour must be
   byte-identical to before this change (`SurfaceVelocity` already returns `Vec3.Zero` for `null`, so
   this should fall out naturally — don't special-case it separately).
2. **`PoweredPhysics`**: thread the same new parameter through every method that calls into
   `PhysicsIntegrator.StepWithAero`/`StepWithAttitude`, and through `SampleExtra`/
   `SampleExtraVesselAero` (which perform the same drag/lift sampling outside the integrator's own
   loop, for handoff/coast reporting — same correction needs to apply there too, for consistency).
   `StepCoastThermal`: compute the same corrected relative-wind vector once (not per-RK4-stage, since
   this method already documents its own thermal step as start-of-step Euler) and pass it to
   `ThermalModel.Step` in place of `state.Velocity`.
3. **`FlightSession`**: in `Advance` and both `AdvancePowered` overloads, pass `body.RotationPeriod`
   (from the already-resolved `FindBody` call) down to `PoweredPhysics`.
4. **`tools/Headless`**: surface the rotation-corrected relative airspeed somewhere consistent with
   this file's existing telemetry output — exact flag/format is the implementer's call.
5. **Tests**: extend `tests/Periapsis.Sim.Tests/AtmosphereAndDragTests.cs` (or add a new file if that
   one is already large) with:
   - A stationary-pad fixture on a rotating body: `DragForce`/`VesselAeroSampler` given the corrected
     velocity report exactly zero relative airspeed.
   - A same-body, same-altitude, same-ground-speed comparison of prograde-with-rotation vs
     retrograde-against-rotation ascent: confirm the relative airspeed (and hence drag) differs in the
     physically correct direction.
   - A `RotationPeriod == null` fixture: confirm numbers are identical to the pre-existing code path
     (run the same scenario through the old and new call shapes and diff).
   - `ComputeMach` using the corrected speed instead of raw speed.

## Acceptance checklist

- [ ] `StepWithAero`/`StepWithAttitude` accept rotation period; `null`/absent reproduces prior
      behaviour exactly (existing tests pass unchanged).
- [ ] A stationary pad craft on a rotating body shows zero drag/lift/dynamic-pressure at v≈0 relative
      ground speed.
- [ ] Prograde vs retrograde launch (same body, same rotation) shows a measurable, correctly-signed
      difference in relative airspeed at the same simulated moment.
- [ ] `ThermalModel` receives the corrected velocity from its caller; `ThermalModel.cs` itself is
      unmodified.
- [ ] Repo-wide grep for `DragForce.Acceleration`, `VesselAeroSampler.Sample`, and
      `ThermalModel.ComputePowers`/`.Step` confirms every call site either got the correction or is a
      documented, deliberate exception (e.g. a pure-vacuum test with no body context).
- [ ] `unity/sync-plugins.ps1` (or `.sh`) run once after this lands.
- [ ] Full existing test suite (`dotnet test`) passes with zero regressions.

**Stop here once complete.** Do not commit — show the user the diff and wait for review, per Stage 4
of `docs/plans/how-to-implement-a-plan.md`.
