# 039-rover-driving.md — Drive a wheeled vessel across the surface

**Builds on:** `docs/plans/012-surface-landing.md` (surface contact test and the pad-hold clamp this
plan must stop reusing for wheeled craft), `docs/plans/007-surface-character-and-gravity.md` (the only
existing terrain-collider + local-origin implementation in the project, in Surface mode), `docs/plans/
020-vessel-attitude-dynamics.md` and `029-rcs-translation-and-torque.md` (attitude dynamics and control
torque, which a wheel drive plugs into the same way RCS does)
**Created:** 2026-09-16

## Goal

A wheeled craft sitting on the ground responds to throttle and steering input by rolling across the
terrain under its own wheel torque, leaning into a slope through real suspension travel, and staying
upright or tipping over for physically sensible reasons — instead of being kinematically glued to a
single contact radius the way every landed vessel is today. Cutting the engine and coasting to a stop
looks like rolling resistance and friction, not an instant velocity clamp.

## Problem

**"Landed" is a clamp, not a physics mode.** `DemoFreePlaySession.PinToRadius`
(`sim/Presentation/DemoFreePlaySession.cs:3547`) snaps position to `SurfaceQuery.ContactRadius`, forces
velocity to exactly `ω × r` (the body's own rotation, nothing else), and rebuilds the `FlightSession`
from that fabricated state every single frame. This is correct for a stationary lander and is *why*
plan 012 could ship "no Unity collider on the planet for flight" — the contact test only ever needs to
answer "has the vessel touched the radius," never "what force does the ground exert." A driving rover
needs the opposite: surface-tangential velocity has to survive from one frame to the next, and the
ground has to push back with a force that depends on suspension compression, not overwrite the vessel's
state outright.

**There is no wheel anywhere in the model.** The survey for this plan found zero references to wheels,
suspension, or landing gear outside the reaction-wheel torque system (a different, unrelated "wheel").
`data/Parts/` has a parser for gimbals, RCS, reaction wheels, lifting surfaces and drag cubes, and
nothing for the stock wheel module. `CraftAssemblyPart` (`sim/Craft/CraftAssembly.cs:9`) is an immutable
pose record with no field for a wheel's spin angle, steering angle, or suspension compression, and no
per-part state at all — every existing part-driven behaviour (gimbal deflection, RCS duty cycle) is
recomputed fresh each frame from control input, never carried forward, because nothing before this plan
has needed hysteresis. A wheel's compression and spin angle are exactly that: state that must survive
between frames.

**Ground contact is a single point today.** `SurfaceQuery.ContactRadius` (`sim/Bodies/SurfaceQuery.cs:59`)
returns one scalar radius from one lat/lon sample. Four (or six) wheels touching independently sloped
ground need independent contact points, independent normal forces, and a resultant torque about the
vessel's centre of mass — none of which the current single-point model can produce even in principle.

**Moment of inertia is a scalar.** `MomentOfInertia` (`sim/Physics/MomentOfInertia.cs:41`) returns one
`double` used uniformly across pitch, yaw and roll. A rover's roll inertia (narrow track) and pitch
inertia (long wheelbase) genuinely differ, and that difference is most of what makes a rover feel
different from a flying craft when cornering. This plan treats the scalar as an accepted approximation
rather than fixing it — a tensor upgrade touches attitude dynamics used by every other flight mode and
is out of scope here (see Risk table).

**The flight scene has no collider to drive on.** Surface mode's `SurfaceModeController.BuildGround`
(`unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs:327`) is the one place in the project
with a real `MeshCollider` on planetary terrain, and it is a separate 1:1 walking view with its own fixed
local origin — explicitly not the flight loop (`docs/plans/012-surface-landing.md:15`). Flight-scene
terrain (`BodyRenderer.EnsurePatch`, `unity/Assets/Periapsis/Scripts/BodyRenderer.cs:1312`) is render-only
geometry that rescales continuously under `WorldScale.Factor` (`sim/Presentation/CloseUpFactor.cs`) as
the camera zooms — not a stable frame a `WheelCollider` could sit in even if one were added.

## Solution

### Where the physics lives, and why

**Wheel and suspension dynamics are computed in `sim/`, in float64, against the sim-side terrain sample
— not as Unity `WheelCollider`s.** This follows the boundary every other part-driven behaviour in the
project already respects (ADR-002: `sim/`/`data/` contain zero `UnityEngine` types, `dotnet test` must
not need the Editor) and it is the only way a driving rover stays numerically consistent with the
float64 body-relative coordinates everything else in flight uses. Unity's job stays what it already is
for every other part: render the pose `sim/` computes, plus one small addition — a *local* collider
purely for wheel-ground contact detection at close range, in the fixed-origin style Surface mode already
proved out, feeding contact normals back into the sim-side model rather than driving a `Rigidbody`
itself. This is a deliberate hybrid: raycasts against a real mesh (cheap, and it reuses geometry that
already exists) computed in Unity, but the forces, integration and vehicle state stay in `sim/` where
they can be unit-tested headlessly and stay consistent with the rest of flight.

The alternative — a pure sim-side heightfield/normal sampler with no Unity collider at all, matching
plan 012's letter exactly — was considered and rejected for *this* feature specifically: `BodyElevationSampler`
gives elevation, not a normal, and deriving a numerically stable normal from a coarse heightfield at
wheel-contact resolution (sub-metre, four points close together) is a harder and less faithful problem
than raycasting the mesh that is already built for rendering. Plan 012's decision stands for the
*single-point* landed/crashed test, which this plan does not touch; it does not extend cleanly to
*multi-point, high-frequency* contact.

### Milestone breakdown

This is greenfield across sim physics, part data, presentation and input, and is too large for one
branch. Split into six milestones, each independently landable and independently testable, ordered so
each one only depends on what came before it:

- [ ] **039a — Terrain contact geometry and wheel part data (headless, no Unity).** Add a sim-side
  surface-normal/slope query built on top of `BodyElevationSampler` (finite-difference the elevation
  sampler at a small lat/lon offset — enough for a first-order tangent plane; document the error this
  introduces at typical wheel spacing). Add `data/Parts/WheelPartData.cs` parsing the stock wheel
  module's declared spring rate, damper rate, suspension travel, radius, and steering/motor capability,
  following `EnginePartData.TryParseGimbal`'s pattern (or a first-party `demo.wheel` module, per
  `DemoEngineModule`, if the stock module's `.cfg` shape is not yet confirmed against the corpus —
  decide by checking the corpus first, not by assuming). Acceptance: normal/slope query validated
  against a handful of known-flat and known-sloped locations (launch pad deck should read ~0° slope);
  wheel data parses for every wheel part in the corpus with a documented count (`N of N`), zero
  exceptions.

