# 021a-atmosphere-corotation.md — Air resistance relative to the ground, not the stars

**Status: PLAN.** Companion task doc: `docs/plans/021a-atmosphere-corotation-task.md`. First of a
four-plan series (`021a`–`021d`) scoped together after testing `020`'s vessel-attitude work in Unity
surfaced several related gaps — see `021b-live-lifting-surfaces.md`, `021c-part-shape-moment-of-
inertia.md`, and `021d-reaction-wheels-and-rcs.md` for the others. **Independent of all three** —
implement in any order, alone or in parallel. Follow-on to `019-atmosphere-and-drag.md` and
`020-vessel-attitude-dynamics.md`.

## Goal

A vessel's airspeed — and therefore its drag, lift, and reentry heating — is computed relative to
the air it is actually flying through, which rotates with the planet, not relative to a fictitious
column of still air hanging over a spinning world. A rocket sitting on the pad has zero relative
wind; a rocket launched eastward (with the spin) has measurably less relative airspeed for the same
ground speed than one launched westward, throughout ascent — not just as a one-time correction baked
into where it started.

## Why "gravity" is named in the request but not changed here

Investigated directly before scoping this series, not assumed: `sim/Physics/PhysicsIntegrator.cs`
implements point-mass two-body gravity (`a_g = −μr/|r|³`) exactly, `sim/World/World.cs` and
`sim/Physics/FlightSession.cs` both re-run sphere-of-influence dominant-body selection every rails
step and every physics sub-step (`RebindSoi`, `SphereOfInfluence.SelectDominant`/`TransitionToBody`),
and `docs/09-simulation-core.md` §"Transition rules" records "at most one dominant body at a time" as
a confirmed `[C]` design decision (patched conics), not an open question. There is no gravity bug to
fix. The one place gravity and a planet's own rotation genuinely interact — a body's spin carrying its
atmosphere around with it — is exactly this plan's subject, which is why it's framed as the series'
"gravity ∩ rotation" contribution rather than a change to gravity itself.

## Current state this plan builds on

