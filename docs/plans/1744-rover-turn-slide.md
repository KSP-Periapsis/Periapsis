# Plan 1744: a rover turning at 10 m/s slides

Status: done on branch `1744-rover-turn-slide` (see Outcome). The "Diagnosis" below is superseded by the Correction section.

## Problem

Owner report on 30af59e2 (main): a rover turning at 10 m/s slides and should not. Before plan 1737 (35a752bc, shoulder casts) hard turns tipped the rover instead. After 1737 it slides at 30 m/s on runway and grass. The owner's primary craft is `testrover.craft` (six wheelMed/TR-2L wheels, no tank on top). `test2.craft` (same wheels, tall tank on top) was checked only as a secondary case.

## Measurement method

Scratch test `Rover1744ScratchTests` (install-backed, not committed). It loads the craft on the KSC pad (flat, not the runway), finds the craft's forward heading from a 2 s throttle run, sets the requested speed along that heading, settles 1 s, then steers full (WheelSteer 1) for 3 s with no throttle. The probe records every rolling contact's pre-clamp lateral demand, lateral cap, slip angle and load on each substep, over the 1 to 3 s steer window only.

Reported whole-craft figures are the sustained lateral acceleration (largest 0.5 s block mean, perpendicular to velocity, gravity removed), mean yaw rate, and the raw peak (bounce-dominated, not sustained).

The synthetic check (no install) uses the settled-craft sideways fixture from `TyreGrip1743Tests`, with 2, 4 and 6 equal wheels, 1000 kg, slip 6, 10 and 20 degrees.

## Measurements

### Whole craft, testrover.craft, steer 1, 1 to 3 s window

| Commit | Plan | 10 m/s lat (g) | 10 m/s yaw (deg/s, mean) | 20 m/s lat (g) | 20 m/s yaw | 30 m/s lat (g) | 30 m/s yaw |
|---|---|---|---|---|---|---|---|
| a5793cb3 | before 1737 | 0.40 | -25.5 (max 80) | 0.40 | -23.9 (max 86) | 0.35 | -22.0 (max 88) |
| 35a752bc | 1737 shoulder casts | 0.47 | 0.5 | 0.50 | 0.2 | 0.51 | 0.1 |
| 8a30140d | 1742 solid tyre body | 0.51 | 0.3 | 0.56 | 0.2 | 0.57 | 0.1 |
| 30af59e2 | 1743 grip curve (main) | 0.47 | 0.3 | 0.43 | 0.2 | 0.42 | 0.1 |

Raw peak lateral (bounce impacts, not sustained): 3.4 / 6.6 / 6.2 / 3.2 g for the four commits at 10 m/s. These spikes come from wheels landing on the pad, so they are not grip.

The 1743 sustained figure is lower than 1742's (0.42 to 0.47 g against 0.51 to 0.57 g). That is the slip-angle fall-off (peak at 8 degrees, floor at 0.87 of peak at 20 degrees) at work on slips of 7 to 20 degrees, not a load effect.

### Per-wheel, main (30af59e2), testrover, 10 / 20 / 30 m/s

Load is the substep mean over the steer window; "cap" is the lateral cap at the moment of the largest pre-clamp demand. Demand is the stick-spring force before clamping, which is not a real force once a wheel slides; read it as "sliding", not as magnitude.

| Wheel (z position) | Mean load kN (10 / 20 / 30) | Max slip deg (10 / 20 / 30) | Sliding % (10 / 20 / 30) |
|---|---|---|---|
| 541 front (+1.42) | 4.15 / 4.10 / 4.09 | 6.9 / 17.3 / 18.9 | 90 / 100 / 100 |
| 542 front (+1.42) | 4.12 / 4.07 / 4.06 | 8.6 / 18.0 / 19.2 | 91 / 100 / 100 |
| 543 middle (+0.06) | 2.88 / 2.88 / 2.88 | 12.1 / 18.3 / 19.3 | 100 / 100 / 100 |
| 544 middle (+0.06) | 2.85 / 2.85 / 2.85 | 15.0 / 19.1 / 19.6 | 100 / 100 / 100 |
| 545 rear, steered (-1.39) | 1.53 / 1.59 / 1.61 | 6.8 / 1.7 / 0.7 | 100 / 100 / 99 |
| 546 rear, steered (-1.39) | 1.49 / 1.55 / 1.56 | 3.0 / 0.5 / 0.2 | 27 / 8 / 8 |

Static equal share is 2.85 kN per wheel (1,743 kg / 6 wheels). The front pair carries about 1.44 times its share, the rear pair about 0.55 times, which moves the load term by only about 5 %.

At 10 m/s every wheel is sliding for most substeps, yet the sustained lateral is only 0.47 g. Caps sum to about 0.8 times the load, so the cap is not the limit here: the wheels' sideways directions do not all point the same way once the rear pair steers.

