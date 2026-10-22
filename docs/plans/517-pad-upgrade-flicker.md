# 517 - Upgrading the launch pad made the whole space centre flicker

**Branch:** `517-pad-upgrade-flicker`. **Fixes:** owner report of 2026-10-22 after plan 510. Owner data point: upgrading the VAB did not flicker, only the pad.

## Problem

Measured with a per-frame probe in `-harness facilities` (new `ProbeUpgrade`), before the change:

- A pad upgrade (level 1 to 2) moved the site root by **0.725 m** in one frame. Plan 510 anchored the site frame on the pad's own level marker (`LaunchPad_spawn`), and the markers of two levels differ sideways as well as in height; 510's radial deck correction cancelled only the height. `OnFacilityLevelChanged` then called `Reanchor`, so every building jumped. Other buildings (tracking station): 0 m.
- The pad and the crawlerway (which follows the pad) were freed at once and rebuilt over several frames: 3 of 11 sampled frames had a building missing. This predates 510 (plan 417) and applies to any upgrade, but only the pad has followers that are big and slow to extract, which is why the VAB did not read as flicker.

## Change

- `Boot.BuildSiteFrame`: the frame is made once, from the level-3 marker at the stock pad point (identical to the level-3 frame as before), and kept. The session pad (deck, craft rest point, runway strip) is placed on this level's marker in that fixed frame (`LocalToBodyFixed`), so it is at the model's marker horizontally too. `OnFacilityLevelChanged` no longer re-anchors.
- `SpaceCentreNodes.Refresh`: the old model stays drawn (`_retiring`) while the new one builds hidden, and is swapped in the frame the new tree is complete (`SwapIn`). `IsDrawn(name)` reports it.
- Harness: `ProbeUpgrade` in `FacilitiesCheck` upgrades the pad and the tracking station in the hub and reports frames sampled, frames with a building not drawn, and the site root's maximum move; the scenario fails on any.

## Outcome

`-harness facilities` (1152x648, low quality), new check on: pad upgrade 17 frames sampled, 0 frames with a building not drawn (was 3 of 11), site root move 0 m (was 0.725 m); tracking station 0 and 0. Scenario passed, including the runway launch on the level-1 strip (x = -1153.1, z = 494.7) and the level-1/2/3 marker checks. Seating of every building (plan 510) is unchanged by construction: the plane is `stock pad - level-3 marker height + 24.8`, the same as 510 gave at every level, and the model-only `FacilitySeating510Tests` do not depend on the frame. A pre-510 baseline run was not made; by reading, before 510 the frame was fixed (the pad never moved), so only the missing-building gap existed then.
