# 341 - Wheel spin and suspension, moon ground against the drawn ground, every body rotates, boarding

**Status:** DONE for items 1 to 3 and the rotation code of item 4; item 4's other-body periods and item 5's jump are not reproduced (below). Branch `341-wheels-suspension-spin`. Godot head and shared `sim/`, `data/` (Unity frozen).

## 1. Wheel spin: each wheel its own rate, with inertia

**Cause of "3 of 4 spin, a different one each time".** The spin angle only advanced for a wheel whose contact was in the loaded state that step, and the springs (item 2) were so stiff that one wheel of four was almost always off the ground, a different one as the body rocked.

**Fix.** `WheelState.SpinRateRadiansPerSecond` and `WheelSpin.Advance` (`sim/Physics/WheelSuspension.cs`): in contact the rate comes up to the wheel's own ground rate with a 0.12 s time constant (`GripSeconds` [H]); in the air it keeps its rate and loses it with a 4 s constant (`CoastSeconds` [H]). The ground rate is read at the wheel's own point (velocity plus turn rate x anchor), so a turn gives inner and outer wheels their own rates. A craft out of probe range coasts its wheels too (`CoastWheelSpin`).

**Numbers** (`Every_wheel_spins_with_the_ground`, install rover, 5 s at speed): spin advance of each of the four wheels against distance rolled / radius: moon (10, 20) 40.59 rad against 41.33, moon (45, -60) 36.52 against 37.21, home (-0.5, -74.7) 241.0 to 241.1 against 244.6 (all within 1.5 %); all four wheels spin.

## 2. Suspension: the spring and damper from the part config, sized to the weight they carry

**Where the config was lost.** Nothing was ignored: `springRatio`, `damperRatio` and `suspensionDistance` reach the contact element. The rule (plan 068 section D) scaled the spring by the part's **rated** load (`maximumLoad`, 10 t for the M1 wheel): 763 kN/m for a wheel that carries 250 kg, a 3 mm sag in 200 mm of travel. On ground that is not flat to the millimetre a four-wheel craft rests on three.

**Fix.** The spring is `springRatio x weightShare / travel / SagConstant` (`WheelSuspension.LoadSpringConstant`, `SagConstant` 8 [H]) so a wheel sags by `8 / springRatio` of its travel at the weight it carries and the local gravity (the M1, ratio 28: 29 %; a ratio-144 free wheel: 6 %), never stiffer than the rated-load spring. The damper is `damperRatio x critical damping` of that spring. `GroundContactDynamics.Step` takes the body's surface gravity (`springReferenceAcceleration`, from `mu / r^2`) and applies the rule per substep; `ContactElement` carries `SpringRatio` and `DamperRatio`.

**Traction control** (new, needed once the springs are soft). Full throttle on the moon stood the rover on its tail (front wheels in the air, pitch 24 degrees): drive force below the centre of mass pitches the craft up and 1.6 m/s2 gravity cannot hold it. `GroundContactDynamics.TractionLimit` scales the drive by the share of the wheel load the leading wheels carry: full above 16 %, none at 7 % (`LeadLoadFullDriveShare`, `LeadLoadNoDriveShare` [H]); the shares shrink to nothing between a 20 degree slope and a 45 degree one (the weight moves back by itself on a climb: without that exemption the 45 degree climb tests of plan 333 failed). Springs of landing legs (`WheelKind.Leg`) keep the rated-load rule: the lander test of plan 068 rocks with soft legs.

