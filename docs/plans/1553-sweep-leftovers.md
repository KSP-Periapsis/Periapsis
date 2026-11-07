# 1553 - Sweep leftovers (navball, partwindow, hub haze)

**Status:** DONE (2026-11-07). **Fixes:** the three "Harness sweep failures (plan 1541)" entries of `known-bugs.md` (navball rim fit, partwindow `eva`, hub haze), removed.

## Problem
Plan 1541's sweep left three harness failures. All three were stale or fragile checks; no game change.

## Findings
1. `navball` (`rimFitOk`/`match` false): the rim-fit numbers were fine (edge 1.0000000037 at 75 and 89 degrees, limit 1.0001). The failing clause was the rim-arrow test: a marker straight left on the back gives `Atan2(-0, -0.5)` = -pi, the check wanted +pi. The same arrow direction, so nothing is wrong on screen. `Near` in `NavballCheck` now compares the angle as a direction (cos and sin).
2. `partwindow` `eva` (engine window y 299.24 against 274): the window's content is a row shorter after the trip (344 to 316 px). A window the player has placed keeps an anchor to the nearest screen edge (plan 363, `DraggablePanel.ApplyAnchor`) resolved with its current size, so the same anchor gives another top-left. The check now compares with `WindowLayout.Resolve(AnchorOf(before), new size)`, and prints both sizes.
3. `hub` haze: reproduced only with `PERIAPSIS_QUALITY=0` (default quality passed, ratios 0.99 to 1.01). The hub camera stops at `HubController.MaxDistanceMetres` (4500 m), so the 6000 m row was the 4500 m picture again (identical numbers). At 4500 m the buildings are a distant skyline of 20 usable points (1.31); 1500 and 3000 m, with 86 and 51 points, read 1.02 and 1.03, and the picture's haze looks right (no regression seen). The check now takes the rows 1500, 3000 and 4500 m and judges a row only with at least 40 usable points; thinner rows stay in the report.

## Outcome
`-harness navball`, `partwindow` and `hub` pass at `PERIAPSIS_QUALITY=0` (see the hand-back for the runs).
