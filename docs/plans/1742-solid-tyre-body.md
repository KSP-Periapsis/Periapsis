# 1742-solid-tyre-body.md — a rolled rover rests on its tyre, not through the cast

**Status:** implemented on branch `1742-solid-tyre-body` (uncommitted, 2026-11-17); see the task doc for the checks. Not merged.
**Branch:** `1742-solid-tyre-body`
**Fixes:** nothing in known-bugs on this symptom.

## Problem

A wheel's contact is a set of casts along its suspension axis from its anchor (plan 341, 1737). Upright, the spring carries the wheel and the cast
finds the ground under the tyre. Once a rover is rolled (on its side, upside down, or on a steep lean), the cast line is no longer the tyre's lowest
point: the rest of the craft is the only solid body on the ground, and the wheels are left out of the craft's hull, so a rolled tyre has nothing that
pushes back on it at its real lowest point. A broken wheel had no solid geometry on the ground at all, and the centre cast could sit a metre outside the
tyre (TR-2L: the part's origin is 0.5 m beyond the outer face).

## Decisions

1. **The tyre is a solid body in the hull.** `Data.Parts.TyreFaces.RimPoints` takes the support points at or beyond 0.85 of the wheel radius from the
   spin axle (the same points that give the faces of plan 1737). They are appended to the craft's hull points (`DemoFreePlaySession.AddTyreBodyPoints`,
   and the left craft's hull through `TyreBodyPoints`), each tagged with its wheel's part id. A broken wheel keeps its body; a retracted wheel has none.
   For a rover with four wheels that is 404 points (about 101 a wheel).
2. **Each wheel's tyre body takes part only when the wheel is tilted or airborne.** `GroundContactDynamics.TyreBodyWeights`: weight = tilt times
   suspension. The tilt is the suspension axis against the local down: 0 at 30 degrees and under, 1 from 40 degrees. The suspension term is 1 when the
   wheel is airborne and falls to 0 over 1 cm of compression, so the spring hands over to the body without a step. Points of the craft's own hull and of
   a broken wheel's tyre weigh 1 (a broken wheel's tyre is always on). Upright, the spring carries every wheel as before.
3. **A weight-0 tyre point is not cast.** Hull planes are cast once per outer step (as before); a point of weight 0 is never read by the force, so its
   plane is skipped. `HullPlaneCache` keys its reuse on which points are active, so a cast made without a point is not reused once that point is needed.
   This is what keeps the upright cost near the baseline (see the Outcome).
4. **The centre cast is at the tyre's centre.** The centre candidate starts at the midpoint of the tyre's two faces along the axle (`TyreCentreMetres`),
   not at the part's origin. The direction of the cast is unchanged.
5. **The shoulder contact stays a pick (plan 1737), not a blend.** The plan's first design was a continuous blend of the three candidates (weights rising
   with the shoulder's depth over 2 cm, contact point, normal and depth as weighted means). It was refuted, see "Refuted: the continuous blend" below.

## Refuted: the continuous blend

The owner's brief for this plan was a contact that does not switch between candidates, because a pick switches the point, and the damper's closing speed
with it, in one step. Measured on the install's Prospector Rover (`RoverSuspension341Tests.Report_rover_contacts`, which requires all four wheels in contact
at least 95 % of the time while driving 12 s at full throttle; and `LeftCraftWheels607Tests`, a parked rover on a slope with its brakes on, which must not
creep more than 0.15 m):

