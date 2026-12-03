# 2012: a mod window's wheel moves the view, not the window; GUI labels wrap in their rectangle

Branch `2012-mod-window-wheel-wrap`, from `origin/experimental-native-modssupport` (377d576c). Not pushed.

## Problem

Owner's report (2026-11-24, after plan 2010):

1. Kerbal Changelog's "N mods updated" window: the wheel over the text moved the whole window down, and the text stayed where it was on
   screen.
2. KSPe/TweakScale's "Houston, we have a Problem!" dialog: its message ran past the window's right edge.

Plan 2010 had made GUILayout labels wrap. The owner's dialog is not a GUILayout dialog: it is KSPe's `KSPe.UI.MessageBox` (`GUI.ModalWindow`),
whose `WindowFunc` calls `GUI.Label(Rect, msg, text_style)` with an explicit rectangle. Those labels did not wrap in the stand-in.

## Cause

Measured in the harness (`-harness modwindow`, the full 60-mod list, the Changelog window in the space centre) before the change:

1. **Window moved by the scroll.** `ExternalGuiLayer.KeptOnScreen` keeps a window on screen by its elements' extent. The extent included the
   content of a scroll view, which sits at its window position less the scroll offset. Once the scroll passed the view's top, that content had a
   negative Y, and the window was pushed down by that amount. Before: window y 4 to 94 with the view scrolled to 150. This matches the owner's
   "window moves down, text stays put" (the content and the window move together, so the text looks glued).
2. **Wheel notches overwrote each other.** `ExternalGuiLayer.Wheel` computed each notch from the view's `ScrollY`, which changes only when the
   mod's next input pass answers. Notches sent before that all started from the same offset, so five notches moved the view 30 px, not 150.
   The window move in (1) appears only once the scroll is past the view's top, so this bug hid it in the first runs.
3. **Labels did not wrap at their rectangle.** `GUI.Label(Rect, text, style)` in the stand-in drew the text as one line. The owner's dialog ran
   past its right edge: before, "the", "mod" and "click the" were cut (`modwindow-before-error.png`, run9).

The stand-in also used a stale copy of `UnityEngine.IMGUIModule.dll` in `godot/.godot/mono/temp/bin` after the stub changed: a clean
`dotnet build --no-incremental godot/Periapsis.Godot.csproj` is needed to pick up stub edits. This is a build-tree issue, not a fix.

Plan 2010's own test (`KerbalChangelogWindowTests`, `GuiLayoutSizingTests`) called the provider directly, so it never exercised the head's
wheel path (`ExternalGuiLayer._GuiInput`, `KeptOnScreen`). That is why the window move was not seen there.

## Change

- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `KeptOnScreen` skips an element with a `ClipIndex` (an element inside a scroll view is clipped to the view, and the view is itself an element).
  - `Wheel` keeps the offset the last notch asked for (`_pendingScroll`) as the base for the next one, until the window list changes.
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`: `GUI.Label` (all overloads) wraps its text to the rectangle's width when the style has
  `wordWrap` and the text is wider (`WrapIn`, reusing `GuiSizes.Wrap`, as plan 2010 does for `GUILayout.Label`).
- `godot/Scripts/Harness/Boot/ModWindowCheck.cs` (new): harness scenario `modwindow`. It creates a game from the start menu, waits for the
  Changelog window in the space centre, sends five wheel notches (one per quarter second) over its text view, checks the window and the view,
  then shows KSPe's error box with a long message through the mod's own `Show` and measures its labels against their rectangles. Registered in
  `BootFlow.cs`.
- `modhost/Tests/GuiLayoutSizingTests.cs`: two tests for `GUI.Label` (wraps inside its rectangle with `wordWrap`; keeps its text without).

## Tests

- `GuiLayoutSizingTests`: 6 of 6 passed (2 new).
- Quick tier of `Periapsis.sln` (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, none failing:
  Data 1377 passed; ModHost 432 passed, 7 skipped; Sim 6210 passed, 1 skipped.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness (`-harness modwindow`, the full 60-mod list from `modhost/README.md` line 328, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, a fresh
  run folder):

| | before (both fixes reverted) | after (both fixes) |
|---|---|---|
| wheel: window y | 4 to 94 (moved 90) | 84 to 84 (not moved) |
| wheel: view scrollY (5 notches) | 150 | 150 |
| error box label | OVERFLOWS: 3313 px needed, 620 available | fits: 481 px, 20 lines |
| harness failures | 2 (window moved; label overflows) | none |

Screenshots (`C:\tmp\p2012-runs\run9\out\`, `C:\tmp\p2012-runs\run10\out\`, the run folder is deleted with the plan's runs):
- before, error box: lines run past the right edge ("the", "mod", "click the" are cut).
- after, error box: lines wrap inside the frame. The message is taller than the window, so its first line sits above the frame.
- before/after Changelog: the text is the same on screen; the window is at y 94 in the before state and at y 84 after.

## Outcome

- Wheel over the Changelog text: the view scrolls 150 px in five notches and the window stays where it was (was: the window moved 90 px).
- The KSPe error box's lines wrap inside its window (was: cut at the right edge).

## Known limits

- A label's wrap uses the 0.6 em estimate of `GuiSizes`, not the head's font, as plan 2010 does (a line may be a few units off the head's
  measure). The harness measure (`NativeModuleProvider.TextMeasure`) fits in both runs.
- The KSPe message is taller than its window: the first line sits above the frame. A wrapped label does not grow its window, and Unity's
  `GUI.Label` does not clip either. Not changed here.
- The head-side fixes (`KeptOnScreen`, `Wheel`) have no unit test: the Godot head has no test project. The harness scenario `modwindow` is the
  check (its JSON `failures` must be empty). The stand-in label wrap has the two modhost tests above.
- `GUI.DragWindow(Rect)` still makes the whole window draggable (the rectangle is ignored), as in plan 2010.
