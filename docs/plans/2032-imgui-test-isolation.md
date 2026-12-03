# 2032: IMGUI test isolation (modhost suite with the mod install set)

**Branch:** `2032-imgui-test-isolation` (from `experimental-native-modssupport`).

## Problem

With the mod install set (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod-test install) the full modhost suite failed four IMGUI
layout tests that pass alone:

- `KerbalChangelogWindowTests.The_changelog_window_fills_its_rectangle_with_wrapped_text_and_the_wheel_scrolls_the_text`
- `GuiLayoutSizingTests.A_label_with_word_wrap_wraps_at_the_width_its_window_leaves`
- `GuiLayoutSizingTests.A_GUI_window_whose_label_is_taller_than_the_window_scrolls_and_the_text_starts_at_its_top`
- `GuiLayoutSizingTests.A_stretched_scroll_view_fills_the_window_and_the_item_after_it_stays_inside`

Baseline full run (before the fix, 2026-11-25): 658 total, 646 passed, 4 failed, 8 skipped. Messages: "the text view stays inside the
window's width", "label ends at 195, window 200", a label height of 175 where 172 was expected, "scroll view stays in the window's width".

## Leaks found

Two pieces of process-wide state leak from one test into a later one in the same process. The test classes share the `NativeWorld` collection, so
they run one after another, but nothing resets the stand-ins' globals between them.

1. **The default skin (the cause of the four failures).** `GUI.skin` is `_skin ??= _default ??= new GUISkin()`. `GUI.ResetState()` clears `_skin` at
   the start of every pass but never `_default`, so any write into `GUI.skin` (a mod's style padding, font size, word wrap) stays for the whole
   process. `MechJebFuelFlowJobTests` runs the MechJeb mod's DLL, which changes the default skin; the layout tests that run after it then measure
   labels, windows and scroll views against the mod's styles. Reproduced: `MechJebFuelFlowJobTests` with `GuiLayoutSizingTests` gives 3 failed;
   the same pair without the mod test gives 0. Bisected from the full run's order: the first half of the mod classes (161 tests) gives the 4
   failures, the MechJeb classes then narrow it to `MechJebFuelFlowJobTests`.
2. **The current runtime's canvases (found while reproducing; the same mechanism as the "more than one element" failures another agent saw).**
   `CanvasUiRecorder.Install()` adds a process-wide contributor to `GuiRecorder.Contributors`. Each GUI pass records every active root canvas of
   `EngineRuntime.Current`, and that runtime is left in place after a test ends. `ModBundleTests` leaves its world's canvases active, so
   `GuiLayoutSizingTests` (which builds no world) got extra windows in its passes: `frame.Single(...)` threw "Sequence contains more than one
   element". Reproduced with `ModBundleTests|GuiLayoutSizingTests`: 2 failed. With `EngineRuntime.Reset()` in the victim's constructor: 19 passed.

Not a leak: `GuiRecorder.TextMeasure` (its test restores it in `finally`), `ScreenSizeProvider` (`GuiWindowCentreTests` restores it in `Dispose`),
`WrapCacheTests` (restores `CanvasUiRecorder.MeasureText`), and the text-measure cache (`GuiSizes.Measured`, cleared on every measure change).

## Fix

- `modhost/Stubs/UnityEngine.IMGUIModule/Gui.cs`: `GUI.ResetDefaultSkin()` drops the default skin, so the next read builds a fresh one.
- `modhost/Runtime/NativeWorld.cs`: a new world calls `GUI.ResetDefaultSkin()` after `EngineRuntime.Reset()`, so a world starts from the engine's
  default skin. This is the product behaviour too: a mod's writes in one world do not carry into the next.
- `modhost/Tests/GuiTestIsolation.cs` (new, test-only, `internal`): `Begin()` calls `EngineRuntime.Reset()` (a fresh runtime with no canvases)
  and `GUI.ResetDefaultSkin()`.
- `GuiLayoutSizingTests` and `KerbalChangelogWindowTests` call `GuiTestIsolation.Begin()` in their constructors (xUnit makes one instance per
  test). No assertion changed.

## Proof

- Reproduction with the fix, `MechJebFuelFlowJobTests|GuiLayoutSizingTests|KerbalChangelogWindowTests`: 14 passed.
- First-half reproduction (161 tests, the classes that ran before the victims in the baseline order): 157 passed, 4 skipped, 0 failed (was 4 failed).
- Full run: see the Outcome section below.

## Outcome

Final full modhost run with the install set (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = the mod-test install, fixed build): 658 total,
650 passed, 0 failed, 8 skipped (before the fix: 646 passed, 4 failed, 8 skipped). The four layout tests pass.
Quick tier: modhost 470 passed / 8 skipped, Data 1377 passed, Sim 6222 passed / 1 skipped, 0 failed. `dotnet build Periapsis.sln --no-incremental`: 0 warnings.