**Numbers** (`RoverSuspension341Tests`, the install's Prospector Rover, 4 wheels, real terrain, 12 s at full throttle; "4 in contact" is the share of steps with all four wheels touching):

| Place | Before: rest, driving | After: rest, driving | Compression at rest, driving (m) | Top speed after |
|---|---|---|---|---|
| moon (10, 20) | 90 %, 0.2 % (wheels 1, 2 never down, wheelie) | 100 %, 100 % | 0.030-0.084, 0.004-0.107 | 4.9 m/s |
| moon (45, -60) | 1 %, 0.2 % | 100 %, 100 % | 0.029-0.085, 0.002-0.108 | 4.4 |
| moon (-30, 100) | n/a, 1.7 % | 100 %, 100 % | 0.035-0.077, 0.010-0.101 | 6.2 |
| home (-0.5, -74.7) | compression 3-5 mm | 100 %, 100 % | 0.035-0.080, 0.012-0.101 | 26.0 |
| home (-0.3, -74.8) | | 100 %, 100 % | 0.037-0.077, 0.013-0.100 | 27.3 |
| home (0.1, -74.6) | | 100 %, 100 % | 0.037-0.078, 0.013-0.100 | 27.1 |

No suspension bottoms out. The moon top speed was 7.4 to 7.9 m/s before, but on two wheels with the rover on its tail; the traction control now trades some acceleration for keeping all four down. At home this rig reaches 26 to 27 m/s at 12 s, within 10 % of the 28.0 the stiff springs gave at the same spot.

## 3. Moon: the ground a craft rests on against the drawn ground

**Measured** (new harness scenario `rover-terrain`, `-rt-body moon -rt-lat 10 -rt-lon 20`, five points under the rover per frame; a ray cast straight down through the triangles the head uploaded against the sim's contact radius): the gap was a steady **0.27 m** (median; 0.30 m largest while driving), the mesh above the surface the wheels rest on, and the quadtree level under the craft was **7**, not 12. Offline (`Mesh_against_sampler_gap_per_level`): gap median 0.22 m at level 6, 0.017 m at 8, 0.001 m at 10 and 0.000 m at 12 on the moon. Not the cause: a sea-level floor in `ContactRadius` (the moon's map has no point below zero: 0 of 2,520), detail added to one of the two (the procedural relief is registered for the home body only).

**Cause.** The quadtree measured the camera's distance to chunk centres that sit on the sea-level sphere. The craft's ground at (10, 20) is 2.17 km above that sphere, so the camera was never close enough to refine below level 7 (about 80 m between vertices). The home body's site is under 100 m, which is why plan 337's check (home, low ground) found 0.000 m.

**Fix** (`TerrainNodes.LodCamera`): the camera the level of detail is chosen from is moved radially down by the ground's height under it (never up: sea floors keep their behaviour). Measured, same run: gap median **0.0002 m**, 95th 0.0005, largest 0.0008 (driving) and 0.0006 (rest); level at the craft **12**; held to 0.3 m. Home (-0.5, -74.7) for comparison: median 0.0004 m, level 12.

## 4. Every body rotates with its period

The sim and the head already rotate any body that has `rotPeriod` (surface velocity, landed carry, orbit and surface frames, the drawn node, the map, time warp all read `BodyRecord.RotationPeriod`). What was missing was data: `StockBodyConfigGenerator` wrote the home body's period by name only.

- `StockBodyConfigGenerator.RotationPeriods`: one table, name, period, **source**; a body with a row spins, a body without one does not. Only the home body has a row (the interactive scene's own 6 h; `docs/15` does not decode rotation).
- **Source probe** (short, as asked): the 17 `CelestialBody` objects of `sharedassets9.assets` were scanned for any double or float near the home period, its angular rate or per-degree rate, and for integer-valued doubles in the object's first 400 bytes. Only radius (+108 or +112), a constant 1000 and two flag-like values show; no per-body period field. (A double 21600 appears 2,424 bytes into the home body's object but nothing comparable in the others, so it is not a field of this object.) **Owner measurement needed: one sidereal day per body**, as an observation record; add a row with the record as its source and the body turns everywhere with no other change. Recorded in `known-bugs.md`.
- Knock-on checked with a synthetic spinning moon (`BodyRotation341Tests`, periods 3600 s and 138,984 s): a rover parked on it keeps the surface speed at 0.0000 m/s with inertial speed 316.36 and 8.19 m/s (equal to omega r cos(lat)), body-fixed drift 0.013 m and 0.000 m in 60 s; under 100x warp for 800 s it stays put (drift 0.000 m); the drawn rotation over 10 s is 0.017453 rad (expected 0.017453). A fast spin tilts the effective down (7 degrees at 25 degrees latitude for 3600 s): a free-wheeling rover then rolls away like on any hill (13 m/s after 60 s, 417 m), so the test parks it with the brake.

## 5. Boarding a landed craft (reported: the craft jumps)

**Not reproduced.** Measured around `GoEva` and `Board` (sim test `BoardingJump341Tests`: Prospector Rover on the moon and at home, Aeris 4A, Crater Crawler; harness `rover-terrain -rt-board 1 -site runway`, the rover on the real runway with the facility collision): the craft's radius changes by at most **2.3 mm**, vertical speed relative to the ground at most 0.096 m/s for one frame (the first frame reads the terrain plane before the facility surface report, a 4.6 cm change of the *reference*, not of the craft); mass 1,253.5 kg before and after (the crew is inside the inventory); the wheel states survive the switch (compressions in the first frame after boarding equal the resting ones). Boarding from a rocket on its tail (Kerbal X, Kerbal 1, the Two-Stage Lander) could not be tried: the person leaves the pod 3 m up and is killed or drifts off before boarding (the test reads "nobody to board" / "moving too fast"). What is left to look at is the launch clamps: `SwitchControlTo` removes every clamp fixture, so a craft that stood on clamps drops onto its own feet; not measured here. The measurements stay as regression checks.

## Verification

See the task doc. Not done: Unity (frozen); other-body periods (need the owner's measurements); a pad craft boarding; a visual comparison of the suspension in the head (the numbers carry it).
