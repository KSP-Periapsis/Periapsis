# Plan 2078: placement of Kerbal Engineer and MechJeb windows (first show, moved windows)

**Status:** implemented in worktree `C:/tmp/p2078-wt`, branch `2078-ker-window-placement` (from `origin/experimental-native-modssupport`). Not pushed. Acceptance judged at 1920x1080 only (owner decision, 2026-11-27).

## Owner decision (binding for this plan)

Do not design for less than 1080p. Acceptance is judged at 1920x1080 only. Smaller sizes need no fix and no picture, as long as nothing crashes. The 1280x720 items of the brief (the popup over the DisplayStack corner, the Build window over the parts list header at 1280x720) are dropped and not measured further. The 1280x720 pictures of this work are crowded, and that is accepted.

## Problem (owner, plan 2064 and 2069 follow-ups)

1. Flight: KER's launcher popup (`FlightAppLauncher`, canvas) is placed left of the rail (`RailSpot`) without checking other windows.
2. Editor: KER's Build window (852 px wide) must not cover the parts list or staging; it may cover the 3D view.
3. A KER editor overlay the player moved returns to its home after close and reopen.
4. MechJeb windows open by default on a fresh install (Ascent Guidance, Ascent Settings, Delta-V Stats, Orbit Info) cover the head panels and each other.

## Causes

- `GuiRecorder.WindowSpot` moved an IMGUI window for a head panel, or for another window only when the host had moved it before (`relocatedBefore`). A window first shown over another mod window kept its place, so two default windows stayed stacked.
- `OtherWindowRects` only saw windows recorded earlier in the same pass, so the answer depended on pass order.
- `NearestClear` found no clear place on a crowded screen and the fallback kept the window where it was.
- `RailSpot` ignored every window.
- `PlayerMoves` and `LastAnswers` were forgotten when a window was not shown, so a player move did not survive a close.
- The navball (a head panel in flight) was not registered with `ModReservedHud`.

## Changes

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`
  - `OtherWindowRects` also counts the windows of the last repaint pass (`PreviousRects`, set in `EndPass`), so a window recorded later in a pass is still an obstacle.
  - A window's first show, and every later pass of a window the host placed, keeps off the other windows (`HostPlaced || first`). The Kerbal Engineer editor overlays use the same rule.
  - `LeastOverlapSpot`: when no place is clear of every obstacle and a window keeps off the others, it takes the place with the least weighted overlap (panel area x 1000, window area x 1), nearest on a tie. Otherwise the panel-only rule (`FreeSpot`) is unchanged.
  - `RememberedSpots`: a window the player moved keeps its place for the session, shown again or not. A reopened window with a remembered place is not centred and is not moved by the placement rules.
  - `ForgetWindowMemory()` (tests only).
- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: a canvas window's first show (`firstShow`, the root not yet in `Positions`) uses the same window rule, with `OtherWindowRects(w0)`. This covers the KER popup (`RailSpot`) and MechJeb canvases.
- `godot/Scripts/Hud.cs`: `ModReservedHud.Add(Navball)`. The navball is a head panel that mod windows keep off.
- `modhost/Tests/WindowPlacementTests.cs`: 4 new tests (crowded screen covers a window before a panel; least overlap; first show over another mod window moves off it and stays; a player-moved window returns to its place when reopened). Test state is cleared in the constructor and `Dispose`.
- `godot/Scripts/Harness/Editor/EditorCheck.KerWindows.cs`: after the drag, closes all Kerbal Engineer windows, reopens them and checks the moved Vessel overlay keeps its place (`movedAfterReopen`, `ker-windows-moved-reopened.png`).

## Evidence (1920x1080)

- Flight pad-idle, KER popup pressed (`harness-pad-idle.png`, run `C:/tmp/p2078-runs/pad2-19201080`): no window covers another window or a registered head panel. The popup is left of the stage column and clear of the MechJeb and KER windows. It is not placed beside the rail button: the nearest clear place is further left.
- Editor, Kerbal X in the VAB, default Build window, overlays and MechJeb window (`ed9-1920`): `passed: true`. The Build window (545..1397, y 66..234) clears the parts list (right edge 545) and the staging (left edge about 1565). The two overlays sit above the symmetry bar and clear each other. Moved-reopen: Vessel at (500,817) before and after close and reopen (`movedAfterReopen`).
- Baseline at the same 1920 scene (`edbase-1920`, commit ec21d4ba): `passed: true`; Resources overlay placed at (1126,766), clear of Vessel.

## Known limits (not judged, per the owner's decision)

- At 1280x720 the flight picture is crowded: the KER popup covers about 25 px of the DisplayStack's corner and part of a MechJeb window. Not fixed.
- At 1280x720 the Build window and an overlay still cover the parts list or the staging on some layouts. Not fixed.
- The KER popup at 1920 sits left of the rail, not beside its button (the nearest clear place).
- A player move of a Kerbal Engineer overlay is kept only for the session (the `RememberedSpots` store), not across a restart.
- Diagnostic `WindowNotes` remain.

## Verification

- Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter WindowPlacementTests|GuiPlayerMoveTests|GuiEventPassTests|GuiLayoutSizingTests`: 36 passed.
- Builds: see the commit message and the hand-back.
