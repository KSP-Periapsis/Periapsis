# 508-map-labels-lines-zoom.md - map body names, lines outside the focused system, closest zoom (Godot head)

**Status:** DONE (2026-10-22). Branch `508-map-labels-lines-zoom`. Owner-approved in the brief; task doc `508-map-labels-lines-zoom-task.md`.

## Problem (owner reports, tracking station and flight map share `MapView`)
1. A body's name was drawn over the middle of its disc (the home planet).
2. Close on a system, the other planets' orbit lines (round the star) and the other systems' moon lines stayed drawn; the focused planet's own path round the star only went at the 15-radii "system" tier, too tight.
3. The closest map zoom on a body was 1.5 radii, too far to read a survey/site contract marker on the ground; "Open in tracking station" framed at 2.4 radii at the least.

## Change
- Names (`MapView.PlaceBodyName`): a body whose disc is under `BodyNameIconPixels` (14 px radius) is named beside its icon as before. A bigger disc is named only on hover or focus, and then past the disc's edge (`MapMarkers.Place(labelShiftPixels)`), never over the middle; a disc whose edge is off screen gets no name.
- Lines (`OrbitLines`): `SystemExtentMetres` (farthest moon orbit point of the focused family, at least 6 planet radii) and `SystemLinesFade` (0 inside 3 extents of camera distance, 1 from 6, smoothstep). `BodyOrbitAlpha(..., systemFade)` multiplies every body orbit outside the family (all planets' orbits round the star, other systems' moon orbits) by it. Not applied with the star focused or no focus.
- Zoom: `MapCameraRules.MapBodyMinRadii` 1.5 to 1.05; `MapView.AimNearestRadii` 1.12 (was 2.4) frames a contract's waypoints.

## Outcome
- Harness `-harness map -site orbit` (Low, 1152x648), new `plan508-N` sections in `harness-map.json`, `failures: []`: camera at 2 system extents (156.7 radii): planet orbits max alpha 0, home orbit round the star 0, other systems' moon orbits 0; at 8 extents (626.7 radii): planets 1, home 1, other moons 0.12 (the faint line); one wheel notch from nothing: 1.050 radii, home disc 534 px, name empty.
- Unit tests: `Lines_outside_the_focused_system_fade_with_the_camera_distance_508`, the 342 zoom test updated to 1.05 (20 of 20 in the OrbitLines/Plan435 filter).
- Pictures: `plan508-0.png` (system filling the view, no star orbits), `plan508-2.png` (closest zoom, no name over the disc), in the run's `-out` folder.
- Not run: the full suite and a tracking-station contract "Open in tracking station" capture (the station uses the same `MapView` code; only `AimAtWaypoints`'s constant differs).
