# 2042: DBS Systems Monitor uGUI layout (power labels, body altitude, heading bars)

Branch `2042-dbs-ugui-layout` (rebased onto the current `origin/experimental-native-modssupport`; plan 2036 is in its history). Source: the owner's review of the DBS
Systems Monitor (`DynamicBatteryStorage`, editor, toolbar `DBSToolbar`, uGUI prefab from DBS's bundle) on the native mod host. Plan 2038 tried to fix
it by sharing spare width in force-expanded groups and was reverted (its content came out 405 wide); this plan finds the rules the host gets wrong.

## Problem

Three symptoms in the editor window (320 x 377, the outer size is right):

1. "Power Generated" and "Power Consumed" wrap onto two lines, and the second line runs over the next row.
2. "Body Solar Altitude" wraps and collides with its slider.
3. The "Power" and "Vessel Situation" heading bars end about 120 short of the panel's right edge.

## Probe (the prefab's layout facts)

`CanvasUiRecorder.LayoutFacts` (in `CanvasUiRecorder.Describe`, the `CanvasTree` diagnostics) prints each object's rect (anchors, pivot, size, position),
layout group flags and padding, layout element sizes, size fitter, and text size, wrap and best fit. The probe run on the branch head showed:

- The window's root is `DBSToolbar`, a horizontal group with a fitter, its own size 200 x 0. The host's window box for a zero-height root is 320 x 240
  (`CanvasUiRecorder.Window`, the "usable box" rule), and the root's one child `PanelBase` is stacked at its **preferred** width, 200. Every column is
  200 wide inside the 320 window: the heading bars end at x = 200 (120 short).
- The horizontal stack (`CanvasUiRecorder.Stack`, horizontal branch) gives each child its preferred width and never distributes the spare width, even
  when the group has `childControlWidth` and `childForceExpandWidth` on.
- A text child with no layout element and no width of its own has a preferred width of 100 (the host's guess, `Preferred`). "Power Generated" (12 px) is
  wider than 100, so it wraps, and the second line lands in the row below (`GenerationData`, `ConsumptionData`).
- The vertical stack gives every child the force-expanded width (`childForceExpandWidth || childControlWidth ? innerW`), even when the group does not
  control the child's width. Vessel rows (`SituationData`, control off, force on) are stretched to the column, which the engine does not do.

## Fix (general, in the uGUI path: `modhost/Stubs/UnityEngine.UI/`)

- `Stack` horizontal: `HorizontalWidths` gives a controlled child its preferred width, and the group's spare width is shared among the controlled
  children in proportion to their flexible width, a child with none counting as 1 under force expand (the engine's CalcAlongAxis and GetChildSizes [P]).
  A child the group does not control keeps its width. The shares are proportional, so they never add up past the group.
- `Preferred` (horizontal): a text with words and no layout element width takes its one-line width (`OneLineWidth`: widest line measured by the head's
  font, plus 4), not the 100 guess.
- `Stack` vertical: the child's width is set only when the group controls it (`childControlWidth`); otherwise the child keeps its own width.
- `Controls.cs`: `HorizontalOrVerticalLayoutGroup.childControlWidth` and `childControlHeight` default to on, as the engine's do. Prefab groups carry their
  own flags from the bundle; only groups built in code see the default.

- Label rule (owner decision, plan 2040's rule on the uGUI path): `CanvasUiRecorder.LabelLines`. A label whose one-line width is at most 15 % over its
  slot (its width less the head's 4 px inset) is drawn on one line at the largest size, down to 7, at which it fits. Longer text wraps at its own size as
  before. The recorder cannot call the head's `ExternalGuiLayer.FitTextSize`, so it measures with the same `MeasureText` the head sets.

## Result

All three symptoms are fixed in the harness (`-mods-ugui-panels`, DBS window: no DBS label wraps, both heading bars reach the panel's right edge).
"Body Solar Altitude" measures 115 in the head's font against a 108 slot, within the 15 % allowance, so it is drawn at 10 px on one line (after
screenshot: `scratchpad/p2042/ugui-dbs-after.png`). The earlier font gap (no layout rule closes it) is now handled by the label rule, not by widening the
slot. Longer text in a slot still wraps.

## Tests

- `modhost/Tests/CanvasLayoutTests.cs`: `A_horizontal_group_gives_its_only_child_the_width_of_its_inside`,
  `A_label_in_a_row_is_as_wide_as_its_words_and_the_spare_is_shared_in_the_row` (the first two rules), and
  `A_label_slightly_wider_than_its_slot_is_drawn_smaller_on_one_line_and_longer_text_still_wraps` (the label rule).
- `godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs` `CheckDbsWindow` (in `-mods-ugui-panels`): no DBS label wraps onto a second line, and each
  "Power" and "Vessel Situation" heading bar reaches the panel's right edge within 4.
