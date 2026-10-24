# Plan 584: the lower-level runways are ground, so a wheel at their edge keeps its support

Owner reports, 2026-10-24: driving slowly off the runway onto the angled side, the front wheel (the LY-05 steerable gear) fell through the terrain; and the craft got stuck on the level-2 runway's edge.

## Diagnosis

The collision classification (`FacilityCollisionClassification.IsGroundSurfaceNode`) names the runway's slab nodes only for level 3 (`End09_Mesh`, `End27_Mesh`, `Section<N>_Mesh`). The lower levels name theirs differently, so their whole strip was an obstacle:

- level 2: `runway1` to `runway7`, `grass_dirt_transition` (the skirt around the strip) and `transition`;
- level 1: `runway_lev1_v2`.

Read with `PERIAPSIS_FACILITY_TIER=2 -harness contacts -site runway`: `collision for 'Runway': 9 authored (9 mesh, 0 box, 0 capsule), 0 ground`; level 3 reads its slabs as ground. A strip that is not ground is a building to the probe: a wheel on it is "on a roof" (the plan 115 path), the hull sweeps strike its edge as a wall (the craft "stuck on the edge"), and the support cast reports it as a resting surface the wheels do not stand on (plan 544's early-out). A wheel driving off it onto the skirt or the terrain changes surface kind in one step, and the short-travel LY-05 (travel 0.1 m, radius 0.2 m) has no slack to ride that change.

Edge heights, level 2 (cross-section straight down every metre across the strip, `PERIAPSIS_CONTACTS_PROFILE=1`, heights over the drawn terrain): the collider top is +1.00 m across `runway2` (about +-15 m) and across `grass_dirt_transition` (to about +-33 m), flat, then ends in a vertical drop to the terrain (no surface at +-35 m and beyond). Level 3 for comparison: +0.95 m across +-34 m, then a sloped skirt (up.n 0.99, 0.17 m per metre) falling from +0.95 to -3.1 m at +-60 m, crossing the drawn terrain at about +-40 m.

## Change

`IsRunwaySlabNode` also matches the level-2 and level-1 names. Test: `FacilityCollisionClassificationTests.GroundNodeNames`. After the change the level-2 strip reads `9 ground`.

Harness knobs for this kind of check (env, contacts scenario): `PERIAPSIS_CONTACTS_THROTTLE`, `_YAW`, `_TRACE_RATE`, `_PROFILE=1` (the cross-section above), `_SIDEWAYS=speed,lateral` and `_DROP` (place the craft mid-strip, nose to the left, rolling); the trace gains a per-wheel `wheelDetail`.

## Follow-up (same plan): the level-2 side slope, and the harness spawn

Drawn against collision at level 2 (`RunwayEdge584Probe`, node extents in site metres): the strip's nine meshes (`runway1`..`runway7`, `grass_dirt_transition`, `transition`) are flat at +0.05 and ARE the mesh colliders (about +-35 m wide, so the vertical drop past +-35 m is their own edge). The drawn side slope is a separate 190 m wide `groundPlane` node (151 vertices, +0.05 down to -24.95) that has no collider; the level-2 prefab's `runway_collider` node carries a mesh collider whose mesh is not in the node (the extractor reads nothing from it), so the install's own level-2 collision is not readable. Level 3's slab meshes carry the same slope as collision (y -25..0). So at level 2 a wheel left the paving over a 1 m drop where the drawn surface slopes.

Change: `FacilityCollisionClassification.Classify(node, facilityName)` gives the `Runway` building's `groundPlane` node its drawn mesh as ground collision (that building only; the sim builder passes the facility name). Cross-section after (heights over the drawn terrain): slab +1.00 to +-35 m, then the slope +0.92 at +-36 m, +0.09 at +-41 m, -0.75 at +-46 m, -1.6 at +-51 m (up.n 0.99), crossing the drawn terrain about 5 m beyond the edge, the same shape as level 3.

Spawn: the tier-2 `-site runway` start was moved to the pad at once. `Boot.BuildSiteFrame` relocates the pad to the level's deck (plan 510) and then repinned the primary vessel to it whenever `SpawnedOnPad` was set, which a runway start also sets; at level 3 the pad does not move, so nothing showed. A runway start now stays on its strip (`PrimaryLaunchSite`/`LaunchedFromRunway`). The early runway markers (`EarlyRunwayMarkers`) also anchor on the level-3 pad marker, as the fixed site frame does (plan 517), so the strip is where the drawn one is. Not touched: revert and in-game launch placement (read only from the pad and the strip markers; nothing from the craft). The owner's one wrong revert while stuck on the edge is not explained by this; it was not reproduced.

Drive-off, level 2 (`PERIAPSIS_FACILITY_TIER=2`, stock Bug-E Buggy, 8 wheels, placed 25 m left of the centreline, nose left, 0.35 throttle; per 0.25 s, wheels in contact of 8):

| | before the slope collider | after |
|---|---|---|
| at +-35.9 m | 4 of 8 | 6 of 8 (one step) |
| at +-38 m | 0 of 8, 1.23 m up | 8 of 8 |
| from +-40 m | 6 wheels left (two broke off), 4 in contact | 8 of 8, source `col_groundPlane` then `terrain` |
| height over the ground | 0.49 to 1.23 m | 0.37 to 0.56 m |

## Outcome

Level-2 runway classified as ground (0 of 9 before, 9 of 9 after). Not shown: a LY-05 craft rolling off the edge before and after. The stock craft with that gear (Albatross 3) is not a ground vehicle and its wheels broke when placed on the strip by the harness, so the drive-off was not reproduced in a run; the claim rests on the classification and the cross-section. Not done: the level-2 skirt ends in a 1 m vertical step (the collider is flat to its edge, where level 3 slopes); whether the drawn mesh slopes there was not compared.
