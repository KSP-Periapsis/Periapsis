# Plan 2105: the stability assist's ring dies at once, everywhere in the envelope (FAR)

**Status:** done (fix in `FlightControls.ControlTorque`); not merged.

## Problem

Owner, 2026-11-29, after plan 2104 (Aeris 4A under FAR, assist on): "It does come to a steady state now, eventually, and pressure on the eventually, because at higher
speed and altitudes it might be a while before it kills it off." Then: "700m/s and 12km with the A4, it wobbles probably 10-15 times forward and back before coming to
easy after a small adjustment." And: "if the player is unlucky, a second tap on the controls is on the peak of an oscillation and aerodynamic stresses become too much and
it breaks apart. The stresses are logical, but the bounciness isn't." The break limits stay as they are; the ringing must not be there to add to.

## Cause

Plan 2104's guard is reactive (two non-decaying half-cycles per 0.6 cut) and its gain cuts did not remove the ring: in a trace at 8 km / 400 m/s and at 12 km / 450 m/s
the guard took the pitch hold's gain factor to its floor of 0.1 inside 3 s and the pitch rate kept swinging +-20 to 45 deg/s at 1 to 1.5 Hz with the elevator at 0 to 12 degrees.
With the assist off the same tap died in two seconds. So the hold was not too stiff: any gain of it pushed the airframe's own short-period mode.

