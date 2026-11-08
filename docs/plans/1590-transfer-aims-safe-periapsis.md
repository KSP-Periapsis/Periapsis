# Plan 1590: a transfer plan aims at a safe periapsis, and reports the periapsis the map draws

**Branch:** `1590-transfer-aims-safe-periapsis`. Owner rule: no approval stop, no stop before commit.

## Problem

Found by plan 1587: for a star-orbit phasing transfer the planner's own "closest approach" was 963 km (just the 0.1 of the sphere it aimed off the centre, which `HohmannPlanToBodyResult.PredictedClosestApproachMetres` reported), but the drawn encounter patch (patched conics) was an impact (Pe -248 km). Lambert paths are aimed at (or a fixed share of the sphere off) the target's centre and the target's pull bends them into the surface; the planner's closeness measure (Kepler distance at the arrival, no pull) differs from what the map draws. Measured before this plan (small system, planet of 250 km radius): star-orbit phasing plans drew Pe 76 km and 9.5 km (impacts), 874 km and 920 km (the 960 km "predicted"); planet from planet: 1175 km, 1304 km and 156 km (an impact, tilted inner planet).

## Change

- `SafeEncounter` (new, `sim/Vessel`): the wanted periapsis, the way to move the aim and the way to measure it.
  - **Wanted height** (`WantedAltitude`): the top of the atmosphere (if any) plus 10 % of the radius, at least 10 km (airless 250 km body: 25 km; a 600 km body with 70 km of air: 130 km). Reasoning: the Lambert aim is exact to the closed-form model, the patched conic is not (the entry point of the sphere is found on the map's 1024-sample grid, which moves the periapsis by about 2 %), so a plan that asks for the surface is an impact in the real run; 10 % of the radius is far enough to absorb that and near enough to be a useful flyby or capture. Band a plan may report as safe: from half the radius share above the surface and the atmosphere's top (`BandLowRadius`) to twice the wanted height (`BandHighRadius`). The solver stops within 15 % of the wanted height.
  - **Aim offset** (`OffsetDirection`): the target's radial direction with its part along the arrival's relative velocity taken out (the B-plane), by a signed length. `TrySolve` solves the length for which the periapsis is the wanted one: a secant step on the logarithms (the periapsis grows about linearly with the offset for a fast arrival and with its square where the pull focuses) inside a bracket every evaluation narrows; a path with no encounter counts as a periapsis too large.
  - `DrawnPeriapsis`: the periapsis of the encounter patch the map draws (`ForwardOrbitPath.Sample`, 1024 samples as the map; `HohmannPlanner.PredictedPeriapsis` now delegates to it).
- `OrbitOverlapTransfer` (star orbits, orbits overlapping the target's): `Result` carries the revolutions, the Lambert branch and the arrival speed; `TryAimedNode` rebuilds the node of the chosen path for any offset; `QuickPeriapsis` is the same patched-conic construction done directly on the two orbits round the planned arrival (scan, bisect the sphere entry, the relative hyperbola), 0.5 ms instead of the map path's 50 ms (several turns of search). `HohmannPlanner.TryOverlap` solves the offset on `QuickPeriapsis`, then finishes on `DrawnPeriapsis` (about 3 map evaluations); the radially outward side first, the other side when the periapsis of a slow arrival falls as the offset grows (the target's pull then dominates the Lambert aim).
- `CheapestTransfer` (planet from planet): `TryShoot` takes an aim offset (the aim point and the Lambert correction rounds move with it, and it is corrected until the path passes within 1.5 km of the aim point, where the centre aim stops at 0.15 of the sphere); the chosen plan is re-shot for each offset the solver tries, on the map's `DrawnPeriapsis`. `Result` carries the heliocentric departure time and the arrival speed.
- `HohmannPlanToBodyResult.PredictedClosestApproachMetres` for these plans is now the drawn periapsis (it was the aim offset share for star orbits).
- Moons from a planet (`TransferAim` plus the offset scan to 100 km above the surface, plan 384) are unchanged: they already aim at a height and measure it by the patched conics; the stock moon of the home planet draws Pe 99.9 km altitude. `InterplanetaryAim` (the fallback when no Lambert path reaches the target) is unchanged: it walks the burn until the path touches the sphere and its reported periapsis is already `PredictedPeriapsis` (the drawn one); it has no offset to solve.
- Harness: `-harness map -site orbit` with `PERIAPSIS_MAP_ENCOUNTER=planet|star` now also writes `drawnPeriapsisMetres`, `drawnPeriapsisAltitudeMetres`, `safeBandMetres` and fails when the drawn periapsis is outside the band or differs from the planner's number by more than 2 %.

## Tests

`SafeEncounterTests`: small system, planet from planet (3 cases) and star-orbit phasing (4 cases, tier Slow): the drawn periapsis (the plan added to a `ManoeuvrePlan`, chained, 1024 samples) is in the band, equals the planner's reported one (2 %), the delta-v within 5 % of the plan's before this change (one slow-arrival case: see Outcome), planning under 2.5 s; the wanted height above an atmosphere; the offset solver on a linear and a focusing response with a miss beyond the sphere. Install tier: the stock innermost planet, the next outward, the outermost, and the home planet's moons (above surface and atmosphere); the stock star orbit phasing cases of plan 1584. `InnerPlanetTransferTests.Stock_star_orbit_overlapping...` asserted the Kepler distance at the planned arrival under the sphere; a slow arrival's encounter is not at the planned arrival time, so it now accepts a drawn encounter instead.

## Outcome

Small system (planet radius 250 km, wanted altitude 25 km, band 262.5 to 300 Mm), drawn periapsis altitude and delta-v before to after:

| Case | Drawn Pe before | Drawn Pe after | Delta-v before / after | Plan time after |
|---|---|---|---|---|
| star phasing, +1 rad | -240 km (impact) | 24 km | 33.8 / 42.6 m/s (slow 35 m/s arrival: the aim moves by about 4 Mm to clear the surface) | 1.1 s |
| star phasing, +3 rad | -174 km (impact) | 25 km | 324.2 / 321.1 m/s | 1.1 s |
| star phasing, +2 rad, 4 deg | 624 km | 27 km | 153.9 / 155.5 m/s | 0.8 s |
| star phasing, +5 rad, 7 deg | 670 km | 26 km | 256.9 / 256.7 m/s | 1.1 s |
| inner planet from 750 km orbit | 925 km | 26 km | 1712 / 1712 m/s | 0.13 s |
| outer planet | 984 km | 32 km (wanted 32 km, 320 km radius) | 1020.2 / 1019.8 m/s | 0.17 s |
| tilted, eccentric inner planet | -94 km (impact) | 26 km | 1635.4 / 1635.3 m/s | 0.10 s |

Stock bodies: innermost planet (circular 100 km home orbit) 26 km, the next outward (90 km of air) 158 km (wanted 150 km), the outermost 23 km, plans in 0.2 to 0.6 s; four stock star-orbit phasing cases 25 to 26 km, delta-v 64, 93, 216 and 295 m/s as before, 0.9 to 1.6 s. Map picture: `scratchpad/1590/run-star/encounter-planet-target-focus.png` (Pe 25,038 m on the patch about the innermost planet; stock harness JSON: drawn 275 038 m, planned 275 038 m).

## Not done

The slow-arrival case's delta-v is 26 % higher (8.8 m/s of 34): clearing the surface with a 35 m/s encounter means the aim is moved by several Mm and the Lambert path with it. A different wanted height would trade this off; 10 % of the radius was kept. The offset is one-dimensional (the B-plane's radial axis); a second axis could pick the cheapest of the two.