### Front-steer variant, main, same craft

Front pair steered, rear pair fixed (set through `SetWheelSteering`): sustained lateral 0.13 g at 10 m/s, 0.20 g at 20 m/s, 0.25 g at 30 m/s; mean yaw 0.1 to 0.2 deg/s in every case.

### Synthetic, equal wheels, settled craft, no install

| Wheels | 6 deg | 10 deg | 20 deg |
|---|---|---|---|
| 2 | 0.800 g | 0.789 g | 0.699 g |
| 4 | 0.799 g | 0.789 g | 0.699 g |
| 6 | 0.799 g | 0.789 g | 0.699 g |

Sideways grip does not depend on the wheel count. Total grip is the friction coefficient times the craft's weight, whatever the split, so there is no count-scaling bug in the load term or the per-wheel caps.

## Diagnosis (partial)

1. **Wheel count is not the cause.** The synthetic check is flat across 2, 4 and 6 wheels, and the caps per wheel are 0.8 times that wheel's own load (checked on the rover's wheels). Per-wheel caps do not sum to less than one wheel's worth.

2. **Caps are not too low at 10 m/s.** Sustained lateral is 0.42 to 0.47 g on main. The friction coefficient is 0.8 (install frictionPeak 1.5 and frictionLimit 1.3 are on the new friction model's slip axis, so only their ratio, 0.87, is used). A real tyre sits at 0.8 to 1.0 g, so 0.8 is at the low end but not the bug.

3. **Steer authority at 10 m/s is about 7 degrees.** The TR-2L `steeringMaxAngleCurve` gives 1.0 at up to 3 m/s, 0.33 at 7.5 m/s, 0.12 at 20 m/s, so the max steer at 10 m/s is about 0.29 times 25 degrees, roughly 7 degrees. Ideal Ackermann on the 2.8 m wheelbase needs v²·tan(δ)/L ≈ 0.46 g at 10 m/s, which is inside the 0.8 g cap. A full-lock turn at 10 m/s should therefore be possible without sliding.

4. **The craft does not yaw.** Mean yaw is 0.1 to 0.5 deg/s after 1737 for both the rear-steer and the front-steer variants, when the ideal turn needs about 26 deg/s at 10 m/s. The rover translates sideways at about 0.45 g instead of turning. That is the slide the owner sees.

5. **Pre-1737 tipping was a spin, not a slide.** At a5793cb3 the mean yaw was about -25 deg/s with spikes of 80 to 88 deg/s and loads up to 82 kN: the craft pivoted and tipped. 1737's shoulder casts removed that spin, but did not add yaw. Those two behaviours point at one chain: lateral force at the contact does not produce the yaw the steer geometry asks for.

What is not yet isolated: why the steered wheels' lateral forces do not produce yaw. Candidate causes, in order of likelihood: (a) the rolling-friction and anchor drag on the fixed wheels cancel the steered pair's yaw torque; (b) the anchor offset from the stick spring carries the old heading into the next substep, so the slip angle never settles; (c) the shoulder planes (1737) keep the outer shoulder in contact and shift the lateral force's line of action.

## Proposed fix (not implemented)

1. Measure, before any change, the yaw moment the wheels exert per substep (sum of lateral force times arm about the CoM), split into fixed wheels and steered wheels. This separates (a) from (b) and (c).
2. If (b): reset the friction anchor on slip, so the stick spring tracks the current heading. The 1743 grip curve is not the cause.
3. If (a): exclude the rolling-resistance and anchor drag from the yaw calculation for rolling wheels, or give steered wheels their own lateral direction.
4. Add a regression test: a four-wheel rover at 10 m/s with full steer holds the Ackermann yaw rate (about 26 deg/s) within 25 % and stays under the 0.8 g cap, on both steering layouts.

Do not change the friction coefficient to hide this. The grip budget is not the limit at 10 m/s.

## Open questions

- Are the fixed wheels' sideways forces the same sign as the steered pair's? Not yet measured per wheel in the lateral direction of the craft.
- test2.craft (tall tank) is not measured.
- 20 and 30 m/s on the runway itself: this run used the KSC pad (flat).

## Artifacts

- Scratch test: `tests/Periapsis.Sim.Tests/Rover1744ScratchTests.cs` in `C:/tmp/p1744-grip` (not committed).
- Measurement hook `Probe1744` in `sim/Physics/GroundContactDynamics.cs` in the three old worktrees and the main worktree (scratch, not committed; the main worktree copy must be reverted before any commit).
- Owner crafts copied to `C:/tmp/p1744-grip/scratch-1744/` (not committed).

## Correction (2026-11-17): the measurement was wrong, and the cause is the steering speed cap

1. **The yaw in the table above was not yaw.** The probe dotted the body-frame `AngularVelocity` with the ground up. The
   real yaw is `EffectiveAttitude.Rotate(AngularVelocity)` against the up. With the fix the testrover yaws (right turn, the
   sign of steer +1) at **-33.7 deg/s mean (max 60) at 10 m/s**, not 0.3. The "barely yaws" finding and the "yaw moment
   cancels" hypothesis are withdrawn. The pre-1737 numbers in the table used the same wrong formula and are not reliable.
2. **The steer is 20 degrees, not 7.** The stock TR-2L `steeringCurve` is a flat 20 at every speed (also on
   roverWheelM1). The stock speed limit is `steeringMaxAngleCurve`: a fraction of `steeringRange` (25) against ground
   speed, 0.23 at 10 m/s (Hermite-evaluated by hand), so 5.7 degrees. The sim never read `steeringMaxAngleCurve`
   (grep: no use in `sim/` or `data/`). At 20 degrees the turn needs v²/R = 1.3 g at 10 m/s, above the 0.8 g grip, so the
   craft slides. That is the slide.
3. **Fix (uncommitted):** `WheelSpec.SteeringMaxAngleCurve` is parsed from `ModuleWheelSteering`;
   `ContactElement.SteerLimitRadians` takes the minimum of the old limit and `steeringRange × maxAngleCurve(speed)`.
   Parts without the curve are unchanged. The same function drives the wheel's posed angle.
4. **Measured on testrover.craft, steer 1, 1 to 3 s, same method (CoM speed 10 m/s):**

   | | before | after the cap |
   |---|---|---|
   | steer angle at the contact, end of window | 20.0 deg | 7.0 deg (contact 8.6 m/s) |
   | mean yaw (deg/s) | -33.7 (max 60) | -18.4 (max 32) |
   | ideal for that steer, v·tan(δ)/L with L = 2.82 m | 74 | 25 |
   | sustained lateral (0.5 s block) | 0.47 g | 0.29 g |
   | speed loss in the window | 4.7 m/s | 2.1 m/s |

   At 20 m/s (steer 3.4 deg) yaw -19.3 against an ideal of 24; at 30 m/s (2.4 deg) -13.4 against 26. The remaining
   gap is the two fixed axles (front and middle): with only the rear pair steering, two fixed axles cannot both roll
   freely in a turn, so they scrub (slips 12 to 19 degrees before the cap). That is geometry, not a grip fault. So a
   6-wheel rover with rear-only steer will not meet a 25 % Ackermann band; a 4-wheel rover with front steering can.
5. **Not established:** a 4-wheel synthetic rig (`GroundContactDynamics.Step`, flat ground, rear steer 7 degrees) gave
   yaw that switched sign and oscillated (-25, 0, +20 deg/s within 0.4 s), so it cannot yet serve as the 4-wheel
   regression. The rig needs a settled start and a steady-state window before the test can use it.
6. **Not done:** the regression test; the install-backed and quick-tier runs (the quick tier started in the worktree
   produced no output for over 35 minutes under shared load and was stopped); the cost measurement; the removal of
   the worktree.

## Outcome

Task doc with the steps and the numbers: `1744-rover-turn-slide-task.md`. Summary:

- **Cause:** the sim never read `steeringMaxAngleCurve`, so a TR-2L held its flat 20 degree `steeringCurve` at 10 m/s. Full lock needs about 1.3 g of sideways grip against 0.8 g.
- **Fix:** the speed cap is parsed (`WheelSpec.SteeringMaxAngleCurve`) and applied in `ContactElement.SteerLimitRadians`. Parts without the curve are unchanged.
- **Crater Crawler, runway, 10 m/s, full steer:** steer 20.00 to 7.07 degrees, yaw -28.65 to -22.10 deg/s, against an outer-axle Ackermann of 23.6 deg/s (the main run's 53.0 is at 20 degrees). Sustained lateral 0.33 g. No sign flips, no tipping.
- **Ackermann applicability:** the craft has five steered axles, three ahead of the centre of mass turning one way and two behind turning the other. A two-group model does not fit (the middle axles scrub), so the check uses the outer two axles as the bicycle; yaw is within 6 % of it.
- **Tests:** `RoverTurnYawTests` (replaces the synthetic rig), `SteerSpeedCapTests`. Quick tier: two Passed! lines (Data 1352/1352, Sim 6205 passed, 1 skipped). Install-backed wheel, rover, tyre, steer and ground classes: 250/250.
- **Warnings:** 0 for `Periapsis.sln` and the Godot project.
- **Cost:** 2.09 ms per step on main against 2.31 ms on the branch (three alternating runs each, whole step, different scenarios). Not a clean solve-cost measure; it is within about 10 % and noisy.
- **Not verified:** the full suite (orchestrator), a harness run of the owner's `testrover.craft`, runway runs at 20 and 30 m/s, the grass case, and the roverWheelM1 steering curve. The docs/21 values are `[P]`.
