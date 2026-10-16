# 068-rover-ground-interaction.md — Real ground contact for wheels and landing legs

## Goal

A rover drives the way a vehicle does. It sits on its own wheels at a height its suspension decides. It
bounces a little when dropped and then settles. It leans and can tip over on a steep enough slope, and
stays upright on a gentle one with no hidden help. It rolls downhill with the brakes off and holds with
them on. A lander set down on its legs rests on the legs, absorbs a firm touchdown in their travel, and
can still use W/S/A/D to rotate the craft, not to "drive" it. Both behaviours work on terrain and on the
launch pad deck. They are measured in the Editor, not judged by eye.

## Problem

**Observed symptom.** The user's verdict: the rover is "partly implemented but basically not working". A
lander with legs that touches down switches to rover controls.

**Root cause.** Plan 039 shipped a kinematic stand-in labelled as an interim step. That stand-in is still
the whole ground model. All code is in `sim/Presentation/DemoFreePlaySession.cs` unless another file is
named.

1. **No vertical dynamics.** `ApplyWheelDriving` puts the centre of mass back at
   `contactRadius + AftClearance` on every step, and only the tangential velocity is integrated.
   `WheelState.CompressionMetres` relaxes toward an even-share static value with a 0.25 s time constant.
   That value is only used for animation. It never produces a force on the vessel. The spring and damper in
   `sim/Physics/WheelSuspension.ComputeWheelForce` are evaluated, but their normal component is thrown
   away (only the tangential acceleration is used). So the craft cannot bounce, sag, settle, unload a
   wheel, or lift a wheel.
2. **One contact normal for every wheel.** The normal comes from `SurfaceQuery.SurfaceNormal` at the CoM's
   latitude and longitude. No wheel samples the ground under itself. On uneven ground, every wheel is
   treated as if it stood on the plane under the centre.
3. **Contacts are fixed in the body frame.** Each `WheelContactPoint` is the wheel's lever arm with zero
   penetration. It turns with the craft and is never tested against the ground. A rolled craft keeps all its
   wheels "in contact", so wheel forces make the craft an inverted pendulum. `RoverInvertedPendulumProof` in
   `tests/Periapsis.Sim.Tests/` documents this. It is covered up by a roll/pitch P-controller (`KpRoll = 50`,
   `KpPitch = 80`, clamped to ±60) added straight into the net torque. That controller is an invisible SAS.
   It makes tip-over impossible and means "stays upright" proves nothing.
4. **Legs are classified as wheels.** In the reference corpus, `ModuleWheelBase` appears on 13 parts in
   `GameData/Squad/Parts`. Their `wheelType` values are `MOTORIZED` ×4 (`roverWheel1`, `roverWheel2`,
   `wheelMed`, `roverWheel3`), `FREE` ×6 (the six landing-gear parts) and `LEG` ×3 (`landingLeg1`,
   `landingLeg1-2`, `miniLandingLeg`). `data/Parts/WheelPartData.TryParseWheel` never reads
   `wheelType`. `UpdateGroundedAndWheeledClassification` sets `_isGroundedAndWheeled` whenever the vessel
   is landed and has any `ModuleWheelBase` part. A landed lander with legs (the stock "Two-Stage Lander" has
   four `landingLeg1-2`) therefore goes into `ApplyWheelDriving`. PitchRate and YawRate become throttle and
   steer, the camera switches to Rover mode, and the legs get "rolling" friction instead of a planted foot.
5. **The ground oracle is never used.** `unity/.../FlightGroundCollider.cs` (039d) builds a true-scale
   collider patch and exposes `TryGetContact`. Nothing calls it. The site prefabs have no colliders
   (known-bugs: "Space-centre buildings and ground have no collision"), so it would not reach facility
   surfaces anyway.
