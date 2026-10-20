# 439 - Hotkeys on buttons

**Status:** DONE (2026-10-20). Godot head only (Unity frozen). Branch `439-button-hotkeys`. Builds on plans 273 (key bindings), 340, 438.

## Problem (owner)

Buttons whose action also has a hotkey should show it in parentheses, e.g. "Plant flag (G)", read from the real bindings so a remapped key shows correctly.

## Solution

`UiKit.WithHotkey(button, actionId, inText = true)` marks a kit button as the click twin of an input action. `UiKit.SetHotkeyLabeler` is fed the live `KeyBindings.Label` by `Boot.Hub` (at `BuildHub` and on every settings change), which rewrites every bound button, so a remap shows at once and the label is the player's own keyboard layout cap. With `inText` the label is "Text (K)", clipped when the button fills its width, and the tooltip carries the full label; with `inText: false` (narrow icon buttons) the key is appended to the tooltip.

Bound: crew window Board and Plant flag (`crew.board`, `crew.plant_flag`), Dock (`flight.dock_with_target`), editor Snap (`editor.toggle_surface_snap`), and by tooltip RCS, BRK, GEAR, LGT (`flight.toggle_rcs`, `flight.brake`, `flight.gear`, `flight.lights`) and the warp step buttons (`flight.warp_slower`, `flight.warp_faster`). The hardcoded "(G)", "(U)", "(Enter)", "(;)" in those tooltips are gone.

Not bound: the EVA button of a selected person (the go-outside key sends the first occupant, not the selection), SAS (its tooltip is rewritten each frame), the pause menu (Escape is a frozen key), and buttons with no action key (hub, tracking station, map, most editor buttons).

Also fixed: `CrewPanel.Rebuild` left freed EVA buttons in its list, so boarding from the crew window threw `ObjectDisposedException` on the next refresh (found by the `eva -eva-script hatch` harness).

## Tests

`eva -site pad -eva-script hatch` checks the Board button reads `Board (B)` from the bindings.
