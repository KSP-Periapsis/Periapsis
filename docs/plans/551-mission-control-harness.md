# 551 - mission-control harness scenario passes again

## Problem

Plan 548 found that `-harness mission-control` reported failures in plan 484's UI steps (window must fit on screen, station outlines, labels, panel, tracker counts). Not investigated then.

## Diagnosis (run at 1152x648)

Three separate causes, 19 reported failures in all:

1. **Game was wrong: Mission Control overflowed the screen.** At 1152x648 the window was asked to be 921 wide but its content minimum was 1046 (list 330 + detail 300 + rewards 290 + gaps), so it grew past the right edge (rect x 115..1161). `DraggablePanel.FitToScreen` sets the custom minimum to the clamped size, but the children's minimum won. Fix: the three panes' minimum widths are now list 290, detail 240, rewards 260, which sum below the 900 unscaled minimum of the window.
2. **Check was stale (plan 548's step): left the station open and its survey active.** `BuildViewInStationSteps` ended inside the tracking station with an accepted far survey, so plan 484's steps ran in the station (Mission Control "must close", outlines, labels, waypoint panel, click pick all read the wrong state) and the tracker counted 2 active contracts (and the limit line said "at most 2"). Fix: that step now leaves the station and cancels its survey.
3. **Game was wrong: the editor's Contracts panel overflowed at 648 px.** `ContractsWindow` sized its list to 26 px per line up to 420 px, placed at the staging column's top plus 150 px; with two contracts the panel's bottom went past the screen. Fix: the list's height is also capped by the room under the panel's top edge.

The checks' failure messages now carry the rect, viewport and minimum for the fit checks.

## Outcome

`-harness mission-control` passes with no failures at 1152x648 and at 1600x900 (`failures: []`, `passed: true`).
