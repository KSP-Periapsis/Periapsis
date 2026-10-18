# 297-aeris-pitch-trim.md — A part's mass sits at its `CoMOffset`; the stock plane is stable at every fuel level

**Status:** DONE (2026-10-16). Three owner measurements still open (see Outcome). **Fixes:** known-bugs "`Aeris 4A` pitch trim: strong nose-down where the reference only oscillates gently" (partly: see Open) and "Body lift per shape: refit in plan 239, Aeris recheck pending" (the recheck is the table below).
**Branch:** `297-aeris-pitch-trim`

## Problem

Plan 233 moved every wing's lift to its `CoLOffset` but left the wing's mass at the part origin ("`CoMOffset` not applied"). Wing parts declare `CoMOffset` equal to `CoLOffset` (up to 1.2 m), so the sim put the lift behind the wing's own mass by that distance. For the stock `Aeris 4A` that left the plane nearly neutral in pitch (centre of lift within centimetres of the centre of mass) and fuel-dependent: draining fuel moved the centre of mass aft and the sign of the slope flipped.

## Re-measure (before any change, HEAD `8beb9d34`, after plans 278/281/282)

Headless: `AerisPitchTrim297Tests` (gear up, 5.8 km, level, prograde; pitch moment about the centre of mass, nose up positive, kN.m per degree of AoA; stable = negative). Same numbers as the 2026-10-14 entry, so plans 278, 281 and 282 did not change the bug.

| Fuel | 300 m/s slope | 1,050 m/s slope | M(0) at 300 / 1,050 m/s |
|---|---|---|---|
| 100 % | +0.3 | +2.6 | -9.3 / -63 kN.m |
| 50 % | +2.8 | +20.3 | -6.9 / -46 |
| 10 % | +6.5 | +46.7 | -3.2 / -21 |

(entry: +6.5 / +47 at 10 %, -10.8 at AoA 0. Matches.) Hands off, SAS off, throttle 0, 300 m/s, 5.8 km: at 100 % fuel from AoA 0 the plane noses down and tumbles through -40 deg at 7 s and -105 deg at 9 s; at 10 % fuel from AoA 3 it diverges to +100 deg in 3 s.

Per-surface lift against the reference (`OBS-2026-10-11` section 4.3; 160 m/s, AoA 7, 500 m): ours / reference = `deltaWing` 1.032, `structuralWing` 1.032, `R8winglet` 1.036, `elevon2` 1.032, `StandardCtrlSrf` 1.032. So the entry's suspicion (canards out-pitching delta wings through a wrong lift magnitude) is refuted: every wing type is within 3.6 % and the error is one common factor. The cause is the lever arm: per-part moments at AoA +/-4 degrees showed each wing's lift acting about 1.3 to 4 m from the centre of mass while its mass sat at the origin.

## Fix

`CraftAssemblyPart.CoMOffset` (part axes, read from the part config by `DragOcclusion.ReadCentreOfMassOffset`) and `MassPoint` = origin + `LocalPose.Rotation.Rotate(offset)` in the assembly frame. `ComputeCom`, `World.ComputeComLocal` and `MomentOfInertia` weight the mass point. Frame check: the CoP/CoL path takes the offset through `AssemblyToBodyPosition` then the part's body rotation, which equals the assembly-frame `q.Rotate(offset)` then `AssemblyToBodyPosition`, so mass and lift use the same convention. Saves write `comOffset` on a part, loads read it (so a loaded vessel keeps its centre of mass); docking keeps it. Part origins stay the geometry for everything else (wheels, colliders, lever arms about the CoM).

## After

| Fuel | 300 m/s slope | 1,050 m/s slope | M(0) at 300 / 1,050 m/s |
|---|---|---|---|
| 100 % | -18.4 | -131 | -28 / -194 |
| 50 % | -22.4 | -160 | -32 / -222 |
| 10 % | -28.5 | -202 | -38 / -264 |

Stable at all three fuel levels and both speeds (the reference "stays stable full and empty", owner). Centre of mass moves forward 0.54 m at full fuel (assembly Z -3.11 to -2.58 m), 0.92 m at 10 %; inertia 149,900 to 133,000 kg.m2. Hands off, same start: AoA settles to -1.3 deg within 2 s at 100 % fuel (start 0 or 3 deg) and -1.2 deg at 10 % fuel, damped, no tumble.

Tests: `AerisPitchTrim297Tests` (5): mass-point arithmetic by hand (CoM and inertia of two parts), stable slope at 100 / 50 / 10 % fuel and 300 / 1,050 m/s, hands-off AoA stays inside +/-12 deg for 12 s, per-surface lift within 5 % of the reference, plus a printed moment table. Full `dotnet test Periapsis.sln` with the install: Data 996, Sim 2,785, all pass.