- **The gap is already named in the code, twice.** `sim/Aero/DragForce.cs`'s own class doc: "`v_rel`
  is velocity relative to the body centre (**no atmosphere co-rotation**)." `sim/Physics/
  PoweredPhysics.cs`'s own class doc: "No atmosphere co-rotation." Confirmed by reading every call
  site in `sim/Aero`, `sim/Physics`, and `sim/Thermal/ThermalModel.cs` in full: none subtracts a
  rotating-air term from velocity before computing drag, lift, or heating.
- **The math to fix it already exists and is already used — once.** `sim/Frames/BodyFixedFrame.cs`'s
  `SurfaceVelocity(inertialPosition, rotationPeriodSeconds)` returns `ω × r`, the inertial velocity
  of a point fixed to a rotating body, needing only position and rotation *period* (not phase — a
  rigid body's instantaneous surface velocity at a given inertial position doesn't depend on where it
  started spinning). Its only caller today is `sim/Vessel/CraftSpawn.cs`'s `SurfacePhysicsState`,
  which seeds a stationary pad craft's *initial* velocity so it isn't treated as static in a frame
  that's actually spinning under it. The moment the craft moves, nothing keeps applying this:
  `DragForce.Acceleration`, `VesselAeroSampler.Sample`, and `ThermalModel.ComputePowers`/`Step` all
  take `velocityRelativeToBody` straight from `PhysicsState.Velocity` — inertial, relative to body
  centre, never corrected for spin.
- **`BodyRecord.RotationPeriod`/`InitialPhase`** (docs/09, already decoded per-body) are exactly the
  inputs `SurfaceVelocity` needs; `FlightSession.Advance`/`AdvancePowered` already resolve a
  `BodyRecord` every sub-step (`FindBody`) for gravity's own `mu`, so the missing piece is wiring, not
  new data.
- **Why this matters beyond the pad**: for the home body specifically, equatorial rotation speed is a
  meaningful fraction of orbital velocity, so today's ascent profile, max-Q, and reentry heating are
  computed against the wrong relative wind at every altitude, not only at liftoff.

## Solution

The correction — `velocityRelativeToAtmosphere = velocityRelativeToBody − BodyFixedFrame.
SurfaceVelocity(positionRelativeToBody, rotationPeriodSeconds)` — is inserted at the layer that
already loops per RK4 sub-stage and already knows both the current `(r, v)` and the body being
integrated against: `sim/Physics/PhysicsIntegrator.cs`'s `StepWithAero`/`StepWithAttitude`. Those
methods gain the body's rotation period as a new optional input (`null`/absent behaves exactly as
today — `SurfaceVelocity` already returns zero for a non-rotating or unspecified body, so this is
additive for every existing caller/test, not a behaviour change). The corrected relative-wind vector
replaces the raw body-relative velocity passed into `DragForce.Acceleration` and
`VesselAeroSampler.Sample`, and Mach number (`PhysicsIntegrator.ComputeMach`) is computed from the
same corrected speed — Mach is a property of motion through the local air, not motion relative to the
body's inertial centre. `sim/Physics/PoweredPhysics.cs` and `sim/Physics/FlightSession.cs` thread the
body's `RotationPeriod` (already resolved via `FindBody` for gravity's `mu`) down to these calls;
`ThermalModel`'s caller (`PoweredPhysics.StepCoastThermal`) applies the same one-time-per-step
correction before calling into it, since thermal already uses start-of-step Euler rates rather than
per-RK4-stage sampling. `DragForce`, `VesselAeroSampler`, and `ThermalModel` themselves are
deliberately **not** changed — they stay pure functions over an explicit velocity vector with no
`BodyRecord` dependency, exactly as designed; only their callers, which already hold the body context
gravity needs anyway, do the extra subtraction.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/PhysicsIntegrator.cs` | Modify | `StepWithAero`/`StepWithAttitude` subtract atmosphere co-rotation before drag/lift/Mach |
| `sim/Physics/PoweredPhysics.cs` | Modify | Thread rotation period through to the integrator; `StepCoastThermal` applies the same correction once per step before calling `ThermalModel` |
| `sim/Physics/FlightSession.cs` | Modify | Pass the already-resolved `BodyRecord.RotationPeriod` down to `PoweredPhysics`/`PhysicsIntegrator` |
| `tools/Headless/Program.cs` | Modify | Surface rotation-corrected airspeed for manual inspection |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Coverage per Verification below |

## Implementation Order

1. Thread rotation period through `PhysicsIntegrator` → `PoweredPhysics` → `FlightSession`.
2. Verify against the pad-stationary and launch-direction tests below.
3. `tools/Headless` telemetry, then full regression pass — confirm every pre-existing test still
   passes unchanged (the design is additive) before considering this done.

## Verification

**Functional tests**
- A vessel spawned stationary on the pad of a rotating body (`CraftSpawn.SurfacePhysicsState`)
  reports exactly zero relative airspeed to `DragForce`/`VesselAeroSampler` — today it would report
  the pad's own rotation speed as if it were wind.
- Two otherwise-identical ascents, one launched with the body's rotation and one against it, reach
  orbital velocity with measurably different propellant use, in the physically correct direction.

**Regression tests**
- Every body/fixture with `RotationPeriod == null` (including every pre-existing test) produces
  identical drag/lift/Mach/thermal numbers before and after, since `SurfaceVelocity` returns zero for
  that case.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Recomputing atmosphere co-rotation every RK4 sub-stage adds a small per-stage cost | Low — same order as the atmosphere density sample already computed alongside it | No mitigation needed; a rough perf check at high part counts is enough |

## Future Enhancements (optional)

1. `AtmosphereSample`'s wind model could someday include altitude/latitude-dependent jet-stream-style
   variation beyond rigid co-rotation — out of scope; rigid-body co-rotation is the entire, confirmed
   fix this plan makes.

## Out of scope here

Any change to gravity itself (patched conics is a confirmed design decision, not a gap — see above).
Non-spherical/oblate gravity or multi-body perturbation — patched conics is this project's chosen
model, not an oversight this plan corrects.
