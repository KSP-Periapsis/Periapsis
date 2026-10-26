# 671 - G-meter in the navball box

**Status:** done (owner pre-approved, 2026-10-26).

## Goal
Show the g the craft feels on the flight HUD. The original had it where our burn meter is; owner design choice: it is one more
mode of the box above the navball (radar altitude, sea level, heading, **g**), cycled by the same click, drawn in the same box and style.

## What changed
- `HudText.HeadingBoxMode.GForce` (stored number 3, `GodotGraphicsSettings.HeadingBoxMode` accepts 0 to 3); click order radar, heading, g, sea level.
  `HudText.GForceText` ("1.0 g") and `HudText.GForceTone` (0 neutral, 1 warning from 70 % of the lowest sustainable g aboard, 2 danger at it; neutral with g limits off).
- `FlightHudSnapshot.GForce` is `DemoFreePlaySession.GMeterG`: plan 668's `CrewGLoad` (proper acceleration, `CrewPortraitRules.GLoad`), except that a craft
  resting on the ground reads its weight in g (a contact force is not in `CrewGLoad`, so the pad read 0 g); with no force snapshot (a pad that is not simulated) the body's pull there.
  `GToleranceG` is `CrewLowestSustainableG` (plan 668's `CrewMaxSustainableG`, lowest of the people aboard; 0 with the option off).
- `NavballView` smooths the value (half-step every 250 ms) in g mode and tints the text with `UiTheme.Warning`/`Danger`.
- Harness: `-harness landing` clicks heading, then g (text, no icon, stored 3), then sea level, then radar; `PERIAPSIS_HEADING_BOX=3` opens a scene on the g mode.

## Evidence
`GMeter671Tests`: pad 1.0 g, coasting 0.0 g, burn 2.5 g, tone thresholds. `-harness landing` passes (orbit reads 0.0 g); `-harness pad-idle` with the g mode reads 1.0 g.
