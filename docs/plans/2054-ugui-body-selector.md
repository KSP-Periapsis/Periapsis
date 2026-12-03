# 2054: SystemHeat's body selector (uGUI drop-down) and preserveAspect pictures

Branch `2054-ugui-body-selector` (from `origin/experimental-native-modssupport`, acb8609e). Source: the owner's report on SystemHeat's Heat Management
window in the editor (native mod host, `-harness editor-part-mods -mods-ugui-panels`). Second item (coordinator): the systems monitor's icons drawn
stretched.

## Problem

1. **Body selector.** The "Body" row of the window is a uGUI `Dropdown` of 32 bodies. The recorder drew it as one toolbar row of 32 cells (`Columns` =
   number of choices), so each cell was about 4 px wide, with no caption. The box read blank, and a click landed on a sliver. Two causes behind it:
   - the recorder had no drop-down: it mapped `Dropdown` to a toolbar element, not to a caption with a list;
   - the stand-in body's `bodyDisplayName` was empty, so the mod's option texts (which it reads from the display name) were all blank. After
     the first fix the caption and the list were still blank for this reason.
2. **Stretched pictures.** `CanvasUiRecorder` drew every `Image` into its full rectangle. An `Image` with `preserveAspect` (and a simple type) was
   stretched to the rectangle, not fitted and centred as the engine draws it.

## Fix (general, not mod-specific)

- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`, `Control`, the `Dropdown` branch: the drop-down is a caption button ("<option> ▼") whose click
  opens or closes a list. The open list (`DrawDropdownList`) is a scroll view of up to 8 rows, one button per option (keyed `<key>#i`); an option's
  click sets `dropdown.value` (so `onValueChanged` runs) and closes the list. A list scroll answer (`<key>#list`) moves it. A value answer still sets the
  value at once. `OpenDropdowns` and `DropdownScroll` are kept per key and cleared by `Reset`.
- `CanvasUiRecorder.Control`, the `Image` branch: a simple image with `preserveAspect` is drawn at `AspectFit(r, sprite.rect)` (the largest rectangle of
  the sprite's shape inside the rectangle, centred). A sliced image keeps its rectangle (its border stretches it). Script reference: `Image.preserveAspect`.
- `modhost/Runtime/NativeWorld.cs`, `Body`: a new stand-in body's `bodyDisplayName` is its name (the stock game names its bodies so in English).

## Result

- Harness `-harness editor-part-mods -mods-ugui-panels` (native layer, the standard `-mods` list, `KSP-modtest`): SystemHeat's window measures as before
  (panel 200 x 371, content 207 x 374). The new check `CheckSystemHeatBodySelector` clicks the caption (32 options open), picks an option other than the
  current one ("Sun" from "Kerbin"), and checks: the caption shows the pick, the list closes, the window's readouts change (8 texts). `uguiProblems` is
  empty and `passed: true`.
- Before: the body box was blank (`C:/tmp/p2054-runs/before/ugui-systemheat.png`, unchanged build: no caption, one toolbar row of 32 cells). After: "Kerbin ▼" in the Body row (`C:/tmp/p2054-runs/after2/ugui-systemheat.png`).
- Limitation: the open list is not in the screenshots. `Shot` takes the frame the head drew last, and the list appears one frame after the pass that
  opened it, so the open-list shot (`ugui-systemheat-body-open.png`) still shows the closed caption. The check reads the window model, not the picture.
- Icons: the arrow picture of the drop-down now sits in its own rectangle at its own aspect (unit test below). The owner's systems-monitor screenshot
  was not re-checked against a stretched icon in this run (the stretched icon was not isolated in the harness); the preserveAspect rule is what the
  unit tests hold.

## Tests

- `modhost/Tests/CanvasControlTests.cs` (14 with the existing `CanvasLayoutTests`, all pass):
  - `A_simple_image_with_preserve_aspect_keeps_its_sprite_shape_and_is_centred` (theory: preserveAspect 100 x 50 centred; without it 100 x 100),
  - `A_sliced_image_keeps_its_rectangle_even_with_preserve_aspect`,
  - `A_drop_down_shows_its_chosen_option_and_its_list_opens_and_a_click_picks_an_option` (caption, list of three options, pick sets the value and fires
    `onValueChanged`, list closes),
  - `A_long_drop_down_list_shows_eight_rows_and_a_pick_past_them_still_sets_the_value` (32 options: an eight-row list, content 32 rows, the last option picks).
- Harness: `godot/Scripts/Harness/Editor/EditorCheck.ModWindows.cs`, `CheckSystemHeatBodySelector` (run by `-mods-ugui-panels`).

## Not done

- The open list does not close when the player clicks elsewhere (it closes on a pick or the caption's second click).
- Option images (`OptionData.image`) are not drawn.
- The list draws over what is under it and is not kept inside the window (a popup, as the engine's template).
