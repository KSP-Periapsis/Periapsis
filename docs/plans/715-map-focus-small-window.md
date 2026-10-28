# 715 - `-harness map` vessel double click at small windows

**Status:** DONE (2026-10-28). Harness only; no game code changed. No separate task doc (pre-approved, harness-only).

## Cause
At 1280x720 and 1152x648 the map's vessel dot, at the check's fixed zoom (4e7 m) with the focus on the moon, was projected to (477, 466) at 1280x720: under the navball, which sits over the map and takes the mouse (a click there is the HUD's, rightly). At 1600x900 the dot lands clear of every panel. The map's own double click logic (plan 705) is fine; not a game bug.

## Change
- `MapCheck`: before the vessel double click it checks whether a visible mouse-taking control covers the dot and, if so, tries the next zoom (`ClickZooms`); the report gains `clicks.vesselScreen`.
- `HarnessDefaults`: `pad-idle` and `launch` default to the Kerbal X on the pad, as the README documents, so a run without `-craft` no longer runs on no parts.

## Outcome
`-harness map -site orbit` passes at 1152x648, 1280x720 and 1600x900 (exit 0, both double clicks focus).
