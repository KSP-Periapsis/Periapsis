# 515-map-name-fade.md - a body's name and icon go with its faded lines; no name under a nearer disc (Godot head)

**Status:** DONE (2026-10-22). Branch `515-map-name-fade`. Follow-up to plan 508; owner-approved in the brief.

## Problem
Owner report 2026-10-22: focused close on the home system (tracking station), a far planet's name was drawn through the home planet's disc while plan 508 had already faded that planet's orbit line out.
Owner decision: a body whose lines the system-focus fade has taken loses its name and icon with them, in step with the fade; and no name or icon is drawn where a nearer body's disc covers it.

## Change (`MapView`, shared by the tracking station and the flight map)
- `MapView.BodyLinesFade(body)`: the same factor `OrbitLines.BodyOrbitAlpha` applies to the body's orbit (`SystemLinesFade` for a body outside the focused family; 1 for the focus, the family planet and its moons).
- Name: placed with that factor as its opacity (`MapMarkers.Place(labelAlpha)`), none at 0. Icon (the body's small disc): hidden at 0 unless the body is a contract or player target.
- `MapView.IsCoveredByNearerBody`: no name where another visible, nearer body's disc covers the body's point.
- `BodyNames` is cleared every frame (it kept a stale name for a body that left the named set).

## Outcome
- `-harness map -site orbit` (Low, 1152x648) `plan508-N` sections gain `bodiesWithLinesFadedOut`, `fadedOutBodiesNamed`, `fadedOutBodiesWithIcon`, `namedBodiesUnderANearerDisc`; `failures: []`: at 2 extents 14 bodies faded out, 0 named, 0 with an icon, 0 names under a nearer disc; pulled back (8 extents) 0 faded out, 0 covered; closest zoom the same as at 2 extents. Before the fix the same assertions failed (13 faded-out bodies named).
- Picture: `plan508-0.png` of a normal-quality 1600x900 run (close home-system view).
- Not run: the full suite; the station-specific capture (same `MapView` code).
