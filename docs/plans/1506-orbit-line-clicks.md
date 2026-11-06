# Plan 1506: other objects' orbit lines are not clickable

**Branch:** `1506-orbit-line-clicks`. Task doc: `1506-orbit-line-clicks-task.md`. Owner approved.

## Problem

Clicking where a rescue craft's orbit line overlapped the moon's (equatorial) orbit line made the moon the target. The original game does not target through orbit lines.

## Decision (owner, follows the original)

Other objects' orbit lines are not clickable for targeting and get no hover highlight, now or later. Targeting goes through object markers and the target menu. Kept: (a) the vessel's own line (click adds a manoeuvre node, `ManoeuvreEditor.TryFindOnLines`, untouched); (b) the current target's line stays clickable and opens its menu (Clear target). The tracking station has no line picking (`PickTarget` returns null there); no hover highlight exists for lines.

## Changes

1. `MapView.PickTargetLine` only considers the line of the current target body or vessel (`TargetBodyId`, `TargetVesselIndex`).
2. The launch-to-target countdown lines of `TargetReadout` (countdown, plane, phase) use `UiKit.WorldOutlined`, the shared black outline of the burn and landing readouts.

## Tests

`-harness map` (`PERIAPSIS_MAP_PHASE=targeting`, `-site orbit`): a click on the moon's line with no target neither picks nor opens a menu nor targets; with the moon targeted the same click opens its menu with Clear target; the vessel-dot click still targets the vessel. `-harness padtarget` screenshot shows the outlined launch lines.

## Outcome

Targeting phase: 0 failures (`lineClickNonTarget`: menu not visible, no target). `padtarget`: launchLines, countdown, padWarpHold ok; the three launch lines are readable over ground and sky. `-harness manoeuvre` reports "dragged delta-v 512 vs 256" identically on a rebuilt origin/main, so it is not caused here.
