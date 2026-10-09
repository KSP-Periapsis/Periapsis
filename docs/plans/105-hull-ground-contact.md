# 105-hull-ground-contact.md — A craft with gear or legs has a solid hull

**Status:** DONE (2026-10-10). Craft with any wheel or leg part are held by their wheels, legs and up to 26 hull
points; a hull hit faster than 1 m/s runs the impact cascade. Craft with neither keep the legacy hold.
**Branch:** `105-hull-wheel-pad-explosion`
**Fixes:** known-bugs "Craft resting on its hull plus one wheel explodes on the pad". Picks up backlog stub
`backlog/hull-ground-contact.md` for craft that carry wheels or legs (deployed or not).

## Goal

A craft that has wheels or legs rests on its hull wherever the hull touches the ground: a rocket that tips over lies on
its side and stays there, nothing sinks through the pad or the terrain, and a hull touch at walking pace breaks nothing.

## Problem

Re-measured live on `main` (harness-built craft: `mk1pod_v2`, `fuelTank`, `liquidEngine`, two `landingLeg1`
(retracted at launch), two `solarPanels4`, one `SmallGearBay` on one side; `EditorBuildTestCraft(..., sideGear:
"SmallGearBay")`, launched on the pad):

| t | tilt | note |
|---|---|---|
| 0 s | 0.6° | resting on the engine bell and one wheel |
| 1.0 s | 41° | tipping, landed |
| 2.0 s | 158° | upside down, not landed |
| 4.0 s | 130° | CoM 3.49 m **below** the contact surface (`DescribeImpact`), 2 m/s ground speed |

A real craft pivoting on its engine would come to rest on its side near 90°. It passed through the deck instead. The
original report (2026-10-06, owner's craft, gone from the saves) had the same start and ended destroyed by 79–242 m/s
"impacts" from rest.

**Cause.** A craft with any wheel or leg is held by `GroundContactDynamics` (plan 068), whose only supports are those
elements. The rest of the craft has no ground contact at all: `TryApplyGroundContact` merely checks whether the rigid
parts are below the surface (`rigidTouch`) and, if so, runs plan 062's impact cascade with the craft's velocity. Nothing
pushes the hull out, so a craft that tips past its wheel goes through the ground, and the cascade reads its fall (and
the solver's correction) as impacts.

## Solution

1. **Hull points.** When the contact elements are (re)built, derive hull points from the rigid parts' boxes (plan 095's
   box rule: drag-cube box per part, rotated with the part; wheels, legs and launch clamps excluded): for a fixed set of
   directions (the 26 cube directions, face/edge/corner), the box corner of all rigid parts that reaches farthest in
   that direction. De-duplicated, that is at most 26 points per craft, the craft's extreme corners, in the vessel frame
   relative to the CoM.
2. **Hull contact in the solver.** `GroundContactDynamics.Step` takes the hull points (optional, with their own
   persistent state for the friction anchor). Each is a push-only contact cast along the ground's down (radial, in the
   ground frame) from a fixed lift above the point, so a point already below the ground still finds it. Force: a stiff
   spring on the penetration plus critical damping, capped like the bottom-out stop (`MaxStiffness`, `MaxDamping`,
   `MaxDepenetrationSpeed`); planted friction with μ = 0.5 [H] (the leg path). Cast once per outer step and cached as a
   plane, as elements are, and only for points that could reach the ground this step.
3. **Session.** The contact path is used whenever the craft has a wheel or leg part, deployed or not (hull points carry
   it when every element is retracted). `rigidTouch` is replaced by the solver's peak hull closing speed: the cascade
   runs when a hull point hits the ground faster than `HullImpactCheckSpeedMetresPerSecond` (1 m/s). Hull contacts
   count as loaded contacts for the landed dwell. The probe-range check includes hull points.
