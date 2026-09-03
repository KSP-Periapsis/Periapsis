# 026-control-authority-saturation.md — Let the controller reach the craft's real torque

**Status: READY.** Full plan, ready to delegate. See companion `026-control-authority-saturation-task.md`.
**Created:** 2026-09-03
**Depends on:** 021d (reaction wheels and RCS), 024 (gimbal), and the attitude-hold slice that
landed early inside 024's branch (`docs/09-simulation-core.md` §1.4.5, "Stability assist holds an
attitude")
**Blocks:** 023b — hold modes built on top of the present gains would feel exactly as feeble as
stability assist does now, and the mode selector would take the blame for a defect that is not in it

## Goal

A craft's rotational authority is set by the torque its parts can actually produce. Install stronger
reaction wheels and the craft turns harder; fly a heavy craft on small wheels and it turns slowly.
That is what 021d set out to model, and it is not what the code does today.

## Problem

**Observed symptom.** Player report, comparing against the original: "the reaction wheel with the
default pod is also WAY stronger than what we have implemented for some reason, i can easy keep it
at off prograde 45 degrees in thick atmosphere at 100m/s." Separately, stability assist "does not
seem to try the slightest" to hold a course on a straight-up launch.

**The capacity is parsed correctly.** The stock Mk1 pod declares `PitchTorque = 5` and
`ReactionWheelData` converts kN·m to N·m, giving 5000 N·m — the kN·m error was already found and
corrected, and this is not a repeat of it. The authority is thrown away *downstream*, in
`FlightControls.ControlTorque`.

**Measured.** Craft held at an attitude error, at rest, wheels 5000 N·m/axis, assist on, no stick:

| Vessel inertia | error 5° | error 45° | error 90° | share of 5000 N·m at 45° | angular accel |
|---|---|---|---|---|---|
| 2,000 kg·m² | 29 N·m | 250 N·m | 250 N·m | **5 %** | 0.125 rad/s² |
| 8,000 kg·m² | 116 N·m | 1000 N·m | 1000 N·m | 20 % | 0.125 rad/s² |
| 40,000 kg·m² | 582 N·m | 5000 N·m | 5000 N·m | 100 % | 0.125 rad/s² |

Read the last column. **The angular-acceleration ceiling is a fixed 0.125 rad/s² — 7.2 °/s² —
independent of how much torque the craft carries.** Fitting bigger wheels changes nothing at all
below 40,000 kg·m², because the controller never asks for what it already has.

**Root cause: two limits multiply into a torque proportional to inertia.**

- the outer hold loop clamps its commanded rate to `MaxAttitudeHoldRateRadPerSec = 0.25`;
- the inner rate loop converts rate error to torque as
  `demand = I · omega_error / DefaultResponseTimeSeconds`, with `DefaultResponseTimeSeconds = 2.0`.

So the largest torque the hold loop can ever request is `I × 0.25 / 2.0 = 0.125 · I`. Dividing by `I`
in the integrator leaves a constant acceleration — the exact mass-independent, "on rails" rotation
that the whole 021 series set out to remove, reintroduced through the *gains* after 021d had
carefully kept `I` out of the gain itself. `ControlTorque`'s own remarks explain why `gain = I` was
wrong and state that "`I` survives in the *saturation* comparison instead". That is the intent, and
the intent is defeated: with these numbers the demand never reaches saturation, so the saturation
comparison — the only place a craft's real capacity enters the result — is dead code for every light
craft.

**Why manual flight feels less broken than assist.** Full stick is `attitudeRateDegrees = 45` °/s
(`DemoFreePlayHost`), i.e. 0.785 rad/s, three times the hold loop's 0.25 clamp, so the stick reaches
`0.393 · I` — three times the authority assist can muster. Hence the player can steer by hand while
assist appears to do nothing. Both are still short: on that 2,000 kg·m² pod the stick asks 1570 N·m
of an available 5000 N·m.

**Why the clamp is there, and what is actually wrong with it.** Its comment says it exists "so a
large error commands a firm correction rather than a violent one" — a real concern, and the reason
this plan does not simply delete it. The mistake is the *instrument*: a flat ceiling on commanded
rate limits authority everywhere in order to limit overshoot at large errors. Overshoot is a
function of whether the craft can still stop in the angle remaining, which is a statement about its
capacity — so the limit belongs there, not on a constant.

## Solution

**Two changes, and the second is the one that matters.**

