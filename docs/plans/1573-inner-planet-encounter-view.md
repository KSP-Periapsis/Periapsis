# Plan 1573: the transfer to the innermost planet shows its encounter; node clicks; patch limit

**Branch:** `1573-inner-planet-encounter-view`. Task doc: `1573-inner-planet-encounter-view-task.md`. Owner report 2026-11-08 after plan 1570: performance good, but the transfer from a 150 km home orbit to the innermost planet still shows no encounter (no patch around the planet, no marker), with and without the planner's "wait for an in-plane window". Later reports in the same session: node placement refused ("node UT is in the past") all round a circular orbit after days in orbit, a path must never end in empty space, and the number of patches must be a setting.

## Problem (measured)

- **The head draws what the sim holds.** `-harness map -site orbit` with `PERIAPSIS_MAP_ENCOUNTER=planet` (new): stock install, 150 km circular home orbit, the session's `TryPlanHohmannTo` the innermost planet, the map on the vessel then on the planet. The map's set held a `GhostPatchLater` line about the planet (512 points), its pick path, an Encounter marker (patch 1, on screen) and a Pe marker, equal to the sim's own chain (`simPatches`: the star's patch, then the planet's). So the head was not the problem.
- **The planner was.** A sweep of 31 start times (every 1.3e6 s) on the stock bodies: 23 had no encounter after plan 1570 (misses of 4e7 to 9e8 m against a 9.6e6 m sphere). The planet's orbit is tilted 7 degrees: at most arrivals it is far out of the home body's plane, and the plane change that costs grows without bound (the old search chased it with a normal burn of up to 1900 m/s and gave up). The "wait for in-plane window" option was not read by the planet-to-planet branch at all.
- **A fly-by patch stopped inside its sphere.** The encounter patch was walked for twice the straight crossing time at the arrival speed (about 4400 s): its line ended at half the sphere's radius, no exit. `TrySpan`'s span for an open path assumes it starts at periapsis.
- **Node placement.** `TryAddManoeuvreNodeAtUt` compared and wrapped the click against the vessel *record's* time, not the clock: a craft that had been in orbit for days keeps the time of its last update, so a click's time worked out against it was a past one (wrapped by one period only, so still past when the record was far off). Same reference in the default placement, the retime clamp and the orbit step.
- **Patch cut short, limit.** A closed (captured) patch was drawn to half a period or its periapsis (plans 384, 435); the chain cap was a constant 4.

## Change

- `InterplanetaryAim`: departure windows one synodic period apart, ordered by how far the target is out of the home body's plane at arrival (sine of its latitude, with 0.01 a window of price in the default mode, none with "wait for an in-plane window"; 8 windows by default, 30 with the option), the best four flown (aligned burn time, time, prograde Δv, normal component), the first that reaches the sphere is taken. `HohmannPlanner.TryPlanToBody` passes the option through. The stock sweep: 3 of 31 without an encounter (23 before), planning 0.3 to 3 s.
- `ForwardOrbitPath.TryBuildPatch`: an open patch is walked to the radius cap outside its sphere (analytic time, no fallback chord), a closed patch for its whole revolution or up to the sphere it meets (sphere trace of the revolution), `captured` cleared when it meets one; a between-samples search for a child's sphere.
- **Conic patch limit (setting):** `ForwardOrbitPath.PatchLimit` (default 3, the owner's value; 1 to 20), `Sample(... patchLimit)` for tests; `SettingsService.ConicPatchLimit` (the Godot head's section of the settings file), a row in the settings window next to the physics rates (`#PERI_set_conic_limit`, seven languages), applied when the settings open and when changed. The last patch is not cut.
- `DemoFreePlaySession`: node time, wrap and retime use the clock (whole periods added until not before now), the default node, retime clamp and orbit step too.
- Harness: `PERIAPSIS_MAP_ENCOUNTER=planet` (and `PERIAPSIS_MAP_INPLANE=1`) in the map scenario's encounter phase: the numbers the head holds against the sim's chain, two pictures.

## Tests

`InnerPlanetTransferTests` (small system and stock): both settings give different departure times for a 7 degree target and the in-plane one is nearer the plane; 29 of 31 stock start times have an encounter; every drawn patch ends at a sphere change or closes, at limits 1, 2, 3 and 6, and a limit is kept; the encounter patch runs to the sphere's edge. `NodeClickPlacementTests`: clicks all round circular, 0.01 and 0.25 eccentric orbits, a few degrees behind the craft included (the next pass), with the vessel record days behind or ahead of the clock.

## Outcome

See the report in the merge commit. Not verified: a play session on the owner's save; the owner's refusal was reproduced as the stale-record time, not seen in his build.
