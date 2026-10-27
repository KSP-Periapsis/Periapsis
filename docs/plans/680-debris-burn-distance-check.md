# 680: why the CPU Test 600 reference launch moved from 2585.19 to 2551.73 m with plan 677

**Status:** done. Investigation only, no code change. Follows plans 662 and 677.

| Build | CPU Test 600, stage every 2 s |
|---|---|
| main before 677 | 2585.19 m, 114.64 m/s |
| main with 677 | 2551.73 m, 112.52 m/s |

**Method.** A temporary per-step trace (not committed) in `MaintainNearbyPhysics`: the primary's radius, speed, mass and the velocity and position change the vessel-vessel collisions gave it, and for every unpacked piece its burning flag, distance, relative speed along the up axis, attitude, turning rate and mass. Two runs of the same harness launch, one as 677 and one with the debris burn switched off (the old behaviour; a temporary environment switch in `StepDebrisInBubble`).

**Finding: legitimate.** The primary is not changed by anything but collisions.
- Mass of the primary at every sampled step is identical in the two runs (333962.3 kg at UT 11682.01, 146328.7 at 11690.01, 9647.4 at 11702.01): no lost or doubled propellant, no thrust change; the pieces draw from their own tanks.
- The speed of the primary is the same to 0.04 m/s until 11690.6; the two runs part only at the collisions. Sum of the velocity changes the collisions gave the primary: 0.22 m/s over 6 steps without the burn, 25.2 m/s (a sum of magnitudes, signs mixed) over 36 steps with it.
- The largest single hit is at UT 11690.62: 12.3 m/s off the primary's speed (215.56 to 203.94 m/s; 83 t). The piece that does it is the 37.5 t core stage dropped lit at the press of 11688. Its engine keeps burning (about 2 MN, 650 kg/s, 60 m/s^2 against the rocket's 9) and the unsteered piece tumbles: the air's torque spins it up from 1 to 8 rad/s in 0.4 s, it sweeps through 180 degrees and, 12 m above the primary's centre, thrusts back at it at 51 m/s relative; a 37.5 t piece at 51 m/s against 83 t gives about 12 to 16 m/s, which is what the collision gives. Four 15.5 t radial boosters of the next tier, burning 9.4 m beside the stack, add 2.7 m/s at 11690.64.
- Earlier tiers (2.7 t boosters, 100 m/s^2) fly ahead of the stack, tumble the same way, and cause the smaller hits (1.7 m/s at 11688.77).
- Without the burn the same pieces fall back past the stack at 4 to 11 m/s and graze it (plan 662: 0.09 m/s).

The result is 1.3 % in altitude and 1.8 % in vertical speed from the old figure, inside the owner's 10 %. `[H]` that a lit unsteered stage tumbles this fast: the only torque on a piece is the aerodynamic one (no thrust-offset torque, plan 677); the turning is the same model as the debris of plan 608, now with a faster airspeed because the piece is thrusting.

**References:** CPU Test 600 2551.73 m (112.52 m/s, stage 1, 35 parts); Kerbal X 3896.50 m unchanged. `tools/bench/README.md` and `docs/plans/orchestrator-guide.md` §8 name this plan.
