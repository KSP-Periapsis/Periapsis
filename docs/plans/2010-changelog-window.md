# 2010: Kerbal Changelog's window fills its rectangle; labels wrap; the wheel scrolls the text

Branch `2010-changelog-window`, from `origin/experimental-native-modssupport` (629dacd0). Not pushed.

## Problem

On a new save with all mods enabled, the native host drew Kerbal Changelog's "Kerbal Changelog, 3 mods updated" window (its combined view) at its
full rectangle, 600 x 800, but the text filled about a tenth of it: the text area was a 200 x 200 viewport at the window's top left. The
mouse wheel was reported to move the window; see "Wheel" below.

## Cause

The reproduction is `KerbalChangelogWindowTests` (before the fix: ScrollView 200 x 200 in a 600 x 800 window; labels at their natural width,
1110 wide, past the view's edge).

1. `GUILayout.BeginScrollView(pos, skin.textArea)` (no size options) took a fixed 200 x 200 placeholder. The original's layout scroll view takes the
   space its group has left (width and height, under the window's top-level layout), so a window's text view fills the window.
2. The layout ignored `ExpandWidth` and the style's `wordWrap`. Labels took their natural width; a label wider than its window or view was cut at
   the edge instead of wrapping. The same cause made "Houston, we have a Problem!" (KSPe/TweakScale) cut its text on the right.
   The built-in skin's label style was not set to wrap (the stub's default `GUIStyle` has `wordWrap` false).
3. Wheel: the head's wheel path (`ExternalGuiLayer.Wheel`) only answers a scroll view under the pointer and never starts a window drag; it only
   sends `Scroll`. With a 200 x 200 viewport most of the window (where the owner's wheel was) is not a scroll view, so the wheel did nothing there
   and a press-and-drag on the text (no control under it) started the window's drag (`DragWindow()` makes the whole window draggable, as in the
   original). The wheel-moves-the-window symptom was not reproduced in code or in a test; the change below removes the cause that is visible in
   code (the small viewport) and tests that a wheel answer scrolls the view and leaves the window in place.

## Change

All in `modhost/Stubs/UnityEngine.IMGUIModule/` (the GUI stand-in):

- `LayoutGroup.RightEdge` (a window's inner right edge, a scroll view's content edge less the bar's 8 units), inherited by child groups.
  `GUILayout.WidthOf` gives an item `ExpandWidth` the width its group has left (vertical groups only); `Begin`/`End` do the same for groups.
- `GUILayout.Label` wraps at that width when the style's `wordWrap` is set and the text is wider (`GuiSizes.Wrap`, the 0.6 em estimate `GuiSizes.Text`
  uses). The default skin's label style wraps [H: Unity's built-in label style wraps].
- `GUILayout.BeginScrollView` without a Width or Height option takes the group's remaining width in a vertical group. In a window's top-level
  layout it also takes its remaining height: the view opens with a 200 placeholder, and when the window is done `GuiRecorder.FitStretch` sets the
  height to the window's inner bottom less the view's top and the extent of what follows it, and moves those items by the change (so the
  window is laid out in the same pass, not a frame late). The view's scroll range is clamped after the fit.
- `GUILayout.Window` is unchanged otherwise: the window keeps its rectangle and grows to its content as before.

## Tests

- `modhost/Tests/GuiLayoutSizingTests.cs` (fast, no install): a wrapping label stays inside the window; a label without `wordWrap` keeps its text;
  a stretched scroll view fills the window and the Close button after it stays inside, under the view; a wheel answer (`GuiRecorder.Scroll`)
  scrolls the view and leaves the window's position.
- `modhost/Tests/KerbalChangelogWindowTests.cs` (install tier, `PERIAPSIS_MOD_CORPUS`): the changelog window's text view is more than 80 % of the
  window's height and inside its width, every text label fits the view's width, and a wheel answer over the view scrolls it by 120 and leaves the
  window where it was.

## Outcome

Before: text view 200 x 200 in a 600 x 800 window; labels 1110 wide in a 584 view.
After: text view 584 x 716 in the 600 x 800 window; the Close button at the bottom, inside the window; labels wrap to the view's width.

Not done: the harness before and after screenshots of the window. No harness scenario opens this window on a new save, so they need a
full-mod launch with a picture of the space centre; the modhost tests above are the evidence in this plan.

Test runs: `GuiLayoutSizingTests` and `KerbalChangelogWindowTests` pass (5 tests, with the install); the focused GUI classes (`GuiPressTests`,
`GuiEventPassTests`, `GuiPassAllocTests`, `ModGuiWindowTests`, `CanvasLayoutTests`, `KisInventoryGuiIlTests`) 22 of 22; `AlarmClockModTests` 4 with
1 skipped, after its header assertion was made to compare the text with its line breaks removed (the header "Alarm List" is 65 units wide and
its style now wraps, so the text is "Alarm\nList"). The quick tier of `Periapsis.sln` has three `Passed!` lines (Data 1371, ModHost 430 with 7
skipped, Sim 6210), none failing. `--no-incremental` builds: `Periapsis.sln` 0 warnings, `godot/Periapsis.Godot.csproj` 0 warnings, the
ModHost test project 0 warnings.

## Known limits

- Labels wrap with the 0.6 em estimate, not the head's font; a line may be a few units off the head's measure.
- A stretched view fits only when it sits in the window's top-level layout and no `GUI.BeginGroup`/`BeginArea` follows it in the same window.
- `GUI.DragWindow(Rect)` still makes the whole window draggable (the rectangle is ignored); not changed here.