6. **Interaction with 065.** `GroundClearance` holds the lowest collision-sphere extent measured at
   touchdown. `ApplyWheelDriving` ignores that value and adds `AftClearance` (the assembly's aft extent at
   spawn) instead. These are two definitions of ride height that disagree. Neither one is the suspension.

**Why it matters.** Rovers are a core surface activity, and landers are the main way to reach a surface.
Today the first is fake and the second is misclassified. The stabiliser also hides any bug in the force
model.

| | Today | After 068 |
|---|---|---|
| Ride height | Pinned at a fixed radius | Comes from spring and damper equilibrium, per wheel |
| Ground under each wheel | Normal at the CoM | Probe per contact (terrain height + normal, pad deck plane) |
| Tip-over | Impossible (P-controller) | Happens near the geometric static tip angle |
| Lander with legs | Rover mode, W/S drive | Rests on legs, W/S/A/D stay attitude controls |
| Wheel compression | Cosmetic relaxation | The real suspension state the forces come from |

## Solution

### A. Wheel kind is data (`data/`)

`WheelSpec` gains a kind: Motorized, Free or Leg, read from `wheelType`. A missing or unknown value is
treated as Free and counted, and the [H] label is applied to that fallback. The spec also gains a has-brakes
flag (a `ModuleWheelBrakes` sibling is present) and a deployable flag (a `ModuleWheelDeployment` sibling is
present). The sibling scan in `TryParseWheel` already exists and is reused. These keys are matched config
strings, so they are quoted as literals.

### B. A ground probe the sim owns

There is a new small abstraction in `sim/Physics`. It answers one question: for a body-fixed ray (origin and
direction, maximum length), where is the first surface along it, and what is the normal there? It has three
implementations:

- **Terrain:** a heightfield march over `BodyElevationSampler` through `SurfaceQuery`. The query is coarse
  in the step and then refined by bisection to millimetres. It returns the hit point and the sampled normal
  at the hit footprint. It does not return the CoM normal.
- **Pad deck:** a plane at the pad's deck radius, limited to the existing pad footprint test. It is
  combined with terrain by nearest hit. This reuses what `TryContactRadius` already knows. The runway uses
  terrain because plan 066 puts the site on land.
- **Test plane:** an arbitrary tilted plane, used only by unit tests. It is what makes tip-over measurable
  against a closed-form answer.

The probe is in the sim, not in Unity, for three reasons. It must run headless and in unit tests. It must
give the same answer under time warp and at any camera zoom. It must be deterministic. `FlightGroundCollider`
is left unused. The plan does not delete it, and records it as a candidate for removal (Future 1).
Building roofs and other facility geometry still have no collision data. On those surfaces the existing
sphere contacts from `VesselCollisionProbe` (plan 062) are still how the craft is supported, and
wheel-on-roof is out of scope.

### C. Ground-contact dynamics (pure sim)

There is a new pure type in `sim/Physics`. It advances a rigid body in contact with the ground through one
outer step. Inputs: position, velocity, attitude and angular velocity relative to the ground, mass, moment
of inertia, gravity, a list of contact elements, a probe, and drive commands. Outputs: the new state, a state
for each element, and a summary (number of loaded contacts, whether any contact bottomed out, and the peak
closing speed at bottom-out).

