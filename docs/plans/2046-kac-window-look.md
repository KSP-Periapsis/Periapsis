# 2046: the alarm clock mod's window: blank toggles and the look of its controls

Branch `2046-kac-window-look`, from `origin/experimental-native-modssupport` (22533d69, plan 2045). Not pushed.

## Problem

Owner's report (native mod host, the standard mod list of `modhost/README.md`): Kerbal Alarm Clock's rail button opens its immediate-mode
window (run by the native host through `GuiRecorder`, drawn by `ExternalGuiLayer`). In that window two buttons are blank (no picture, no text),
and the window looks bad overall.

## Cause

Measured with `-harness editor-part-mods -mods-flight-computers` (standard list, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`), which opens the
alarm clock's window in the flight (`KerbalAlarmClock.KACFlight`).

1. **Picture toggles lost their picture before the head saw them.** `GUI.Toggle(rect, value, Texture)`, `GUI.Toggle(rect, value, Texture, style)`,
   the `GUIContent` forms and `GUILayout.Toggle(value, Texture, style)` passed `""` to the text overload, so the image was dropped at the stub. A toggle
   recorded no texture, and the layer's toggle path draws only text, so it drew a frame with nothing in it. The baseline dump
   (`kacElements`) shows three such toggles with empty text and no picture: index 1 at 73,20 (27x27), index 5 at 226,20 (28x20) and index 6 at
   258,20 (28x20). The owner saw two; the third is the grey square beside the "Alarm List" label.
2. **A button with text and a picture drew the text only.** The recorder keeps the picture of every picture button (plan 2023), but the layer draws a
   picture only when the button has no text. Nothing in the alarm clock's window needs it, but the same loss applied to every mod.
3. **The blank check looked at buttons only.** `GuiControlChecks.BlankButtons` (plan 2023) tested `Kind == Button`, so the three blank toggles passed
   (`kacBlankButtons: []` in the baseline). The check could not fail on the reported state.
4. **A disabled control's picture was drawn at full strength.** Its text is greyed (`GUI.enabled` false), its picture was not.

The window's other drawing was checked against the mod's layout in the baseline picture (`flight-kac.png`): no overlaps, no clipped text
(`kacOverlaps`, `kacClipped` empty). Its label, text fields and scroll view draw where the mod's layout puts them.

## Change

- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`
  - `SetPicture(GuiElement, Texture)`: a control's picture is recorded as the texture draws record it (name, `Texture2D`, `RenderTexture`). `ImageButton`
    uses it.
  - `ToggleImage(...)`: the one toggle recorder. Every `GUI.Toggle` overload with a picture or `GUIContent` goes through it; the text-only overload passes no picture.
  - `GUILayout.ToggleOf(...)`: the toggle's layout. A picture with no text is a 32 px square (as a picture button is, plan 2023); otherwise the text
    plus the box's 20 px, as before. Every `GUILayout.Toggle` overload uses it.
- `modhost/Stubs/UnityEngine.IMGUIModule/GuiTexturesAndScopes.cs`: `GUILayout.Toggle(bool, Texture, GUIStyle, ...)` keeps the picture.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`
  - `ContentIn(...)`: a control's picture and text. No text: the picture fills the control (3 px inset, as before). Text and a loaded picture: a
    square picture at the left (the control's height less 6 px) and the text centred in what is left. A picture that does not load leaves the text
    alone (no frame drawn for it in a control with text).
  - Toggles with a picture are drawn as buttons (filled with the accent when on, a frame, the picture inside).
  - `pictureTint`: a disabled control's picture is drawn at half strength, as its text is greyed.
  - `PictureLoaded`: a provider's picture or an install file (`AgencyLogos`).
- Harness:
  - `godot/Scripts/Harness/Boot/ModWindowControls.cs`
    - `BlankButtons`: a control drawn as a button (a button, or a toggle styled `button`) with no text and no picture the head can draw. A picture
      the head does not hold (no provider picture with visible pixels of that name, no install file of that name) counts as no picture. The message
      names the picture that did not draw.
    - `PictureDrawn(e)`: the test used by the check.
    - `Dump`: each element also gives its key, value, enabled state, texture name and `pictureDrawn`.
  - `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs` and `godot/Scripts/Harness/Boot/ModWindowCheck.cs`: the blank check's message says
    "text or picture" and covers button-styled toggles (`-mods-flight-computers` for the alarm clock; `-harness modwindow` for FAR's window).
- Tests: `modhost/Tests/GuiPictureControlTests.cs` (new): a toggle given a picture records it; a toggle given `GUIContent` with a picture and text
  records both; a layout toggle with a picture and no text is 32 px and keeps it; a button with text and a picture keeps both.

## Measured

Harness: `-harness editor-part-mods -mods-flight-computers`, the standard list (`modhost/README.md`), install `<install>` (KSP-modtest, read only),
`--max-fps 30`, `-harness-stall 900`, fresh `-saves` and `-game-settings` per run, run folders under `<runs>`.

| | before (`before`) | after (`after`) | negative control (`neg-control`: old stub, new check) |
|---|---|---|---|
| KAC window: blank buttons (with a picture or text missing) | 3 blank toggles, not counted by the old check | 0 | 3 blank, check fails |
| KAC window: toggles with a drawn picture | 0 | 3 (plus the chevron button) | 0 |
| KAC window: overlaps / clipped text | 0 / 0 | 0 / 0 | not measured |
| Mod exception count (`no mod exception: 12`) | 12 | 12 | 12 |

The mod exception count (12 MissingFieldException in `PQSManager.PQSWrapper.Update` and one AggregateException) is the same before and after and is
not IMGUI: the scenario's last check fails on it in every run, before and after this plan. It is not changed here.

Pictures (in the run folders, not committed): `<runs>/before/flight-kac.png` (three blank squares in the alarm list's header row) and
`<runs>/after/flight-kac.png` (the same header with the three toggles' pictures; the chevron, the "Add" button with its frame, the disabled "Warp Next"
dimmed).

## Tests

- `GuiPictureControlTests` (4 new): all pass. Targeted (`GuiPictureControlTests`, `GuiLayoutSizingTests`, `GuiPressTests`,
  `GuiWindowTitleStripTests`): 23 passed, 0 failed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost Native 498 passed, 8 skipped; Data 1388 passed; Sim 6222
  passed, 1 skipped; 0 failed (three `Passed!` lines).
- `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done

- **The window's look beyond the picture controls.** The layer draws every control with the head's own fill, frame, font and alignment, and the
  recorder keeps only a style's name, not its colours, background or padding. A mod's `GUIStyle` background (a picture a style paints under its
  text) is therefore not drawn. Kerbal Alarm Clock's styles were not checked for this, so it is not known whether it is the cause of any part of the
  look the owner saw. Recording the style's background would need a new element field and a host-side change in `GuiWindowModels`; not attempted.
- **Window chrome and font.** The title strip, frame and the head's fallback font are unchanged (plans 2033, 2034 and 2036 set them).
- **The two buttons the owner saw.** The harness found three blank controls; all three are the alarm clock's toggles. The one beside "Alarm List" was
  not reported and is fixed by the same change.
