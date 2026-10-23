# 571 - A click on the orbit line wins over the planet behind it

## Problem
Owner report 2026-10-23: in a low orbit, a click aimed directly over the vessel's orbit line sometimes picks the planet instead of the line (no path menu, a target menu for the body).

## Diagnosis
`ManoeuvreEditor.Place` decided a click on the vessel's own path with "a dot or a sphere under the pointer is a target click even over the path". A body's sphere counts as under the pointer anywhere inside its disc (`PickTarget`, reach = the disc's radius), so every point of the near-side line that is drawn over the disc went to the body. The line is drawn on top of the disc, so it must win there.

## Change
- `PickTarget(screen, includeLines, includeBodies)`: bodies can be left out.
- `ManoeuvreEditor`: `MarkerUnderPointerIsDot` (a vessel's or waypoint's dot, as before wins over the line), `BodyUnderPointer`, `PointIsHiddenByBody`. A click on the own path is a path click unless a dot is under the pointer, or a body's disc is under it **and** the path's point is behind that body (`MapView.HiddenByBody`: the ray from the camera to the point meets a visible sphere before the point).
- The hover preview dot follows the same rule (it is no longer suppressed over the disc, and is suppressed where the line is hidden behind it).
- Harness: `MapCheck.LinePick.cs`, `PERIAPSIS_MAP_PHASE=linepick` with `-harness map -site orbit`.

## Outcome
`-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=linepick` (100 km circular orbit, view from above at 0.6 rad pitch, 2048 line points, pick distance 30 px): a click on the near-side line over the disc gives a path click; a disc point at least 35 px from every part of the line gives the body's target click; a far-side line point seen through the disc and at least 35 px from every visible line point gives the body's target click. 0 failures.
