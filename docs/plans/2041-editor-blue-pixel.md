# 2041: the editor's blue pixel (mod build)

Branch `2041-editor-blue-pixel`, from `origin/experimental-native-modssupport` (aed50ae8). Not pushed.
Task doc: `docs/plans/2041-editor-blue-pixel-task.md`.

## Problem

Owner's report (native mod host, the full list of `modhost/README.md`): in the editor a single blue pixel shows about 5 px from the top-left
corner of the window. Plan 2023 had the same report and did not reproduce it; its guard (skip windows of zero size) stayed a defensive measure.

## Cause

Measured with `-harness editor` (the editor scenario, `editor-empty.png` at the start of the run), with and without the native mods.

- Without mods: the corner (0..12, 0..12) has no blue-dominant pixel.
- With the full mod list: (3,4), (4,3), (4,4) are cyan, (75,215,237) at (4,4).
- The corner readout (`EditorCheck.Corner.cs`) lists three windows of owner `FerramAerospaceResearch.FARGUI.FAREditorGUI.EditorGUI`:
  untitled, no elements, 1 x 1 px, placed by `KeptOnScreen` at (4,4) (the 4 px screen margin).
- `ExternalGuiLayer.Redraw` skipped only windows of size 0 or less. A 1 x 1 window is drawn: its frame is four one-pixel lines at one point,
  a single dot at (4,4).

So the 2023 guard was right in kind but too narrow: a window under one drawable pixel is skipped, but a 1 px window still is not.

## Fix

- `godot/Scripts/Ui/ExternalGuiLayer.cs`: `Redraw` skips a mod window narrower or lower than `MinWindowSide` (2 px, a new internal constant beside
  `ScreenMargin`). Small change in a file that agent 2036 also touches; no other lines of it changed.
- `godot/Scripts/Harness/Editor/EditorCheck.Corner.cs` (new): the readout. At `editor-empty` the editor scenario lists every visible Control whose
  global rectangle touches the corner square, and every window and element of `ExternalGuiLayer` there, into the report as
  `corner-editor-empty-controls` and `corner-editor-empty-windows`. The windows list reads the layer's window model, so it still names the FAR
  windows after the fix; what is drawn is shown by the pixels.

## Evidence

- Before (mods, `C:\tmp\p2041-runs\b-mods\out\editor-empty.png`): bluish pixels at (4,3), (3,4), (4,4); (4,4) = 75,215,237.
- After (mods, `C:\tmp\p2041-runs\d-fixed\out\editor-empty.png`): no bluish pixel in the corner; (4,4) = 60,60,56.
- Without mods (`C:\tmp\p2041-runs\a-plain\out\editor-empty.png`): no bluish pixel; (4,4) = 47,47,44.
- The scenario passed in every run.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines: Sim 6222 passed (1 skipped), Data 1388 passed,
  ModHost.Native 483 passed (8 skipped). No test covers the draw skip (it is in the head, and the harness readout is the check).

## Not done

- Not pushed. Not merged.
- The blue pixel is judged by the corner's pixels in one editor run at one window size (1152 x 648). Other sizes were not measured.
- `ModWindowCheck` and `EditorCheck.FlightComputers` still count zero-size windows as the "zeroSizeWindows" list (`<= 0`); they report the 1 px
  windows as normal. Left unchanged (agent 2036's harness code).
