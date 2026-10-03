# 069-wheels-on-site-surfaces.md — Wheels and legs stand on the runway and other site surfaces

**Status:** DONE (2026-10-03). Branch `069-wheels-on-site-surfaces`. Outcome below.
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

## Outcome (2026-10-03)

Suites: sim **1373/1373** (6 new: 5 session, 1 dynamics; 1367 before), data **657/657**. Editor compiles clean; plugins synced.

### Block 1 — site collider census

285 `MeshCollider` and 212 primitive colliders (147 box, 65 capsule) under the site, measured in the Editor
(up = the site anchor's up; up-facing = triangle normal within 25 deg of it). Ground-tagged before 069: the
`*ground*`/`*crawlerway*` nodes only. Untagged drivable slabs the census found:

| family | nodes | shape | was |
|---|---|---|---|
| runway slabs | `col_End09_Mesh`, `col_End27_Mesh`, `col_Section1..4_Mesh` | solid slabs, top 56-72 k m^2 up-facing, up-fraction 0.30-0.33 (thick sides) | wall |
| runway box | `col_box_Plane` | `BoxCollider` 69.95 x 0.50 x 479.5 m, thin axis on up | wall — struck at 26.7 m/s, 1235 m down the strip |
| ground fillers | `col_filler_apollo_x1/x2`, `col_model_filler_1x/2x_type1_v1` (7 `*_grounds_*` facilities) | 100 % up-facing, 8.6-12.1 k m^2 | wall |

**Rule.** Mesh nodes: the old name rule, plus `*filler*`, plus `^(end\d\d|section\d+)_mesh$`. Box primitives:
by shape — thinnest side within 1 deg of the facility's up, at most 1 m thick, footprint at least 1000 m^2;
exactly one of 147 boxes qualifies (`Plane`), the next largest footprint is under 200 m^2. Runway lights,
pad structures (`obj_pad`, ramps, shoulders) and every building stay obstacles.

**Correction during implementation.** The census first covered mesh colliders only, and the first
full-length drive still lost three parts at 1235 m on `col_box_Plane`. The first shape test then compared
against world `Vector3.up`; the build matrix is in world space, which is tilted to the body's surface, so it
rejected the slab. Fixed by testing against the facility's own up.

### Block 3 — per-element surface hits

As planned, with one change to §C found by measurement: **nearest-wins never selected the runway.** Its
slab tops are 0.03-0.05 m *under* the terrain heightfield on every frame of a full-length drive (10,086 of
10,086 frames, Prospector), so the wheels rode the terrain 4 cm above the drawn runway. A reported site
surface now takes precedence over terrain/deck when it is at most
`SiteSurfaceBelowTerrainToleranceMetres` = 0.15 m below it (`PreferredGroundProbe`); deeper, it is treated
as buried and ignored (apron surfaces 0.55 m under the terrain were ignored in the wall run). The per-element
probe replaces the shared one for that element (`GroundContactDynamics.Step(..., elementProbes)`). Hits are
bounded planes (2 m patch) valid for 0.25 s of sim time; an all-null report clears them.

Frame check, independent of the code under test: each element's Unity ray, re-cast in the sim from its own
anchor, lands **0.00 m** from the reported point on all four wheels (`DescribeSiteSurfaces`).

### Editor acceptance (live loop, `DriveRunway`, full throttle)

| Scenario | Result |
|---|---|
| Owner's `rover.craft`, full strip | **Pass.** 2400 m, peak 27.5 m/s, peak tilt 0.5 deg, parts 6 -> 6. Joints: End09->Section4 at 226 m (baseline flipped here), ->Section3 713 m, ->Section2 1237 m, ->Section1 1713 m, ->End27 2179 m, pitch <= 0.5 deg at each |
| Prospector Rover, full strip | **Pass.** 2400 m, peak 28.1 m/s, peak tilt 0.2 deg, parts 18 -> 18, every joint crossed (same distances). Needs `PlaceOnSurfaceHere(-90)` after launch: runway spawn of a VAB craft tips it over, also on `main` (known-bugs) |
| Wheels on the runway | **Pass.** `DescribeContacts` shows `col_End09_Mesh` ... `col_End27_Mesh` per wheel along the strip |
| Two-Stage Lander on a runway section | **Pass.** 4/4 legs on `col_End09_Mesh`, load 155,672 N vs weight 156,482 N, tilt 0.07 deg (placed upright; same spawn bug) |
| Lander on the pad deck | **Pass**, unchanged: 4/4 legs on `deck`, load 155,669 N |
| Rover into a building wall | **Pass.** `PlaceFacingFacility("SpaceplaneHangar")`: drives onto the hangar apron (tagged ground), then `col_model_sph_exterior_main_v40` is struck at 17.2 m/s, 6 -> 3 parts |
| Performance | **Pass on the mean.** Contact solve 0.20 ms + site raycasts 0.05 ms per frame (four wheels). Single-frame Editor peaks reach 4.2 ms solve / 21 ms raycasts once per run (GC/Editor spikes; the next-highest are under 2 ms) |

### Harness added
`DriveRunway(seconds, throttle, maxDistance)` / `DriveRunwayReport()` (live-loop recorder: surface
changes per element, sweep hits, part losses, impacts, site-surface height above terrain, solve and
raycast cost), `DescribeSiteSurfaces()`, `PlaceFacingFacility(name, clear)`, and the surface source per
element in `DescribeContacts`. `VesselCollisionProbe.LastSweepHit` names the collider a sweep struck.

### Filed
known-bugs: VAB craft tips over on a runway spawn; per-frame rigid graze on the owner's rover; the 036d/041
entry updated (runway drivable, slab-vs-terrain numbers).