4. Rockets with no wheel or leg keep the legacy upright hold (out of scope; noted in Future).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Physics/GroundContactDynamics.cs` | Modify | Hull points and their contact |
| `sim/Physics/VesselCollisionShape.cs` | Modify | Box corners / support points helper (next to the plan 095 box rule) |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Build hull points; use them; cascade trigger; path selection |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `EditorBuildTestCraft(sideGear)` (added during investigation); hull readout in `DescribeContacts` |
| `tests/Periapsis.Sim.Tests/HullContact105Tests.cs` | New | Solver and session tests |

## Verification

- **Unit (solver):** a box with only hull points dropped 0.5 m onto a flat plane rests with its lowest corner within
  0.01 m of the plane, speed < 1 mm/s after 3 s, and never bounces above its drop height. A tall box started at 30° tilt
  about a bottom edge falls to rest on its side (tilt 85–95°) and stays below 95°. On a 10° slope it does not slide
  (μ 0.5).
- **Unit (session):** a craft with one deployed wheel and a hull, spawned upright on a pad deck with a lateral nudge,
  ends at rest, not crashed, CoM above the deck.
- **Live (harness):** the hull-and-wheel craft above on the pad: settles within 10 s at a tilt ≤ 100°, CoM above the
  contact, not crashed, all 8 parts intact, largest recorded impact < 5 m/s. Stock `Kerbal X` on the pad unchanged
  (legacy path). Owner's `rover.craft` (save `test`) `DriveRunway(30)`: speed and grazes as before. Solve time
  (`LastContactSolveMilliseconds`) under 1 ms for both.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Stiff hull contact destabilises the explicit integrator | High | Caps already used by the bottom-out stop; unit test for no energy gain |
| A rover's body touching on a bump now pushes instead of grazing | Medium | Intended; the rover drive check guards against regressions |
| Hull points are a coarse convex outline (26 directions) | Low | Good enough to lie on a side; a concave craft may rest slightly off |

## Future Enhancements

1. Hull contact for craft with no wheel or leg (a toppled rocket, a lander without legs).
2. Lift plan 072c's "gear is carrying load" refusal, so belly landing works by choice.

## Outcome

- Solver tests (`HullContact105Tests`, 10): 1 m cube dropped 0.5 m rests 0.33 mm into the plane, 0 mm/s after 3 s,
  peak rebound 0.019 m; 1×4×1 box tipped 30° falls to 90.00° (max 90.12°) and stops; 10° slope drift 2.75 mm in 5 s;
  a point starting 2 m underground leaves at ≤ 0.98 m/s and settles; session hull-plus-leg craft nudged at 0.3 m/s ends
  at rest, landed, not crashed. `dotnet test`: Data 702/702, Sim 1810/1810.
- Found during implementation: a corner contact on a lever arm needs the effective mass `1/(1/m + r²/I)` in the
  stiffness, damping and depenetration limits (a plain mass share launched a tilted box at 80 m/s). A clamp release left
  the craft with a stale orbital velocity that the old landed hold had hidden; `SplitAtParts` now gives a landed piece
  the surface velocity.
- Live:
  - the harness hull-and-wheel craft on the pad: upright and still for 12 s on 4 hull points under the engine, CoM above
    the deck, not crashed, 8 of 8 parts (before: 158° tilt at 2 s, CoM 3.49 m below the contact);
  - stock `Kerbal X` (it carries legs, so it is now on the contact path, 19 hull points): released at zero throttle,
    moves 0.014 m, tilt 0.00° for 10 s;
  - owner's `rover.craft`, `DriveRunway(40)`: 178.4 m, 7.5 m/s peak, 0 grazes (before: 176.7 m, 7.5 m/s); contact
    solve 0.446 ms mean (was 0.137), one 18.8 ms peak frame;
  - stock `Aeris 4A` on the runway: 3/3 gear loaded, 0 hull points in contact, tilt 0.71° steady.
- Not done live: a tip-over onto the side (covered by the solver test, not seen on screen).
