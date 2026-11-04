# Plan 1482: map lock notices instead of a standing line; scan map from the station opens on the home body

**Branch:** `1482-map-lock-notices`. **Pre-approved** (owner, 2026-11-04).

## 1. Problem

In a career game the map's caption carried what the buildings lock as a standing line after "MAP <focus>": "The map shows only the current orbit: upgrade the Tracking Station (it is at level 1)." and the manoeuvre line (plan 1381). The caption pill is at the lower left, so the long line ran under and over the hold-button column and the navball's readouts. Owner decision: remove it; say it when the player tries something locked.

Second request: the big scan map opened from the tracking station should start on the home body; from flight it keeps its default (the body the vessel is at).

## 2. The gates the old line described

Both come from the Tracking Station (and Mission Control) levels, in `DemoFreePlaySession.Facilities.cs`:

| Gate | Rule | What the player tried |
|---|---|---|
| Patched conics | `FacilityLimits.PatchedConics` of the Tracking Station (level 1: no) | the map draws only the current orbit (`query.NoPatchedConics`); there is nothing to click that is "beyond" it, so the notice rides on the manoeuvre click below |
| Manoeuvre nodes | Tracking Station patched conics and Mission Control flight planning, both level 2 (plan 1381); plus a connection (plan 429, not a building gate) | a click on the vessel's own path, which opens Warp here / Add manoeuvre node |

Targeting is not gated by a building; unknown-object detection is the Tracking Station's `TrackedObjectClass` but is not a map control.

## 3. Change

- `MapView` caption is `MAP   <focus>` only (plus a harness suffix). `PatchedConicsNote` is deleted.
- `DemoFreePlaySession.MapLockNotice()` builds the text from Txt keys (`#PERI_map_lock_nodes_need`, `#PERI_map_lock_conics`; title `#PERI_map_lock_title`, all in the 7 languages): line 1 is the toast ("Manoeuvre nodes need Tracking Station and Mission Control at level 2 (now 1 and 1)."), line 2, kept in the message log, names the level that opens patched conics. `ManeuverFacilityRefusal` uses the same key, so the disabled "Add manoeuvre node" button's tooltip and the refused node text are the short line too (hover: tooltip only).
- `MapView.PostLockNotice()` posts it as a career toast on a path click, at most once per 6 s (`LockNoticeDebounceSeconds`); the old always-post of plan 1370 goes through it.
- The caption pill now sits right of the hold-button column (`MapView.CaptionLeftEdge`, set in `Boot`): the fixed 100 px offset predated the column's present width and covered the pill's left end.
- `ScanMapWindow.DefaultToHomeBody` (set by `TrackingStationView.BindScanMap`): the station's window starts on `DemoFreePlaySession.HomeBodyName` (now public); the flight window is unchanged.

## 4. Verification

- Tests: `Facilities417Tests` (notice text for level 1 and level 2 with Mission Control short, toast keeps the whole first line, no notice when both are open); quick tier green (two `Passed!` lines).
- `-harness map -site orbit` with `PERIAPSIS_MAP_PHASE=locknotice` (new phase, `MapCheck.LockNotice.cs`), career at level 1, 1280x720 and 1920x1080: caption has no upgrade text, a real click on the path posts one notice, a second click inside the window posts none, the menu's Add node is off with the reason as tooltip; `map-locknotice.png`. Pass at both sizes, nothing overlaps.
- `-harness tracking` step C1: the scan map opened from the station shows the home body (`scanMapFromStation` in the JSON, `tracking-scanmap-*.png`). In that fixture the controlled vessel is also at the home body, so the check proves the station window's body is the home body; the difference from flight is the `DefaultToHomeBody` flag.
