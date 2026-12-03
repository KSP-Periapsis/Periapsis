# 1991: the toolbar press is an input pass

Branch `1991-toolbar-press-input-pass`, from `origin/experimental-native-modssupport` (28ed7686, plan 1989). Not pushed.

## Goal

Plan 1987 made the native mod host's OnGUI follow the engine: a frame is a Layout and a Repaint call, and each input is its own event call
(Layout, the input's event, Repaint). Its open item: `NativeModuleProvider.ToolbarPress` still ran `GuiPass()` (a frame) instead of delivering
the press as an input pass. Make the toolbar press go through the same per-input path.

## Model

A toolbar button is a click on the stock toolbar, not a control of a mod's window, so no window takes an answer for it. The engine's click is a
mouse down, then a mouse up, each an OnGUI call of its own [P]. The press's callback runs between the two, as the click does.

## Change

- `modhost/Runtime/NativeModuleProvider.cs`:
  - `RunInputPass(type)`: one input as the engine delivers it, a Layout call, the event call of `type`, a Repaint call, then the publish.
    `GuiInput` now uses it (its taken and dropped lists are read after it, as before).
  - `ToolbarPress(key)`: `RunInputPass(MouseDown)`, the button's `Press()` (a throwing callback is logged as before), then
    `RunInputPass(MouseUp)`. A key that names no button still runs both passes, as the old frame did.
  - `RecentGuiPassTypes`: the event types of the last 16 OnGUI calls, for the test (a diagnostic; no per-frame allocation after the first 16).
- `modhost/Tests/ModToolbarTests.cs`: `A_toolbar_press_runs_a_mouse_down_and_a_mouse_up_input_pass` (corpus test): the last six calls are
  Layout, MouseDown, Repaint, Layout, MouseUp, Repaint, and the button is on.

`ToolbarHover` still calls `GuiPass()`: a hover is not a press, and it was not in this plan's brief.

The press does not move the pointer or report a `Input.PeriapsisMouse` event: a toolbar button has no window-local position of the kind a
window press has, and the mods' Update code that reads the mouse was not in scope. [H] whether the real game's toolbar click also reaches the
mods' `Input` reads is not checked here.

## Outcome

Done. `ToolbarPress` runs a mouse down input pass, the press callback, then a mouse up input pass; each is Layout, the event, Repaint, publish.
`GuiInput` uses the same helper for its inputs, so the press and the other inputs share one path.

Tests (run with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the owner's mod-test install, `KSP-modtest`):

- Quick tier, `Periapsis.sln`: Data 1,347 passed, 0 failed. Sim 6,210 passed, 7 failed. The 7 are environment, not this change:
  six `ChuteWobble329Tests` (`FileNotFoundException` for `PartDatabase.cfg` in the test's stock-view copy) and
  `ModCompatibilityDocTests` (`docs/43-mod-compatibility.md` is stale against the mod-copy census). Neither reads the GUI path. Not re-run on the base.
- Quick tier, `Periapsis.ModHost.Native.Tests`: 421 passed, 0 failed (one run, 18 minutes: one test runs long with the corpus set).
- Corpus, `ModToolbarTests` alone: 3 of 3 passed, including the new `A_toolbar_press_runs_a_mouse_down_and_a_mouse_up_input_pass`
  (the last six OnGUI calls are Layout, MouseDown, Repaint, Layout, MouseUp, Repaint).
- Corpus and targeted: `GuiEventPassTests`, `GuiPressTests`, `GuiPassAllocTests`, `CanvasUiTests`, `CanvasLayoutTests` 24 passed;
  `FlightComputerModsTests`, `ModGuiWindowTests`, `KisInventoryGuiIlTests`, `ModBundleTests`, `ModScenesTests` 19 passed.
- Build: `Periapsis.sln --no-incremental` 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- Harness: not run. The corpus test is the check for the pass sequence; no change to what the head draws beyond the extra input pass.

Not done: `ToolbarHover` still calls `GuiPass()` (a hover is not a press). The mods' `Input` reads do not see the toolbar click
(see Change).
