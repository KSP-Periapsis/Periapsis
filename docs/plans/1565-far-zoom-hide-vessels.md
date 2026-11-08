# 1565: far map zoom hides vessels about a planet or moon

**Fixes:** known-bugs "Map zoomed out to several planets still draws vessels orbiting a planet or moon" (entry deleted).

## Problem

Owner 2026-11-07: with the map pulled out far enough to see several planets, every vessel about a planet or moon sits on that
planet's marker and crowds it. Only vessels about the star matter at that scale.

## Rule

`OrbitLines.HideVesselAtFarZoom(mapView, keep, starOrbit, parentSoiPixels)` (pure): in the map, a vessel not about the star and
not kept is hidden (marker and orbit line) while its dominant body's sphere of influence is under
`OrbitLines.FarVesselHideSoiPixels` (5) pixels of radius. `SoiApparentPixels` gives the pixels with the same projection as the
moon-orbit rule (`ApparentOrbitPixels`: radius over the distance from the camera, times pixels per radian). Kept: the active
vessel, the target, the selected vessel of the tracking station. Unknown projection (no pixels per radian) hides nothing.

Cost: one body lookup and one position lookup per vessel per frame, from values the world already holds; no patch scan. A hidden
vessel's path cache is kept (it stays in the keep set), so it is back at once when the camera comes in.

## Where

- `sim/Presentation/OrbitLines.cs`: the rule and `SampleVessel` (orbit lines of a station's vessels and the target's line).
- `godot/Scripts/Map/MapView.Target.cs` (`FarVesselHidden`, the flight map's other-vessel dots) and `MapView.Station.cs` (station dots).

## Tests

- `tests/Periapsis.Sim.Tests/MapFarVesselHideTests.cs`: the rule as pure logic (far hides, near keeps, kept and star-orbit never hidden, flight view untouched, threshold exclusive).
- `-harness map` with `PERIAPSIS_MAP_PHASE=targeting` (step 130/131): camera at 3e11 m, the vessel about the home body has no dot, and keeps it as the target.

## Outcome

- `-harness map` `PERIAPSIS_MAP_PHASE=targeting`: pass, no failures. At camera 3.0e11 m the home body's sphere reads 0.36 px (threshold 5): the vessel about it has no marker unless it is the target (`hiddenWhenNotTarget=True keptAsTarget=True`). The close-in steps of the same phase (dot present at 4e7 and 1.5e5 m) still pass.
- Unit tests (`MapFarVesselHideTests`, `OrbitLines269Tests`, `TrackingStation334Tests`, all `*Map*` Sim tests): 150 passed, 5 skipped (install tier). Data quick tier: 1317 passed. The Sim quick tier as a whole did not finish in 30 minutes on the loaded machine (not run to the end).
- `godot/` builds with 0 warnings.