**1. Make the inner loop stiff enough that capacity is the binding constraint.** Keep the
`I · omega_error / tau` form — it is correct, and it is what keeps the controller mass-aware — and
shorten `tau` from 2.0 s to **0.25 s**. `tau` is being used as an actuator gain while being
documented as a guidance time constant ("the time it would take to null a body-rate error if the
vessel had unlimited torque"); at 2.0 s a light pod would need a 5 rad/s rate error to ask for its
own wheels. At 0.25 s the demand saturates for ordinary errors and the clamp against real capacity —
wheels, then gimbal, then RCS, in 024's order — becomes what decides the answer, which is the design.

`tau` must stay comfortably longer than the integrator substep or the demand oscillates instead of
converging. The substep is `DemoFreePlaySession.PhysicsMaxStep = 0.05 s`, so 0.25 s is five
substeps. **This is the floor, and it is why the number is not smaller.** Do not tune `tau` below
0.15 s without re-deriving it against `PhysicsMaxStep`.

**2. Replace the flat hold-rate clamp with a braking-distance limit.** The commanded rate becomes
the smallest of three terms:

- `theta / tau_attitude` — the existing proportional approach, which governs near the target;
- `sqrt(2 * alpha_max * theta)` — the braking limit;
- `omega_ceiling` — a civility cap.

`alpha_max` is the angular acceleration the craft can *actually* produce on that axis: available
torque (wheels + gimbal-at-current-throttle + RCS-if-enabled) divided by `I`. The middle term is the
standard result for "fastest slew from which the craft can still stop exactly on target": a strong
craft is allowed to slew fast because it can brake, a weak one is held back because it cannot.
Authority and overshoot protection stop fighting each other, and the original's characteristic
behaviour — a snappy probe, a ponderous station — falls out of the parts rather than out of a
constant.

`omega_ceiling` keeps a huge error civilised and is set to the player's own full-stick rate
(`attitudeRateDegrees`, 45 °/s), on the principle that **assist should never slew faster than the
player can command by hand.** That is a defensible ceiling with a reason, unlike 0.25 rad/s.

**This requires reordering `ControlTorque`.** Per-axis capacity is currently computed *after* the
demand, because nothing needed it earlier. The braking term needs `alpha_max` *before* the
commanded rate exists. So capacity computation moves ahead of the attitude-hold block and both the
hold loop and the existing saturation clamp read the same figures — one source, so they cannot
disagree. This is the plan's only structural change and its main review risk.

**Correction, made during implementation: it was three constants, not two.** Landing the two
changes above and then measuring showed the defect still standing, one constant further out. With
the flat clamp gone and the inner loop stiffened, the binding term became
`theta / AttitudeHoldTimeConstantSeconds` at its existing 3.0 s, so demand was
`I * theta / (3.0 * 0.25)` — an angular acceleration fixed by constants alone, with the saturation
comparison still never reached. The 2,000 kg*m2 pod at a 45 degree error asked for **2094 N*m of its
5000 N*m, and doubling its wheels changed that figure not at all**. 42 % is better than the 5 %
measured before and it is the same defect.

The braking term did not cover it, and the reason is worth stating because this plan's Solution
asserted the opposite. The braking limit and the proportional term cross at
`theta = 2 * alpha_max * tau_attitude^2`; at 3.0 s that crossover sits at 45 rad for an ordinary
pod — beyond any attitude error that exists — so the braking term never bound anything and the
sentence above claiming it "governs away from the target" was true only in principle. Shortening
`AttitudeHoldTimeConstantSeconds` from 3.0 s to **1.0 s** is what moves the crossover inside the
useful range. 1.0 s is four times the inner loop's constant, which preserves the cascade separation
that was this constant's whole reason for being slow, and it makes the linear term equal the 45 deg/s
ceiling at exactly a 45 degree error.

After the change the pod saturates its wheels at a 45 degree error — 5000 N*m of 5000, against 250
before — and doubling its wheels raises commanded torque to 6283 N*m.

This is also the plan's own method working as intended: the defect was found by the acceptance test
this plan specified ("stronger wheels turn the craft harder"), not by reading the diff. The
diagnosis was incomplete and the acceptance criterion caught it.

**What deliberately does not change.**

- The blend order (gimbal, then wheels, then RCS) and every capacity formula in it.
- Assist off still means an uncommanded axis produces *zero* torque, so an aerodynamic departure is
  still free to build. That is 021d's deliberate property and this plan must not weaken it. A
  stiffer loop makes assist *better* at preventing departures, which is what assist is for; with
  assist off the behaviour must be bit-identical.
- The attitude-hold cascade's shape (angle outer, rate inner) and its shortest-way-round handling.
- Anything about thrust, drag, lift, or the force snapshot.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/FlightControls.cs` | Modify | `DefaultResponseTimeSeconds` 2.0 → 0.25; replace `MaxAttitudeHoldRateRadPerSec` with the braking-distance limit and a full-stick ceiling; hoist per-axis capacity above the hold block; **and `AttitudeHoldTimeConstantSeconds` 3.0 → 1.0, added during implementation — see the correction in Solution** |
| `tests/Periapsis.Sim.Tests/ControlAuthorityTests.cs` | Modify | Add the capacity-reach and scaling properties below |
| `tests/Periapsis.Sim.Tests/GimbalAuthorityTests.cs` | Modify | Several cases compute expected demand from `t = 2 s`; the arithmetic in the *comments and setup* changes. Assertions about behaviour must not |
| `tests/Periapsis.Sim.Tests/GimbalEndToEndTests.cs` | Modify | Samples "while the rate error is still large" on the stated grounds that "the controller's time constant is 2 s". At 0.25 s the craft reaches the commanded rate roughly eight times sooner, so the sampling point needs re-deriving |
| `docs/09-simulation-core.md` | Modify | Record the corrected gains and, in place, why the earlier ones were wrong |
| `docs/plans/023b-stability-hold-modes.md` | Modify | Note the dependency and that the error-to-rate cascade already exists |

## Implementation Order

1. Hoist capacity computation above the hold block, changing no numbers. Full suite green — this
   step is a pure refactor and any behaviour change in it is a bug.
2. Braking-distance rate limit, replacing the flat clamp.
3. Shorten `tau`.
4. Re-derive the affected tests' arithmetic, each with a comment saying what changed and why.
5. New authority tests.
6. Docs, then `unity/sync-plugins.ps1`.

Steps 2 and 3 are separated on purpose: each changes flight feel on its own, and landing them
together makes a bisect useless if the result oscillates.

## Verification

**Unit — the properties that were missing, which is why this defect survived**

- **Capacity is reachable.** A craft 45° off its hold attitude with 5000 N·m of wheels and
  2,000 kg·m² of inertia commands torque within a small factor of 5000 N·m, not 250. Assert against
  the *capacity figure*, not a hand-computed gain product — a test that recomputes the controller's
  own expression tests nothing, which is precisely how the present numbers passed review.
- **Stronger wheels turn the craft harder.** Same craft, same error, wheels doubled: commanded
  torque increases. Today it is bit-identical, and that is the whole bug in one assertion.
- **Heavier craft turn slower.** Same wheels, inertia doubled: angular acceleration falls. This is
  021d's mass-awareness property and must survive the change.
- **No limit cycle.** Hold for 60 s of simulated time from a 45° error: the error settles small and
  the sign of the commanded torque does not alternate every step. A stiff saturating loop chattering
  around zero is the plausible failure mode of this change.
- **Braking, not overshoot.** From a large error with a weak craft, the error decreases
  monotonically once slewing and does not sail past zero and come back.
- **Assist off is unchanged.** An uncommanded axis produces exactly zero torque, and the mid-flip
  departure case from 021d still departs.

**Functional checks in the editor**

| Check | Expected |
|---|---|
| Straight-up launch, `T` on, brief nose-over pulse, hands off | returns to vertical, visibly and promptly — not the 0.5° drift measured before attitude hold, and not a slow creep |
| Hold 45° off prograde in atmosphere at ~100 m/s | holdable, as in the original |
| `F10` overlay while holding | blue wheel-torque arrow at or near full length, not a stub |
| Full stick, engine lit | nozzle to its `gimbalRange` stop, easing off as the rate builds (024's behaviour, now reachable) |
| `T` off, mid-flip | departure still builds; assist is not secretly always on |

**Regression** — the umbrella's unchanged-flight check, `dotnet test Periapsis.sln` green,
`unity/sync-plugins.ps1` run.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A stiff saturating loop chatters around zero error | **High** — the likeliest way this change goes wrong | The braking term goes to zero with `theta`, so the inner loop damps rather than driving; pinned by the explicit no-limit-cycle test, and `tau` floored at five substeps |
| Existing tests encode `t = 2 s` in their arithmetic | Medium | Re-derive each with a comment recording the change. **If a test's assertion (not its setup arithmetic) has to change to pass, stop and report it** — that means behaviour moved somewhere this plan did not intend |
| 021's aerodynamic-departure property weakened | Medium | Assist-off path untouched and asserted bit-identical; departure test retained |
| Gimbal now saturates far more often, so nozzles sit on the stop | Low, and intended | This is the behaviour asked for in 024's follow-up; the deflection stays clamped to `gimbalRange` |
| Craft with strong RCS gains authority only when `R` is on, so `alpha_max` changes under the player | Low | Compute `alpha_max` from the sources actually enabled that step, so the limit is always consistent with the torque available; note it in the docs |
| 0.25 s is still a tuned constant | Low | Derived from `PhysicsMaxStep` with the derivation recorded, and it now bounds *response*, not authority — capacity does that |

## Future Enhancements

1. `torqueResponseSpeed` from `ModuleReactionWheel`, which the corpus carries and 021d chose not to
   model — a first-order lag on wheel output, once authority itself is right.
2. Electric charge draw gating wheel torque (021d's documented simplification).
3. Per-axis inertia. `momentOfInertia` is one scalar today, so a long rocket is as easy to roll as to
   pitch; the braking limit would sharpen noticeably with a real tensor.
4. Gimbal slew rate (`gimbalResponseSpeed`), deferred from 024.
