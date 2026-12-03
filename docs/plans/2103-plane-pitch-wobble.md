# Plan 2103: the stock plane wobbles in pitch after taps (stability assist, FAR)

**Status:** done (fix in `FlightControls.ControlTorque`).

## Problem

Owner, 2026-11-29, mod branch, native host on with FAR: flying `Aeris 4A` at about 350 m/s and 2,000 m with the stability assist on, pitch
taps started a wobble that did not die out; all control surfaces swung to full deflection each way, continuously (a bang-bang limit cycle).

## Cause (with numbers)

The hold of plan 2062 is a PD law of natural frequency 8 rad/s (damping 0.7, so a rate gain near 11 rad/s), tuned for a gimbal and wheels. On an axis
whose torque comes from aerodynamic surfaces the actuator is slow: the 0.15 s lag of plan 2083 plus the surface's own slew (FAR's time constant), about
0.3 s in all. At the damping crossover that lag is more than 3 rad of phase, so the loop is unstable and rings against the surfaces' stops.

Measured on the Aeris 4A at 2,000 m, 350 m/s, throttle 0.5, three 0.15 s full-pitch taps 0.5 s apart, hands off (pitch rate in deg/s, peak over a window):

| Case | during the taps | 3 to 6 s after | 8 to 12 s after | 12 to 20 s after |
|---|---|---|---|---|
| FAR, assist on, the build as it was (no ramp on surface axes, plan 2096) | 85 | 65 | 57 | 33 (dies out about 18 s) |
| FAR, assist on, with plan 2083's press ramp back (before 2096) | 71 | 68 | 69 | 72 (never dies out) |
| FAR, assist off | 72 | 2.0 | 1.7 | 1.6 |
| our aero in the modded install, assist on | 47 | 25 | 21 | 15 |
| our aero, stock install fixture (`Plane355`), assist on | 45 | 21 | 0.1 | 0.1 |

So the oscillator is the assist's hold (assist off settles in 3 s); plan 2096 is not the cause, it makes the ring smaller than with the ramp, and plan 2062's
stiffer hold is what rings (the plan 2062 rocket tuning applied to surfaces). Our aero only rings slowly because its surfaces are quicker.

## Changes

- `FlightControls`: `AttitudeHoldSurfaceNaturalFrequencyRadPerSec` = 3 rad/s. Per axis the hold's natural frequency moves from 8 toward 3 by the share of
  that axis's capacity (wheels, gimbal, RCS, surfaces) that the surfaces supply, so a rocket is unchanged (no surface authority: exactly the old code) and
  a plane's axes hold at 3. The outer time constant, the braking term's lag and the damping gain all follow the per-axis value.
- Sweep (FAR, assist on, same taps, peak 8 to 14 s after): 8 rad/s 57, 4 rad/s 21 (still rings), 3 rad/s 0.7, 2.5 rad/s 0.7. 2.5 failed
  `PlaneHandling355Tests.A_sharp_full_elevator_pulse_settles_with_a_slight_overshoot` (3.5 degrees over the release attitude against a bound of 3.5); 3 gives 3.3.
- Tests: `PlanePitchTaps2103Tests` (stock sim, 3 taps / 6 alternating taps / one long tap at 350 m/s, 2 km: from 6 s after the last tap the pitch rate is under
  3 deg/s) and `FarFlightTests.Taps_*` (the same under FAR, needs `PERIAPSIS_MOD_CORPUS`; each run alone, the fixture skips when another mod context is loaded).
  `AssistTrim355Tests` expects the surface frequency on its pure-surface loop (static error M / (I wn^2) is now 12.7 degrees before the trim).

## Outcome

- FAR, assist on, 3 taps: the peak 6 to 14 s after is 0.7 deg/s (57 before); 6 alternating taps (peak 179 deg/s during): 0.2; our aero in the modded install 0.1.
  The pitch rate during the taps is unchanged (65), the response ends in about 4 s.
- Not fixed, seen at the end of the FAR runs: above about 430 m/s (transonic) a few deg/s of jitter grows hands-off; outside this report's speed.
- Quick tier: Data 1388, ModHost.Native 570 (8 skipped), Sim all pass; targeted: `PlaneHandling355Tests`, `JetAltitude368Tests`, `ControlHandover2083Tests`,
  `Pivot2088Tests`, `SasHold2062Tests`, `AssistTrim355Tests`, `PlanePitchTaps2103Tests` pass.
