# 772 - Unknown objects are detected only by station level or a survey telescope

**Status:** DONE (2026-10-30, branch `772-asteroid-detection`, uncommitted to main). Owner report 2026-10-30, approved.
**Fixes:** known-bugs entry "Asteroids are visible from a level-1 tracking station" (deleted).

## Problem
Unknown objects (asteroids nobody tracks) showed in the tracking station list and map, the flight map and the target list at tracking station level 1.

## Solution
- Detection rule `DemoFreePlaySession.UnknownObjectsDetectable`: the tracking station's `TrackedObjectClass` limit is not 0 (a game without levels never limits), or a vessel carrying a part with the install's `SentinelModule` (the infrared survey telescope) is orbiting, escaping or sub-orbital. `SpaceObjectKnown(index)` adds "tracked stays".
- The install names the stat (`UnownedObjects` on the station tooltip, docs/17 section 5.1) but states no level: the figure is the owner's observation `[H]`, level 3 (`FacilityLimitsTable`: 0, 0, 1).
- Applied in `VesselList()` (station list, target list, vessels panel), the station map markers and the flight map markers. A tracked object stays everywhere; orbit lines already hid untracked ones.

## Files
`sim/Career/FacilityLimitsTable.cs`, `sim/Presentation/DemoFreePlaySession.SpaceObjects.cs`, `DemoFreePlaySession.VesselList.cs`; `godot/Scripts/Map/MapView.Station.cs`, `MapView.Target.cs`; test `UnknownObjectDetectionTests`.

## Outcome
Level 1 and 2: none listed; level 3: listed; a telescope in orbit at level 1: listed; a tracked one: listed at level 1. Harness `tracking` run: see the report.
