# 1743-tyre-grip-curve.md — a rolling tyre's sideways grip follows its slip angle and its load

**Status:** implemented and merged to `main` by squash; see the task doc for the checks.
**Branch:** `1743-tyre-grip-curve`
**Fixes:** nothing in known-bugs on this symptom.

## Problem

A rolling wheel's sideways grip was a Coulomb cap: `WheelFrictionCoefficient` (0.8) times the wheel's load, whatever its slip angle and whatever
its load. The owner asked for a grip that builds with slip to a peak near 6 to 10 degrees and falls a little after it, that gives less grip per
newton as the load rises, and that shares one friction budget between braking, driving and turning. "If we can do that without making it cost too much."

## Decisions

1. **The sideways cap follows the slip angle.** `GroundContactDynamics.Friction` (rolling wheels only) takes the slip angle of the contact,
   `atan2(|sideways speed|, |forward speed|)`, and multiplies the cap by `TyreSidewaysGripFactor`: 1 up to `TyrePeakSlipDegrees` (8, the middle of
   the owner's 6 to 10), then linear down to `TyreLimitShare` at `TyreLimitSlipDegrees` (20). `TyreLimitShare` is the install's ratio of
   `frictionLimit` to `frictionPeak` on the stock rover wheel (1.3 / 1.5, `roverWheelM1.cfg`, `ModuleWheelBase` with `useNewFrictionModel`). The slip
   units of those keys are not documented in the install, so the slip values are not read from it, only the ratio.
2. **The slip term is zero below 0.5 m/s** (`TyreSlipSpeedMetresPerSecond`). A parked wheel's jitter has a slip angle near 90 degrees, and would
   otherwise lose 13 percent of its holding cap on a slope.
3. **The load term.** `(normal force / equal static share of the craft)^-0.15`, clamped to 0.8 to 1.2 (`TyreLoadExponent`, `TyreLoadFactorMin/Max`).
   The reference is the wheel's equal share (`massShare * g`), not the rated load: a stock rover's rating (10 t) is far above what a wheel carries, so a
   rated-load reference clamps every stock rover to the same 1.2. The equal-share reference is 1 at an even load.
4. **Only the sideways cap of a rolling wheel changes.** The braked wheel (anti-lock, `SaturateBrake`) and the drive (motor grip, `DriveFrictionCoefficient`)
   keep their caps, so upright braking and driving are unchanged.
5. **The friction ellipse was already there** for both rolling and braked wheels (`lateralCap = sqrt(cap^2 - longitudinal^2)`; `latCap` in the braked branch).
   This plan keeps it: the sideways cap is the ellipse of the new cap. Nothing new is needed for "one budget".

## Not done: the build-up from zero slip

A tyre's grip does not build instantly from zero slip in reality. The model's sideways force is a stick spring towards a friction anchor, with a
stiffness of `normal / StickLengthMetres` (1 cm), so a stuck wheel is at its cap at almost no slip. A true build-up needs a compliant tyre (a
relaxation length, a cornering stiffness), which changes the slope hold (plans 068, 419, 1742) and the stability of the explicit spring. That is a
separate plan if the owner wants it. What this plan delivers is the fall-off past the peak, the load term and the shared budget; the peak sits at the
slip where a sliding tyre first reaches the cap, and the curve in the Outcome is measured from a sliding craft, not from a stuck one.

## Outcome

Numbers are in the task doc: the curve, the load term, the upright and brake checks, the hard turn, the solve cost (3 alternating runs), and the
warning counts. Summary:

- Sideways grip per unit weight, settled four-wheel craft, sliding at 6 m/s: 0.80 at 2 to 8 degrees (main is 0.80 at every angle by construction), 0.744 at 15,
  0.699 at 20, 0.693 at 30 (the floor, 0.867 of the peak).
- Upright drive and brake: identical to main to the printed digits.
- Hard turn at 10 m/s with full steer: max tilt 2.16 degrees (main 2.41), max slip 6.66 (main 7.80), yaw rate 40.7 deg/s (main 46.6). It neither slides
  past the peak nor tips over in this scenario. The change comes from the load term, since the slip stays under the 8-degree peak.
- Contact solve: 0.104 ms a step on the branch against 0.101 on main (mean of three alternating runs; the spread within a tree is about 10 percent).
