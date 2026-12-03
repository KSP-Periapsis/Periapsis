# 2111: a mod's option fields are option choosers, and a float range snaps to its step

**Branch:** `2111-mod-option-fields`. **Status:** done, not merged.

## Problem

Owner, 2026-11-30 (editor, modded install, Procedural Parts): "Texture switcher is a float slider, but changes texture at each whole number." And: "same with shape slider."

A mod field the mod declares as a choice of options (the original game's option chooser: a label with left and right arrows) was drawn as a continuous float slider. The value was an option index, so the texture or shape only changed when the drag crossed a whole number, and the slider showed "Texture: 1.37" with no option name.

## Cause

`NativeModuleProvider.EditorControls` already found the option fields (`UI_ChooseOption`, or a mod's own control on an `int` index with a count member) but handed them to the part window as `ExternalFieldKind.Slider` over `0..count-1`. `ExternalField` had no option labels, and `PartWindowSliderRow` had no step: the head (`PartWindow`) drew every slider with `SliderStep(min, max)` (a fine step of a fiftieth of the range), ignoring the field's own `stepIncrement`. Setting the value already went back the right way (`EditorSetField`: rounded to an index, field set, then the control's `onFieldChanged`), so only the reading and the drawing were wrong.

## Change

- `ExternalFieldKind.Choice` and `ExternalField.Options` (labels, in order). The provider reports an option field as `Choice` with its labels (the display names when the module gives them).
- `PartWindowChoiceRow` and `PartWindowModel.Choices`: label, options, current index; `Stepped(+1/-1)` wraps round the ends. The structure key includes the choosers' options and index, so the window redraws when one changes.
- `PartWindow` (head): a chooser is a label over a row of a previous arrow, a dropdown naming the current option, and a next arrow (icon buttons with tooltips, `UiKit.DrawChevron`, new strings `#PERI_l4_pw_tip_prev_option` / `_next_option` in all seven languages). An arrow or the dropdown runs the field's action with the option index.
- Float range step: `PartWindowSliderRow.Step` (from `ExternalField.Step`) and `Snap(value)`; the head draws the slider with the field's step when it has one (the fine default only when it has none) and snaps in the change handler. A scale control keeps its stock stops and Shift-free drag (plan 1804).
- `B9PartSwitchFromDllTests` read the subtype index as a slider; it is a chooser now and the test reads `Choices`.

## UI control kinds (editor part window)

| Control | Before | Now |
|---|---|---|
| Option chooser (`UI_ChooseOption`), and a mod's index control with a count member (B9 subtype index) | free float slider, no labels | chooser with labels and arrows; value is the option index; field set then `onFieldChanged` |
| Float range (`UI_FloatRange`) | slider, field's `stepIncrement` ignored | honoured: slider step and snap |
| Scale control (`UI_ScaleEdit`) | stops and Shift (plan 1804) | unchanged |
| Float edit (`UI_FloatEdit`) | slider, own step (plan 1776) | unchanged |
| Toggle (`UI_Toggle`) | button with its own on/off text | unchanged |
| Flight scene fields | float range and toggle only | unchanged; a flight option chooser is still not drawn (the flight list does not take option fields) |
| Typed-text entry of a float edit, and its small and large step buttons (`incrementSmall`/`incrementLarge`) | not drawn | not done (a float edit is a slider) |

## Outcome

- `ProceduralPartsFromDllTests.Texture_and_shape_fields_are_option_choosers_and_option_n_switches_them` (corpus): texture (19 options, Original, Tiles, ...), ends texture (4), shape (9: Cylinder, Cone, ...) and the tank type come as `Choice` with labels; setting option 1 reads back Tiles / Cone.
- `PartWindowModFieldRowsTests` (Sim, no install): step snapping from the minimum, clamping, no step, stops, chooser stepping with wrap, structure key.
- Harness `editor-part-mods -mods-procparts` (extended): the next arrow on Texture goes Original to Tiles, on Shape Cylinder to Cone; picture `editor-procparts-choosers.png` (run folder `C:\tmp\w2111out2`, temporary `-saves`/`-content-settings`/`-game-settings`, sun 80 degrees).
- Seen in the same run, not this plan's area: the length and diameter ranges are narrow (plan 2110).
