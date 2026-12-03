# Plan 2015: mod launcher buttons in the right-hand rail

**Issue:** GitHub issue 19 (owner). The mod toolbar buttons (EVE, FAR, the alarm clock, ...) were drawn as a separate
column of icon tiles at the right edge of the space centre and the editor. The column started at a fixed offset
(hub: 150 px from the top, editor and tracking station: under the career bar) and was not part of the stock rail, so at
some window sizes it overlapped the stock Messages and Alarms buttons.

## Problem (before)

- `ExternalSceneHost` built its own `VBoxContainer` ("ModToolbar") with its own tiles, separate from every rail.
- The space centre's stock rail (`HubView._messageRail`, a plain `VBoxContainer` in a `PillPanel`) had no fit logic.
  Its stock buttons and the mod column were positioned independently, so they collided when the rail grew.
- The editor's mod column sat at the right edge, where the staging panel (340 px wide, `EditorStagingColumn`) also
  stands. Measured on the baseline run at 1152 x 648 (full mod list, `editor-part-mods -mods-scene-toolbar`):
  6 overlaps with the staging panel's buttons (AddStage at x 1082..1124, y 146..174; ConditionChoice; three Remove
  buttons; the MechJeb module menu's Remove), all inside the column's x 1082..1104..1124 range.
- Owner's log (issue 19): 8 lines `Rect2 size is negative` in the space centre with the full mod list (see below).

## Change (after)

1. **One rail class.** `ToolRail` (the flight's rail) gains `stock: false` (no flight tools) and `RemoveExtra`;
   `AddExtra` returns its button. The hub's right-hand rail is now a `ToolRail` (`HubView._messageRail`):
   Messages (with its unread badge), Contracts (career games, hidden otherwise), then the hub's mod tools, then the
   mods' toolbar buttons from `SetExternalButtons`. It is fitted in `HubView.Place` to the space from its top to the
   window's bottom margin, so it wraps or shrinks instead of running off the window or overlapping.
2. **The layer uses the rail.** `ExternalSceneHost(ToolRail? rail)`: the space centre's layer shares the hub rail
   (`Boot.ModScenes`: `new ExternalSceneHost(_hub.View.Rail)`). A layer with no rail (editor, tracking station, main
   menu) owns a `ToolRail` (`stock: false`) at the top right, placed from the layer's width and fitted to its height.
   `Deactivate` clears the scene's buttons from a shared rail.
3. **The editor's staging panel makes room.** `EditorStagingColumn.RightReserve` moves the panel left by the rail's
   width plus a gap while the rail has buttons (`Boot.ReserveEditorRoom`, run when the rail resizes and when the editor
   opens). The panel keeps its width.
4. **Flight and map** already used the flight `ToolRail` (`ExternalGuiLayer.Rail`); unchanged.
5. **Negative-size rects.** `ExternalGuiLayer` drew and clipped mod elements with rects that can have a negative side
   (an element smaller than the inset or cell taken out of it, or the clip of such an element). The engine merges a
   clip or custom rect and logs `Rect2 size is negative, this is not supported` once per draw. Drawn and clip rects now
   go through `ExternalGuiLayer.NonNegative` (drawn at zero size).

## Harness

- `editor-part-mods -mods-scene-toolbar` (`EditorCheck.ModScenes.cs`) checks the editor's and the hub's mod buttons
  against every other visible button in the tree (`CheckModLauncherLayout`, `RailOverlap` in `RailFitCheck.cs`): no
  overlap with a stock button, each button wholly inside the window. The report has `modLayout-editor` and
  `modLayout-hub` (the rects and the failures).
- `rail-fit` (`RailFitCheck.cs`) runs the same overlap check on the flight rail's external buttons.

## Measurements

Full mod list (`modhost/README.md` standard list, 59 names, `PERIAPSIS_MODHOST_NATIVE=1`), KSP-modtest install,
`--resolution` as stated, `--max-fps 30`, `-harness-stall 600`, `--audio-driver Dummy`. Command: `editor-part-mods -mods-scene-toolbar`
(the editor check, then the hub after the editor closes).

| Size | Editor: mod buttons / stock buttons / failures | Hub: mod buttons / stock buttons / failures |
|---|---|---|
| 1152 x 648, before | 9 / 189 / **6 overlaps** (AddStage, ConditionChoice, three Remove, the MechJeb menu's Remove); scenario FAILED | not reached (the editor failure ended the scenario) |
| 1152 x 648, after | 9 / 189 / 0 | 7 / 7 / 0 |
| 1280 x 720, after | 9 / 189 / 0 | 7 / 7 / 0 |
| 1920 x 1080, after | 9 / 189 / 0 | 7 / 7 / 0 |
| 2560 x 1440, after | 9 / 189 / 0 | 7 / 7 / 0 |

Every after run also checks that each mod button lies wholly in the window (no failure at any size). Total mod buttons: 16 (9 in the
editor scene, 7 in the hub scene). The hub's stock count is its right-hand rail.

Negative-size log lines (`Rect2 size is negative`): the owner's log had 8. The after runs have 0 (4 runs). The before count was not
measured: the guard was already in the build for the first harness run, so no run here shows the pre-guard count.

Screenshots (scratchpad): `p2015-before-editor-1152x648.png`, `p2015-before-hub-1152x648.png`, `p2015-after-editor-<size>.png`,
`p2015-after-hub-<size>.png` for the four sizes. The hub before picture shows the mod buttons as a separate column below the stock
pill; the after picture shows one column with Messages, Alarms, the hub tools and the mod buttons together.
The flight rail's overlap check (`rail-fit`) was not run with the full mod list in this pass.

## Tests

- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1377 passed, Sim 6210 passed
  (1 skipped), ModHost.Native 437 passed (7 skipped), 0 failed.
- Build `godot/Periapsis.Godot.csproj --no-incremental`: 0 errors, 0 warnings. The solution build: see the report.
