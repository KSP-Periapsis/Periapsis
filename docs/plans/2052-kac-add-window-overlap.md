# 2052: the alarm clock mod's add window: icons drawn over the text of its buttons

Branch `2052-kac-add-window-overlap`, from `origin/experimental-native-modssupport` (acb8609e, plan 2051). Not pushed.

## Problem

Owner's report (native mod host, the standard mod list of `modhost/README.md`): the alarm clock mod's "+" toggle opens a second immediate-mode
window (its add-alarm window, "Quick Add"). In that window the icons and the text of its buttons overlap: the icon beside "Raw Alarm (10 Min)"
and "Earth Alarm (1 Hr)" is drawn over the first letter of each text.

## Cause

Measured with `-harness editor-part-mods -mods-flight-computers` (standard list, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, install read only).
The window is 300 x 76 with five elements: two buttons (129 and 121 px wide, 20 px high, text centred, style padding 4/4/4/6) and, drawn after
each, a picture element 18 x 14 at the button's left (x 12 and 12, the button at x 4). The picture is a separate texture element, not the button's
own picture, so the picture-in-control path of plan 2046 does not apply. The head drew each button's text centred in its whole width, so the
text ran under the picture ("R" and "E" covered).

The existing checks passed because they looked at controls only: `Overlaps` takes buttons, labels and toggles, not textures, and `BlankButtons`
and `ClippedText` do not look at pictures drawn over text. Nothing in the harness read where a text was drawn against a picture.

Two more layout gaps found in the same code, not reached by this window:

1. A layout button or toggle with a picture and text was sized to its text alone (`GUILayout.Button(GUIContent)`, `GUILayout.Toggle` with a
   picture): the head then drew the picture in the control's left and centred the text in what was left, so the text overflowed the picture's side.
2. A picture-in-control text that did not fit beside its picture, even at the smallest font size (7 px), was still drawn in the rest (over the picture).

## Change

- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `PictureCovers`: the pictures a label, button, toggle or box has drawn over it (the textures after it in its clip, with a picture the head holds,
    overlapping its height). Set before each element is drawn (`_covers`).
  - `FreeSpan` (pure, `internal static`): the widest span of the control's width that no picture covers; the whole width when none is free.
  - `NarrowAroundPictures`: `Text` draws the line in that span, so the text sits beside an icon and not under it.
  - `ContentIn`: a picture with text is drawn beside the text only when the text fits the rest at the smallest font size; otherwise the text is drawn
    alone (it was drawn over the picture).
  - `DrawnTexts` (public static, cleared each redraw): where each single-line text was drawn (screen x, width, whether it was beside the control's own
    picture), per window id and element index. The harness reads this, so the check sees the drawn position, not the placement rule.
- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`
  - `PictureSize`: a layout button or toggle with a picture and text is its text's width plus the picture's square (its height), as the head draws it;
    a picture alone is 32 px; a toggle without a picture keeps its 20 px box. Used by `ImageButtonOf` and `ToggleOf`.
- Harness:
  - `godot/Scripts/Harness/Boot/ModWindowControls.cs`
    - `PictureTextOverlaps` (rewritten): for each label, button, toggle or box with a single-line text, the drawn text (`DrawnTexts`) must not lie over
      a picture drawn over it, must not lie over its own picture when drawn beside it, and must stay within its control when a picture is involved.
    - `Dump` gives each element its `alignment` (the style's `TextAnchor`).
  - `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: after the alarm clock's window is checked, the "+" toggle (`kacPlusKey`) is pressed
    (`GuiInput`, a click), one second later the second window of the mod is read (`kacAddWindows`, `kacAddElements`) and checked with the same
    checks as the main window (`kac add: ...`), and `flight-kac-add.png` is photographed.
- Tests: `modhost/Tests/GuiPictureControlTests.cs`, two new: a layout button with text and a picture is the text's width plus the picture's
  square (measured against the same text without a picture); a layout toggle with text and a picture is the text's width plus the square, not the box.

## Measured

Harness: `-harness editor-part-mods -mods-flight-computers`, the standard list (`modhost/README.md`), install `<install>` (read only),
`--max-fps 30`, `-harness-stall 900`, `--audio-driver Dummy`, fresh `-saves`, `-game-settings` and `-content-settings` per run, run folders
`C:\tmp\p2052-runs\<run>`.

| Run | Head | Check | Result: "Quick Add" pictures over text |
|---|---|---|---|
| `before2`, `before3` | plan 2051 | the window's control checks, and a picture check that covered only a control's own picture | the icon covers "R" and "E"; the checks pass (blind to a picture drawn over text) |
| `neg` (negative control) | this plan, text placement made the old way (`NarrowAroundPictures` disabled) | the new check | **2 flagged**: "Raw Alarm (10 Min)" drawn 12 to 125 over the picture at 12 to 30; "Earth Alarm (1 Hr)" likewise |
| `after2` | this plan | the new check | **0 flagged** |

Pictures: `C:\tmp\p2052-runs\before3\flight-kac-add.png` (before: the icon covers the first letter of each button) and
`C:\tmp\p2052-runs\after2\flight-kac-add.png` (after: the icon sits at the left of the text, the text beside it). The main alarm window
(`flight-kac.png`) is unchanged in its checks: no overlaps, no clipped text, no blank buttons.

The unchanged exit code: `no mod exception: 12` (the MissingFieldException group in `PQSManager.PQSWrapper.Update`) is the scenario's last check and
fails in every run here, before and after, as in plans 2046 and 2049. It is not changed here.

## Tests

- Targeted (`GuiPictureControlTests`, `GuiLayoutSizingTests`, `GuiPressTests`, `GuiWindowTitleStripTests`, `GuiStyleLookTests`):
  35 passed, 0 failed (two of them new).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost Native 512 passed, 8 skipped; Data 1389 passed; Sim 6222
  passed, 1 skipped; 0 failed (three `Passed!` lines).
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done

- **Button text alignment.** The head draws a button's text centred whatever its style's `alignment`; the recorder keeps the alignment now (the dump
  shows it) but the head does not use it for buttons. Not needed for this window (its buttons are centred); a mod that sets a left or right
  alignment on a button would still get the text centred.
- **Pictures drawn under a control's text are not moved.** Only a picture drawn over the text (after its control) narrows the text; a picture drawn
  before its control is covered by the control's fill.
- **Label with a picture.** `GUILayout.Label(GUIContent)` and `GUI.Label(GUIContent)` keep the text and drop the picture (the layer draws a label's
  text only). Not on this window's path.
- **Pictures the head does not hold** (no provider picture with visible pixels, no install file) neither narrow a text nor count in the check: a
  picture the head does not draw covers nothing.
