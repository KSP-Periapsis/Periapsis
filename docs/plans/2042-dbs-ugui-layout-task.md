# 2042 task: DBS Systems Monitor layout

Status: done on branch `2042-dbs-ugui-layout` (rebased onto the current origin). The commit and test numbers are in the plan's hand-back.

## Done

- [x] Probe: `CanvasUiRecorder.LayoutFacts` (the `CanvasTree` diagnostic) prints each object's rect, group flags and padding, layout element, fitter and
      text facts. The probe's dump was replaced by the assertions below (no probe code is left in the harness).
- [x] `Stack` horizontal: `HorizontalWidths` shares the spare width among controlled children by flexible width (force expand counts 1).
- [x] `Preferred`: a text with words takes its one-line width (`OneLineWidth`), not the 100 guess.
- [x] `Stack` vertical: a child's width is set only when the group controls it (`childControlWidth`).
- [x] `HorizontalOrVerticalLayoutGroup.childControlWidth/Height` default on (the engine's default).
- [x] Label rule (`CanvasUiRecorder.LabelLines`, the coordinator's decision, plan 2040's rule on the uGUI path): a one-line label within 15 % of its slot is
      drawn on one line at the largest size that fits (down to 7).
- [x] Unit tests (`modhost/Tests/CanvasLayoutTests.cs`): `A_horizontal_group_gives_its_only_child_the_width_of_its_inside`,
      `A_label_in_a_row_is_as_wide_as_its_words_and_the_spare_is_shared_in_the_row`,
      `A_label_slightly_wider_than_its_slot_is_drawn_smaller_on_one_line_and_longer_text_still_wraps`.
- [x] Harness check `CheckDbsWindow` in `-mods-ugui-panels` (no DBS label wraps; the heading bars reach the panel's right edge), and `ugui-dbs.png`.

## Runs (`C:/tmp/p2042-runs/`, deleted after the copies; the `-mods-ugui-panels` run needs `-install`)

- `probe2` (before the fix): all three symptoms, the probe dump.
- `fix1`: share among columns, no vertical rule. Failed: "Mm" 405, "km" 404, "Vessel Orbital Altitude" 339 past the 320 right edge (the vertical stack
  widened uncontrolled rows to the column).
- `fix2`: vertical rule and control default on. Failed on one check: "Body Solar Altitude" wraps.
- `fix3`: plus the measured width in the message: 115 in a 108 wide label.
- `fix4`: plus the DBS PNG. Same one failure.
- `toolbar1` (`-mods-scene-toolbar`, fix4 code): passed.
- `after1` (label rule, on the rebased branch): `-mods-ugui-panels` passed, no uGUI problems. After PNG:
  `<scratchpad>/p2042/ugui-dbs-after.png`.
- `after2` (`-mods-scene-toolbar`, label rule): see the hand-back.

## Screenshot (after1, `ugui-dbs-after.png`)

The DBS window, 320 wide, in the Vehicle Assembly Building. "Systems Monitor" title; "Power" and "Vessel Situation" bars run to the window's right edge.
"Power Generated" and "Power Consumed" each on one line with their ▶ and value. "Body Solar Altitude" on one line, drawn smaller than the other labels
(10 px), its field and slider clear. "Vessel Orbital Altitude" and its field fit. "Advanced" at the bottom. The battery and efficiency pictures in the power
block are drawn wide (untextured images with no size of their own, the host's 100 guess; not changed here).

## Tests

- Canvas set (`CanvasLayoutTests`, `CanvasUiTests`, `ModBundleTests`, `ScanIconsBundleTests`, `WindowPlacementTests`, `GuiLayoutSizingTests`,
  `WrapCacheTests`): 43 passed, 7 skipped (install-backed), 0 failed.
