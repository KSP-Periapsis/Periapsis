# Plan 1514: gimbal range in engine details, clamps out of the size readout, warp stop before a launch window

**Status:** done. **Branch:** 1514-gimbal-range-info.

## Problem
1. An engine's details did not say how far it gimbals.
2. A launch clamp part's own mesh still counted in the editor's height and width readout (plan 1513 only left the clamp's truss and anchor out, and the part count, mass and `OfDraft` stats).
3. Warping on the pad toward the launch window to an orbiting target ("LAUNCH IN") could carry the craft past the window.

## Change
1. `PartInfoLines` adds a "Gimbal" row (`#PERI_pi_gimbal`, 7 languages) to an engine's card (editor hover card), read from `ModuleGimbal`: `gimbalRange`, or `gimbalRangeXP/XN` and `YP/YN` (largest of each pair); "3°", or "4° / 1.5°" when X and Y differ, "0°" with no gimbal module. Read once per part definition (`ConditionalWeakTable` on the part node). The in-flight part window shows the same row beside the Engine line (`PartEngineInfo.GimbalText`).
2. `EditorScene.CraftBounds` skips every mesh of a part that is a launch clamp, so the size readout and the size limits ignore it. The count, mass and stats already did (plan 1513, `FacilityLimitRules.OfDraft`).
3. The warp-stop rule of a manoeuvre burn is now `WarpStopDue` (10 s or half a second of wall time at the rate, so a high rate steps down early); `ClampWarpRateCore` applies it to the pad's launch window (landed, target in orbit, once per window) and returns 1x.

## Tests
`PartInfoLines554Tests.Engine_shows_gimbal_range_and_zero_when_fixed`; `PadWarpAndLaunchWindow1489Tests.Warp_to_a_launch_window_drops_to_1x_before_the_window_never_past_it`. Item 2 measures Godot meshes (no unit test; checked by reading the code path).

## Item 4: no lock toast on a path click
A click on an orbit path of a map whose manoeuvre nodes are not unlocked no longer posts plan 1482's lock toast (`MapView.PostLockNotice` and its debounce removed); the disabled "Add manoeuvre node" button's tooltip says what it needs. The `locknotice` map harness phase now expects the path menu open with the button off, its tooltip set and no message posted. `MapLockNotice` itself stays (tests in `Facilities417Tests`).