## Open

- The nose-down moment at AoA 0 is larger (-28 kN.m at 300 m/s), so the stock plane needs back stick or trim to hold altitude, and the trim AoA without stick is -1.3 deg. The reference is only described as "needs small corrections". No reference pitch moment, trim AoA or centre of mass exists in `docs/`, so whether ours is too stiff cannot be told. **Measurement that decides it** (owner, in the original game or the reconstruction): the stock `Aeris 4A`, gear up, 5.8 km, 300 m/s, full fuel: (a) the centre of mass in craft coordinates, (b) the neutral-stick AoA it settles to with throttle 0 and SAS off, (c) the pitch period of the short oscillation after a stick tap. Add 1,050 m/s for (b) if easy.
- (Editor snapshot centre of mass: done in plan 303.)

## Outcome

**Owner measurements still needed** (stock `Aeris 4A`, gear up, 5.8 km, 300 m/s, full fuel; original game or reconstruction): (1) the centre of mass in craft coordinates; (2) the neutral-stick AoA it settles to with throttle 0 and SAS off (ours: -1.3 deg); (3) the period of the short pitch oscillation after a stick tap (ours: about 2.2 s at 300 m/s, 0.8 s at 1,050 m/s, from slope and inertia). Add (2) at 1,050 m/s if easy.

**Centre-of-mass shift by craft** (`Centre_of_mass_shift_by_craft`): `Aeris 4A` 15 of 40 parts carry a `CoMOffset`, CoM moves 0.5504 m (assembly Z); Kerbal X 15 of 73 parts, CoM moves 0.0008 m (offsets cancel left and right). Other craft are unchanged unless they carry wings.


**Godot regression** (worktree build, temp output dirs, `PERIAPSIS_KSP_INSTALL` set; all exit 0). Against plan 281 / plan 263:

| Scenario | Now | Before | Explanation |
|---|---|---|---|
| `launch` (Kerbal X, 30 s) | 3895.4951 m, 264.8435 m/s | 3895.4963 / 264.8435 (281); 3895.4942 / 264.8431 (HEAD before 281) | 1.2 mm; Kerbal X CoM moves 0.8 mm (15 of 73 parts carry the offset, left and right cancel) |
| `contacts` pad (Kerbal X) | contact radius 600077.4921 m, 0 wheels | 600077.4929 m (263) | 0.8 mm, the same CoM shift |
| `turns` (Aeris, orbit) | yaw +0.7707, roll +4.2735, pitch +0.7608 | +0.6976, +3.8593, +0.689 (281) | all pass; +10 % each: inertia fell 150 to 133 t.m2 (-11 %) with the same wheel torque |
| `contacts` runway (Aeris, settle 2 s) | mains 84.0 / 84.1 kN, nose 20.7 kN, total 188,890 N; contact radius 600067.509 m | mains 94.5 / 94.3, nose 0 at 2 s (263) | CoM 0.55 m nearer the nose moves about 20 kN onto the nose wheel (104 kN.m over a 5 m wheelbase); total unchanged; the nose wheel is also in contact by 2 s |
| runway roll, no stick, ground speed every 5 s | 23.6 72.4 130.4 201.9 298.4 m/s (headless sim, `Runway_roll_speed_by_time`) | identical on HEAD (same test with the sim change stashed) | no rotation without stick, so the roll is unchanged; Godot reads 298.35 m/s at 27 s, plan 263 201.8 at 22 s, consistent |
| `wheels` (Aeris, 8 s yaw) | nose turns +109.07 deg, hinge +23.562 | +78.38, +23.562 (281) | passes (gear gap -0.0455 m, spin ratios 1.0008 to 1.0035); nose swings more because the nose wheel now carries 20.7 kN instead of about 5 kN, so it steers harder |
| `ascent` (Kerbal X to orbit) | Done at t=197.5 s: apoapsis 113,698 m, periapsis 73,133 m | 113,697.8 x 73,135.6 m (281) | periapsis -2.6 m (0.004 %), apoapsis equal; the scripted pilot is closed-loop, so a 0.8 mm CoM shift moves the result by metres, not by a trend. The run's process was still running its post-"Done" coast at the time of writing; the scenario reached its pass state |

**Update 2026-10-19 (plan 355).** The owner's picture of the original's editor gave the centre of mass and centre of lift (agree with this plan's to about 0.1 m), and the stick-centred nosedive was assist's proportional hold, not the airframe: `docs/plans/355-plane-handling.md`. The three measurements asked for above are replaced by one (assist off, neutral-stick AoA and oscillation period).
