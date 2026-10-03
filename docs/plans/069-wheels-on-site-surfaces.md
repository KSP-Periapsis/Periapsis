# 069-wheels-on-site-surfaces.md — Wheels and legs stand on the runway and other site surfaces

**Status:** PLANNED (2026-10-03). Branch `069-wheels-on-site-surfaces` (not yet created). Awaiting approval.
Follows plan 068 (its Future 4, scoped to site ground surfaces).

## Goal

A rover drives the full length of the runway, over every section joint, without striking anything, and its
wheels visibly ride on the runway surface rather than on the terrain under or above it. The same holds for a
lander on any site surface that is drivable ground (runway, pad deck, aprons). Buildings, walls and roofs keep
their current behaviour.

## Problem

**Observed (manual test, 2026-10-03).** Driving down the runway, the rover strikes "something" at the next
section and loses parts.

**Measured with `PeriapsisHarness` (live loop, stock Prospector Rover):**
- At the joint between the threshold slab `col_End09_Mesh` and `col_Section4_Mesh`, an impact at **19.5 m/s**
  (the driving speed) destroyed the Illuminator and the Octagonal Strut. The user's own rover stopped at the
  same joint. Another run struck the `col_Section3_Mesh` joint at 18.8 m/s (Illuminator, 2 × command seat).
- The section tops are not at one height. Relative to the rover root along local up: End09 −1.08 m, Section4
  −0.65 m (a **0.43 m step up**); Section2 −2.64 m and Section3 −0.92 m elsewhere (1.7 m apart).

**Test craft (owner, 2026-10-03):** `rover.craft` in the `test` game (`Ships/SPH`): fuel-tank body, four
`roverWheel1`, 4.8 t. Launched on the runway it spawns upright on its wheels (all four loaded, CoM 1.03 m up).
**Baseline before 069:** full throttle held on the live loop, it covers ~250 m and is thrown over at the
End09 → Section4 joint (tilt 109°, airborne). This craft is the primary acceptance vehicle; launch it with
`PeriapsisHarness.Launch(<game folder>/Ships/SPH/rover.craft, "runway")`.

**Root cause.** Two independent gaps meet at every joint:
1. **The contact probe sees only terrain** (`sim/Physics/GroundProbe.cs`, plan 068): terrain heightfield plus the
   pad deck plane. Runway colliders exist only in Unity. Where a section's top is above the terrain, the wheels
   roll into the slab.
2. **Runway pieces are obstacles, not ground.** `FacilityCollisionBuilder.IsGroundSurfaceNode` tags only nodes
   named `*ground*` / `*crawlerway*` with `FacilityGroundSurface`. The rigid-sphere sweep in
   `VesselCollisionProbe` skips tagged colliders and treats everything else as a wall, so a section's front face
   is hit at full speed by the body's collision spheres (plan 062 cascade breaks parts).

Plan 068 added two mitigations that stay but do not fix this: wheel and leg spheres are left out of the sweep
(`GetFacilityCollisionSpheres`), and while resting on the suspension, rigid spheres are trimmed to stay 0.1 m
above the terrain. A 0.43 m step is far above that margin.

## Solution

### A. Site ground surfaces are drivable (Unity)
Extend the ground-surface tag to the runway's pieces and other drivable site slabs, so the rigid sweep stops
treating their edges as walls. Decide the rule from the site data, not by guessing names: list every collision
node of the site facilities with its name, bounds and up-facing area (a harness/editor dump), and tag nodes
whose collider is a mostly-horizontal slab of the runway, pad and apron families. Record the rule and the list
in the plan's Outcome. Buildings, walls and roofs stay obstacles.

### B. Per-element site-surface hits (Unity → sim)
Each frame, after the session step, `VesselCollisionProbe` (or a small sibling) raycasts **for each contact
element** from its anchor along its suspension axis (the `ContactReadout` already exposes anchor, axis, travel
and radius, vessel frame) against the **ground-tagged** site colliders only. Hits are reported to the session in
body-fixed coordinates: point, normal, element index. No hit is reported as "none"; "probe not running" stays
distinct from "nothing there", the same contract as `ReportSupportingSurface` (plan 044).

