# 1300-vessel-menu-switch-to.md — "Switch to vessel" in the map's vessel menu

**Status:** DONE (2026-11-01).
**Branch:** `1300-vessel-menu-switch-to`
**Fixes:** owner request 2026-11-01: "clicking a vessel gives a menu, that menu should have option to switch to vessel".

## Problem
The flight view's vessel menu (`Hud.OpenVesselMenu`, right click) already offers "Switch to vessel". The map's menu (`MapView.OpenTargetMenu`, click on another vessel's dot or orbit line) offered only Set/Clear target and Focus.

## Solution
`MapView.OpenTargetMenu` adds "Switch to vessel" for a vessel pick, after Focus. It uses the one existing path: `DemoFreePlaySession.SwitchRefusal(index)` decides (shown as a disabled entry whose tooltip is the reason) and `SwitchControlTo(index)` switches, the same two calls the flight menu, the vessel list and the tracking station use. No new sim code. A failed switch is logged, as the flight menu does. Bodies and waypoints get no such entry. The active vessel is not pickable in the map, and its index is refused ("no such vessel") if it ever were.

Refusals are the session's existing ones (flag, released clamp, asteroid or comet, debris, unowned stranded vessel). The session has no thrust/acceleration refusal and the flight menu has none; this plan does not add one (owner: reuse the existing rules).

## Tests
No sim logic changed. Harness `map` targeting phase (`MapCheck.Targeting.cs`) asserts the vessel menu has "Switch to vessel" and that its enabled state equals the session's refusal. Not run in this worktree (no `GODOT_BIN`); the godot head builds with 0 warnings.
