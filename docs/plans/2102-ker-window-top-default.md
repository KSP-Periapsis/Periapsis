# Plan 2102: Kerbal Engineer's flight windows start at the top (a drag or a push is not saved as the mod's own place)

**Status:** implemented in worktree `C:/tmp/w2102-kertop`, branch `2102-ker-window-top` (from `experimental-native-modssupport`). Not pushed.
**Fixes:** no known-bugs entry existed for it (searched `docs/plans/known-bugs.md`).

## Problem (owner, 2026-11-29, mod branch, native host, Kerbal Engineer on)

"Top left KER window still is not moved up to the top by default." The top readout stack (Apoapsis section) must start at the top in a session with no player move.

## Cause (plan 2086's untraced cause 2), with evidence

Kerbal Engineer keeps its window places in its own settings files (`GameData/KerbalEngineer/Settings/SectionLibrary.xml`: `FloatingPositionX/Y` of the
HUD sections; `DisplayStack.xml`: `windowPositionX/Y`) and passes them to `GUI.Window` at the next start. The recorder answered a window with the
rectangle it was drawn at, and the mod stores the answer as its own place. So every place the host made (plan 2086's drag, a head panel's push, the
centring of plan 2022) was written into the mod's file and came back as the window's "own" place in every later session.

Evidence (`-harness ker-flight-drag`, 1920x1080, `-mods KerbalEngineer -bundled-disable Readouts`, install copy with the owner's KER settings removed so the
mod starts fresh; the harness writes the mod's settings into `<saves>-mod-overlay`, not into the install):

- Run on fresh settings (`C:/tmp/w2102out/r8`): sections at (519,0) and (1229,0), the Flight Engineer window at (832,488) (centred). After the scripted drag
  of 60,200 the overlay's `SectionLibrary.xml` holds HUD 1 `FloatingPositionX/Y` = 578.6, 200 (before the fix), and `DisplayStack.xml` holds
  `windowPositionX/Y` = 832.5, 488.1 (the centred place).
- The owner's install copy had HUD 1 at 918.9,0, HUD 2 at 2073.9,0 and the DisplayStack at 2257.5,389.4: places a drag or a push had saved.
- The mod's first pass gives the DisplayStack a zero rectangle (0,0,0,0); it asks for its own centre from its second pass on, so the Flight Engineer
  window's default is the mod's.

## Rule chosen (design choice, stated for the owner)

The original's readout windows are not draggable; the drag is our own addition (plan 2086). So a drag, like a head panel's push, is for the session only:
for Kerbal Engineer flight windows (`KerbalEngineer.Flight.`) the window is drawn where the host puts it, but the mod is **answered with its own place**
(`GuiRecorder.KeepsOwnPlace`), so it never saves a host-made or dragged place and the next start is at the mod's default (the top). The window is also no
longer centred by the host's first-show rule (plan 2022); the mod's own default stands. Other mods keep the old rule (their save follows the player's move).
A place an earlier build already saved stays in the player's settings file (Kerbal Engineer's own file; this repo does not edit it): the owner deletes or
edits `SectionLibrary.xml`/`DisplayStack.xml` once.

## Changes

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `KeepsOwnPlaceOwnerPrefix`, `KeepsOwnPlace`; `Window` returns the mod's passed place (with the window's size) for such owners, and the host's first-show centring skips them.
- `modhost/Tests/GuiPlayerMoveTests.cs`: the 2086 test reads the drawn place from the frame; new `A_Kerbal_Engineer_flight_window_dragged_is_answered_with_the_mods_own_place_so_it_saves_the_top` and `The_stand_in_and_the_sim_name_the_same_Kerbal_Engineer_flight_owners`.
- `godot/Scripts/Harness/Flight/KerFlightDragCheck.cs` (`ker-flight-drag`): fails when a top section is not at y 0 before the scripted move; reports every window (`allWindows`, with the recorder's note). Run it twice on one `-saves` folder: the first run drags, the second must still start at the top.

## Outcome

- Same `-saves` twice: run 1 (`C:/tmp/w2102out/s9a`) top sections at (519,0), (1229,0), dragged to (579,200); run 2 (`C:/tmp/w2102out/s9b`) again (519,0), (1229,0), `failures: []`. The overlay's `SectionLibrary.xml` then holds `FloatingPositionY` 0 for both sections (578.6/200 before the fix). PNG: `C:/tmp/w2102out/s9b/ker-flight-before.png` (top stack at y 0 after a run that dragged), `ker-flight-dragged.png` (the drag still works).
- Quick tier: 570 + 1388 + 6257 passed, 0 failed (three `Passed!` lines). Targeted `GuiPlayerMoveTests|WindowPlacementTests|GuiWindowCentreTests|GuiEventPassTests`: 33 passed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not verified

- The owner's own machine (2560-wide screen, existing saved places); only the 1920x1080 harness.
- Whether the original centres the Flight Engineer window itself: it is the mod's own default here (observed), not read from its code.