- [ ] **039b — Per-part state and the suspension force model (headless, no Unity).** Give parts
  somewhere to keep state across frames — the smallest change that unblocks this is a per-vessel
  `WheelState[]` (compression, spin angle, steering angle) threaded alongside `CraftAssemblyPart`
  rather than a general per-part state system (ADR-008's reduced-coordinate multibody stays provisional
  and out of scope). Implement the spring-damper suspension force and a simple slip-based tire friction
  model per wheel, each wheel resolved independently against its own contact point and normal. Add
  `WheelThrottle`, `WheelSteer` and `Brake` fields to `FlightControls` (`sim/Physics/FlightControls.cs:22`),
  clamped the same way existing fields are. Acceptance: a headless test drops a four-wheeled test
  vehicle onto a flat sim-side plane from a small height and asserts it settles to a stable resting
  compression (not oscillating, not penetrating) within a bounded number of steps — the "does it explode
  on contact" check every physics feature in this project has needed at least once.

- [ ] **039c — Driving integration: replace the clamp for wheeled vessels.** Add a driving mode to
  `DemoFreePlaySession` that, for a vessel classified as wheeled and grounded, calls the 039b suspension
  model each substep instead of `PinToRadius`, feeding summed per-wheel forces and torques into
  `PhysicsIntegrator`/`AttitudeState.Integrate` the same way `PoweredPhysics` feeds thrust. Ungrounded or
  non-wheeled vessels take the existing clamp path unchanged — this milestone adds a branch, it does not
  touch the landed/crashed logic for anything else. Acceptance: a straight-line acceleration test against
  a known rolling-resistance figure (does the vehicle's steady-state speed under constant throttle match
  the friction model's prediction, not just "it moves"); a slope-hold test (a stationary vehicle on a
  slope below its friction limit stays put; above it, it slides — both against the corpus's own declared
  friction coefficients, not against a number the test recomputes from the same code path it's checking).

- [ ] **039d — Unity flight-scene terrain collider.** Add a fixed-local-origin ground mesh with a real
  `MeshCollider`, scoped to a small radius around the active grounded vessel and rebuilt/recentred only
  when the vessel travels far enough to approach its edge — following `SurfaceModeController.BuildGround`'s
  precedent (true metre scale, non-convex `MeshCollider`, `Physics.SyncTransforms()`) but pinned at
  `WorldScale.Factor == 1` regardless of camera zoom, since a physics collider cannot rescale under the
  vehicle standing on it. This collider is queried by raycast for wheel contact points and normals only;
  it does not host a `Rigidbody` and nothing in `sim/` depends on Unity to compute forces. Acceptance:
  raycast hit points/normals from this collider agree with the 039a sim-side slope query within a stated
  tolerance at several corpus locations, including at least one visibly sloped one (not just the flat
  pad); recentring is verified not to introduce a position discontinuity the vessel would feel as a
  bump.

- [ ] **039e — Wheel visual presentation.** Add per-wheel scalars (steering angle, spin angle, suspension
  compression) to the vessel render snapshot (`sim/Presentation/RenderFrameSnapshot.cs`, alongside the
  existing `GimbalPitchRadians`/`GimbalYawRadians` scalars), and a `PartVesselRenderer` method following
  `ApplyGimbalAnimation`'s exact pattern (`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs:834`):
  find each of the wheel's named sub-transforms (steering hinge, spin axle, suspension strut) once at
  clone time, capture their rest rotations/positions, and compose the live value onto the captured rest
  pose every frame rather than replacing it — the exact trap 039e must not repeat, since `024`'s gimbal
  work hit it first. Acceptance: verified in the Unity Editor (this cannot be delegated or
  unit-tested — see `how-to-implement-a-plan.md`'s "what cannot be delegated at all"), with a check whose
  correct answer is known independently of the code: driving over a corpus location with a known,
  visible slope, the wheel on the uphill side should visibly compress more than the downhill one.

- [ ] **039f — Rover input context and end-to-end driving.** Add rover action ids to
  `data/Settings/InputActionCatalog.cs` and a `Rover` nested class to `InputBindings.cs`
  (`unity/Assets/Periapsis/Scripts/InputBindings.cs`), following the existing `Eva`/`Flight` pattern and
  explicitly checking for key conflicts with `Eva`'s WASD the way `SurfaceModeController.cs:164` already
  documents having to. Wire polling into `DemoFreePlayHost`'s input-gathering site
  (`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs:683`) alongside the existing flight controls.
  Acceptance: driving a real corpus rover craft (`docs/01-config-container-format.md` names stock
  examples — confirm at least one exists as a loadable `.craft` in the corpus, or use a test craft
  assembled from corpus wheel parts) around the space centre, through a turn, up the pad's ramp if one
  exists, and to a controlled stop under braking, without the vehicle tunnelling through terrain,
  spinning out unrecoverably, or exploding on the first frame.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Bodies/SurfaceQuery.cs` | Modify | Add surface-normal/slope query alongside `ContactRadius` |
| `data/Parts/WheelPartData.cs` | New | Parse wheel module: spring/damper rate, travel, radius, steering/motor capability |
| `sim/Craft/CraftAssembly.cs` | Modify | Add per-wheel state slot(s) alongside `CraftAssemblyPart` |
| `sim/Physics/WheelSuspension.cs` (name indicative) | New | Spring-damper force + slip friction model, one wheel at a time |
| `sim/Physics/FlightControls.cs` | Modify | Add `WheelThrottle`, `WheelSteer`, `Brake` fields |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Driving branch for grounded wheeled vessels, alongside existing `PinToRadius` path |
| `sim/Presentation/RenderFrameSnapshot.cs` | Modify | Per-wheel steering/spin/compression scalars on the vessel snapshot |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs` | Reference only | Precedent for the flight-scene collider; not modified by this plan |
| `unity/Assets/Periapsis/Scripts/FlightGroundCollider.cs` (name indicative) | New | Fixed-local-origin, Factor-1 ground mesh + `MeshCollider` for wheel raycasts |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | `ApplyWheelAnimation`, following `ApplyGimbalAnimation`'s rest-pose composition pattern |
| `data/Settings/InputActionCatalog.cs` | Modify | Rover action ids (throttle, steer, brake) |
| `unity/Assets/Periapsis/Scripts/InputBindings.cs` | Modify | `Rover` nested class |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Poll rover input, feed into `FlightControls` |

## Verification

- **Functional:** drive a corpus rover forward, brake to a stop, turn under steering input, climb a
  visible slope without flipping unexpectedly, park on a slope within the friction limit and stay put.
- **Regression:** every existing landed/crashed/pad-hold behaviour for non-wheeled craft must be provably
  unchanged (039c's branch condition), and `dotnet test` for `sim/`/`data/` stays green with no Editor
  dependency introduced.
- **Numeric:** steady-state driving speed matches the rolling-resistance model's prediction, not just
  qualitative "it moves"; resting suspension compression is stable, not oscillating; slope-hold matches
  the corpus's declared friction coefficient, checked against that number, not against the same
  computation restated.
- **In-Editor (cannot be delegated, per `how-to-implement-a-plan.md`):** wheel suspension visibly
  compresses more on the uphill side when driving across a known slope; the ground collider does not
  visibly recentre as a bump; the vehicle does not tunnel through terrain at speed.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Scalar moment of inertia makes cornering/tipping dynamics approximate | Medium | Accept as a known limitation for this plan; document it in 039c; a tensor upgrade is future work touching every flight mode, not scoped here |
| Raycast-against-Unity-mesh for contact normals reintroduces a Unity dependency into what is otherwise a headless-testable feature | Medium | Confined to reading contact points/normals only; forces and integration stay in `sim/`; 039d's acceptance criterion cross-checks the raycast against the sim-side slope query so the two never silently diverge |
| Four to six independent wheel contacts per vessel is a real cost increase over one contact test | Low–Medium | Each wheel is independent and embarrassingly parallel within a substep; measure before optimising rather than guessing |
| `WorldScale.Factor` rescaling under camera zoom is fundamentally incompatible with a physics collider | High if unaddressed | 039d pins the ground collider at Factor 1 regardless of zoom — the vehicle's own visual scale already follows Factor via the existing render pipeline, only the collider is exempted |
| Reversing part of plan 012's "no Unity collider on the planet for flight" decision | Low | Scoped narrowly: the new collider exists only for wheel contact raycasts on grounded wheeled vessels, not as a general flight-physics floor; the single-point landed/crashed test for everything else is untouched |
| Stock wheel module `.cfg` shape unconfirmed against the corpus at plan-writing time | Medium | 039a's first step is checking the corpus before committing to a parser shape; falls back to a first-party `demo.wheel` module (as `DemoEngineModule` already does for engines) if the stock shape is awkward |

## Future Enhancements (optional)

1. Inertia tensor (replacing the scalar `MomentOfInertia`) once a second feature besides rovers needs it.
2. Full per-part state / reduced-coordinate multibody (ADR-008), which would let suspension state live
   on a general joint graph instead of a rover-specific array.
3. Damage/breakage on hard landings or collisions for wheels specifically.
4. Terrain deformation (tracks in regolith) — purely cosmetic, no physics dependency.
