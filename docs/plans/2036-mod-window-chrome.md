# Plan 2036: mod window chrome (title, close X, placement against the head's panels)

Status: implemented on branch `2036-mod-window-chrome` (based on `experimental-native-modssupport`); not pushed.
Task doc: `2036-mod-window-chrome-task.md` (same folder).

## Problem

Mod windows drawn by the head had four visible faults:

1. A canvas (uGUI) window showed its root object's name as its title (`SCAN_BigMap`, `DBSToolbar`, `SystemHeatToolbar`).
2. A mod window had no way to be closed from the head, other than its rail button.
3. A mod window first shown at the top left was placed over the editor's own panels (top bar, space centre card, staging panel).
4. The title strip check (plan 2034) rejected a mod's own title bar controls that sit beside the title (KER's header toggles).

## Decisions (owner and coordinator)

- A canvas window has no title text. Its owner is `Canvas:<root object name>`; its title is empty and the strip holds the close X only.
- Every mod window has a close X at the top right of its title strip (14 px box, 4 px in from the frame's edge, centred in the strip). It presses the
  window's rail button when it has one (a second press, as the rail's does), so the mod's own callback clears its state. A window with no button is hidden
  until the mod shows it again.
- Placement against the head's panels (ModReservedHud): a window is moved off a panel it covers. The check runs on every pass, not only the first show,
  until the player has moved the window (the player's place wins). A panel with no size yet holds the decision (its first layout).
- No clear place: when no place beside the panels is clear of them (a window wider than the room), the window takes the least-overlap place on the
  screen (nearest on a tie), not its original place. The check fails only when a clear place exists and the window still covers a panel.
- Title strip rule (extends plan 2034): a button or toggle may start inside the title strip when it does not cover the title text. A control that starts
  above the strip, or covers the title text, still fails. The head's close X is not part of the rule.

## What changed

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `FreeSpot` returns the nearest clear place, else the least-overlap place (new `Overlap`
  helper, grid searched only when no edge candidate is clear, 16 px steps). The first-show block is a per-pass check until the window is in `PlayerPlaced`
  (set by a drag, pruned with `Shown`).
- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: `ShownRoots` removed; the same per-pass check until `MovedByPlayer`. Canvas window title is empty;
  `ButtonOwners` maps a window to the rail button it sits on.
- `modhost/Runtime/NativeModuleProvider.cs`: `GuiClose` presses the window's button (or hides it); `_hiddenWindows` forgets a window once a pass
  does not show it. `LastGuiClose` is a harness diagnostic.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: the close X is drawn and takes the press (`CloseBox`, `OnCloseBox`); the title is fitted to leave room for it
  (`TitleBox`, the drawn title's extent for the harness). `LastPressNote` is a harness diagnostic.
- `godot/Scripts/Ui/ModReservedHud.cs` (new), with registrations in `HubView`, `EditorStagingColumn`, `EditorTopBar`, `StageStackView`: the head's
  panels a mod window must not cover.
- `godot/Scripts/Harness/Boot/ModWindowControls.cs`: `TitleStripProblems` (button or toggle beside the title is allowed), `RawTitles`, `OverReserved`.
- `godot/Scripts/Harness/Boot/ModWindowCheck.cs`, `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`, `EditorCheck.ModWindows.cs`,
  `godot/Scripts/Harness/Flight/ScansatFlightCheck.cs`: checks for the rules above; canvas windows are found by owner (`Canvas:<name>`), not title.
- `sim/World/ExternalModules.cs`: `GuiClose` on the provider interface (default: ignored).
- `modhost/Stubs/Assembly-CSharp/Toolbar.cs`: the anchor records its button's owner.
- `modhost/Tests/ScansatFlightTests.cs`: canvas window found by owner.

## Diagnoses

- **KER BuildAdvanced / SystemHeat first shown before the staging panel registered its rectangle**: the first-show check ran once. Fixed by the per-pass check.
- **KER window not moved (first attempt)**: the check found no clear place beside the 340x494 staging panel and the 1076-wide top bar. The old FreeSpot returned
  the original place. Fixed by the least-overlap fallback. Verified: KER now at 0,66 (852x168), with an overlap of about 148 x 98 px on the staging panel's
  top-left corner (see the screenshot below).
- **DBS close X, rail button still on**: there is exactly one DBS button (`toolbar/1/DynamicBatteryStorage.UI.SystemsMonitorUI`), so it is not a stale
  second button. In the first runs the harness pressed a box computed from its own snapshot of the window, which differed from the layer's drawn copy;
  the press missed the box and reached the window body instead. The harness now takes the box from the layer's own window. With that, the press hits the
  close X, `GuiClose` finds the window's button, the rail button goes off (`on=False`), and the window closes. No double toggle was found.

## Test runs (branch head before the commit)

All runs use `-harness ... -install <install> -harness-stall 900` with the standard mod list (`PERIAPSIS_MODHOST_NATIVE=1`,
`PERIAPSIS_MODHOST_NATIVE_MODS` from modhost README section "The standard `-mods` list"), `--max-fps 30`, `--audio-driver Dummy`, a fresh run folder.

| Scenario | Result |
|---|---|
| `-harness modwindow` | no failures (the FAR close X case passes; `firstShownOverHud` and `rawTitles` empty) |
| `-harness editor-part-mods -mods-scene-toolbar` | `passed: true`; KER and SystemHeat first shown with no clear place for KER (`ClearPlaceExists: false`); DBS close X closes it and the rail button goes off |
| `-harness editor-part-mods -mods-ugui-panels` | `passed: true`; `uguiProblems` empty |
| `-harness editor-part-mods -mods-button-lifecycle` | `passed: true` |

Build: `Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.

Tests: quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, with `PERIAPSIS_KSP_INSTALL` set): three `Passed!` lines, Data 1388 passed, ModHost 483 passed and 8 skipped, Sim 6222 passed and 1 skipped, 0 failed. Touched modhost tests
(`WindowPlacementTests`, `ScansatFlightTests`, `GuiTestIsolation`, `ModBundleTests`, `WrapCacheTests`): 8 passed, 13 skipped (install-gated; skipped
in this run even with `PERIAPSIS_KSP_INSTALL` set to the mod-test install, which is not the reference install the install-gated tests read).

Screenshot: `editor-mod-window.png` of the scene-toolbar run (the run folder is kept out of the repo). It shows the editor with KER at
top left (its header toggles under the MechJeb window, its close X over the COMPACT toggle), MechJeb's window, and SystemHeat's Systems Monitor window
left of the staging column, which is at the right edge. No before picture exists: no run on `origin/experimental-native-modssupport` was taken for the
same scene, so this is an after-only record.

## Open items (not fixed here)

- The head's close X sits over the right-most header control of KER's window (COMPACT). A click on that toggle's right edge closes the window. The
  owner should decide: reserve room for the X in the strip, or move the X out of the mod's control area.
- KER's window (852x168) covers about 148 x 98 px of the staging panel's top-left corner, because no clear place exists on the test screen. Accepted by the
  least-overlap rule; a screen with room would avoid it.
- `-mods-ugui-panels` takes about 2 minutes to load and then needs the full 900 s stall window; it looked hung while its report was still being written.

## Outcome

- Canvas windows show no raw object names; every mod window has a close X that presses its rail button; the rail button follows the close X.
- Mod windows first shown over a head panel are moved off it (or to the least-overlap place when none is clear), on every pass until the player moves them.
- Title bar controls beside the title pass the strip check (KER's header toggles).
- All four harness scenarios pass; both projects build with 0 warnings.
