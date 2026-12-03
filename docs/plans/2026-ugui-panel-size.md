# 2026: uGUI panel size (SystemHeat's toolbar window was 1,580 x 1,181 around a 200 x 371 panel)

**Status:** on the branch `2026-ugui-panel-size` (from `experimental-native-modssupport`), committed on the branch, not pushed.
**Area:** the native mod host's canvas layout (`modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`), the mod-window harness (`godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs`).

## Goal
A mod's uGUI canvas window sizes like the original: SystemHeat's toolbar window is its panel, not a box around the panel and its root.
Owner report: SystemHeat's toolbar window is huge and only a small part of it has information.

## Cause (measured, not guessed)
SystemHeat's toolbar root (`SystemHeatToolbar`) is 200 x 0, has a `ContentSizeFitter` (vertical, PreferredSize) and no layout group, so nothing sizes it.
Its panel (`PanelBase`, a vertical layout group with a fitter) is a child placed by its own anchors: anchor top-left, pivot bottom-right, anchored position
(-1,180, 810) from the root, so the panel lies 1,180 to the left of the root and 810 above it. The mod sets that position on the toolbar's own transform
(`ToolbarPanel.SetToolbarPosition`) and never moves the panel itself.

`CanvasUiRecorder.Window` boxes a zero-height root with the box of its children (plan 1628), and `ChildBox` started the box from the root's own
rectangle. That rectangle sits at the button, so the window was the union of the root (200 x 0 at the button) and the panel 1,180 away:

| | window | panel (children laid out) |
|---|---|---|
| before (probe, `ModBundleTests` setup) | 1,580 x 1,181 (+24 title) | 200 x 371 |
| after | 200 x 371 (+24 title) | 200 x 371 |

The 1,580 is 900 (the root's position from the screen edge, pivot right) plus 680 (the panel's left edge, 1,180 + 200 to the left of the root); the
1,181 is the 810 gap plus the 371 panel. The recorder placed the panel correctly; the box around the root was the bug.

## Fix
- `ChildBox` (CanvasUiRecorder.cs): the box is the union of the root's active children, placed and fitted against the root, and not the root's own
  rectangle. The caller uses the box only for a root no taller than 20, which holds no area of its own (the existing rule for a zero-height root with
  a size fitter and no layout group).
- Layout rules (the mod's other controls), checked and kept: a layout group's preferred size is its padding, its active children's preferred sizes and the
  spacing between them (`GroupPreferred`); a layout element's minimum height floors its group's preferred height (plan 1628); a content size fitter
  grows its object to the preferred size on each fitted axis (`Fit`). Tests pin each rule (`CanvasLayoutTests`).

## Tests
- `CanvasLayoutTests`: `A_zero_height_root_with_a_fitter_is_a_window_as_big_as_the_panel_it_holds` (the 200 x 0 root with its panel 1,180 away:
  window 200 x 114, rows at 24, 54, 84); `A_layout_group_is_as_high_as_its_padding_rows_and_spacing` (4 + 3 x 20 + 2 x 5 + 6 = 80);
  `A_minimum_height_on_a_layout_group_floors_its_preferred_height` (min 100 over a preferred 80 gives 100).
- `ModBundleTests`: `System_heat_window_is_as_big_as_its_panel` (width 199 to 201; the lowest control within 12 of the window's bottom). The existing
  `AssertWindow` no longer requires labels to start inside the window: SystemHeat's title text starts 7 past its 200-wide title strip, where its prefab
  places it, and is drawn so.
- Harness `editor-part-mods -mods-ugui-panels` (`EditorCheck.ModWindows.cs`, `AddUguiPanelsScript`): presses every toolbar button of the mod list in the
  editor, measures each canvas window (panel = window less its 24 title strip; content = the elements that start inside the panel, to the lowest bottom)
  and presses the button again. SystemHeat's window: width within 8 and height within 12 of its content. Writes `uguiPanels` into the report and
  `ugui-systemheat.png`.

## Measured (harness, full `-mods` list of `modhost/README.md`, `KSP-modtest`)
Canvas windows opened by the toolbar buttons of the eight mods that have one (the other buttons open IMGUI windows, which this check does not measure):

| window | before: panel / content | after: panel / content |
|---|---|---|
| SystemHeat `SystemHeatToolbar` | 1,580 x 1,181 / 349 x 374 (ratio 4.53 x 3.16, HUGE) | 200 x 371 / 207 x 374 (0.96 x 0.99) |
| Dynamic Battery Storage `DBSToolbar` | 320 x 377 / 310 x 380 (1.03 x 0.99) | unchanged, 320 x 377 / 310 x 380 |

Content is the elements that start inside the panel's width, to the lowest bottom, less the 24 title strip. After the fix SystemHeat's content reaches
207 because its Body drop-down (x 75, 132 wide) runs 7 past the 200 column in the prefab; the harness allows 8 for that. The title text starts past the
panel's edge (x 207): after the fix the harness counts it as 1 element past the right edge, not as content. Before the fix it sat inside the 1,580-wide
box, which is why the before content reads 349.

Harness: `-harness editor-part-mods -mods-ugui-panels` passed after the fix (`harness-editor-part-mods.json`, `passed: true`), and failed before it on
both SystemHeat checks. Pictures (SystemHeat's toolbar window, the Kerbal X in the editor): before `ugui-systemheat-before.png`, after
`ugui-systemheat-after.png`, both in the session scratchpad. `modExceptions` is 1 in both runs (one `System.AggregateException` at load, not from this change).

Tests: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj` filtered to `CanvasLayoutTests`, `ModBundleTests`, `CanvasUiTests`,
`GuiLayoutSizingTests` (install-backed with `PERIAPSIS_MOD_CORPUS` set): all pass except the two `GuiLayoutSizingTests` label tests in one combined run
(see Not done). Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1,377 passed, Sim 6,222 passed (1 skipped), ModHost
native 459 passed (8 skipped), 0 failed. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Not done / open
- The harness measures the toolbar buttons only. Canvas windows opened from part windows or from other mods' buttons are not measured.
- SystemHeat's `Body` drop-down and title text run 7 units past their column in the prefab. Drawn as placed (the content is measured to them); not clipped.
- Toggle captions are drawn clipped to their element (`Show Overla` in the picture); the head clips a caption to the element's width.
- `GuiLayoutSizingTests`' two label tests fail when they run after `ModBundleTests` in one process (`frame.Single()` sees the bundle tests' canvas
  windows left in the shared runtime). They pass alone and with `CanvasLayoutTests`. Not investigated.
