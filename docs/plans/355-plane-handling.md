# 355-plane-handling.md — The stock plane holds level with the stick centred, answers a sharp pull without bouncing and turns into the airflow

**Status:** DONE (2026-10-19). Shared `sim/` and the Godot head (Unity frozen, not touched). **Fixes:** known-bugs "`Aeris 4A` pitch trim: stable now, trim stiffness unverified" (rewritten to what stays open).
**Branch:** `355-plane-handling`

## Goal

The owner flies the stock `Aeris 4A` in the original and in this project, the stick centred (assist on, its default). In the original it holds level at cruise and
needs tiny occasional corrections; a sharp full elevator input is smooth and well damped; the nose turns into the airflow. Here it nosedived, answered a pull with a
late, bouncing swing and slid sideways. After this plan: the stick centred holds altitude within a few m/s over 60 s; a full pull settles with a slight overshoot and
no bounce; a sideslip disturbance weathervanes back in a few seconds; the other craft are unchanged.

## What was measured first (the owner's picture and the shared sim, 300 m/s, 5.8 km, `Aeris 4A`, 19,360 kg)

Headless, with the install (`PlaneHandling355Tests`). "Before" is origin/main at `cc1874cf`.

### 1. The geometry is not the cause

The owner's screenshot of the original's SPH (`aeris-original-com-col.webp`) was measured against the part layout. Scale from the canard-to-vertical-tail span (about 7 m across
873 px, 125 to 130 px/m), cross-checked by the fuselage diameter (1.25 m, about 150 px).

