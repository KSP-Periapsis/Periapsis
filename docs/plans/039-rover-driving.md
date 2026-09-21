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

### Control scheme: reuse the rotation axes, and give the mode a name the project already has

The stock game does not give a rover its own throttle/steer keys. `W`/`S` (pitch) and `A`/`D` (yaw) —
the same physical keys that command attitude rate in flight — drive wheel throttle and steering when
the active vessel is grounded and wheeled. This project's own bindings already assign those exact keys
to `PitchRate`/`YawRate` (`data/Settings/InputActionCatalog.cs:165-200`: `PitchNoseDown`/`PitchNoseUp` =
W/S, `YawPositive`/`YawNegative` = D/A), so the correct move is reinterpreting those two existing
`FlightControls` fields in rover mode, not adding `WheelThrottle`/`WheelSteer` alongside them. Two
fields commanding two different physical systems depending on context is exactly the shape
`FlightControls` already has for `Throttle` (main engine vs RCS is decided by context elsewhere too);
this is not a new pattern.

**Where stock KSP leaves this ambiguous, and where this plan does one better.** In the original game
the wheel module and the attitude/SAS system both read the *same* raw input state independently, so a
grounded rover's `W`/`A`/`S`/`D` presses reach the wheels **and** simultaneously get submitted as
attitude-rate commands — harmless only because SAS on a vessel sitting on its wheels rarely has
enough authority to fight the ground, but it is not a designed interaction, and it is the reason a
tipped-up rover can feel like it's fighting itself under SAS. This plan makes the split explicit
instead of accidental, and gives it a visible name using a mode concept the project already has for
exactly this kind of context switch:

**`FlightViewMode` (`sim/Presentation/FlightViewMode.cs:10`) gains a fourth value, `Rover`.** The enum
already exists for precisely this shape of problem — `Auto` resolves to `Surface` or `Orbit` from real
vessel state (`DemoFreePlaySession.EffectiveViewMode`, `:512`, checking `PrimaryUsesRadialCameraUp()`),
a locked mode is returned as-is, and the HUD already renders whichever one is active by name
(`FlightHud.cs:232`, `DebugOverlay.cs:233`). `Auto`'s resolution gains a further check, ahead of the
existing surface/orbit split: if the primary vessel is grounded **and** wheeled, resolve to `Rover`.
This is the same kind of state-derived auto-pick `Surface`/`Orbit` already do, not a new mechanism, and
it means the driving mode is visible on the HUD the same way `docking` already is — the player sees
`rover` the moment the classification flips, instead of the mode change being invisible.

**The camera/HUD mode and the control-input gating share one underlying question, but are not the same
switch.** `EffectiveViewMode == Rover` is a *read* of the grounded-and-wheeled classification for
display and camera framing; it must not itself be the source of truth the way it would be if a player
could lock `Rover` from empty space and have it start interpreting keys as wheel input. So the actual
gate `ControlTorque` (`sim/Physics/FlightControls.cs:346`) uses is the raw grounded-and-wheeled boolean
computed once per step in 039c — `EffectiveViewMode` reads the *same* boolean to decide whether `Auto`
resolves to `Rover`, rather than the gate reading the view mode. Two consumers of one fact, not two
facts that could disagree. A player who manually locks the view mode to `Docking` while driving still
drives normally; a player who somehow locks `Rover` while flying does not have their attitude control
disabled by a camera preference. `CycleViewMode`'s modulus (`DemoFreePlaySession.cs:521`) becomes `% 5`
to include the new value in the manual cycle, matching how `Docking` is already both auto-reachable
(the docking-test fixture at `:2231`) and manually selectable.

`ControlTorque` is excluded from consuming `PitchRate`/`YawRate` as attitude rate whenever the
grounded-and-wheeled boolean is true — they are consumed by the wheel model instead, and only
`RollRate` (still `Q`/`E`, unclaimed by driving) and SAS's own attitude-hold state continue to produce
torque. This keeps SAS able to help a rover recover from a lean without also fighting the driver's
steering input every frame, which is strictly better than stock's "both systems read the same raw
booleans" and costs nothing extra to implement since the classification already exists.