| Variant | moon 10,20 | moon -30,100 | moon 45,-60 | braked slope creep | ReleasedFromLean |
|---|---|---|---|---|---|
| Pick (1737 rule, centre cast at the tyre's centre, tyre body on) | pass | pass | pass | pass | pass |
| Continuous blend (point, normal and depth), default | fail | fail | fail | fail | pass |
| Blend, normal taken from the deepest candidate (the "use the deepest normal" idea) | 72.3 % fail | 74.2 % fail | 65.2 % fail | pass | pass |
| Blend, shares gated by axle tilt (3 to 10 degrees) | 92.7 % fail | pass | 82.3 % fail | 0.219 m fail | pass |

Driving percentages are four-wheel contact while driving; the 95 % line is the test. The normal is not the cause: the blended point is (with the normal
from the deepest candidate, the moon cases still fail). The blended point moves the contact point of the front wheels, and their drive with it; their
contact is 72 to 92 % of the drive, so they are out of contact for 8 to 35 % of it. The gate on axle tilt does not help either: the moon 10,20 and 45,-60
cases and the slope still fail, so the trouble is not confined to a leaned wheel. The default blend row's slope creep (0.177 m) and its three moon
failures are the owner's numbers from the same branch before this check.

`ReleasedFromLean_NeverGainsHeight` passes under the pick as well (both 20 and 30 degrees). A probe of the centre of mass over 300 steps from 2 to 180
degrees gave a maximum gain of -0.0004 to -0.0020 m (never above the start) and a peak upward velocity of 0.02 to 0.27 m/s under the pick, against
0.03 to 0.27 m/s under the blend. So the blend was not what made that test pass.

## Outcome

Numbers are from the install's Prospector Rover on the home runway (`-0.5,-74.7`, flat), two trees run alternately: this branch and `origin/main`
(55e6299b). The machine is shared with other agents: identical builds differ by up to about 15 % in the cost numbers, so each pair is shown.

**Targeted tests (branch):** `LeftCraftWheels607Tests`, `RoverSuspension341Tests` (incl. the moon and home `Report_rover_contacts` cases),
`TyreShoulderContactTests` (lean sag, `ReleasedFromLean_NeverGainsHeight`, `RolledRover_TyreBody_*`, `BrokenWheel_KeepsItsTyreBody`): 27 of 27 passed.
With the hull tests (`GroundContactDynamicsTests`, `HullContact105Tests`, `HullRoofLedge149Tests`): 60 of 60 passed. Install-backed wheel, rover, tyre, leg,
ground and hull classes (filter over the Sim tests): 501 passed, 0 failed, 1 skipped (502).

**Upright driving vs `origin/main`:**

| Measure | branch | origin/main | difference |
|---|---|---|---|
| Speed at 4 s, full throttle | 10.196 m/s | 10.179 m/s | +0.17 % |
| Speed at 8 s | 18.607 m/s | 18.596 m/s | +0.06 % |
| Speed at 12 s | 24.483 m/s | 24.464 m/s | +0.08 % |
| Time to 10 m/s | 3.94 s | 3.94 s | 0 |
| Distance in 12 s (speed integrated) | 165.96 m | 165.83 m | +0.08 % |
| Turn, 0.5 throttle and full steer, 6 s: heading change | 92.34 deg (15.39 deg/s) | 92.20 deg (15.37 deg/s) | +0.15 % |
| Mean speed in that turn | 24.19 m/s | 24.18 m/s | +0.05 % |
| Brake from 13.59 m/s (branch) / 13.49 m/s (main): stop distance | 14.21 m | 13.94 m | +1.9 % |
| Stop distance scaled by (speed)^2 | 0.0769 m per (m/s)^2 | 0.0766 m per (m/s)^2 | +0.4 % |
| Braking time | 2.10 s | 2.08 s | +1 % |

The brake's entry speed differs by 0.8 % because the run-up is sampled at a different step; the scaled figure removes that. All of them are within 2 %.
The turn heading includes the planet's turn over the 6 s (about 0.1 deg), the same on both trees.

**Cost (contact solve, `LastContactSolveMilliseconds`, mean over the steps that ran a solve, 600 steps rest and 600 steps driving per run):**

| Run | origin/main rest / drive (ms) | branch rest / drive (ms) |
|---|---|---|
| 1 | 0.841 / 0.680 | 1.042 / 0.731 |
| 2 | 0.842 / 0.720 | 1.066 / 0.772 |
| 3 | 0.930 / 0.728 | 1.006 / 0.750 |
| **mean** | **0.871 / 0.710** | **1.038 / 0.751** |

So the solve costs about **+0.17 ms (+19 %) at rest** and **+0.04 ms (+6 %) driving** more than `origin/main`. Before the weight-0 skip (decision 3) the
branch cost 10.5 ms at rest and 14.1 ms driving (1 run each, same fixture): every tyre point was cast every outer step. The skip brought it to the
figures above. The remaining cost is the 404 tyre points that every substep walks (`HullContacts` and `Summarise` loop over the whole hull). The lever
left is to thin the rim points (for example to about 40 a wheel: the sagitta of a 0.5 m rim at 40 points is about 1.5 mm, inside the 1 cm test),
which is not done here, because it changes the tyre body's accuracy and needs its own check.

**Not verified:**
- The harness screenshot of a rolled rover was not taken. The Godot harness has no scenario that rolls a rover, and the double-precision editor binary
  (`GODOT_BIN`) is not recorded anywhere in this worktree; locating it would mean searching outside the repository, which AGENTS.md forbids, and
  building the engine takes hours. The rolled rover is covered by `RolledRover_TyreBody_NoTyrePointDeeperThanOneCentimetre` (90, 135 and 180 degrees,
  all under 1 cm) in code, not by a picture.
- The moon driving under the pick was not printed as a percentage: it passes the 95 % test.
- The turn and brake numbers use the rover's own fixture; no other vehicle was driven.
- The driving comparison ran before the weight-0 skip (decision 3). The skip does not change any point of weight 0, and the targeted tests passed after it,
  but the six driving numbers were not measured again.
- The owner's "lift off while it rotates about its centre of mass" case (`TyreLiftOff1742Tests` in the owner's scratch folder) is not in the branch.

## Test

- `TyreShoulderContactTests`: the rolled rover's tyre body (3 cases), the released-from-lean height (2 cases), and the broken wheel's body (1 case).
- The existing install-backed suites named above for the upright and moon driving and the slope creep.
- Quick tier: `Periapsis.Data.Tests` 1346 of 1346; `Periapsis.Sim.Tests` 6197 passed, 0 failed, 1 skipped (`ModCompatibilityDocTests`), 6198 in total.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
