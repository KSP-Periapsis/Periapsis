# 176-surface-response-sign.md — Pitch input moves the rudder (ground loop near 130 m/s)

**Status:** DONE (2026-10-12). Surface response is now the odd part of the torque in the deflection; pitch no longer moves the rudder.
**Branch:** `176-surface-response-sign`
**Fixes:** known-bugs "Ground loop near 130 m/s with no pitch input".

## Goal

A pitch command moves only the surfaces that actually pitch the craft. The `Aeris 4A` held nose-down on the runway rolls
straight past 130 m/s, and pitch inputs in the air no longer yaw or roll the plane.

## Problem

**Symptom.** `TakeoffReport(50, 1, 60, 0.5)` (+0.5 is nose *down*): one main gear unloads near 123 m/s, then the
heading swings and the plane circles on the runway. The known-bugs title says "no pitch input". Measured live on `main`
(`6f19892`), that is wrong: with pitch input 0 the plane rolls straight to 370 m/s. Only the run *with* pitch input
loops.

**Measurements (live, `Aeris 4A`, runway).**

| Condition | Nose / right main / left main load, kN |
|---|---|
| 106 m/s, pitch 0 | 6.7 / 63.8 / 63.7 (symmetric) |
| 102 m/s, pitch +0.5 since 60 m/s | 51.0 / 16.1 / 56.8 |
| 118 m/s, same | 61.1 / 0.8 / 51.0, and the right main leaves the ground at 123 m/s |

In the air at 500 m and 120 m/s, `AxisResponseReport(0.5, 0, 0, 1)` gives body rates pitch 0.843, **yaw 0.082, roll
0.029** rad/s; neutral input gives 0.04 / 0.02 / 0.00.

`DescribeAero` while pitching (command pitch 0.64): the vertical-tail rudder `elevon3` is deflected **−12.7°**, and both
`R8winglet`s ±9.6°. The rudder's job is yaw. Deflecting it for pitch makes yaw, and roll too, because the fin sits above
the CoM. On the ground that roll moment unloads one main gear. Once that gear's lateral grip is gone the nose wheel
steers the plane round.

**Root cause.** `ControlSurfaces.FullDeflectionResponse` (`sim/Aero/ControlSurfaces.cs`) measures a surface's response
as *torque at full positive deflection minus torque at neutral*. That difference contains:
- the lift change, which is odd in the deflection. This is the control derivative.
- the deflection drag change (plan 125's cube blend, and the induced-drag change), which is **even** in the
  deflection: it adds drag whichever way the surface moves.

The drag acts at the fin, high above the CoM, so it makes a pitch moment. `Measure` enrols a surface in an axis when
that axis holds ≥ 10 % of the response's L1 norm. The even drag term pushes the rudder over that threshold on pitch,
with an arbitrary sign. A pitch command then deflects it, and the deflection's real (odd) effect is yaw and roll.

## Solution

Measure the response antisymmetrically: half of (torque at +range minus torque at −range). The even (drag) part
cancels exactly, and the odd (lift) part is unchanged to first order. The neutral sample is no longer needed. The cost
stays at two lifting-surface samples per surface per sub-step.

Nothing else changes. Participation share, signs, authority and `Advance` all keep their meaning. A symmetric
elevon pair's roll response still cancels pairwise under a pitch command, as before.

**Harness, first.** Two gaps cost time in this diagnosis:
- No per-surface view of what the law decided. Add `DescribeControlSurfaces()`: one line per surface with its control
  frame response (N·m), the axes it joined and with which sign, and its current deflection. The session keeps
  the last `ControlSurfaceAuthority` for this.
- `TakeoffReport` shows only the count of loaded gear. Add `GroundRollReport(seconds, throttle, pitchAfterSpeed,
  pitchInput)`: the same run, with every row also giving each element's load, the body yaw and roll rates, and the
  sideslip on the ground (heading minus ground track).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Aero/ControlSurfaces.cs` | Modify | Antisymmetric response; `ControlSurfaceState` keeps the last authority |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Expose the last authority for the harness |
| `tests/Periapsis.Sim.Tests/ControlSurfaces176Tests.cs` | New | The fix pinned against independent facts |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeControlSurfaces`, `GroundRollReport` |
| `docs/TESTING.md` | Modify | Harness table rows |
| `docs/plans/known-bugs.md` | Modify | Remove the entry |

## Implementation Order (one commit per milestone)

1. **M1 — harness.** Last-authority readout in sim plus the two harness methods. Measure `main`'s behaviour with them.
2. **M2 — fix.** Antisymmetric response and tests.
3. **M3 — verify and close.** Live acceptance runs, docs.

## Verification

- **Unit (M2):** (a) a rudder-like vertical surface above the CoM, placed on the centreline in an airflow along the
  nose: after the fix it takes part in yaw and not in pitch. Before the fix it joins pitch (this test fails on
  `main`). (b) a horizontal elevator behind the CoM still takes part in pitch with the sign it had before. (c) for any
  surface, the response at −range equals minus the response at +range (the response is odd by construction).
- **Live (M3):**

| Check | Before | Expected after |
|---|---|---|
| `DescribeControlSurfaces` while pitching: `elevon3` axes | pitch (and yaw) | yaw only; deflection ~0 under pure pitch |
| `AxisResponseReport(0.5,0,0,1)` at 500 m / 120 m/s, yaw and roll rate | 0.082 / 0.029 | below 0.02 each |
| `GroundRollReport(40, 1, 60, 0.5)` | right main 0 kN at 123 m/s, heading swings | mains within 20 % of each other to rotation or lift-off; heading 90 ± 2° |
| `TakeoffReport(…, 60, −0.15)` lift-off (plan 175: 76.7 m/s) | — | unchanged within ±5 m/s |
| Pure yaw and roll inputs | — | still respond (rates comparable to before) |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Past the stall, + and − deflections are not mirror images, so the odd part is less exact | Low | The same was true of the old measure. Signs come from the dominant (lift) term either way |
| Rudder authority on pitch was helping a plane rotate | Low | It was coupling, not authority. Lift-off speed is checked |
| Airbrakes | None | Excluded from `Measure` already |

## Outcome (measured live, `Aeris 4A`)

| Check | Before | After |
|---|---|---|
| `elevon3` (rudder) response P / Y / R, 500 m, 120 m/s | joins pitch | 4 / −115,852 / −58,117 N·m: yaw and roll only |
| `AxisResponseReport(0.5,0,0,1)` yaw / roll rate | 0.082 / 0.029 rad/s | 0.001 / 0.001 rad/s |
| Yaw 0.5 / roll 0.5 inputs | — | 0.191 rad/s yaw / 0.718 rad/s roll: still respond |
| `GroundRollReport(30,1,60,0.5)` main gear loads | 16.1 / 56.8 kN at 102 m/s; right main 0 at 123 m/s, heading swings | 28.0 / 28.2 at 113 m/s, 14.0 / 14.2 at 135 m/s; heading 90.0° |
| `TakeoffReport(20,1,60,−0.15)` lift-off | 76.7 m/s (plan 175) | ~76.6 m/s, heading 90.0° into the climb |

Unit: `ControlSurfaces176Tests` (raised rudder fails on the old code: pitch sign −1; oddness fails on the old code), full
suite Data 736 + Sim 2114 green. One existing assertion changed: `Authority_is_reported_in_the_control_frame` expected
plan 171's tilt-drag yaw sign, which was the even term and is now 0.

Not a defect, noted: holding full nose-down (+0.5) past ~160 m/s unloads both mains symmetrically and leaves the plane on
its nose wheel, which then departs at ~170 m/s. A held nose-down command does that physically.
