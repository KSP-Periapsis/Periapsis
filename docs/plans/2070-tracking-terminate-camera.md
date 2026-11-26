# Plan 2070: terminating a vessel in the tracking station keeps the camera on its body

**Status:** done in the branch `2070-tracking-terminate-camera` (uncommitted until the owner asks). Harness `-harness tracking` passes
with the new checks; the picture after a moon craft is terminated shows the camera on the Mun with no row selected.

## Problem (owner report)

In the tracking station, Terminate on a vessel jumps the view to another vessel, possibly one around another body.

## Cause

`TrackingStationController.ConfirmRemoval` removes the vessel, then selects the visible row now at the same place in the list (or the
last row). That row is any vessel of any body, and `Select` focuses it on the map, so the camera moves to it.

## Change

- `godot/Scripts/Map/MapView.cs`: `CameraBodyId`, the body the camera is at (the focused vessel's dominant body, else the focused body,
  else the last one). It is the same rule the map already uses for its level of detail (`LodBodyId`).
- `godot/Scripts/Tracking/TrackingStationController.cs` (`ConfirmRemoval`): reads `CameraBodyId` before the removal, refreshes the
  list, then `FocusBody(viewBody)`. No vessel is selected afterwards; the strip marks the body. The place-in-list selection is gone.
  The same path serves Recover, so a recovered craft also leaves the camera on its body (not separately checked).

## Harness (`godot/Scripts/Harness/Tracking/TrackingCheck.cs`)

- `RecordViewBody()` runs when Terminate is pressed (`TerminateAskPerson`, `TerminateControlledAsk`): the body the camera is at.
- `CheckFocusBodyKept(what, otherThanHome)` asserts after the removal: no vessel focused, the map's body and the camera's body are the
  recorded one, no row selected. For the moon craft it also asserts the body is not the home body, so the check covers the case the
  owner reported.
- Checked for: the person on EVA (home body), the Moon Base Beta craft landed on the moon (career game), the controlled orbiter (home).
  The old assertion that a remaining vessel must be selected and focused is replaced.
- Shot `tracking-terminated-moon-<size>.png` after the moon craft's removal.

## Evidence

- `-harness tracking --resolution 1600x900`, `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp saves and settings:
  failures `[]`, "tracking scenario passed". Focus entries in `harness-tracking.json`:
  - the person: before body 5 (home), after focus body 5, camera 5, no vessel, no selection;
  - the moon craft: before body 6 (the Mun), after focus body 6, camera 6, no vessel, no selection;
  - the controlled orbiter: before body 5, after focus body 5, no selection.
- The picture `tracking-terminated-moon-1600x900.png` shows the Mun focused, the strip's Mun button active, the notice
  "Moon Base Beta terminated, 1 crew missing", no row selected.
- Not run: the same harness against the unchanged `origin/main` (the check was not shown to fail on the old code; the old code selects
  the row at the removed row's place, which the assertions reject).

## Open

- `ConfirmClearDebris` still selects the first visible row after clearing debris. It is not a terminate and was not in the report.
- Recover's focus is not asserted by the harness; it takes the same path as Terminate.