### C. The contact probe combines terrain with the reported surfaces (sim)
In `TryApplyGroundContact`, each element's probe becomes the nearest hit of: terrain, the pad deck plane (068),
and a plane through the element's last reported site hit (point + normal), valid for the next step only. This
plugs into the 068 per-outer-step plane cache unchanged: the cast that seeds the substep plane simply sees one
more surface. One frame of lag is the cost; at 25 m/s that is 0.5 m of travel, so the reported plane must also
be accepted when the element has moved off it — the hit is extended as a plane, exactly as the 068 cache already
assumes (Risk 1).

### D. Steps the wheel cannot see in time
A wheel reaches a step face before its downward ray crosses the edge. Make the element's ray lead the motion:
cast a second ray from a point displaced forward by `speed × frame time` (vessel frame, along the ground
velocity) and take the higher of the two hits. With A in place a missed edge costs a short climb, not an impact.

### E. Diagnostics
- `DescribeContacts` prints, per element, which surface supplied the hit (terrain / deck / site collider name).
- `PeriapsisHarness.DriveRunway()` drives the full strip from the threshold to the far end with the live loop
  (held input through the existing pitch pulse) and reports every joint crossed, the peak body pitch, and any
  impact — the acceptance run below.

## File Changes Summary

| File | Change |
|---|---|
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` | Ground-surface rule covers drivable site slabs (from the dump) |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` (or new `ContactSurfaceProbe.cs`) | Per-element raycasts against ground-tagged colliders; report to session |
| `sim/Presentation/DemoFreePlaySession.cs` | `ReportContactSurfaceHits(...)`; contact probe = nearest of terrain, deck, reported plane |
| `sim/Physics/GroundProbe.cs` | Nothing new expected (`PlaneGroundProbe` + `CombinedGroundProbe` already cover it) |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Surface source in `DescribeContacts`; `DriveRunway`; site collider dump |
| `tests/Periapsis.Sim.Tests/GroundContactSessionTests.cs` | Session cases below |
| `docs/plans/known-bugs.md` | Update the 036d/041 entry (runway now drivable); file anything the dump finds |

## Verification

### Session (sim)
- A reported site plane above the terrain lifts the rover onto it: ride height equals the 068 rest height above
  that plane.
- A reported plane below the terrain is ignored (nearest hit is the terrain).
- No report ("not running") leaves 068 behaviour unchanged; "nothing there" clears the previous plane.
- A step of 0.43 m approached at 20 m/s with the lead ray: the element climbs, no rigid-touch cascade.

### Editor acceptance (PeriapsisHarness, live loop)

| Scenario | Pass |
|---|---|
| Owner's `rover.craft`, `DriveRunway()` full length at full throttle | No impact, no flip, no part lost; passes the End09 → Section4 joint where the baseline flips |
| Prospector Rover, `DriveRunway()` full length at full throttle | No impact, no part lost; body pitch over each joint reported; every joint crossed |
| Same, wheels visibly on the runway | Per element, `DescribeContacts` shows the runway collider as the source while on the strip |
| Two-Stage Lander set down on a runway section | Rests on its legs on the section top, not the terrain |
| Lander on the pad deck | Unchanged from 068 (rests on the deck) |
| Rover into a building wall | Still an impact (walls are not ground) |
| Performance | Contact solver plus per-element raycasts < 0.5 ms per frame for 4 elements |

## Risk / Trade-offs

| # | Concern | Mitigation |
|---|---|---|
| 1 | One frame of lag between Unity's raycast and the sim step | Plane extension (C) and the lead ray (D); measured over joints at full speed |
| 2 | Tagging the wrong nodes as ground makes a wall passable | Rule derived from the dumped bounds/normals, list recorded; wall test in acceptance |
| 3 | The runway sections themselves are mis-placed (heights differ by up to 1.7 m) | Out of scope: wheels follow whatever surface is there. If the visual runway disagrees with its colliders, file it against the site build (036d/066) with numbers |
| 4 | Headless/unit runs have no Unity colliders | Unreported = 068 behaviour; tests drive the session through the report API |

## Future

1. Roofs and other non-ground facility tops as wheel surfaces (068 Risk 7).
2. Surface-dependent friction (runway vs regolith), 068 Future 6.
