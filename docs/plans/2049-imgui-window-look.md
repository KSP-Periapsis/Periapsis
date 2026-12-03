# 2049: mod IMGUI windows look bad: label rows, padding and wrapped labels

Branch `2049-imgui-window-look`, from `origin/experimental-native-modssupport` (6dd4ccf2, plan 2046). Not pushed.

## Problem

Owner's report: mod immediate-mode windows (Kerbal Alarm Clock's most of all) look bad after plan 2046 fixed the pictures. In
`C:\tmp\p2046-runs\after\flight-kac.png` the "Alarm List" label of the header row wraps onto two lines, the row's controls sit at odd
heights, and the window has a large empty area.

## Cause

Measured with `-harness editor-part-mods -mods-flight-computers` (standard list, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, install read only).
The baseline dump (`kacElements`, index 0) gives the label as `"Alarm\nList"`, width 65, font 13, in the row with the picture buttons at x 73 on. The
mod's width for that label is narrower than the one-line width of its text in this font, and `GUILayout.Label` wraps a label whose style wraps
(`wordWrap`, the built-in label style) at the width it is given, in a row too. In the original's font the same width fits one line.

Also: the recorder kept no padding of a mod's style (the layout counted it in widths, the head drew text at a fixed 2 px inset), and the
harness had no check for a row label broken across lines.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `GuiElement` gains `PadLeft/Right/Top/Bottom` (the drawing style's padding),
  `Wrapped` (a label the layout broke across lines) and `InRow` (laid out in a horizontal group). `Reset` and `Context.Add` keep them.
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`: `GUILayout.Label(text, style, options)` in a horizontal group takes
  `max(width given, one-line width)` and is not wrapped. A label in a column wraps as before.
- `sim/World/ExternalGui.cs`, `modhost/Runtime/GuiWindowModels.cs`: the new fields carried to the head; `SameElement` compares them.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: `Text` insets the text by the style's left padding and takes its room less the left and right
  padding (`TextRoom`); the top-aligned baseline and the multi-line top start below the top padding. Default styles have padding 0, so their
  text does not move.
- Harness: `godot/Scripts/Harness/Boot/ModWindowControls.cs`: `WrappedLabels` (a wrapped label in a row, or a wrapped label of at most 16
  characters), `Dump` gives `wrapped`, `inRow`, `padding`, and `CutText` takes the padding off its room.
  `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: the KAC block reports `kacWrappedLabels` and checks it is empty.
- Tests: `modhost/Tests/GuiLayoutSizingTests.cs`, two new: a label in a row takes its one-line width, is not wrapped and pushes the next control
  past it; a wrapped column label is marked and keeps its padding.

## Measured

Harness: `-harness editor-part-mods -mods-flight-computers`, the standard list, install `KSP-modtest` (read only), `--max-fps 30`,
`-harness-stall 900`, fresh `-saves` per run, run folders `C:\tmp\p2049-runs\before2` and `C:\tmp\p2049-runs\after`.

| | before (`before2`) | after (`after`) |
|---|---|---|
| KAC header label "Alarm List" | `"Alarm\nList"`, width 65, two lines | `"Alarm List"`, width 72, one line |
| KAC window: overlaps / clipped / blank buttons | 0 / 0 / 0 | 0 / 0 / 0 |
| KAC window: wrapped labels in a row or short (`kacWrappedLabels`) | not recorded (old stub) | 0 |
| Mod exception count | 12 | 12 (the same pre-existing MissingFieldException group in `PQSManager`; the scenario's last check fails on it in both runs, as in 2046) |

Pictures: `C:\tmp\p2049-runs\before2\flight-kac.png` and `C:\tmp\p2049-runs\after\flight-kac.png`. In the after picture the header row sits on
one baseline: the label, the picture buttons and "Add" line up, and the disabled "Warp Next" is dimmed. The empty list area and the 200 px
scroll view remain (the mod's layout). MechJeb 2, Flight Engineer and Ascent Settings draw as before in the same frame: their text and frames
are unchanged in the two pictures (the MechJeb and Ascent Settings windows sit at different positions in the two runs, because the run's
other windows differ, not because of this change). No other mod window was re-measured by a check; the change touches only a row label's width
and a style's padding.

The new check is not run against the old stub: the baseline dump has no `wrapped` field to read. The before dump's element (`"Alarm\nList"` in
a row, width 65) is the case the check names.

## Tests

Targeted (`GuiLayoutSizingTests`, `GuiPictureControlTests`, `GuiPressTests`, `GuiWindowTitleStripTests`): 25 passed, 0 failed.
PLACEHOLDER: quick tier and build results.

## Not done

- **Style backgrounds.** A mod's `GUIStyle` background is not recorded: the stub's `Texture2D` keeps no pixels, so a painted background has no
  colour to draw. Would need pixel storage in the stub (`SetPixel` and the like) and a background field on the element.
- **Window chrome.** Title strip, frame and fallback font unchanged (plans 2033, 2034, 2036).
- **Empty area and row heights.** The window's height is the mod's; a button's height follows its font size (a `+` toggle at size 16 is 26.6
  px beside 32 px picture buttons). Not changed here.
