# 2068-rail-placement.md — The mod launcher row moves out of the editor's staging and the station's panels

**Status:** DONE in branch `2068-rail-placement` (uncommitted until the owner says so). Not pushed.
**Branch:** `2068-rail-placement` (from `experimental-native-modssupport`).
**Scope:** the mod launcher rail (the native mod layer's toolbar buttons) in the editor and the tracking station. The space centre's rail, the flight and the hub are unchanged.

## Goal

With the full standard mod list (58 mod folders), the mod launcher rail overlapped other windows: in the editor it ran into the staging column's edge
and in the tracking station it covered the vessel and info panels at the top right. The owner's decisions:

1. Editor: the buttons go to the bottom, to the right of the symmetry bar, as a horizontal row that wraps when long.
2. Tracking station: the buttons go to the free space at the top.
3. Flight and the hub stay as they are.

## Problem

`ExternalSceneHost` (plan 1620, with plan 2015's shared rail) gave the editor and the station a column of buttons at the top right under the career bar. A column
is 58 px wide and as tall as the mod list, so with the full list it sat on the staging column (the editor shrank the staging panel by the rail's width, which
left the column over the vessel panels of the station, and the station had no reserve at all). The station's column covered its right-hand panels.

## Design

- **`ToolRail` horizontal mode (`ToolRail(..., horizontal: true)`).** The same buttons, chunked the same way as the vertical rail (plan 1797): the holder is a column
  of rows instead of a row of columns. `FitToWidth(width)` puts as many buttons in a row as the width holds (the pill's horizontal padding is `PanelPadding`) and
  wraps into more rows, as even as the count allows. The buttons keep their full size (no height scaling in a row).
- **`ExternalSceneHost(rail, horizontalRail)` and `RailPlacement`.** A layer that owns its rail can be given a placement delegate, called each frame it is shown.
  The editor and the station set one; the default (a column at the top right) stays for the main menu.
- **Editor (`Boot.ModScenes.cs` `PlaceEditorRail`).** The row is four buttons wide at most (`EditorRowWidth`) and sits at the editor's bottom margin, with its right
  edge a gap left of the staging column. The symmetry bar keeps its width and moves left of the row (`SymmetryBar.RightReserve`, the row's width and a gap; none when
  the row has no buttons). The staging column is no longer moved (`StagingColumn.RightReserve` stays 0).
- **Editor on a narrow window.** The row's room is the gap between the parts list (`CataloguePanel`, the visible panel, not the full-rect catalogue control) and the
  staging column, and its left edge also clears the symmetry bar's minimum width. At 1152 px the room is about 240 px, so the row is two buttons wide and four rows tall
  rather than the bar running under it. The row's width is passed as the bar's reserve, not the row's measured size (the measured size lags a frame behind the fit).
- **Station (`Boot.ModScenes.cs` `PlaceStationRail`).** The row sits in the band under the station's top bar, from the right edge of the vessel list (`TrackingStationView.ListPanel`:
  the list is wider than its nominal 340 px on a narrow window, about 389 px at 1152) to a gap left of the right-hand column, and starts level with the list's top. The first design
  put it to the right of the top bar; on a 1152 px window that band is about 55 px (the top bar's contents are about 720 px wide), too narrow for one button.
- **Mod windows.** `ExternalGuiLayer.RailInset` took the rail's width at the right edge off the mod windows' room; a horizontal row takes none (`ToolRail.Horizontal`).

## Measurements

Harness `rail-placement` (new, `godot/Scripts/Harness/Editor/EditorCheck.RailPlacement.cs`): the assembly building empty and with the Kerbal X, the hangar empty and
with the Aeris 4A, the tracking station; each row's rectangle against every visible `PanelContainer` and `Panel` of the tree (the rail's own pill excluded), every
button against the window, and one press of the first mod button (its on state or its windows change). Run with `PERIAPSIS_MODHOST_NATIVE=1` and the standard
`PERIAPSIS_MODHOST_NATIVE_MODS` list (58 folders), `--max-fps 30`, `--audio-driver Dummy`, a temporary `-saves`.

Button counts (the number the provider lists for each scene; the list is not changed by this work): editor 7, station 4. Before: the same 7 buttons in the editor
(the earlier screenshot of the same run before the change shows the same seven), the same 4 in the station. After: 7 and 4, every button on screen, one press
reaches its mod in each scene.

Final run (`rail-placement`, the build of this commit; each size is one process that enters the assembly building empty and with its craft, the hangar empty
and with the Aeris 4A, then the tracking station). Every size: zero failed checks, every button on the screen, every row clear of every visible panel,
and the first mod button of the editor and of the station reaches its mod (on state or its windows change).

| Size | Editor row (x, y) | Editor buttons, rows | Station row (x, y) | Station buttons, rows | Panels checked |
|---|---|---|---|---|---|
| 1152x648 | x 649..788, y 375..596 | 7, 4 | x 395..656, y 72..134 | 4, 1 | 8 to 50 |
| 1280x720 | x 655..916, y 553..668 | 7, 2 | x 395..656, y 72..134 | 4, 1 | 8 to 50 |
| 1920x1080 | x 1295..1556, y 913..1028 | 7, 2 | x 395..656, y 72..134 | 4, 1 | 8 to 50 |

The pictures are `rail-editor-vab-empty-<w>x<h>.png`, `rail-editor-sph-craft-<w>x<h>.png` and `rail-station-<w>x<h>.png` in the run folder (not in the repo).
Looked at (the final runs): the 1152x648 editor with the craft (the two-wide row to the right of the bar and left of the staging column). The 1280x720 station and
SPH pictures were looked at on the builds before the last two layout fixes; the station row now sits between the list and the right column under the top bar.

Iterations that the harness caught (kept here so the next change does not repeat them): a row beside the top bar overlapped the station's list and info panels at 1152
(the top bar is about 720 px wide there); a row bottom at the editor's bottom margin ran into the transient "Loaded <craft>" line; a catalogue rect taken from the full-rect
control made the row a single tall column; a bar reserve taken from the row's measured size lagged the fit.

Not checked by the harness: the SPH's "Static Analysis" sheet (a plain control, not a `PanelContainer`/`Panel`) is drawn across the editor's middle; at 1280x720 the
row's top edge sits about 12 px inside its lower rim, on empty dark space. The row's bottom is the bar's bottom on purpose (lower, it runs into the transient status line).
The picture was looked at; the check cannot see the sheet.

Build and tests: `dotnet build godot/Periapsis.Godot.csproj` 0 errors, 0 warnings; quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1389 passed,
ModHost.Native 533 passed (8 skipped), Sim 6235 passed (1 skipped), zero failed. The head has no unit tests; the harness scenario above is its check.
Counts before and after: the provider lists 7 editor buttons and 4 station buttons; this change moves them and does not change the list (the editor's 7 were the same 7 in the
screenshot taken before the change, `editor-toolbar-vab.png` of the same mod list).

## Not done / notes

- The SPH's "Static Analysis" sheet (a plain control, not a `PanelContainer`) is drawn across the editor's middle and is not in the check's view. The row's bottom is
  at the editor's bottom margin so it clears the sheet at 1280x720; the picture was looked at, not measured by the harness.
- A part window the stock editor opens on a craft load (the resource readout) can sit under the row; the window is movable and the row is drawn above it.
- Core or mod branch: `ToolRail.cs` and `SymmetryBar.cs` exist on `main` and the horizontal mode and the reserve are core head code. `ExternalSceneHost.cs`,
  `Boot.ModScenes.cs` and `ExternalGuiLayer.cs` exist only on `experimental-native-modssupport` (the native mod layer is not on `main`), so the placement itself is mod-branch
  work; the owner decides whether the two `main` files go over.