- **Contact element.** Each wheel or leg is one element. It has an anchor (the part's attach point relative
  to the CoM, in the vessel frame), a suspension axis (vessel "down" in the part's local frame, [H]: stock
  parts mount their suspension along the part's own down axis), travel (`suspensionDistance`), wheel radius,
  spring and damper constants, kind, brake torque and steering range.
- **Per-substep contact.** Every substep, each element casts along its axis from the anchor. Length is
  travel plus radius. A hit gives compression (penetration into the travel), compression rate (from the
  contact point's velocity along the hit normal), and the hit normal. With no hit, compression is zero and
  the element applies no force. That is wheel lift.
- **Suspension force.** Spring plus damper, applied along the hit normal at the contact point and limited to
  push only. This is the existing `WheelSuspension` law, applied at the real contact. Past full travel, a
  stiff bottom-out stop takes over: a penalty spring tens of times stiffer, plus critical damping. The
  closing speed at that moment is reported so plan 062's cascade can decide whether the part breaks.
- **Tangential force.** Computed per contact, limited by μ × that contact's own normal load:
  - Motorized: drive torque from throttle, limited by `WheelSpeedMax`.
  - Steerable: lateral slip uses the steered heading.
  - Brakes: when has-brakes is set.
  - Free: rolling resistance only, plus brakes when has-brakes is set.
  - Leg: a planted foot. High static friction, no rolling, no drive, no steer.
  The load-dependence is new. It is the mechanism that gives a real tyre its restoring behaviour, so the
  stabiliser is not needed.
- **Integration.** Gravity (full vector) and the summed contact forces and torques are integrated with
  semi-implicit Euler at a fixed internal substep inside each session step. The substep is chosen so that
  it stays well below the stiffest contact's period. The starting point is 2 ms, at most 25 substeps per
  0.05 s `PhysicsMaxStep`. The substep is a public constant. Rotation uses `AttitudeState.Integrate` and
  the existing scalar `MomentOfInertia` ([P] adequate for static tip-over, which depends on geometry and not
  inertia; see Risk 3).
- **The P-controller is deleted.** No stabilising torque is added anywhere.

### D. The spring constant has to scale with the craft

`WheelSuspension` uses `springRatio × 1000` N/m. For a 6 t lander on four `landingLeg1-2` legs
(`springRatio = 30`, `suspensionDistance = 0.75`) at 1 g, the static compression is about
6000 × 9.81 / (4 × 30 000) ≈ 0.49 m. A heavier craft bottoms out completely. The meaning of `springRatio`
and `damperRatio` is not established by any spec ([H]). The plan takes this position:
- [H] stiffness is expressed against `maximumLoad`: k = springRatio × (maximumLoad in N) / travel / a
  normalising constant. The constant is chosen so that a wheel at its rated load sits at roughly half
  travel.
- Damping is `damperRatio` × the critical damping of that wheel's share of mass ([H]).
The constants are public and named. A `docs/observations/QUEUE.md` entry records the open question. Block 3
measures settle heights for every stock wheel and leg under its rated load. The choice is accepted only if
none of the 13 bottoms out at rated load and none floats above 10 % of travel.

### E. Session wiring

- **Classification splits in two.** One flag means *ground-contact vessel*: it has at least one wheel or
  leg element. The other means *drivable*: it is a ground-contact vessel with at least one Motorized or
  steerable element loaded. Only *drivable* reinterprets PitchRate and YawRate as throttle and steer, and
  only *drivable* drives the camera's `Rover` view mode (`SolarSystemCamera`, `FlightGroundCollider` gate).
  A lander on legs keeps attitude controls.
- **Who handles the landed state.** In `ApplySurfaceHold`, a landed ground-contact vessel goes to the new contact dynamics,
  both on terrain and on the pad deck. The pad stops being a pin for these
  vessels; the probe sees the deck plane. Every other vessel keeps `PinToRadius` and `PinToPad` unchanged.
  Debris (067) and non-primary vessels are not touched.
- **Touchdown.** For a ground-contact vessel, touchdown is the first loaded contact. The probe already
  reaches below the rigid spheres, so legs touch first. From then on the vessel stays in free flight
  plus contact forces: the session hands the same step to the solver while it is in the air within
  probe range. It is classified landed when it has at least one loaded contact and its ground-relative speed
  is below the land threshold for a short dwell. The plan 062 impact cascade runs when a rigid collision
  sphere touches or when an element bottoms out above its tolerance. Parts with suspension absorb a hard
  landing in their travel, which was the point of giving legs suspension.
- **Lift-off.** With throttle, or after a bounce, all contacts unloaded for longer than the dwell clears
  `IsLanded`. The vessel then returns to the ordinary airborne path, so a craft can hop.
- **Plan 065 clearance.** For ground-contact vessels the held `GroundClearance` is not used for ride
  height; the suspension decides. It is still used for vessels without elements, and for the
  rigid-sphere check described above. `AftClearance` drops out of the wheeled path.
- **Time warp and rails.** When the session holds the surface on rails (`HoldOnSurface`), the vessel is
  pinned at the last settled CoM radius and attitude the solver produced. It is not pinned at
  `GroundClearance`. Leaving warp resumes from that state without a drop.
- **Wheel states** stay in `_wheelStates` and keep flowing through `SimPresentationAdapter` to
  `PartVesselRenderer`. The compression is now real, so wheel pistons and leg pistons animate from
  physics. Legs have `suspensionTransformName = Piston`, so check that the existing transform path picks
  them up.

### F. Deployment is out of scope

Legs and gear carry `ModuleWheelDeployment`. Periapsis has no deploy state, so every element is treated as
deployed. A known-bugs entry records this, with the part count. Future 2 covers it.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/WheelPartData.cs` | Modify | Wheel kind (Motorized/Free/Leg), has-brakes, deployable |
| `sim/Physics/GroundProbe.cs` | New | Probe abstraction plus terrain, pad deck and test-plane implementations |
| `sim/Physics/GroundContactDynamics.cs` | New | Substepped rigid body plus per-contact suspension, friction and drive |
| `sim/Physics/WheelSuspension.cs` | Modify | Stiffness and damping from the §D rule; per-contact load-limited friction; leg foot model; old single-normal assumptions removed from remarks |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Classification split; contact path replaces `ApplyWheelDriving`; touchdown, lift-off, warp hold; stabiliser removed; contact readout |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify (if needed) | Legs' wheel states reach the renderer |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs`, `FlightGroundCollider.cs`, `DemoFreePlayHost.cs` | Modify | Gate Rover mode and drive input on *drivable* |
| `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` | Modify | Per-contact compression, load and slip lines |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Harness additions (Verification) |
| `tests/Periapsis.Data.Tests/WheelPartDataTests.cs` | Modify | Kind/brakes over the corpus: 4/6/3 of 13 |
| `tests/Periapsis.Sim.Tests/GroundProbeTests.cs`, `GroundContactDynamicsTests.cs` | New | See Verification → Unit |
| `tests/Periapsis.Sim.Tests/RoverInvertedPendulumProof.cs`, `RoverDrivingTests.cs` | Modify | Inverted: stable *without* a controller; driving through the new path |
| `docs/plans/known-bugs.md`, `docs/observations/QUEUE.md` | Modify | Deployment entry; `springRatio`/`damperRatio` meaning |

## Implementation Order

1. Data: wheel kind and flags, with corpus tests.
2. Ground probe and its tests (terrain hit and normal against the sampler, deck-plane priority, test plane).
3. Contact dynamics as a pure type, with the full unit suite against the test plane. Pick the §D constants
   here from the settle-height sweep.
4. Session wiring: classification split, then ground-contact landed path, then touchdown and lift-off, then
   warp hold, then removal of `ApplyWheelDriving` and the stabiliser. Sim suite green. Run plugin sync.
5. Unity: control and camera gate, overlay readout, harness additions. Editor compiles clean.
6. Editor acceptance with the harness. Record numbers in an Outcome section.
7. Docs: known-bugs, observations queue, plan outcome.

## Verification

### Unit (sim, against the test plane unless noted)

- **Corpus kinds:** of the 13 `ModuleWheelBase` parts, 4 Motorized, 6 Free, 3 Leg, 0 fallback. Report as
  "N of 13".
- **Probe:** a terrain hit matches the sampler's height to within 1 cm. The normal matches
  `SurfaceQuery.SurfaceNormal` at the *hit* footprint. The deck wins over the terrain under it inside the
  footprint and loses outside it. A miss beyond the maximum length reports no hit.
- **Settle:** a four-wheel test rover dropped from 0.3 m on level ground settles within 3 s. Each wheel's
  compression is within 2 % of the static prediction (mg/4 per wheel when the CoM is centred; the
  lever-arm share when it is offset). The peak-to-peak oscillation after 3 s is below 1 mm.
- **Wheel lift:** raise one corner's ground by more than the travel. That wheel reports no contact and zero
  force; the others carry the load.
- **Tip-over:** on planes tilted sideways at increasing angle, with brakes on, the measured tip angle is
  within 10 % of atan(half track / CoM height above the contact plane). Below it the rover stays upright
  with no stabilising torque anywhere in the code (a test that reflects over the source is not needed; the
  removal is a review item).
- **Pendulum proof inverted:** the 039c scenario stays upright on level ground for 60 s with no controller.
- **Slope hold and roll:** on a 10° plane, brakes on: drift below 5 cm in 30 s. Brakes off, Free wheels:
  it accelerates downhill at close to g·sin θ minus rolling resistance.
- **Drive:** Motorized wheels at full throttle reach a speed within 10 % of the `WheelSpeedMax`-derived
  limit on level ground. Free wheels do not accelerate on throttle. Legs never produce drive.
- **Legs:** a test lander on four Leg elements settles on its feet. Ground-relative drift is 0 on a 10°
  plane. A 3 m/s vertical touchdown is absorbed without bottoming out. A 10 m/s touchdown bottoms out and
  reports the closing speed.
- **Substep invariance:** the settled height is the same to within 1 mm for session steps of 0.02 and
  0.05 s.

### Session (sim)

- A lander with legs that lands is a ground-contact vessel but not drivable. PitchRate produces attitude
  torque, not drive.
- A rover that lands is drivable.
- Lift-off under throttle clears `IsLanded`.
- Warp hold and resume: the CoM radius moves less than 1 cm.
- A vessel with no elements still lands exactly as before 065/067 (regression).

### Editor acceptance (PeriapsisHarness over the Unity MCP)

Harness additions:
- `LaunchStock(name, site)` loads a craft from the reference install's `Ships/` (path taken from the game's
  configured install, never hardcoded).
- `DescribeContacts()` lists, per element: part, kind, in contact, compression/travel, load in N, slip, and
  the hit normal.
- `Drive(throttle, steer, brake, seconds)` holds the commands for a duration while stepping, and reports
  distance, peak speed, maximum roll and pitch, and final heading change.
- `FindSlope(minDeg, maxDeg, searchKm)` scans the elevation sampler around the space centre and returns a
  spot. `PlaceOnSurface(lat, lon, headingDeg, heightMetres)` places the active vessel at a spot, upright
  relative to local up.
- `MeasureTipOver(stepDeg, maxDeg)` places on progressively steeper found slopes, cross-slope, brakes on,
  and reports the first angle at which roll exceeds 60°. Reuse `DropTest` for drops.

| Scenario | Pass |
|---|---|
| Prospector Rover (four `roverWheel1`) on the runway, settle | Each wheel's compression within 5 % of the static prediction. Body clear of the ground. Still after 3 s |
| Same, `Drive(1, 0, 0, 20)` | Moves forward, peak roll < 5°, no part destroyed |
| Same, `Drive(1, 1, 0, 20)` | Heading changes; no rollover at that speed, or a rollover consistent with the measured speed (report it) |
| Same, parked on a 10–15° slope, brakes on | Drift < 0.1 m in 30 s |
| Same, `MeasureTipOver` | Tip angle within 15 % of the geometric prediction from the harness's CoM and track |
| Two-Stage Lander (four `landingLeg1-2`) drop at 3 m/s | No part destroyed; settles on the legs within 5 s; W/S rotate the craft; camera not in Rover mode |
| Lander on the pad deck | Rests on its legs on the deck, not on the dirt below |
| Rover, warp ×100 for 60 s, then back | Position change < 0.1 m; no drop |
| Performance | Contact solver < 0.5 ms per frame for 4 elements (MCP profiler) |

## Risk / Trade-offs

Ranked by severity.

| # | Concern | Impact | Mitigation |
|---|---------|--------|-----------|
| 1 | The meaning of `springRatio`/`damperRatio` is unknown. A wrong guess bottoms out heavy craft or makes light ones pogo | High | The §D rule plus a settle sweep over all 13 parts at rated load before session wiring; constants public; observation entry |
| 2 | Stiff contacts with an explicit integrator diverge (bottom-out penalty especially) | High | Fixed 2 ms substep, semi-implicit Euler, critical damping on the stop, substep-invariance test; lower stiffness of the stop before raising substep count |
| 3 | A scalar moment of inertia is wrong for long, flat rovers. It changes how they respond in time, not when they tip | Medium | Static tip-over is geometry-only, so acceptance holds; a principal-axis inertia is Future 3 |
| 4 | A heightfield probe misses features finer than the sampler (rocks, the runway lip). The ground model is only as good as the elevation data | Medium | Accepted; the same data drives the rendered terrain, so what is seen is what is touched |
| 5 | Touchdown and lift-off oscillate between landed and airborne on a bouncing craft (crash cascade re-runs, camera flips) | Medium | Dwell time on both transitions; cascade only on rigid-sphere or bottom-out events |
| 6 | Floating-origin/body-rotation drift: contacts computed in the body-fixed frame while state is inertial | Medium | Do all contact maths body-fixed, converting once per outer step, as `ApplyWheelDriving` already does for the normal |
| 7 | Facility roofs and buildings have no wheel contact | Low | Out of scope; rigid sphere contacts (062) still hold the craft |
| 8 | Assuming the suspension axis is the part's local down is wrong for some mounts (radial legs angled out) | Low | [H] label; `DescribeContacts` prints the axis; fall back to the vessel's down if the axis is more than 60° from it, and record the count |
| 9 | Treating every leg as deployed | Low | Known-bugs entry; Future 2 |

## Future Enhancements (optional)

1. Remove `FlightGroundCollider` if nothing adopts it, or turn it into a debug visualiser of probe hits.
2. Deploy and retract for legs and gear (`ModuleWheelDeployment`), with retracted elements not contacting.
3. A principal-axis inertia tensor for attitude dynamics everywhere, not just on the ground.
4. Wheel contact on facility geometry once site colliders are decoded.
5. Wheel damage from load above `maximumLoad`, and from impacts, joined to the 062 cascade.
6. Friction that depends on the surface (pad, runway, regolith).

## Outcome (2026-10-03)

Suites: data **657/657**, sim **1367/1367**. Editor compiles clean. Plugins synced.

### §D settle sweep (C = 18), compression/travel at rated load, 13 of 13 corpus parts

| part | kind | springRatio | travel m | maxLoad t | fraction |
|---|---|---|---|---|---|
| GearFixed | Free | 112 | 0.2 | 8 | 0.161 |
| GearFree | Free | 144 | 0.1 | 8 | 0.125 |
| GearLarge | Free | 45 | 0.5 | 90 | 0.400 |
| GearMedium | Free | 45 | 0.5 | 60 | 0.400 |
| GearSmall | Free | 70 | 0.2 | 30 | 0.257 |
| SmallGearBay | Free | 60 | 0.12 | 10 | 0.300 |
| landingLeg1 | Leg | 30 | 0.75 | 20 | 0.600 |
| landingLeg1-2 | Leg | 33 | 0.95 | 40 | 0.545 |
| miniLandingLeg | Leg | 40 | 0.8 | 3 | 0.450 |
| roverWheel1 | Motorized | 28 | 0.2 | 10 | 0.643 |
| roverWheel2 | Motorized | 24 | 0.195 | 8 | 0.750 |
| roverWheel3 | Motorized | 44 | 0.25 | 60 | 0.409 |
| wheelMed | Motorized | 40 | 0.125 | 30 | 0.450 |

At rated load the fraction is `C / springRatio`; springRatio spans 24–144, so the 10 %–100 % window admits
only 14.4 < C < 24. Corpus kinds: Motorized 4, Free 6, Leg 3, fallback 0 of 13.

### Unit (against analytic planes)

Settle 0.0491 m vs 0.0491 predicted, p2p 0.000 mm after 3 s; offset CoM front/rear 2954/1951 N vs
2943/1962; tip 47° vs atan(0.8/0.701) = 48.8°; 10° braked drift 0.00 mm/30 s; 0.5° coasting drift < 5 mm;
Free roll 1.510 vs 1.510 m/s²; drive 5.000 of 5.0 m/s; lander on 10° 0.000 mm; 10 m/s touchdown bottoms out
at 4.68 m/s closing; four-wheel steer with rear reversed turns, same-way crabs; 039c layout upright 60 s
with no controller. Probe: 7 of 7 real-terrain footprints, worst radius error 0.00 mm.

### Editor acceptance (PeriapsisHarness over the Unity MCP)

| Scenario | Measured | Pass |
|---|---|---|
| Prospector Rover settle (runway) | loads front 2170/2158 N, rear 3884/3872 N vs lever-arm statics 2165/3877 N (total 12 084 N, weight 12 147 N); compression 2.8/5.1 mm; still (0.000 m/s) from 0.5 s | yes |
| `Drive(1,0,0,20)` | 335.7 m, peak 24.4 m/s, max pitch 0.26°, roll 0.00°, parts 19→19 | yes |
| `Drive(1,1,0,20)` | heading change −413° over 20 s, steady 14.7 m/s, max roll 0.33°, no rollover (inner front wheel lifts) | yes |
| Parked 10.05° slope, brakes on | drift 0.000 m in 30 s; brakes off rolls at 1.52 m/s² (predicted 1.51) | yes |
| `MeasureTipOver` | CoM 0.808 m, half track 0.555 m → 34.5° predicted; upright at 29.99°, tipped at 32.70° (ratio 0.948) | yes |
| Two-Stage Lander, 3 m/s drop | four legs loaded within 0.5 s, 37 mm each, total 111.3 kN = weight; nothing broke; not drivable, view Surface; W pitches it 0.08° on its legs (load shifts 25.6→24.8 / 30.0→30.9 kN), ground speed 0 | yes |
| Lander on the pad deck | rests on its legs 2.316 m above the deck, 7.166 m above the dirt under it; 111.3 kN on four legs | yes |
| Rover warp ×100 for 60 s, then back | moved 0.0000 m during warp and after resume | yes |
| Performance | contact solver 0.166 ms mean / 0.175 p95 parked, 0.152 / 0.169 driving, 0.156 / 0.170 lander (4 elements; Stopwatch around `GroundContactDynamics.Step`, Editor) | yes |

### Corrections made during acceptance (each overturns a plan statement; recorded where it was made)

1. **Risk 8 fallback** compared each part axis with the vessel's down *at build time*. The runway spawn lays
   SPH craft down plane-fashion (intended — first filed as a bug, retracted after the owner confirmed it),
   so all four correct `roverWheel1` axes were "corrected" to point
   sideways and the rover rolled over. The fallback now compares against the consensus of the element axes.
2. **Suspension anchor.** The part origin is not the wheel or foot: the large leg's foot ended 0.8 m above
   the lander's engine bells. The foot at full extension is now the far point of the part's drag-cube box
   along the axis ([H]).
3. **`wheelSpeedMax` is m/s**, not rad/s: every stock `torqueCurve` reaches zero near it (34/42, 12/11, 58/59).
4. **Drive force.** 0.7 × μ × load flipped the rover backwards at a standing start (5.5 m/s² against a
   0.42 g wheelie threshold). Drive now uses `torqueCurve` (kN·m, [H]) capped by the part's `frictionAdherent`
   (low-slip μ, [H]): ≈ 0.3 g.
5. **`autoSteeringAdjust`**: all four Prospector wheels steer; steering them the same way crabbed sideways
   (heading change 0.0°). Wheels behind the CoM now steer opposite ([H]). `steeringCurve` gives gear their
   steering angle.
   *Superseded by plan 227 (owner design choice 2026-10-14, [H]):* `autoSteeringAdjust` still decides the rear under **Auto**:
   a wheel ahead of the wheelbase midpoint (the midpoint of the feet of every non-leg wheel along the nose; stable as fuel
   burns) steers with the command, one behind it opposite when the part has `autoSteeringAdjust`, else not at all (plane
   main gear); a wheel can instead be set to **Normal** (+1), **Inverted** (-1) or **Off** (0) from its window, saved with
   the craft (`steeringMode` on `ModuleWheelSteering`, a key this project chose) and with flight saves (`PERIAPSIS_WHEEL_STEER`).
6. **Rolling resistance** faded out below 0.05 m/s, so a coasting rover crept down a 0.17° runway at 7 mm/s.
   It is now static friction capped at Crr × load.
7. **Probe quantisation**: bisection to 1 mm made a 0.58 mm compression step, a 440 N load jitter; the probe
   now finishes with a linear interpolation.
8. **Facility collision** swept the legs' bounding spheres (r = 1.63 m) against terrain colliders and pushed
   a landed lander up every frame; wheels and legs are now left out of that sweep
   (`GetFacilityCollisionSpheres`), and a recorded facility surface is a roof only when it is above the
   ground the probe sees (the runway's own collider sat 2.6 m below the terrain).
9. **Damping** uses the element's share of the *vessel's* mass, not its rated load (rated load made the
   explicit damper unstable on a light craft), and the bottom-out stop cannot push out faster than 1 m/s
   (a buried spawn launched the rover at ~20 m/s).
10. **Performance**: probing every substep cost 1.29 ms/step; one probe per element per outer step, cached
    as the local tangent plane for the substeps ([P]), brought it to 0.15–0.17 ms with identical results.

Not done here, filed in `known-bugs.md`: legs and gear are always deployed (7 of 13 parts carry `ModuleWheelDeployment`). Harness headings are in the sim's frame,
which is mirrored relative to the display: steer +1 (D, "yaw right") measured +12.3° clockwise on screen.
**Corrected by plan 278:** the harness's heading uses `east = up x north`, the mirrored sense, and the display is a relabelling of axes, not a mirror: steer +1 then turned the craft to the left
(`docs/23` §1.4). The sim turns right on D now, and the harness reads that as heading falling.
W/S deliver the keyboard attitude rate (45°/s = 0.785) as throttle, as the 039 path did.

**Manual testing (owner, 2026-10-03):** driving confirmed much improved. Radially mirrored wheels spun
backwards on screen (cosmetic; the renderer spins about each wheel's local X, which a mirrored part has
reversed); fixed by signing the spin per wheel (`SpinSign`).


**Runway section joints (manual testing, 2026-10-03):** the rover strikes the step between runway pieces
(`col_End09_Mesh` → `col_Section4_Mesh`, 0.43 m higher) at driving speed, because wheels see only terrain and
runway pieces are not tagged as ground. Not fixed here; planned as `069-wheels-on-site-surfaces.md`.

> **Correction (plan 228):** the note that the Prospector rear pair "flips" is refuted: its rear pair is saved `steeringEnabled = False`. That reading rested on a project-chosen steering mode, with no evidence the reference saves one.
