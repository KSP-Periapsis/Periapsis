# 153-group-burnout-mid-step.md — when one engine group runs dry mid-step, the others keep burning

**Status:** DONE (2026-10-10). Surviving engine groups burn through the rest of the step; both group paths.
**Branch:** `153-group-burnout-mid-step`

## Why (found by a harness sweep of stock craft)

`GDLV3` (Skipper core + 4 SRBs, no fuel lines) under `AscentToOrbitReport`: at t = 70.5 s the report printed
"FLAME-OUT: engineLargeSkipper, solidBooster1-1 ×4", yet the Skipper then circularised on 650 kN, and a burn with no
staging showed it kept drawing 207 kg/s after the SRBs died. The report reads `session.BurningEnginePartIds`, which is
empty when `IsThrusting` is false — i.e. the step in which the SRBs ran dry applied **no thrust at all**.

Cause, `sim/Physics/PoweredPhysics.cs`: both group paths (`StepWithThrusterGroups`, ~L486, and the attitude-dynamics
path, ~L575–700) take `tFire = min over groups of burn time`, burn every group for `tFire`, then **coast the rest of the
step with every engine off** and return the coast acceleration. One group running dry cuts all the others for up to
one step, and the step reports zero thrust (HUD, FX, audio and the burning set all read it).

## Change

In both group paths, when `tFire < deltaTime` and groups are in use, step the remainder (`deltaTime − tFire`) again
from the post-burn state and inventory through the same method, so `LiveGroups` drops the dry group and the rest keep
burning (recursion depth ≤ number of groups; a remainder below 1e-12 s coasts as now). The returned accelerations are
the time-weighted mean of the segments (thrust, aero and total alike), so `AppliedThrustNewtons`/`IsThrusting` report
what the step really applied. Single-thruster (no groups) paths unchanged.

## Tests

- Two groups, A with 0.01 s of propellant, B with plenty, dt 0.02: after one step B has drained a full 0.02 s of
  flow, the velocity gain equals A·0.01 + B·0.02 (impulse) to 1e-9 relative, and the returned thrust acceleration is
  non-zero. Both paths (`AdvancePowered` and the attitude path).
- All groups dry mid-step → coast remainder as before (no regression).
- Existing suites green.

## Acceptance (live)

`GDLV3`, `AscentToOrbitReport()`: the SRB burnout line lists only the four `solidBooster1-1`, not the Skipper.

## Outcome

- `PoweredPhysics`: both group paths step the remainder again on the still-live groups (depth ≤ 16, remainder
  ≥ 1e-12 s); accelerations are time-weighted over the segments. Single-thruster paths unchanged.
- Tests: `GroupBurnoutMidStep153Tests` (4): with A holding 0.01 s of propellant and B plenty, B drains a full 0.02 s
  and the velocity gain equals the exact two-segment impulse to 1e-9 relative, thrust acceleration non-zero, in both
  `Step` and `StepWithAttitude`; all-dry still coasts. Both survivor tests fail on the old code. Data 735, Sim 2039.
- **Live, `GDLV3` `AscentToOrbitReport()`:** the t = 70.5 s burnout line lists only the four `solidBooster1-1` (before:
  the Skipper too), and the auto-stage now fires on "thrust 649 kN fell under 75 % of its 1367 kN peak" instead of
  "no engine burning". Orbit 80.1 × 71.5 km, same as before to 0.2 km.