`Brake` is the one control a rover genuinely needs that flight has no analogue for, and gets one new
binding (stock's own default is a dedicated key, not an overload). Nothing about entering "rover mode"
is a toggle the player operates directly — the *vessel's* grounded/wheeled state decides it, the same
way the vessel (not the player) already decides whether `Throttle` fires a main engine, and the same
way `Auto` already decides `Surface` vs `Orbit` without a player action.

### Milestone breakdown

This is greenfield across sim physics, part data, presentation and input, and is too large for one
branch. Split into six milestones, each independently landable and independently testable, ordered so
each one only depends on what came before it:

- [x] **039a — Terrain contact geometry and wheel part data (headless, no Unity).** Add a sim-side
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

- [x] **039b — Per-part state and the suspension force model (headless, no Unity).** Give parts
  somewhere to keep state across frames — the smallest change that unblocks this is a per-vessel
  `WheelState[]` (compression, spin angle, steering angle) threaded alongside `CraftAssemblyPart`
  rather than a general per-part state system (ADR-008's reduced-coordinate multibody stays provisional
  and out of scope). Implement the spring-damper suspension force and a simple slip-based tire friction
  model per wheel, each wheel resolved independently against its own contact point and normal. Add a
  `Brake` field to `FlightControls` (`sim/Physics/FlightControls.cs:22`) — throttle and steering reuse
  the existing `PitchRate`/`YawRate` fields (see "Control scheme" above), so no parallel wheel-input
  fields are added. Acceptance: a headless test drops a four-wheeled test
  vehicle onto a flat sim-side plane from a small height and asserts it settles to a stable resting
  compression (not oscillating, not penetrating) within a bounded number of steps — the "does it explode
  on contact" check every physics feature in this project has needed at least once.

## 039b notes

**Three sign errors were found and fixed while implementing this milestone, all in
`sim/Physics/WheelSuspension.cs`; none were caught by the milestone's first pass of tests, which only
checked static single-call force *magnitudes*, never direction or behaviour over time.**

1. **The damper term was an anti-damper — `-c·ẋ` instead of `+c·ẋ`.** This adds energy to the
   suspension every oscillation cycle instead of removing it, so a wheel dropped onto flat ground
   never settles: it bounces with growing amplitude until it leaves the ground for good (measured:
   compression stuck at exactly `0` for the entire back half of a 20-second simulated drop, for every
   drop height tried). Caught only once a real settle-over-time test existed — see below.
2. **Longitudinal drive friction had the sign backwards** — `Sign(longitudinalVelocity −
   wheelSpinVelocity)` instead of `Sign(wheelSpinVelocity − longitudinalVelocity)`. Friction on the
   vehicle opposes the contact patch's velocity *relative to the ground*, which subtracts the wheel's
   own spin-driven surface velocity from the vehicle's translational velocity; getting the subtraction
   order backwards means pressing the throttle would have decelerated the vehicle instead of driving
   it forward.
3. **Lateral (cornering) friction was missing its opposing sign** — `+Sign(lateralVelocity)` instead
   of `−Sign(lateralVelocity)`, which would have pushed a sliding vehicle further sideways instead of
   resisting the slide.

**A fourth defect was a missing feature, not a sign: steering had no effect on the computed force at
all.** The longitudinal/lateral axes were hardcoded to fixed body `+Z`/`+X` regardless of
`wheelState.SteeringAngleRadians`; they now rotate by the steering angle about body `+Y` (consistent
with the class's existing "wheel stays upright, level terrain" simplification).

**Block 4's actual acceptance test was replaced with four single-call unit tests that only checked
force magnitude in isolation, never a real drop-and-settle over time — exactly the test that would
have caught defect 1.** Added `DroppedWheel_settlesToStableRestingCompression`
(`tests/Periapsis.Sim.Tests/WheelSuspensionTests.cs`), which steps a one-corner vertical drop for 20
simulated seconds at three drop heights and asserts both that compression never exceeds the wheel's
suspension travel and that it converges to the spring's own static-equilibrium value (`m·g / k`) rather
than merely "stops moving somewhere." This is the milestone's actual Block 4 deliverable per the task
doc; the four static tests remain as additional, narrower coverage.

**The brake fixture in the existing `Brake_input_produces_opposing_friction` test needed a much larger
`MaxBrakeTorque`** (1000 vs. 2 N·m) once the drive-friction sign was fixed — at the original fixture's
spring/grip settings, an unpowered coasting wheel already produces a large passive "drag" friction
(this model has no free-wheel inertia: a wheel at zero throttle is treated as though its spin were
locked at zero, not spinning up to match ground speed — a real, documented limitation, not a bug fixed
here), which exceeded the original brake torque's tiny cap and made braking look like it *reduced* the
stopping force. Recorded as a known limitation for 039c/039f to be aware of when tuning a real drive.

- [x] **039c — Driving integration: replace the clamp for wheeled vessels.** Add a driving mode to
  `DemoFreePlaySession` that, for a vessel classified as wheeled and grounded, calls the 039b suspension
  model each substep instead of `PinToRadius`, feeding summed per-wheel forces and torques into
  `PhysicsIntegrator`/`AttitudeState.Integrate` the same way `PoweredPhysics` feeds thrust. This
  classification (grounded AND wheeled) is computed once and shared by three consumers: the suspension
  model, `ControlTorque`'s exclusion of `PitchRate`/`YawRate` from attitude torque (see "Control scheme"
  above), and `EffectiveViewMode`'s `Auto` resolution, which this milestone extends to pick the new
  `FlightViewMode.Rover` value ahead of the existing `Surface`/`Orbit` split. `PitchRate`/`YawRate` feed
  wheel throttle/steer whenever the classification is true — wire that reinterpretation in this
  milestone, not in 039f, since this is where the classification is decided. Ungrounded or non-wheeled
  vessels take the existing clamp path and the existing attitude-rate interpretation unchanged — this
  milestone adds a branch, it does not touch the landed/crashed logic for anything else. Acceptance: a
  straight-line acceleration test against a known rolling-resistance figure (does the vehicle's
  steady-state speed under constant throttle match the friction model's prediction, not just "it
  moves"); a slope-hold test (a stationary vehicle on a slope below its friction limit stays put; above
  it, it slides — both against the corpus's own declared friction coefficients, not against a number
  the test recomputes from the same code path it's checking); a control-split test asserting that with
  the classification true, `PitchRate`/`YawRate` produce zero attitude torque, `RollRate` still produces
  roll torque as normal, and `EffectiveViewMode` reads `Rover`; and a test that manually locking
  `ViewMode` to `Rover` on an ungrounded vessel does **not** by itself disable attitude control (the
  camera-mode read and the control gate must not be swappable for one another).

## 039c notes

**A first delegated pass built the classification, the per-vessel wheel list, `FlightViewMode.Rover`,
and every switch-exhaustiveness fix — but left the actual driving physics (Block 3) as a stub that
just called `PinToRadius` again, and wired the control-torque exclusion (Block 4) only into a code
path (`AdvanceAttitudeOnly`) that is unreachable while `IsLanded` is true — exactly the scenario the
whole milestone is about.** Both were replaced with working implementations; the corrections below are
substantial, not cosmetic.

**`ApplyWheelDriving` was a literal duplicate of `PinToRadius`, discarding the entire point of the
milestone.** Replaced with a real implementation that sums per-wheel forces/torques from
`WheelSuspension.ComputeWheelForce` and integrates them, with two deliberate simplifications recorded
in the method's own remarks rather than left implicit:

- **One shared contact normal for all wheels**, sampled once from `SurfaceQuery.SurfaceNormal` at the
  vessel's own position — pending 039d's real per-wheel raycast.
- **Ride height is held at the contact radius** (matching `PinToRadius`'s own convention) rather than
  letting the vessel's centre of mass bounce on its suspension. Each wheel's `CompressionMetres` still
  evolves — relaxed toward its static-equilibrium value each step (unconditionally stable for any
  `deltaTime`, unlike the full spring-damper ODE 039b's settle test needed fine sub-stepping for) — so
  039e has a real compression value to animate, but the vessel body itself does not dynamically bounce
  in this milestone. What *does* integrate for real: horizontal velocity/position from wheel
  drive/brake/rolling-resistance friction and the ground-plane component of gravity, and attitude from
  the net wheel torque via `AttitudeState.Integrate`.

**Block 4's exclusion was wired to a dead path.** `ControlTorque`'s `isGroundedAndWheeled` parameter was
only threaded into the call inside `AdvanceAttitudeOnly` — the coasting-on-rails path taken when
**not** landed. The actual powered/landed path calls `FlightSession.AdvancePowered`, which has its
*own* two internal `ControlTorque` call sites (one for vessels with real reaction-wheel/RCS/gimbal
capacity, one simpler idealized-SAS fallback for vessels with none — exactly the case a bare rover with
only wheels hits). Both needed the parameter threaded through `AdvancePowered`'s own signature and both
overloads of `FlightControls.ControlTorque`; done now, and covered by two pure-function tests
(`RoverDrivingTests.ControlTorque_*`) that pin the exact zero-on-pitch/yaw, roll-still-works property
directly, with no session machinery needed.

**A one-frame lag in Rover-mode detection at the moment of touchdown, noted rather than fixed.**
`UpdateGroundedAndWheeledClassification` reads `IsLanded` at the *start* of `StepPowered`, but
`ApplySurfaceHold` — later in the same step — is what actually sets `IsLanded = true` for the first
time. So the very first step after touchdown computes the classification against the *previous*
(not-yet-landed) value, and `EffectiveViewMode` doesn't read `Rover` until one step later. Negligible
next to the several frames any realistic fall already takes to register contact at all, and left as a
known property rather than reordered, since reordering risks disturbing every other consumer of
`UpdateGroundedAndWheeledClassification` running ahead of `ApplySurfaceHold` for reasons unrelated to
this lag.

**Test-writing note for whoever extends `RoverDrivingTests`:** an early draft asserted that steering
while driving produces *zero* change in angular velocity — backwards. A steering rover legitimately
yaws from asymmetric wheel friction (`ApplyWheelDriving`'s own torque, not `ControlTorque`); asserting
zero would test for the opposite of what this milestone builds. The property Block 4 actually promises
— PitchRate/YawRate stop feeding `ControlTorque`'s attitude-*rate* command while grounded and wheeled —
is what the pure-function tests pin; the session-level steering test only corroborates that driving
doesn't crash or throw, deliberately not re-asserting the zero-torque claim at a level where real wheel
torque would make it false.

- [x] **039d — Unity flight-scene terrain collider.** Add a fixed-local-origin ground mesh with a real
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

## 039d notes

**The Unity Editor was compiling against a stale plugin DLL for the whole 039a–c review pass, exactly
the failure mode `unity/README.md` warns about.** Every `sim/` change from 039a onward (`FlightViewMode.Rover`,
`BodyFixedFrame.FromElevationSpherical`, the `WheelSuspension` types) was invisible to any Unity script
until `unity/sync-plugins.ps1` actually ran — it hadn't, for this whole plan, because milestones a-c
never touched anything under `unity/Assets/`. The first sign was eight `CS0117` errors ("`FlightViewMode`
does not contain a definition for `Rover`") the moment this milestone's own script referenced it. Running
the sync script is now part of this milestone's own gate, per the project's working agreement, rather
than left for whichever later plan happens to touch Unity next.

**A real bug, found only once raycasting was actually exercised: triangle winding produced a normal
facing *away* from "up" at every centre location except the one it was first tested at, and
`MeshCollider.Raycast` — like Unity's physics raycasts generally — does not hit backfaces by default.**
The patch's vertices are placed by walking global lat/lon (not a fixed local East/North/Up basis), so
the grid's `(i, j)` index directions do not correspond to a fixed handedness relative to "up" for every
centre point — a winding that happens to face up at the equator faces away from up elsewhere. The
symptom was total silence: every raycast simply missed, with no error, no exception, nothing in the
console — measured directly with a throwaway `MeshCollider.Raycast` reproduction before touching the
real code, isolating the bug to winding rather than the many other candidates it could have been
(PhysX cook timing, Edit-mode-vs-Play-mode, mesh degeneracy). Fixed by computing the winding-implied
normal's sign against "up" once per rebuild and flipping the triangle order if they disagree — a
five-line, per-rebuild check rather than a claim that a fixed winding is correct for every location.

**Cross-check against 039a (Block 5), against the real reference install (not synthetic data), at four
locations including the near-flat space-centre plateau and three arbitrary others:**

| Location (lat, lon, radians) | Angle between collider normal and 039a's `SurfaceNormal` | Position error |
|---|---|---|
| (0.0, 0.0) — space-centre plateau | 0.001° | 0.000 m |
| (0.3, 0.5) | 0.012° | 0.000 m |
| (1.2, 1.0) — near-polar | 0.005° | 0.000 m |
| (-0.4, 2.1) | 0.001° | 0.000 m |

All four agree to within float32 noise. The first attempt at this table used a fixed radius (600,000 m)
for every test location regardless of real terrain height there, which put the probe ray kilometres
from the actual ground everywhere except the reference sphere — every raycast missed for a reason
having nothing to do with the collider itself. Anchoring each test at the location's *actual*
`SurfaceQuery.GroundRadius` (matching how a real vessel would be placed) fixed it; recorded here since
the same mistake is easy to make again when writing a caller for `TryGetContact`.

**Recentring's "no discontinuity" property is verified by construction, not by a dynamic play-through**
(this milestone's `LateUpdate` never ran during Play-mode testing because there was no wheeled vessel
in any loaded scene to drive `EffectiveViewMode` to `Rover` — that needs 039f's real end-to-end craft).
The `_patchGo` transform is never moved at all; a rebuild only replaces mesh vertex data and the
`OriginBodyFixed` bookkeeping, and `TryGetContact` always resolves fresh against whichever origin is
current. There is no stored state that a recentre could leave stale, which is what makes the "no bump"
property hold structurally rather than needing to be tuned. 039f's real driving test is what will show
this is actually felt correctly, not just argued.

**`TryGetContact` is a built, working oracle that nothing calls yet.** Per the plan's own design, this
milestone builds the raycast query; wiring a per-wheel call from `ApplyWheelDriving`'s shared-normal
approximation to this collider's real per-wheel raycast is follow-up work, not part of this milestone's
acceptance bar.

- [x] **039e — Wheel visual presentation.** Add per-wheel scalars (steering angle, spin angle, suspension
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

## 039e notes

**Per-part, not per-vessel — a deliberate departure from the gimbal precedent's shape, not an
oversight.** `RenderVesselSnapshot.GimbalPitchRadians`/`GimbalYawRadians` are single vessel-wide
values applied to every gimbal transform alike; wheels cannot use that shape at all, because a
rover's own wheels genuinely differ from each other (steering, spin phase, suspension compression).
The three new scalars (`WheelSteeringAngleRadians`, `WheelSpinAngleRadians`, `WheelCompressionMetres`)
live on `RenderPartSnapshot` instead, keyed implicitly by array position — `BuildRenderParts` resolves
each part's own state by `CraftAssemblyPart.PartInstanceId` before constructing its snapshot entry, so
the multiple wheels of one rover (same part name, four instances) never collide the way a
`Dictionary<partName, …>` would have.

**The wheel's own transform names come from `WheelPartData.TryParseWheel`, called directly in
`PartVesselRenderer` — not threaded through the snapshot at all.** This mirrors exactly how
`ApplyGimbalAnimation` already gets `GimbalTransformName` from `EnginePartData.TryParseGimbal` at the
Unity side, re-parsed fresh each frame rather than cached. Only the three *live* scalar values cross
the sim→render boundary; the corpus-derived transform names never need to.

**Axis conventions — verified in-Editor against the real corpus part (`roverWheel1`/RoveMax M1), not
assumed and shipped.** All three matched the first-guess convention already written into the code, but
each was checked by rotating/translating the real transform in a live Scene view and screenshotting
the result, exactly the "known answer, not just implemented" standard the task doc asks for:

| Transform | Convention checked | What was seen |
|---|---|---|
| `WheelPivot` (spin) | Local **X** | Rotating 90° about X produced *no visible change* — the only rotation a circularly-symmetric tire disc can make invisible in a static shot is one about its own axle. Y and Z each visibly reoriented the disc (Z laid it flat, Y exposed the hub mount from a different angle), confirming X is uniquely the axle. |
| `SteeringPivot` (steering) | Local **Y** | Rotating 45° about Y turned the whole wheel+strut assembly to face a new heading while staying upright — visually unambiguous steering. |
| `suspensionPivot` (suspension) | Local **Y**, negative sign for increasing compression | Translating +0.2 along local Y visibly **extended** the telescoping strut (less compressed); the shipped code's `-travel` therefore retracts it toward the vessel as compression increases, which is the direction already coded before this check ran. |

No axis had to be corrected — the first guess (matching the same X-pitch/Y-yaw convention
`ApplyGimbalAnimation` already uses) was right for all three on this part. Recorded with the method
used, not just the conclusion, since the next wheel part checked (`roverWheelS2`/`TR-2L`/`XL3`) is not
guaranteed to share the same authored convention and this is exactly how to re-check it if it doesn't.

**What was not checked: `WheelPartData`'s corpus-measured accuracy for the other three wheel parts.**
039a's own corpus test (5 of 5 parse) already covers whether `SuspensionTransformName`/
`SteeringTransformName` are read correctly for all of them; only the M1's actual in-scene geometry was
visually verified here. `roverWheelXL3` has no `SteeringTransformName` at all (confirmed from its own
`.cfg`: `ModuleWheelMotorSteering` carries `steeringTorque` but no `caliperTransformName` — that part
has no steering hinge, `steeringTorque` there is a differential-braking effect) — `ApplyWheelAnimation`
already handles this correctly by skipping the steering block entirely when the name is null/empty.

- [x] **039f — Brake binding and end-to-end driving.** No new `Rover` input context and no new
  throttle/steer bindings — 039c already made `W`/`A`/`S`/`D` (`PitchRate`/`YawRate`) drive a grounded
  wheeled vessel, reusing the flight bindings exactly as stock does. The only new binding this milestone
  adds is `Brake`: one action id in `data/Settings/InputActionCatalog.cs` next to the existing
  `flight.*` ids, one `Flight.Brake` accessor in `InputBindings.cs`, defaulted to an unclaimed key (stock
  uses a dedicated brake key rather than overloading one of the existing flight bindings — pick
  similarly, and check it doesn't collide with `Eva`'s or `Flight`'s existing bindings the way
  `SurfaceModeController.cs:164` already had to for a different key). Wire the brake poll and the
  `PitchRate`/`YawRate`-as-throttle/steer path into `DemoFreePlayHost`'s input-gathering site
  (`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs:683`) alongside the existing flight controls.
  Acceptance: driving a real corpus rover craft (`docs/01-config-container-format.md` names stock
  examples — confirm at least one exists as a loadable `.craft` in the corpus, or use a test craft
  assembled from corpus wheel parts) around the space centre using only `W`/`A`/`S`/`D` and the new
  brake key, through a turn, up the pad's ramp if one exists, and to a controlled stop under braking,
  without the vehicle tunnelling through terrain, spinning out unrecoverably, or exploding on the first
  frame; confirm SAS (`T`) can still be toggled and still helps recover a leaning rover without fighting
  the steering input, per 039c's control-split test; confirm the HUD's view-mode readout shows `rover`
  the whole time (`FlightHud.cs`/`DebugOverlay.cs`'s XML summary at `FlightViewMode.cs:4-8` calls this a
  "trio" — update that comment to the new fourth member as part of this milestone, since 039c is the one
  that made it inaccurate).

## 039a notes

**Block 0 finding: the stock module shape is directly parseable, no `demo.wheel` fallback needed.**
All 5 wheel-bearing parts in the corpus (`roverWheelM1`, `roverWheelS2`, `roverWheelTR-2L`,
`roverWheelXL3`, and Making History's `roverWheelM1-F`) declare the same consistent module set:
`ModuleWheelBase` (radius, wheel transform name), `ModuleWheelSuspension` (spring/damper ratio,
suspension distance, max load), `ModuleWheelBrakes` (max brake torque), `ModuleWheelSteering`
(steering range), and either `ModuleWheelMotor` or a combined `ModuleWheelMotorSteering` (the XL3's
variant). `data/Parts/WheelPartData.cs` parses this directly. **5 of 5** wheel parts parse without
exception, corpus-backed test (`WheelPartDataTests.CorpusWheelParts_AllParsableWithoutException`,
skips cleanly with no reference install configured).

**Correction — the first implementation of the slope query used the wrong Cartesian conversion.**
`SurfaceQuery.SurfaceNormal`'s first draft finite-differenced elevation using lat/lon in the
`BodyFixedFrame.ToElevationSpherical` convention (`atan2(X, Y)`, correct — it matches
`BodyElevationSampler`), but then converted those lat/lon values back to Cartesian using
`BodyFixedFrame.ToCartesian`, which is the inverse of the *other* convention,
`ToSpherical`'s `atan2(Y, X)`. This is exactly the two-longitude-conventions trap
`sim/Frames/BodyFixedFrame.cs`'s own remarks already warn about, and the task doc flagged it by name —
it was made anyway, silently, with a code comment claiming the opposite of what the code did. Fixed by
adding `BodyFixedFrame.FromElevationSpherical` (the actual inverse of `ToElevationSpherical`, matching
the formula already duplicated at `data/Scene/LaunchSiteDecalCatalog.ElevationLatLonToUnit` for a
different layering reason) and using that instead. The original tests only asserted the returned
normal was unit length, which passed regardless of this bug; a new test
(`SurfaceNormal_deviates_from_radial_on_a_real_slope_but_not_on_flat_ground`) asserts direction — a
flat heightfield's normal must be purely radial and a steeply-ramped one must not be — and would have
caught this.

**Finite-difference error.** `dTheta = 1e-8` radians, chosen for numerical stability against
`BodyElevationSampler`'s bicubic (Mitchell-Netravali) filter rather than nearest-neighbour texel
lookup — the filter is smooth enough that a sub-texel offset still resolves the local gradient rather
than reading an identical quantised value. At a 600 km body radius this is an angular offset of
`R * dTheta` ≈ 0.006 m (corrected from the first draft's comment, which claimed ≈0.6 m — off by 100×).
Validated only against synthetic heightfields so far, not real corpus locations (the pad deck reading
~0° slope, specifically) — the task doc's "known-flat and known-sloped location" acceptance criterion
is met by the synthetic flat/ramp test, not yet by a live install query; flagged here rather than
claimed as done.

## 039f notes

**Blocks 1, 2, and 4 are code-complete and verified headlessly; Block 3 (the actual end-to-end drive)
is deliberately left for the user to perform in-Editor, not simulated here.** Per direction given
partway through this plan's implementation ("continue with e and f and i'll test after"), this
milestone's job was to get every prerequisite for that drive into a state where the user can just press
Play — not to claim the drive happened when it didn't.

**`Brake` bound to `B`.** Added `flight.brake` to `InputActionCatalog.cs` (default key `"B"`) and
`InputBindings.Flight.Brake`, checked against every existing `Flight`/`Eva` binding — no collision.
Wired into `DemoFreePlayHost.ApplyFlightInput`'s existing poll site, feeding `FlightControls.Brake`
(already consumed by 039b's `WheelSuspension`) alongside the untouched `PitchRate`/`YawRate`/`RollRate`
polling. `InputActionCatalogTests`'s pinned audited-total test updated 71 → 72 with a comment recording
the deliberate addition, per that test's own guard-against-silent-drift purpose.

**Block 3's craft question is answered: a real stock rover craft exists in the corpus, no assembly
needed.** `docs/01-config-container-format.md` names `Ships/SPH/Prospector Rover.craft` as a stock
example; it's present in the reference install and is small (19 parts: `structuralIBeam3` frame, four
`roverWheel1` (RoveMax M1 — the exact part 039e's axis-convention check verified) wheels,
`seatExternalCmd` × 2, fuel cells, battery, a decoupler). `Ships/SPH/Crater Crawler.craft` (115 parts)
and `Ships/VAB/Rover + Skycrane.craft` also exist but are larger/more complex — Prospector Rover is the
better first drive. `DemoFreePlayHost` already supports loading an arbitrary corpus-relative `.craft`
path via its `craftPath` inspector field / `SpawnVesselFromPath`, so no loader change was needed: set
`craftPath` to `Ships/SPH/Prospector Rover.craft`, spawn grounded, and drive with `W`/`A`/`S`/`D` plus
the new `B` brake key.

**What the user should check, verbatim from the task doc's Block 3, when driving it:** accelerate
forward, turn through a corner, brake to a controlled stop; drive up/down the pad's ramp if one is
nearby; toggle SAS (`T`) while driving and confirm it doesn't fight the steering input; confirm the
HUD's view-mode readout shows `rover` throughout and reverts if airborne; confirm no tunnelling,
unrecoverable spin-out, or launch-on-contact. This is the plan's own overall acceptance test, not just
this milestone's — its outcome should be recorded here once observed.

**Doc-comment tidy (Block 4).** `FlightViewMode.cs`'s class summary no longer calls
`Surface`/`Orbit`/`Docking` a "trio" — it now names `Rover` explicitly as this project's own fourth
addition from 039c.

**`dotnet test` is green** across the solution (the pre-existing, already-documented
`FacilityTextureDecoderTests` failure aside), including the updated `InputActionCatalogTests` count.
Unity Editor compiles clean after `unity/sync-plugins.ps1` and a forced reimport.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Bodies/SurfaceQuery.cs` | Modify | Add surface-normal/slope query alongside `ContactRadius` |
| `data/Parts/WheelPartData.cs` | New | Parse wheel module: spring/damper rate, travel, radius, steering/motor capability |
| `sim/Craft/CraftAssembly.cs` | Modify | Add per-wheel state slot(s) alongside `CraftAssemblyPart` |
| `sim/Physics/WheelSuspension.cs` (name indicative) | New | Spring-damper force + slip friction model, one wheel at a time |
| `sim/Physics/FlightControls.cs` | Modify | Add `Brake` field; `ControlTorque` gains a grounded-and-wheeled parameter that excludes `PitchRate`/`YawRate` from attitude torque while set |
| `sim/Presentation/FlightViewMode.cs` | Modify | Add `Rover = 4` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Driving branch for grounded wheeled vessels, alongside existing `PinToRadius` path; reinterprets `PitchRate`/`YawRate` as throttle/steer when active; `EffectiveViewMode`'s `Auto` resolution picks `Rover`; `CycleViewMode`'s modulus becomes `% 5` |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Add a `Rover` case alongside the existing `Docking` cases |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Add a `Rover` case alongside the existing `Docking` cases |
| `sim/Presentation/RenderFrameSnapshot.cs` | Modify | Per-wheel steering/spin/compression scalars on the vessel snapshot |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs` | Reference only | Precedent for the flight-scene collider; not modified by this plan |
| `unity/Assets/Periapsis/Scripts/FlightGroundCollider.cs` (name indicative) | New | Fixed-local-origin, Factor-1 ground mesh + `MeshCollider` for wheel raycasts |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | `ApplyWheelAnimation`, following `ApplyGimbalAnimation`'s rest-pose composition pattern |
| `data/Settings/InputActionCatalog.cs` | Modify | One new `Brake` action id; throttle/steer reuse the existing `flight.pitch_*`/`flight.yaw_*` ids |
| `unity/Assets/Periapsis/Scripts/InputBindings.cs` | Modify | Add `Flight.Brake`; no new nested class |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Poll brake; reinterpret existing pitch/yaw input as throttle/steer when the active vessel is grounded and wheeled |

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
  visibly recentre as a bump; the vehicle does not tunnel through terrain at speed; a rover tipped onto
  two wheels recovers under SAS without the recovery fighting a simultaneous steering press (the
  control-split behaviour, seen rather than just asserted).
- **Control scheme:** with a wheeled vessel grounded, `W`/`A`/`S`/`D` drive wheel throttle/steer and
  produce no attitude torque, and the HUD's view-mode readout shows `rover`; the same vessel airborne
  (jumped off a ramp, or not yet landed) reverts to ordinary pitch/yaw attitude control on those same
  keys and the readout reverts to `surface`/`orbit`, with no separate mode switch required from the
  player. Manually cycling to `Rover` while flying (or to `Docking`/`Surface`/`Orbit` while driving)
  changes only the camera/HUD framing, never the control gate.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Scalar moment of inertia makes cornering/tipping dynamics approximate | Medium | Accept as a known limitation for this plan; document it in 039c; a tensor upgrade is future work touching every flight mode, not scoped here |
| Raycast-against-Unity-mesh for contact normals reintroduces a Unity dependency into what is otherwise a headless-testable feature | Medium | Confined to reading contact points/normals only; forces and integration stay in `sim/`; 039d's acceptance criterion cross-checks the raycast against the sim-side slope query so the two never silently diverge |
| Four to six independent wheel contacts per vessel is a real cost increase over one contact test | Low–Medium | Each wheel is independent and embarrassingly parallel within a substep; measure before optimising rather than guessing |
| `WorldScale.Factor` rescaling under camera zoom is fundamentally incompatible with a physics collider | High if unaddressed | 039d pins the ground collider at Factor 1 regardless of zoom — the vehicle's own visual scale already follows Factor via the existing render pipeline, only the collider is exempted |
| Reversing part of plan 012's "no Unity collider on the planet for flight" decision | Low | Scoped narrowly: the new collider exists only for wheel contact raycasts on grounded wheeled vessels, not as a general flight-physics floor; the single-point landed/crashed test for everything else is untouched |
| Stock wheel module `.cfg` shape unconfirmed against the corpus at plan-writing time | Medium | 039a's first step is checking the corpus before committing to a parser shape; falls back to a first-party `demo.wheel` module (as `DemoEngineModule` already does for engines) if the stock shape is awkward |
| Reusing `PitchRate`/`YawRate` for driving instead of adding dedicated fields means a bug in the grounded/wheeled classification changes what the same keypress does (steer vs. turn) | Medium | The classification is computed once in 039c and shared by the suspension model, `ControlTorque`, and `EffectiveViewMode`'s `Auto` resolution, rather than several places independently guessing; 039c's control-split test pins the boundary behaviour |
| A rover mid-air (jump, fall) must not have its `W`/`A`/`S`/`D` silently swallowed by leftover wheel-mode state | Low | The classification is re-evaluated every step from the current grounded/wheeled state, not latched, so losing ground contact reverts to attitude control on the same frame |
| Conflating the cosmetic `FlightViewMode.Rover` readout with the actual control gate would let a manually-locked view mode enable or disable attitude control by accident | Medium | The gate reads the grounded-and-wheeled boolean directly; `EffectiveViewMode` reads the same boolean but only when resolving `Auto` — a manually locked mode never feeds back into the gate. 039c's acceptance criteria include a test for exactly this |

## Future Enhancements (optional)

1. Inertia tensor (replacing the scalar `MomentOfInertia`) once a second feature besides rovers needs it.
2. Full per-part state / reduced-coordinate multibody (ADR-008), which would let suspension state live
   on a general joint graph instead of a rover-specific array.
3. Damage/breakage on hard landings or collisions for wheels specifically.
4. Terrain deformation (tracks in regolith) — purely cosmetic, no physics dependency.

---

## Outcome — closed, squash-merged to `main` as `badfd3b`

All six milestones 039a–039f landed. **Driving works end to end and was confirmed in the Editor**;
the feel needs tuning, which is deliberately deferred rather than treated as remaining scope.

**Confirmed working:** a wheeled craft launches from the SPH onto the runway lying level, drives under
throttle/steer, brakes, and holds on a slope. `W`/`A`/`S`/`D` drive wheel throttle/steer while
grounded and revert to attitude control airborne, with no separate mode switch.

**Not independently verified** — the Verification section's *numeric* criteria were never measured
against an external oracle, so they remain open rather than passed: steady-state speed against the
rolling-resistance model's prediction, and slope-hold against the corpus's declared friction
coefficient. Tuning work should close these; do not assume they hold.

**Two things landed on this branch that were not in the 039a–f breakdown:**

- **Space-centre site flatten.** The runway previously sat in the terrain. `BodyElevationSampler`
  gained a site-flatten pass, covered by `SiteFlattenTests` and `SpaceCentreSiteFlattenTests`. Craft
  now also land on the correct surface at revert, with a surface camera for rovers
  (`SurfacePhysicsStateFrameTests` pins the body-fixed frame convention).
- **Rover attitude stabilisation.** Body-frame-fixed wheel contacts rotate *with* the craft, so
  gravity pumps energy into any tilt — an amplifying torque, documented with a failing-model proof in
  `RoverInvertedPendulumProof`. The original velocity damping fought that restoring torque and
  oscillated every frame; it is replaced by a gravity-aware proportional controller measuring
  roll/pitch deviation. Tyre contact patch lateral offset remains unimplemented, so cornering and
  slip-angle forces are still limited by the scalar moment of inertia (risk row 1 above).

**Surface render precision — partly fixed here, rest deferred to plan `041`.** Diagnosing the rover
jitter turned up a rendering defect unrelated to wheel physics: at `Factor == 1` the home body's mesh
centre sits ~600,118 display units from the scene origin, where float32 ULP is 0.0625 m, and measured
jitter was exactly 1–2 of those quanta. Landed craft and the whole space-centre site are now
positioned in double precision relative to the camera origin instead of through the body mesh
transform — vessel jitter measured **0.0699 → 2.8e-08**, confirmed visually. The body mesh itself
still shimmers against the runway; that is not fixable by better arithmetic and is planned as
`041-body-fixed-display-frame.md`, with the full diagnosis and call-site inventory in
`docs/plans/known-bugs.md`.

