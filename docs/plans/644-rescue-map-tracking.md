# 644: rescue contracts in the tracking station and the flight map; the Missions list obeys its filter

## Problem (owner, 2026-10-25)

1. "View in tracking station" on an offered (not accepted) contract left the Missions list on "Accepted only" yet it listed that unaccepted contract.
2. A rescue contract had no "View in tracking station" and no row in the Missions list.
3. In the flight map the stranded person was not there at all.

## Diagnosis

1. `UpdateMissions` let a highlighted contract through whatever the filter said (`TrackingWaypointRules.Visible(..., highlighted)`), so the viewed offer was listed under "Accepted only".
2. `MissionControlModel.HasWaypoints` knew survey sites and target orbits only; the station knew no stranded vessels.
3. Not the map: `MapView.PlaceTargetMarkers` draws a dot for every vessel, and a person accepted in a flight is a dot and can be targeted (harness `rescueMap`). The cause is the launch. A rescue is accepted in Mission Control, in the hub, and `TrySpawnCraftOnSurface` clears the whole world for the new craft, so the person placed at acceptance was gone when the flight began (harness before the fix: `rescueAfterLaunch` index -1, 1 vessel).

## Change

- The Missions list uses its filter alone (no highlight exception); "View in tracking station" of an offer switches the filter to All first, so the offer is listed, selected and focused.
- `DemoFreePlaySession.StrandedVesselIndex(contractId)`: the world index of an accepted rescue's person (or stranded craft). `HasWaypoints` is true for an accepted rescue; `TrackingStationController.ViewContract` selects that vessel (filter All, camera turned to it, its orbit is the selected vessel's), and the Missions list gets a row `MissionVessel_<contract>_0` for it.
- `TrySpawnCraftOnSurface` puts the vessels of the accepted rescue contracts (`StrandedVesselsToKeep`) back after the new craft, which keeps index 0. Everything else of the old flight is cleared as before.

## Tests

`RescueStation644Tests` (index, offer has none, launch keeps the person and drops others, targetable). Harness `mission-control` (`MissionControlCheck.Rescue644.cs`): offered view opens on All with the contract listed, Accepted only does not list it, rescue view focuses the person and lists it, the person is there after a launch, a dot in the flight map, targetable with its orbit drawn (`mc-flight-rescue-map-<size>.png`). `ContractsUi484` check updated: viewing an offer now switches to All.