The loop's lag is 0.4 s: plan 2083's actuator lag (0.15 s, a first-order lag on the torque demand, the model of a wheel or a nozzle taking time) and the surface's own lag
(FAR's time constant 0.25 s, or our surface actuator). At the short-period mode (1 to 2 Hz, 7 to 12 rad/s, rate feedback through 0.4 s) that is more than 170 degrees of phase:
the rate feedback is positive there, at any gain. The surfaces are lagged twice.

Terms switched off one at a time (env switches, since removed; `X` = the pitch/roll/yaw hold's response at 5 points, three taps / hands off / small tap, FAR; "late" = the largest rate
from 6 s after the last tap, deg/s, at 8 km / 400 m/s, three taps):

| Experiment | late (8 km / 400, taps) | note |
|---|---|---|
| plan 2104 build | 10.6 | hands off 4.1, small tap 4.3 |
| guard off | 54 | rings at 50 to 85 deg/s everywhere (the guard is a real backstop) |
| no mod lead term (plan 1682) | 10.7 | no change |
| no trim integrator | 6.3 | trim adds phase lag, but removing it loses the trim (plan 355) |
| trim integral time 2 s / 4 s | 2.2 / 7.1 | helps at some points, not at others |
| surface command x0.5 / x0.25 (also shrinks the stick) | 2.4 / 0.6 | the loop gain was the issue, but this takes the stick down too |
| authority used by the law x2 / x4 | 7.8 / 3.8 | not enough |
| **no actuator lag on the surface share of an axis** | **0.1** | **every point settles, hands off 0.1** |

## Change

- `FlightControls.ControlTorque`: after the actuator lag (plan 2083) the demand of an axis is blended back toward the unlagged demand (clamped to the axis's capacity) by the
  share of that axis's capacity that surfaces supply (`surface / (wheels + gimbal + RCS + surfaces)`). A plane's axes are then not lagged a second time (the surface lag stays in the
  aerodynamics, ours or the mod's); a rocket has no surface share and runs the old code exactly; a mixed axis is blended.
- The guard of plan 2104 stays as a backstop (it is unchanged: with it off the points still settle, see the sweep note below; it is there for a mod whose surfaces lag more).
  The hold's frequency (3 rad/s), the authority floor and the trim are unchanged.
- Tests: `ControlHandover2083Tests.An_axis_the_surfaces_fly_is_not_lagged_a_second_time_and_a_wheel_axis_still_is` (fast); `FarFlightTests.Envelope_far_assist` widened to 12 km and
  550/700 m/s with a settling-time metric and the owner's small tap at 12 km / 700 m/s (settle within 3 s, late under 1 deg/s), bounds 1 deg/s late and 3 s settle (they were 5.5 and none);
  `FarFlightTests.Second_tap_at_the_peak_far` (new, Slow): one tap against a second tap 0.3 to 1.5 s after the first at 5 km / 450, 8 km / 400 and 12 km / 700 m/s; peak load factor within 15 % of one tap,
  joint stress under its limit; `PlaneAssistEnvelopeTests` bound from 3 to 1 deg/s.
  The envelope sweep runs with the structural limits raised (x1000) and reads the stress back as its true ratio, so a point that would break (3 full taps at 700 m/s) is reported, not fatal to the sweep.

## Outcome

Sweep (FAR, assist on, Aeris 4A, `FarFlightTests.Envelope_far_assist`): altitude 1, 2, 5, 8, 12 km x speed 200 to 700 m/s (the throttle holds the speed; the points left out
were not flown: in the first sweep (structural limits on) 1 km at 550 and 700 m/s broke the plane and ended the run, and 2 km at 700 m/s and 12 km at 200 m/s were left out unmeasured as out of the
plane's range; the sweep now runs with the limits raised (x1000) and reads the stress back as the true ratio, e.g. three full taps at 2 km / 550 m/s are 1.19 of the limit; at 12 km and 350 to 700 m/s it cannot keep the speed level and slows while the run lasts (700 to 564 m/s in 20 s), the point is still flown). Each cell is
"settling time / late" for the run, in seconds / deg/s: the settling time is from the last tap (0.15 s taps, 0.5 s apart; the small tap is 0.1 s at 0.3 of the stick) until the largest of
the pitch, roll and yaw rates stays under 1 deg/s (14 s or 20 s = it had not settled at the end of the run); late is the largest rate from 6 s after the last tap.

Before (e57e7b08, plan 2104), three full taps:

| altitude m | 200 | 300 | 350 | 400 | 450 | 550 | 700 |
|---|---|---|---|---|---|---|---|
| 1,000 | 2.5/0.1 | 2.9/0.4 | 4.1/0.5 | 6.0/1.2 | 6.7/1.3 | - | - |
| 2,000 | 2.2/0.3 | 3.0/0.2 | 4.2/0.5 | 5.3/0.6 | 6.0/0.9 | 7.9/3.1 | - |
| 5,000 | 2.6/0.4 | 4.3/0.2 | 4.6/0.4 | **14.0/3.6** | 8.8/2.5 | 8.0/2.4 | 8.6/3.4 |
| 8,000 | 3.0/0.3 | 7.0/1.8 | 7.4/2.4 | **14.0/8.3** | 11.2/1.8 | **14.0/4.1** | 10.7/3.2 |
| 12,000 | - | 4.6/0.7 | 10.3/2.1 | 3.2/0.3 | 5.2/0.7 | **14.0/7.8** | **14.0/10.2** |

After (this plan), three full taps:

| altitude m | 200 | 300 | 350 | 400 | 450 | 550 | 700 |
|---|---|---|---|---|---|---|---|
| 1,000 | 0.8/0.1 | 1.1/0.4 | 1.1/0.1 | 1.9/0.5 | 0.5/0.1 | - | - |
| 2,000 | 0.8/0.1 | 1.2/0.4 | 1.1/0.2 | **2.9**/0.5 | 0.6/0.1 | 0.5/0.2 | - |
| 5,000 | 1.0/0.1 | 1.3/0.2 | 1.0/0.1 | 2.1/0.2 | 0.6/0.1 | 0.6/0.2 | 0.6/0.2 |
| 8,000 | 1.1/0.1 | 1.3/0.1 | 0.9/0.1 | 0.5/0.1 | 0.6/0.1 | 0.6/0.1 | 0.6/0.2 |
| 12,000 | - | 1.0/0.1 | 0.4/0.1 | 0.5/0.1 | 0.5/0.2 | 0.5/0.1 | 0.6/0.1 |

Small tap (the owner's "small adjustment"), settling time in seconds, before / after:

| altitude m | 200 | 300 | 350 | 400 | 450 | 550 | 700 |
|---|---|---|---|---|---|---|---|
| 1,000 | 1.3 / 0.6 | 1.8 / 0.8 | 2.1 / 0.6 | 3.4 / 0.5 | 3.1 / 0.4 | - | - |
| 2,000 | 1.5 / 0.6 | 1.9 / 0.8 | 2.4 / 0.6 | 2.9 / 0.5 | 2.9 / 0.4 | 2.9 / 0.3 | - |
| 5,000 | 1.8 / 0.6 | 2.5 / 0.8 | 3.8 / 0.6 | 4.1 / 0.3 | 6.7 / 0.3 | 14.0 / 0.3 | 3.6 / 0.3 |
| 8,000 | 2.0 / 0.5 | 3.2 / 0.6 | 4.6 / 0.3 | **13.9** / 0.3 | **14.0** / 0.3 | 5.5 / 0.3 | 5.2 / 0.3 |
| 12,000 | - | 4.7 / 0.3 | 6.0 / 0.2 | 3.6 / 0.1 | **14.0** / 0.1 | **14.0** / 0.1 | **13.7 / 0.1** |

Hands off (no taps, 20 s): before 8 km / 400 m/s 4.3 deg/s and 12 km / 450 m/s 16.9 deg/s (never settles); after, every point 0.1 deg/s at most (0.2 at 12 km / 450 m/s) and a settling time of 0.

- **Every point settles under 1 deg/s within 3 s of the last tap** (worst 2.9 s: 2 km / 400 m/s after three full taps; the next 2.1 s at 5 km / 400, 1.9 s at 1 km / 400; the small tap at most 0.8 s); the largest late
  rate of the whole sweep is 0.52 deg/s (late 6 to 14 s). Before, 25 of 31 three-tap points took more than 3 s (up to 14 s, not settled) and the late rate reached 10.2.
  The named case, 12 km / 700 m/s after a small tap: 13.7 s before, 0.1 s after, late 0.1 deg/s (one swing, no more). Our own aero in the modded install (`Envelope_ours_assist`): late 0.25 deg/s, settling at most 1.1 s.
- The tap at the peak (`Second_tap_at_the_peak_far`; a second 0.15 s full tap in the same direction 0.3 to 1.5 s after the first; peak load factor in g of the run, joint-stress ratio of the limit, no break at any point):

| point | one tap, before | worst second tap, before | one tap, after | worst second tap, after |
|---|---|---|---|---|
| 5 km / 450 m/s | 7.84 g | 8.49 g (+8 %), stress 0.61 | 6.93 g, stress 0.52 | 7.15 g (+3 %), stress 0.52 |
| 8 km / 400 m/s | 4.19 g | 4.69 g (+12 %), stress 0.30 | 2.99 g, stress 0.23 | 2.98 g (0 %), stress 0.22 |
| 12 km / 700 m/s | 7.47 g | 11.07 g (+48 %, at 0.3 s), stress 0.63 | 2.94 g, stress 0.20 | 3.27 g (+11 %, at 0.9 s), stress 0.21 |

  The single tap's own load fell too (5 km: 7.84 to 6.93, 12 km: 7.47 to 2.94 g): the old ring added to it. The second tap now adds at most 11 % (the test's bound is 15 %), and the plane never reaches its limit (the break limits are not touched).
  Not changed: a hold that takes an axis back after a tap commands what the loop's error asks, which is now the settled response (no extra gain is needed once the ring is gone).
- Tap response at 2 km / 350 m/s, FAR (three taps, `Envelope`): peak pitch rate during the taps 63.3 deg/s (65.2 before), the largest rate in the 3 s after the last tap 60.0 (50.4), peak load 6.58 g (7.33). `Taps_far_assist_3`
  (taps 0.5 s apart from the end of the first): during 62.3, 6 to 14 s after 0.33 (0.56); `Taps_far_assist_6_alternating`: during 131, 6 to 14 s after 0.45 (0.17 in plan 2104; the bound is 3);
  `Taps_far_noassist_3` 1.79 and `Taps_ours_assist_3` 0.11 (as before: no assist, no change). The responsiveness to the stick is unchanged (the stick goes to the surface directly); the hold takes the rate off sooner, not later.
- A rocket without surfaces: the blend is by the surfaces' share of the axis, which is zero, so the code is the same as before (`An_axis_the_surfaces_fly_..._and_a_wheel_axis_still_is`, the plan 2083, 2088, 2062 and 2093 tests). `FarChuteAndLaunchTests.Far_aero_sas_launch` (the Kerbal X, which does have six AV-R8
  winglets as fins): largest tilt to 10 km 2.33 deg (2.34 on e57e7b08, plan 2104's figure); it still exceeds its 2.08 limit as it did before this plan (not touched).
- The guard (plan 2104) is unchanged. With the guard disabled in an experiment the five probe points settle the same (0.5 to 2.4 s), so it is only a backstop now.
- Quick tier: Data 1388, Sim 6266 (1 skipped), ModHost.Native 570 (8 skipped) pass. Targeted (Sim, with the install): `ControlHandover2083Tests`, `PlaneAssistEnvelopeTests` (bound now 1 deg/s), `AssistHoldGuardTests`, `PlaneHandling355Tests`,
  `JetAltitude368Tests`, `AssistTrim355Tests`, `Pivot2088Tests`, `SasHold2062Tests`, `PlanePitchTaps2103Tests`: 43 pass. FAR (each alone, `PERIAPSIS_MOD_CORPUS`): `Envelope_far_assist`, `Envelope_ours_assist`, `Second_tap_at_the_peak_far`,
  `Taps_far_assist_3`, `Taps_far_assist_6_alternating`, `Taps_far_noassist_3`, `Taps_ours_assist_3` pass; `Far_aero_sas_launch` needs `PERIAPSIS_PART_DATABASE` and fails its 2.08 limit as before (2.33). `dotnet build Periapsis.sln --no-incremental`
  and `godot/Periapsis.Godot.csproj`: 0 warnings.

## What is left

- The plane cannot hold 700 m/s at 12 km (it slows to about 560 in the 20 s); the sweep flies through those points but they are not trimmed cruise points.
- 1 km at 550/700 m/s and 2 km / 700 m/s are not flown by the sweep (the plane breaks in the dive at those, with the limits on); 5 km / 700 m/s with three full taps reaches 0.97 of the joint limit (18 g), 2 km / 550 m/s 1.19: that is the stress the owner accepts, not a ring.
- The envelope is one plane under FAR; a plane with slower surfaces (a heavier mod) would still lean on the guard.
- Not verified by hand in the game. The sim is deterministic; each FAR cell is one run. The experiment switches (an authority scale, a trim time, no trim, no lead, a command scale) were removed before the commit.
