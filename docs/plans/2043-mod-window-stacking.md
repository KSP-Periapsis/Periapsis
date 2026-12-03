# Plan 2043: mod windows stacking over each other in flight

Status: implemented on branch `2043-mod-window-stacking` (based on `experimental-native-modssupport` 3000dd7b); not pushed.
Task doc: `2043-mod-window-stacking-task.md` (same folder).

## Problem

Owner's click review, flight with MechJeb's menu open: MechJeb's Ascent Settings, Orbit Info and Delta-V Stats and KER's flight engineer windows
were drawn over each other, hiding each other's titles and text. In the editor, MechJeb's menu window sat over KER's title strip. The owner also
reported the readouts card drawn over the MechJeb menu list.

## Cause

- **Mod windows did not avoid each other.** Plan 2036's placement (`GuiRecorder.FreeSpot`, `CanvasUiRecorder`) moved a window only off the head's
  panels (`ModReservedHud`). A window the host moved therefore landed on another mod window.
- **A window can move after placement.** `ExternalGuiLayer.Ordered` clamps a window off the tool rail when it draws (`KeptOnScreen`, rail inset).
  Placement ran before that clamp, so a window placed clear of the windows could be pushed onto one beside it. Measured in run `run7-menu`
  (`C:\tmp\p2043-runs\run7-menu`): KER's DisplayStack raw x 768, drawn x 735, over MechJeb's menu. Fixed by registering the tool rail as a
  reserved head panel (see Change 5).
- **MechJeb's E and C title-bar buttons covered the title.** The head drew an unshrunk title at x 8, where those buttons sit (x 10 and 25).
  Unity's default window title is centred (the owner's decision, 2026-11-25); see Change 4.
- **Readouts z-order: no change.** The readouts card (`ModFlightPanels`) is added to the flight root before `ExternalGui` (`Hud.cs`), so the
  mod window layer draws over it. Run `run8-menu` reports the readouts panel (`DataPanel`) at child index 4 and the mod window layer at 29. The
  overlap the owner saw with the MechJeb menu list was not reproduced in any run of this branch (the readouts card sat at x 753+ beside the menu).
  The owner's layout may differ.

## Which windows the host moved (coordinates)

Measured in `run8-menu` at the stacking check (screen 1152x648; drawn and raw positions are the same unless noted):

| Window | Drawn | Raw (provider) | Host placed |
|---|---|---|---|
| MechJeb 2.15.4 (menu) | 341,4 424x401 | 341,0 | yes |
| MechJeb Ascent Guidance | 391,186 371x276 | same | yes |
| MechJeb Ascent Settings | 403,4 346x660 | 403,-12 | yes |
| MechJeb Orbit Info | 417,137 318x375 | same | yes |
| MechJeb Delta-V Stats | 316,248 449x200 | same | yes |
| KER DisplayStack | 144,464 255x94 | same | yes |
| KER SectionWindow | 413,4 252x136 | 413,0 | no (the mod's own) |
| KER SectionWindow | 105,4 236x112 | 105,0 | yes |

"Host placed" is `GuiRecorder.IsHostPlaced` (first-show centring or a head panel push). Windows the mod placed itself keep their place: their
overlaps are reported (`stackingOverlaps`), not failed. In the baseline (`C:\tmp\p2043-runs\before-menu`) Ascent Settings sat at 403,-12 and KER's
SectionWindow at 413,0; those are the mod's own spots.

## What changed

1. `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `WindowSpot` places a window the host moves. It prefers a place clear of the head panels
   and the other mod windows already recorded this pass (soft obstacles), then the panel-only rule (`FreeSpot`), then its own place. A window the
   host has not moved is moved only off a panel. `HostPlaced` marks the windows the host moved; `IsHostPlaced`, `ClearPlaceExists` and
   `OtherWindowRects` are the helpers.
2. `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: the canvas placement call uses `WindowSpot` (placement only).
3. `modhost/Runtime/NativeModuleProvider.cs`: `GuiWindowHostPlaced` (harness diagnostic).
4. `godot/Scripts/Ui/ExternalGuiLayer.cs`: an unshrunk title is centred in the strip (`TitleLeft`), so a title bar's own buttons at the left do not
   cover it. When a button or toggle of the window in the strip would still cover the centred title, the title takes the first clear place: the left
   inset, then just right of each such control. `TitleBox` (harness) uses the same rule.
5. `godot/Scripts/Hud.cs`: the tool rail is registered with `ModReservedHud`. Placement then keeps a host-moved window off the rail, so the draw-time
   clamp does not move it onto another window (the cause above).
6. `godot/Scripts/Harness/Editor/EditorCheck.MechJebTab.cs` (`-mods-menu-tab`): (a) `CheckModWindowStacking`: a host-placed window overlapping another
   mod window fails only when a clear place exists (8 px grid, against every other window and the head panels); mod-placed overlaps are reported
   only; (b) every mod flight panel's child index is below the mod window layer. The scenario closes the other MechJeb windows through their close X
   (`CloseModWindowsExceptMenu`, each pressed once, reported as closed or still open) before it picks a menu entry, and it draws a frame first. No
   window is moved for this. Ascent Guidance is shown again by MechJeb after its close X, so it stays open and reported.
7. `modhost/Tests/WindowPlacementTests.cs`: three `WindowSpot` tests (a mod-placed window keeps its place over another window; a host-moved window
   moves clear of another; a window over a panel with no clear place takes the panel rule).

## Results (branch head, with the harness check)

Build: `Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

Harness (native mods, the standard list, `--max-fps 30`, `-harness-stall 900`; run folders `C:\tmp\p2043-runs\run8-*`):

| Scenario | Result |
|---|---|
| `editor-part-mods -mods-menu-tab` (flight, MechJeb) | passed (`run8-menu`); stacking problems 0; z-order: readouts panel index 4 below layer 29 |
| `editor-part-mods -mods-scene-toolbar` | passed (`run8-toolbar`) |
| `editor-part-mods -mods-button-lifecycle` | passed (`run8-lifecycle`) |
| `-harness modwindow` | `failures` empty in `harness-modwindow-run.json`; the run exits 0 |

Tests: quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, with `PERIAPSIS_KSP_INSTALL` set): Data 1388 passed; Sim 6222 passed,
1 skipped; ModHost 491 passed, 8 skipped; 0 failed. `WindowPlacementTests`: 8 passed (the five from plan 2036 and the three new).

Pictures (copied to the session scratchpad `p2043\`, not committed):
- `before-flight-menu-open.png` (origin tip, `before-menu`): MechJeb's menu and its windows at the flight's start, before any change.
- `after-flight-menu-open.png` (this branch, `run8-menu`): the same scene. Titles are centred and the KER window sits at 144,464.
- `after-flight-after-closes-smart-open.png`: after the scenario's closes and the Smart A.S.S. entry opened.

## Open items

- The mod's own spots are kept (as briefed). Ascent Settings (403,4) and Orbit Info (417,137) still overlap the menu window where the mod put them.
- The MechJeb windows Ascent Guidance is shown again after its close X; the harness reports it still open.
- The cause of the earlier DisplayStack overlap (run `run7-menu`) is confirmed: the rail clamp after placement. Its fix is Change 5.
- The title centring follows the owner's decision (Unity's default window title); the exact title alignment in the install was not checked.
