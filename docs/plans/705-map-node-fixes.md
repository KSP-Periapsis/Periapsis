# 705 Map and manoeuvre node fixes

**Fixes:** the known-bugs entries "Map: the planned node's path changes during the burn", "Map: a zero-delta-v node on a steep suborbital path makes Ap and Pe flicker",
"Map: the body popup appears too late after a click" and "Map: the home planet's name label sits in the middle of the planet" (the hover label of a body seen up close).

## Problem
Four owner reports on the flight map, 2026-10-27 (details were in the known-bugs entries, now deleted).

## Measurements and causes
1. **Planned path moves during the burn.** `PlannedPathDuringBurn705Tests` burns an 820 m/s prograde node (node 150 s ahead, burn 0 to 300 s, centred) from a 100 km orbit and samples the map
   every step. The planned apoapsis went from 8950 km to 7818 km (13 %). Cause: the planned path was rebuilt from the vessel's live state plus the node's remaining (scaled) delta-v; a finite burn
   is not an impulse at the node, so the sum drifted, and a post-moon periapsis (the owner's case) is far more sensitive than an apoapsis. The original keeps the plan fixed.
2. **Ap and Pe flicker.** `ZeroNodeMarkers705Tests` puts a vessel on a 100 km by 2 km radius path and adds a zero-delta-v node; the vessel's elements wobble by 1e-5 per frame. Planned markers came and
   went (0 to 1 of 2 per frame). Cause: the node's planned orbit is the current orbit rebuilt from a slightly older state; the planned apsides were added unless within 1 m of the current ones, and on a
   nearly radial orbit a tiny change moves the apsides far more than 1 m.
3. **Popup too late.** Confirmed by reading: a click on a body waited out the double-click window (0.35 s plus 30 ms) before opening. Harness: 0.38 s or more before, 0.017 s (the next frame) after.
4. **Hover label.** The hover name of a body was shown for any disc over 14 px; a disc that fills the view had its name beside or over it.

## Change
1. `OrbitLineQuery.PinnedFirstPostBurn`, `ManoeuvrePlan.GetChainedStates(..., pinnedFirstPostBurn)`: while the first node is burned (active, or paused with its progress valid) the planned chain starts
   from the post-burn state the session captured when the burn began (`DemoFreePlaySession.PinnedBurnPlannedState`); the plan hash keys on it, so no rebuild per step. Planned apoapsis drift 13 % to 0.25 %
   (the capture is one step after the burn started).
2. A node with under `OrbitLines.UnchangedOrbitDeltaV` (0.01 m/s) adds no planned apsis markers.
3. The body/vessel popup opens at the click; a second click of a double click closes it (every press does) and focuses as before. `MapView.Target.cs` lost the pending-menu timer.
4. `MapCameraRules.HoverNameAllowed`: no hover name when the disc radius is 25 % of the view height or more. A focused body keeps its name past its edge.

## Tests
`PlannedPathDuringBurn705Tests` (pinned stays within 0.5 %, unpinned drifts over 5 %), `ZeroNodeMarkers705Tests`, `MapHoverName705Tests`; `-harness map` with `PERIAPSIS_MAP_PHASE=targeting` records
`secondsFromClickToPopup` and fails above 0.25 s.

## Outcome
See the numbers above. Not changed: the closest-approach and landing predictions (`Target.cs`, `Landing.cs`) still fold the plan from the live vessel and so still move during a burn.
