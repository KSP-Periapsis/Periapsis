# Plan 1570: the transfer to the innermost planet reaches it, and costs nothing per frame

**Branch:** `1570-inner-planet-transfer`. Task doc: `1570-inner-planet-transfer-task.md`. Owner report 2026-11-08: from a 150 km orbit of the home body, "Plan transfer" to the innermost planet (no manual node edits): the frame rate falls to 12 as soon as the node exists, and the planned line never reaches the planet (no encounter drawn). The planner window open costs nothing. Measured on origin/main with plans 1562 and 1567 in.

## Problem (measured, stock bodies, 150 km circular home orbit, node from `TryPlanHohmannTo`)

- **Cost.** The planner's node was 877,000 s (10 days) ahead. `PatchedPropagation.TryNextChange` (plan 1562) probed the whole way at 0.3 ms a look, 90 ms for `ManoeuvrePlan.GetChainedStates`; `ManoeuvreNodeOrbitPeriod` (the node panel, every frame) 21 ms; `LandingAids` 92 ms every 0.4 s; the apsis alarm 22 ms; the first planned-path rebuild 322 ms. A closed low orbit cannot meet any sphere, but the trace did not know.
- **Planner (why the line missed).** `HohmannPlanner.TryPlanToBody` for a planet burned prograde at the moment the planets had the Hohmann phase, wherever the craft was on its parking orbit: the escape then left in any direction (the post-burn heliocentric orbit had its apoapsis at 2.7e10 m for an inward transfer: it went the wrong way; brute-force closest approach to the innermost planet 1.3e10 m, its sphere 9.6e6 m). It also took the planets' anomalies at their epoch, not at the craft's time, and ignored the target's inclination and eccentricity.
- **Encounter not found (why the line was cut short).** Even a path that does reach the planet was not drawn as an encounter: (a) the star patch of a heliocentric orbit is drawn to half a period or its periapsis (`TryBuildPatch`, `captured`), and the planet's sphere comes after the periapsis; (b) a `captured` patch was a chain terminator even when its walk saw a child's sphere (`BuildChain` stops at `captured`); (c) the walk of a patch had no search between samples (plan 1558 added it to the first segment only), and the planet's sphere is crossed inside one step of 512 samples over half a heliocentric period; (d) `ManoeuvrePlan.SampleSegment` replaced a patch chain after an interplanetary escape by the legacy half-period transfer arc, so nothing after the star orbit was drawn.

## Change

- `PatchedPropagation.StaysClearOfEverySphere`: a closed orbit whose apoapsis is inside its own sphere and whose radius range is clear of each child's orbit shell (periapsis less sphere to apoapsis plus sphere) has no sphere change: no probes however far ahead (the 150 km orbit ten days ahead: 90 ms to 1 ms).
- `ForwardOrbitPath.TryBuildPatch`: for a closed (captured) patch the whole revolution is traced for the next sphere change (`PatchedPropagation.TryNextChange` from the second sample); the patch ends just before it, `captured` is cleared, and the chain goes on into that sphere (a patch that ends past its drawn half period is extended up to it). A between-samples search (`TryFindMissedCrossing`) as in the first segment, skipping a child the path starts inside of.
- `ManoeuvrePlan.SampleSegment`: when the sampled chain after an escape meets a sphere other than the parent's, the chain (star patch, encounter patch) is the segment, not the transfer arc.
- `InterplanetaryAim` (new) and `HohmannPlanner.TryPlanToBody` (planet to planet): the planets' phases are taken at the craft's time; the burn is timed inside the parking orbit so the escape asymptote leaves along (outward) or against (inward) the home body's motion; then the burn time (aligned, in steps), prograde Δv and a normal component are adjusted until the heliocentric path passes inside a quarter of the target's sphere (closest approach by scan and golden section; at most 160 refinement paths). `PredictedClosestApproachMetres` is the periapsis of the encounter patch.

## Tests

`InnerPlanetTransferTests`: a small system (star, home, inner and outer planets): the planned node reaches the sphere of each target at five start times (periapsis inside the sphere, the segment's patch chain holds the encounter, the predicted closest approach is set); an inward node's heliocentric periapsis is at the inner planet's orbit; an inclined (7 degrees), eccentric (0.2) inner planet is reached with a normal component; twenty chain asks cost under 100 ms. Install tier: the stock home body, 150 km, `TryPlanHohmannTo` the innermost planet: an encounter patch in the plan, 20 node panel asks under 150 ms, an Encounter marker on the map set.

## Outcome

Sim fixture (stock bodies, 150 km orbit, planner node 352,820 s ahead, the planner's own call):

| call | before | after |
|---|---|---|
| plan found | node 877,181 s ahead, wrong direction, miss 1.3e10 m | encounter patch with periapsis 7.2e6 m inside the 9.6e6 m sphere |
| `GetChainedStates` | 90 ms | 1.2 ms |
| `ManoeuvreNodeOrbitPeriod` (every frame) | 21 ms | 0.6 ms |
| `LandingAids` (every 0.4 s) | 92 ms | 14 ms |
| first planned-path rebuild (once) | 322 ms | 80 to 90 ms |
| pressing "Plan transfer" (once) | 30 ms | about 500 ms (the aim searches 190 paths) |

Not verified: a play session on the owner's save, and a harness frame number (the numbers are from the sim fixture, as in plan 1562).