| Quantity | Picture | This sim |
|---|---|---|
| Centre of mass to the canards (R8winglet) | 482 px = 3.7 to 3.9 m | 3.82 m (mass point) |
| Centre of mass to the vertical tail (`delta.small`) | 393 px = 3.0 m | 2.94 m |
| Delta-wing root leading edge against the centre of mass | "near the front of the wing root" (owner) | about 0.2 m behind it (`[P]`, from the part's extent) |
| Centre of lift, behind the centre of mass | 105 px = 0.84 m | 0.87 m with the flow along the cockpit axis (the editor's case); 0.65 m at 3 degrees; neutral point 0.58 m |

So the centre of mass and the centre of lift agree with the original's editor to about 0.1 m, inside the picture's resolution. The two plan 233 / 297 offsets (lift at `CoLOffset`, mass at
`CoMOffset`) are consistent with it. **No change to either.** Whole-craft lift against `OBS-2026-10-11` section 4.2 (500 m): 160 m/s AoA 0, 3, 7, 10: 1.085, 1.037, 1.003, 0.984 of the reference. Unchanged.

The airframe is statically stable by about 0.58 m of the mean-chord-sized body: pitch slope -18 to -20 kN.m per degree, short-period 2.1 s (2.85 rad/s), yaw slope 13 kN.m per degree
(tail alone +52 kN.m at 4 degrees). With no assist (`T` off) it settles hands off at **AoA -1.2 degrees** and descends, because level flight at 300 m/s needs **+4.1 degrees** (lift 190 kN
against 34.6 kN at AoA 0 and 140 kN at 3): the moment at the level angle is -125 kN.m, which about a fifth of the stick (20 %, AoA 3.7 degrees settled) balances. Nothing in the aerodynamics
the owner's data pins down adds a nose-up moment, so the stick-centred plane that holds level in the original is the assisted one (see the Open item).

### 2. The default is assist on, and assist could not hold a plane

`StabilityAssistEnabled` defaults to true, so the owner's stick-centred plane is held by `FlightControls.ControlTorque`. That law is proportional in rate (`I * rate error / 0.25 s`) inside a
proportional attitude loop (`angle / 1 s`): against a steady aerodynamic moment M it settles with an attitude error of `M * 1 s * 0.25 s / I`. At the level angle that is 125 kN.m * 0.25 / 130,000 =
0.24 rad (14 degrees). Measured, assist on, stick centred, throttle holding 300 m/s: the nose drooped, the plane descended at **-39 to -49 m/s** (full fuel), **-43 to -52** (half), **-44 to -54** (10 %)
over 60 s. That is "wants to nosedive".

### 3. Other causes measured

| Cause | Number | Fix |
|---|---|---|
| Hold had no integral (above) | -39 to -54 m/s of descent | trim integrator (below) |
| An inertial hold drifts with the horizon | the horizon tips 0.029 deg/s at 300 m/s over a 600 km body: +1.7 deg of nose-up in 60 s, +9 m/s of climb (measured +13 m/s at 55 s with the trim in) | the hold target turns with the local vertical for a craft on aerodynamic surfaces in air |
| Hold capacity left the surfaces out | the braking-rate term counted the wheels, gimbal and RCS only (surface authority 495 kN.m at 300 m/s); a craft with weak or no wheels got a zero or tiny hold rate | surface authority counted in the hold's capacity |
| Actuator slewed at `actuatorSpeed` degrees per second | a 25 degree stroke took 0.6 s; after a 0.5 s full pull the assist braked 1 s late and the nose ran **10.6 degrees** past the release attitude (5.9 at 3x the rate, **1.4** with a lag; measured with the trim in place) | steering surfaces follow their command as a first-order lag (`[H]`) |
| Yaw held the heading against the airflow | after a 0.5 s rudder tap the sideslip stuck at 1.0 to 3.6 degrees for 8 s or more (the path turns toward the nose with a 13 s time constant at 300 m/s); a 5 degree start was still at -1.7 after 10 s | assist only damps yaw where there is a rudder |
| Parts met the vessel's velocity, not their own | no aerodynamic rate damping at all; the plane's damping came from the global angular drag alone (zeta 0.21) | each part's flow includes omega x r (zeta 0.26 hands off) |
| Moment of inertia | scalar 129,987; tensor from the part masses and boxes: pitch 107,938, yaw 132,693, roll 30,411 kg.m2 | **not a cause** (the scalar is above the pitch value); left |

## Solution

All in the shared sim; the Godot head compiles unchanged.

1. **Local flow** (`VesselAeroSampler`). The drag cube, the lifting surface and the body lift each take the air velocity at their own lever arm: the vessel's velocity relative to the air plus `omega x r`, with the Mach number scaled by the speed ratio.
   At zero angular velocity the result is bit-identical. This is the pitch, yaw and roll damping a tail gives: the unit test's tail (150 m/s, 4 m arm) damps 3,659 N.m.s/rad, equal to `dM/dalpha * arm / speed` to 0.3 %.
   For the `Aeris 4A` it adds about 0.05 to the damping ratio (0.21 to 0.26): the plane's tail volume is small.
2. **Trim integrator** (`FlightControls.ControlTorque`, `ControlSurfaceState.AssistTrim`, `FlightSession.AdvancePowered`). On an assisted axis with aerodynamic surface authority, not hand-commanded, not on the ground, the demand carries a trim torque that
   integrates the proportional demand with `AssistTrimIntegralSeconds` = 0.5 s (closed-loop poles: a real root at -0.86 and a pair at damping 0.51 for the 0.25 s inner and 1 s outer loops), bounded by the surfaces' authority, frozen in the direction of a saturated demand
   (anti-windup), reset with assist. Craft without surface authority, and every axis without it, run the old law unchanged.
3. **Yaw damper.** With a rudder in air, assist nulls the yaw rate and does not hold the heading; the airframe's weathervane turns the nose into the flow. Pitch and roll keep the attitude hold. A pilot yaw command works as before.
4. **Horizon-following hold** (`DemoFreePlaySession.FollowHorizonWithHold`). Hold-current for a craft with steering surfaces in air is carried with the local vertical each step (the same shortest rotation the landed case applies for the body's spin). Rockets and craft out of the air keep the inertial hold.
5. **Hold capacity** counts the surfaces.
6. **Actuator** (`ControlSurfaces.Advance`). A steering surface follows its target as a lag closing `1 - exp(-actuatorSpeed * dt)` of the gap each step. `[H]`: plan 112 read `actuatorSpeed` as degrees per second; the stock 25 to 40 then gave 0.6 s strokes and the
   owner's "responds late"; read as a 1/s lerp rate the time constants are 25 to 40 ms. An airbrake keeps the 70 degree sweep at its speed (plan 125, tests unchanged).

## Results (same tests, before and after)

| Case | Before | After |
|---|---|---|
| Stick centred, assist on, vertical speed over 60 s (12 s settle), fuel 100 / 50 / 10 % | -48.7..-38.9 / -52.1..-42.8 / -54.3..-44.3 m/s | **-0.3..0.0 / 0.7..0.9 / 2.8..3.7 m/s** |
| Same, from a cold start (trim 0), vertical speed at 5 s | -23.5 m/s | -3.1 m/s |
| Full back stick 0.5 s, assist on: nose beyond the release attitude | 12.6 deg | **2.5 deg** (a 14 degree pull; the rate at release allows about 2.6) |
| Same: angle of attack 3 s to 10 s | 1.2 then 2.5 (swings) | 5.1 then 5.1 (monotone) |
| Same: nose below the held attitude after the pull | 9.4 deg | 5.4 deg, recovered in 4 s (the trim following the new angle of attack) |
| Sideslip 5 degrees, assist on | -2.2 at 3 s, -1.7 at 10 s (a skid) | -0.2 at 3 s, 0.0 at 4.5 s, no swing through the airflow |
| Sideslip 5 degrees, assist off | after 1 s: min -1.3, max +2.5 | min -1.0, max +2.2; inside 1 degree from 3.5 s |
| Free short period, assist off | period 2.10 s, zeta 0.21 | period 2.12 s, zeta 0.26 |
| Kerbal X `launch` (30 s) | 3895.5005 m, 264.8439 m/s | 3896.5244 m, 265.0242 m/s (+0.03 %: the rocket's own turning in air) |
| Kerbal X `ascent` | apoapsis 113,368 m, periapsis 73,051 m | 113,559 m, 73,050 m |
| Aeris `turns` (orbit) | +0.7707, +4.2735, +0.7608 | identical |
| Aeris `contacts` runway / Kerbal X pad | mains 84.0 / 84.1 kN, nose 20.8 kN; radius 600077.4921 m | identical |
| Aeris `wheels` | nose turn 109.07 deg (baseline run also failed the spin check on one wheel) | 95.97 deg, all checks pass: more yaw damping at 100 m/s |

## Open (not fixed here, with the measurement that decides it)

- **Assist off.** The nose settles at AoA -1.2 degrees and the plane needs 20 % back stick to hold level; the short period rings with zeta 0.26 (a sharp full pull overshoots about 50 %). The geometry matches the picture and the lift matches the readings, so this is the airframe the data describe:
  if the original also holds level with assist off, something this sim does not model adds about 125 kN.m of nose-up moment at 300 m/s. **Owner measurement:** the stock `Aeris 4A` in the original with SAS off, gear up, 5.8 km, 300 m/s, full fuel: the neutral-stick pitch angle against the flight-path angle (AoA), and the period of the pitch oscillation after a tap.
- **Roll inertia.** The scalar is 4.3 times the tensor's roll value (30,411 kg.m2): roll is slower than a real plane's. Not touched (it changes every craft's roll).

## Tests

`PlaneHandling355Tests` (12, corpus-guarded), `AssistTrim355Tests` (9) and `LocalFlow355Tests` (7), plus `ControlSurfaces112M2Tests` updated for the lag. Full `dotnet test`: see the Outcome section of the task.
