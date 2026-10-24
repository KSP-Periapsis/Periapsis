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

## Outcome

Level-2 runway classified as ground (0 of 9 before, 9 of 9 after). Not shown: a LY-05 craft rolling off the edge before and after. The stock craft with that gear (Albatross 3) is not a ground vehicle and its wheels broke when placed on the strip by the harness, so the drive-off was not reproduced in a run; the claim rests on the classification and the cross-section. Not done: the level-2 skirt ends in a 1 m vertical step (the collider is flat to its edge, where level 3 slopes); whether the drawn mesh slopes there was not compared.
