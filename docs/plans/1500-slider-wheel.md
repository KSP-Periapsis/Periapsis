# Plan 1500: the mouse wheel scrolls a page and never changes a value

**Branch:** `1500-slider-wheel`. Task doc: `1500-slider-wheel-task.md`.

## Problem

Scrolling Settings with the wheel moved every slider the pointer crossed (owner). Godot's `Slider` takes the wheel when `Scrollable` is on (the default); a focused `SpinBox` does too.

## Fix

`WheelGuard.Install(tree)` (called from `BootFlow._Ready` and `Boot._Ready`, once) watches `SceneTree.NodeAdded` and walks the existing tree. A `Slider` gets `Scrollable = false`, so the wheel bubbles to the `ScrollContainer`. A `SpinBox` or `OptionButton` gets a `GuiInput` handler that accepts the wheel and scrolls the nearest `ScrollContainer` above it. One place, game-wide: settings, part windows, every panel. Values change by drag, click and keyboard only.

## Outcome

`-harness settings-menu` sends three wheel notches over the Graphics page's shadow-distance slider: value 0.24 before and after, page scrolled 42 to 244, all 8 sliders in the window `Scrollable == false`. `FlowCheckInput.Wheel` is the new helper. 0 warnings.
