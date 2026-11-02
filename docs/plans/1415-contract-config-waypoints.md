# Plan 1415: Contract Configurator waypoints (follow-up D of plan 1394, waypoint half)

**Branch:** `1415-cc-waypoints`. **Task doc:** `1415-contract-config-waypoints-task.md`. **Kind:** `sim/` runtime on plans 1396, 1399, 1405; `tests/`. No head change. **Fixes:** nothing in `known-bugs.md`.
(Requested as 1413; that number was taken by a parallel branch, so this is 1415.)

## 0. Provenance

Public information only, read 2026-11-02, `[P]`. No DLL was opened.
- Wiki https://github.com/jrossignol/ContractConfigurator/wiki, pages `WaypointGenerator-Behaviour` (nodes `WAYPOINT`, `RANDOM_WAYPOINT`, `RANDOM_WAYPOINT_NEAR`, `PQS_CITY`; `altitude` is the height above the terrain and 0 means the ground; `waterAllowed` default true; `forceEquatorial`; `nearIndex` counts every generated waypoint, `chained`, `minDistance` default 0, `maxDistance`; `clustered` adds a numeral; `pqsOffset` is an offset from the city centre) and `VisitWaypoint-Parameter` (`index` default 0, `distance` default 500 m on the surface and 5 m otherwise, `horizontalDistance`, `hideOnCompletion`, `showMessages`). The page does not say how the distance is measured.
- Contract files of the modded copy (plan 1394, `[C]`): 22 contracts use `WAYPOINT`, 3 `RANDOM_WAYPOINT`, 1 `RANDOM_WAYPOINT_NEAR` (five nodes in the rover pack), 3 `PQS_CITY` files.
- Measured on the install `[C]`: the four distinct `pqsCity` names the packs use (KSC, IslandAirfield, RockArch00..02) are all placed surface objects (docs/17 section 13); the object "Face" of Duna stands at latitude 17.0585 and longitude -85.459, the pack's 17.06 and 274.54, so the packs' longitudes are the geodetic convention the sim already uses (test `The_pqs_cities_the_packs_name_...`).

## 1. Built

| File | Holds |
|---|---|
| `sim/Contracts/Config/ConfigWaypoints.cs` | the generator on `ConfigContractEvaluator` (partial): `AllWaypoints`, `WaypointsOf`, the four node forms, ground distance and destination-point maths. Waypoints are made once at the offer, kept in the memo (`$waypoints` per behaviour) and so saved with the contract |
| `ConfigParameterRules.cs` | `VisitWaypoint` |
| `ConfigRows.cs`, `ContractArea.cs` | a `VisitWaypoint` row carries body, latitude, longitude and range (`distance`), so the map overlay and the tracking station draw it as they draw a survey waypoint; the title is "Location: name" |
| `ConfigWorld.CityLocation`, `DemoFreePlaySession.Anomalies.cs`, `AnomalyCatalogue.FromInstall(includeFacilities)` | where a named place of a body stands, from the install's placed objects, facilities included |
| `ConfigRequirements.cs` | `SCANsatLocationCoverage` with `pqsCity` now works (it threw before) |
| `ConfigContractMaker.cs` | the memo is exported after the rows and the waypoints are made before |
| `ExprLibrary.Methods.cs`, registry | `@WaypointGenerator.Waypoints()` reads the evaluator; `VisitWaypoint` and `WaypointGenerator` implemented; key `horizontalDistance` |

## 2. Decisions `[H]`

- Stored altitude is above sea level: ground (never below sea level) plus the `altitude` asked for.
- Distance is the straight line (ground distance and height difference) unless `horizontalDistance` is given, which bounds the ground distance alone. A waypoint is "on the ground" for the default when its altitude is within 1 m of the terrain.
- A random waypoint with no `altitude` is on the ground (the wiki says random between 0 and the atmosphere ceiling); a missing `name` is "Waypoint"; water is avoided by up to 60 retries.
- `pqsOffset` is not applied: the waypoint stands at the city's own place (the offsets in the packs are a few hundred metres and their frame is not documented; the third number is height-like, not an east/north/up triple).
- No body (an empty `targetBody` in a world that cannot pick one) generates nothing; a reader of the list then fails on its own.
- `hideOnCompletion`, `showMessages`, the waypoint's `parameter` and `hidden` are read and ignored (the row shows the place while unfinished).

## 3. Results (`ConfigContractValidator` on plan 1394's modded copy with SCANsat)

| Measure | Before (main) | After |
|---|---|---|
| ready | 105 of 105 | 105 of 105 |
| playable | **62 of 105** | **69 of 105** |
| types without a body | WaypointGenerator, VisitWaypoint, OrbitGenerator, ReachSpecificOrbit, ChangeVesselOwnership, SpawnKerbal, SpawnVessel, CollectScience, DialogBox, Monolith | OrbitGenerator, ReachSpecificOrbit, ChangeVesselOwnership, SpawnKerbal, SpawnVessel, CollectScience, DialogBox, Monolith |

Gained 7: Tourism SubOrbital and the five KSS base missions that use only waypoints, and one more of the KSS/Tourism set. The 14 AnomalySurveyor waypoint contracts are blocked only by `DialogBox` (follow-up E); InvestorTour by `SpawnKerbal`; UnmannedContracts by the orbit types; the rover pack and FieldResearch by `CollectScience`.

## 4. Not done

`pqsOffset`, `hideOnCompletion`, `showMessages` and waypoint names on the map markers; `DialogBox` (E), `SpawnKerbal` on a city, generated orbits (rest of D), `CollectScience` (F).
