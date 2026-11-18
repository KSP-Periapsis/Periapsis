# 1797-tool-rail-fit.md — The flight tool rail fits any window height

**Status:** DONE (2026-11-18), on branch `1797-tool-rail-fit`. Companion task doc: none (a one-head layout fix).

## Goal

The flight tool rail (the right-hand column of tool buttons, `godot/Scripts/Ui/ToolRail.cs`) must show every button at any window
height. Buttons that run off the bottom of the screen cannot be clicked, and mod buttons are added at the end, so they are the first
to go.

## Problem

- At 1152 x 648 the rail ran from the top margin down to y 610, so its bottom buttons sat under the warp bar (bottom right) and the
  rail overlapped the bar (`hud-layout`'s panel overlap list reported `warpBar / toolRail`). Any further button (a career's contracts
  tool, a mod's button) pushed the last ones under the screen edge.
- The rail had one column and a fixed button height (`UiTheme.RailButtonHeight`, 50 units), whatever the window.

## Decision

- The rail fits the space between its top margin and the warp bar's top (`Hud.Place` computes it: `size.Y - margin - WarpBar.Size.Y - gap - margin`).
- Buttons keep their width and shrink in height first, down to `ToolRail.MinButtonScale` (0.8, a 40 px button; the icon and caption fit it).
- When they still do not fit, they wrap into a second (third, ...) column, column-major (the first column holds the first buttons, read top to bottom),
  as the original game's app launcher does. Columns are balanced (the rows of each column are `ceil(count / columns)`).
- The pill's own vertical margins (`PillPanel`, a Gap at each end) are subtracted from the space.
- A tool added after the stock set (a mod's button) goes at the end: `ToolRail.AddExtra(id, label, icon, tooltip)`; the layout is redone.
- `ToolRail.FitTo` is idempotent: a call that changes nothing does nothing, so the `Resized` cascade from `Place` ends.
- The rail's `Size` is reset after each relayout (a Control keeps its last size when its minimum shrinks; the first build left the rail 876 px tall).
- Map view: the same rail (the map runs on the flight HUD), so the same fit applies. The hub's own rail (`HubView`, three buttons) is short and was not changed.
- The version label strip (`VersionLabel`, bottom-left) is not touched: the rail never reaches the bottom edge.

## Harness

`-harness rail-fit` (`godot/Scripts/Harness/Flight/RailFitCheck.cs`, craft Kerbal X on the pad): `-rail-extra N` adds N fake extra buttons
(`harness-extra-1..N`). It measures the rail and every button against the viewport and the warp bar on the pad and in the map, and writes
`rail-flight-<w>x<h>.png` and `rail-map-<w>x<h>.png`. It exits 1 when a button is off the screen or the rail runs into the warp bar.

## Outcome

Measured with the harness (`harness-rail-fit.json`), window bottom edge and warp bar top:

| Window | Buttons | Columns | Button height | Rail (y) | Warp bar top | Off screen |
|---|---|---|---|---|---|---|
| 1152 x 648, stock | 11 | 1 | 48 (scale 0.96) | 18..588 | 594 | none |
| 1152 x 648, +6 extra | 17 | 2 | 40 (0.8) | 18..414 | 594 | none |
| 1920 x 1080, stock | 11 | 1 | 50 (full) | 18..610 | 1026 | none |
| 1920 x 1080, +20 extra | 31 | 2 | 40 (0.8) | 18..715 | 1026 | none |

Before the change, 1152 x 648 stock: rail y 18..610, overlapping the warp bar (`hud-layout` reported `warpBar / toolRail`).
Hub (two buttons, Messages and Alarms, with a career's contracts tool), 1152 x 648: fits, unchanged.

Known limit: a two-column rail is 139 px wide, and at 1152 x 648 its left edge (x 995) sits 3 to 5 px under the data panel's right
edge (x 1000; the data panel is placed from the centre column's right edge, not from the rail). It needs 14 or more buttons at a
648 px height. Fixing it means narrowing the readouts or the rail's labels; not done here.

Screenshots: `C:\tmp\rail-shots` (flight and map at each size, and the hub).
