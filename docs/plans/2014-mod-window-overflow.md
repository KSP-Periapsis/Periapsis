# 2014: a mod window's content taller than the window scrolls; a label's text starts at its top

Branch `2014-mod-window-overflow`, from `origin/experimental-native-modssupport` (1042e6d8, plan 2012). Not pushed.

## Problem

Owner's report (2026-11-24, after plan 2012): KSPe's "Houston, we have a Problem!" dialog (`KSPe.UI.MessageBox`, drawn through IMGUI with
`GUI.Label(rect, text, style)`) now wraps its message, but the message is taller than its window. The first line sits above the frame, and nothing
scrolls. The owner wants a vertical scroll the player can wheel or drag, with the text clipped inside the frame and starting at its top.

## Cause

Measured with `-harness modwindow` before the change (`harness-modwindow-before.json`, the full 60-entry mod list):

1. **The label's text is middle-aligned in its rectangle.** KSPe's label is a fixed rectangle shorter than its wrapped text. The head draws
   multi-line text centred in the rectangle (`ExternalGuiLayer.Text`), so the text overflows above and below it. The first line's top was -27.5 px
   in window coordinates (inner top 20, frame top 0).
2. **Nothing scrolls.** A `GUI.Window` has no scroll view unless the mod opens one, and KSPe's label is not in one. The wheel over the text found
   no view, so the text did not move (`errorView` null, wheel scroll -1).

The overflow is a stand-in (`modhost/Stubs/UnityEngine.IMGUIModule`) and head (`godot/Scripts/Ui/ExternalGuiLayer.cs`) gap, not KSPe-specific.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`, `FitOverflow`, called when a non-layout window's function has run:
  - A multi-line label whose lines need more height than its rectangle (lines times `LabelLineStep` = 1.42 times the font size, plus 4) is set to
    top alignment and grown to that height, so its first line starts at its rectangle's top.
  - If the window's top-level content reaches below its inner bottom, that content is put in a scroll view (`window-scroll` key) over the inner
    area: from below the title band (`TitleBandHeight` 20, or the padding top if larger) to above the frame's bottom border (`FrameInset` 4). The
    content is shifted by the scroll offset the player's wheel asked for (taken from the answer to the view's key, clamped to the range). The view is
    the window's first element, so a scroll view the mod opened itself, nested in it, is still the innermost one the wheel meets.
  - A window whose content fits gets nothing new (no element added, no change).
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: a press on a scroll view's track (its right 6 px, where the bar is drawn) starts a drag of the thumb: the
  scroll follows the pointer (`PressScrollTrack`, `DragScroll`, `ScrollDrag`). The wheel is unchanged (plan 2012: the window does not move; wheel
  notches add up).
- `godot/Scripts/Harness/Boot/ModWindowCheck.cs` (`-harness modwindow`): new checks. The error text starts at the window's inner top (text top from
  the head's font step, measured as `fontStepPerSize`); a scroll view exists when the content is taller than the window; the view lies inside the
  frame below the title band; five wheel notches over the error text leave the window where it was, move the view, and move the text by the scroll.
  The picture is `modwindow-<tag>-error.png` and `-error-scrolled.png`.
- `modhost/Tests/GuiLayoutSizingTests.cs`: three tests (a taller label scrolls with its text at the top; a wheel answer moves the text and not the
  window; a window whose content fits gets no scroll view).

## Measured

Harness: `-harness modwindow`, the full mod list from `modhost/README.md` (`PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`,
install `<install>` (a read-only copy), fresh run folders under `C:/tmp/p2014-runs`).

| | before (`before2`) | after (`after3`) |
|---|---|---|
| error text top (window y; inner top 20) | -27.5 (above the frame) | 22.0 |
| scroll view on the error window | none | y 20, height 452 (bottom 472 of 480), content 515.2 |
| wheel, 5 notches: view scrollY | no view (-1) | 63.2 (= content 515.2 less view 452: the range) |
| wheel: window x,y | 256,84 (unchanged) | 256,84 (unchanged) |
| text top after the wheel | -27.5 | -41.2 (= 22.0 less 63.2) |
| labels overflowing their width | 0 | 0 |
| harness failures | 3 (text top, scroll view, wheel) | none |

The changelog checks in the same run are unchanged: wheel 150 px in five notches, window at 396,84.

Head font step measured by the harness: 1.417 em per line (`fontStepPerSize`); `LabelLineStep` is 1.42 to match.

Pictures (copied out of the run folders, not committed):
- before: `<scratchpad>/p2014-before-error.png`
- after, at rest: `.../scratchpad/p2014-after-error.png`
- after, scrolled: `.../scratchpad/p2014-after-error-scrolled.png`

Intermediate finding (`after2`): the first view ran from the style's padding top (0 on this window), so its top was under the title bar and scrolled
text overlapped the title. The view now starts below the title band (`TitleBandHeight`), which `after3` shows: the title is clear and the text is cut at
the view's top edge.

## Tests

- `GuiLayoutSizingTests`: 9 of 9 passed (3 new).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost 435 passed, 7 skipped; Data 1377 passed; Sim 6210 passed,
  1 skipped. Zero failures. The targeted run (`GuiLayoutSizingTests`, `KerbalChangelogWindowTests`, `AlarmClockModTests`) reported 5 install-backed
  tests Skipped (no install in the test run); the changelog behaviour is covered by the harness run above (its checks passed).
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors (one xUnit warning found and fixed during the run).
- `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Known limits

- The label growth uses the head's fallback font step (1.42 em per line), measured once. A different font changes where a label starts growing.
- A label's text is still clipped at the view's edge, not wrapped to a new column; a window wider than its content keeps its own width.
- The drag is on the scroll track only (the 6 px bar). Dragging the text itself is not a scroll (as before).
- `GUI.DragWindow` still makes the whole window draggable, as in plan 2010 and 2012.
