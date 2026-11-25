# 2044: the small scan map opens from the big map's icon button, not from a rail button

Status: on branch `2044-small-scan-map-from-big-map`, cut from `origin/main` at `ea75f732` (after plan 2030). Not pushed.

## Goal

Owner decision (2026-11-25): the small scan map opens only from an icon button in the big scan map window, as plan 1699 had it. It has no
rail button of its own. Plan 2030 moved the scan map into the bundled mod `mods/ScanMap` and kept a "Mini map" rail tool, which undid plan
1699's decision.

## What changes

| Where | Change |
|---|---|
| `godot-modapi/Mods/ModUiContributions.cs` | `ModToolContribution` gets `RailButton` (default true). False: the screen still makes the tool's window and the head can open or find it, but the flight rail gets no button. |
| `mods/ScanMap/Head/ScanMapHead.cs` | The small map's contribution is `RailButton: false`. Its icon body is `internal` so the big map's button can draw the same icon. |
| `mods/ScanMap/Head/ScanMapWindow.cs` | The big map's controls row gets `SmallMapButton` (icon, tooltip `#PERI_tool_mini_map_tip`, hidden until `OpenSmallMap` is set) and `OpenSmallMap`, as plan 1699 had them. |
| `godot/Scripts/Hud.cs` | The flight rail adds a button only for tools with `RailButton`. After the windows are made, the big map's `OpenSmallMap` toggles the small map's window (`TogglePanel`). The station's big map has no small map, so its button stays hidden. |
| `godot/Scripts/Harness/Map/MapCheck.ScanMap.cs` | Step 265: asserts no small-map rail button, opens the big map from its rail button, checks the icon button's tooltip and visibility, and presses it. Step 267 no longer toggles the big map with its rail button (it is open). |
| `mods/ScanMap/README.md` | The rail description of the small map and the seam list. |

## What does not change

- The small map's window, its layers and its canvas (`ScanSmallMapWindow`).
- The big map's rail button and its place in front of Messages.
- The mod switch: with the mod off, neither map exists and no small-map button is shown.
- The strings: `#PERI_tool_mini_map` (the contribution's label key, unused on the rail) and `#PERI_tool_mini_map_tip` (the button's tooltip) stay.

## Acceptance

- Flight rail: no button for the small map (`HasButton` false).
- The big map's icon button is visible, shows the small map's tooltip, and opens the small map on the home body.
- Station: the big map's small-map button stays hidden (no small map there).
- Mod off: no scan map rail tools, no window, no small-map button.
- `-harness map -site orbit` (`PERIAPSIS_MAP_PHASE=scanmap`) passes.
