# 1972: does plan 1961's RemoveEditorShip break the flight menu after the editor?

Branch `1972-flight-menu-after-editor`, from `origin/experimental-native-modssupport` (b0c0785f, plan 1971's doc).

**Result: refuted.** Plan 1961's `RemoveEditorShip` is not the cause of `FlightComputerModsTests.After_the_editor_the_flight_autopilot_menu_opens`. No code change is made. The test still fails with the editor ship's removal disabled, so the fix is not in 1961's change.

## Goal

Decide whether plan 1961 (the editor's ship parts leave the world when a flight starts, `RemoveEditorShip` called first in `EndSceneBeforeFlightParts`, `modhost/Runtime/NativeModuleProvider.cs`) broke the MechJeb flight menu after an editor flight. If it did, fix it so that the editor ship's parts and modules still leave the world at flight start and the flight add-ons still come up.

## Method

Corpus runs of the modhost test classes: `PERIAPSIS_MOD_CORPUS` set to the modtest corpus, `PERIAPSIS_KSP_INSTALL` set to the read-only install, `dotnet test modhost/Tests --filter ...`.

1. Head (b0c0785f), `FlightComputerModsTests`: 2 of 4 pass. Failing: `After_the_editor_the_flight_autopilot_menu_opens` (line 149) and `The_pod_modules_run_in_flight_and_their_toolbar_buttons_open_windows` (line 86).
2. Probe A: the first `RemoveEditorShip(world)` call in `EndSceneBeforeFlightParts` disabled. Same two failures. This probe alone does nothing useful: with `_scene == Editor`, `EndScene` calls `RemoveEditorShip` again, so the editor ship still went.
3. Probe B: both calls disabled (the first, and the one in `EndScene` under `_scene == ExternalScene.Editor`). The editor ship survives. Result: the editor's own core is still there (`Test Ship/mk1pod_v2: stat=NORMAL active=False`), and the flight core is still `stat=HIDDEN` after the two presses. The same two failures, the same assertions.
4. Probe B on `ModGuiWindowTests` (both calls disabled): `The_reactor_control_window_is_drawn_from_its_dll_and_answers_input` still fails with `Sequence contains no elements` at line 58. Not caused by the removal.

The probes were reverted before the final runs. The worktree has no probe edits.

## What the After test shows

Before the presses, the flight's menu reads `stat=NORMAL` (the test's `wasUp` is true). The test presses the toolbar button twice (close, reopen) and then expects an open MechJeb window with `Ascent Guidance`. After the two presses the flight core's menu reads `stat=HIDDEN`, so the second press did not reopen it. The `Ascent Guidance` window is not drawn in the window list at that point. This is the menu toggle state, not the editor ship.

Not investigated here: why the second press does not reopen the menu (the 0.5 s step between presses, a close or open animation, or a state read of the wrong core). That belongs with the MechJeb work of plan 1965, which this plan leaves alone.

## Other failures

- `The_pod_modules_run_in_flight_and_their_toolbar_buttons_open_windows` (line 86): the toolbar holds only `KerbalEngineer.Flight.FlightAppLauncher` and `MuMech.MechJebModuleMenu`, no `ToolbarControl_NS` owner. It fails the same way with the removal disabled (probe B). Not shared with 1961. Left open.
- `ModGuiWindowTests.The_reactor_control_window_is_drawn_from_its_dll_and_answers_input` (line 58, empty `World.Vessel.parts`): fails the same way with the removal disabled (probe B). Not shared with 1961. Left open.

## Fixes

None. No cause in plan 1961's change was confirmed. The After test's failure is in the flight menu's toggle state, which the editor ship's removal does not affect.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed, ModHost.Native 402 passed (7 skipped), Sim 6216 passed (1 skipped). Three `Passed!` lines. Without the corpus variable set, the corpus tests are skipped, as in plan 1971.
- Targeted (corpus variables set): `EditorShipTests`, `FlightComputerModsTests`, `ModGuiWindowTests` on head. Results in the table below.

| Test | Head (before) | Head, probes B (removal disabled) | After (no code change) |
|---|---|---|---|
| `EditorShipTests` (5) | pass per plan 1971 | not run | see run |
| `FlightComputerModsTests.After_the_editor_the_flight_autopilot_menu_opens` | fail, line 149 | fail, line 149 | fail, line 149 |
| `FlightComputerModsTests.The_pod_modules_run_in_flight_and_their_toolbar_buttons_open_windows` | fail, line 86 | fail, line 86 | fail, line 86 |
| `FlightComputerModsTests.The_flight_engineer_*` (2) | pass | pass | pass |
| `ModGuiWindowTests.The_reactor_control_window_is_drawn_from_its_dll_and_answers_input` | fail, line 58 | fail, line 58 | fail, line 58 |

## Next steps

- Find why the second toolbar press leaves the flight menu hidden (the After test). Measure the menu state after each press with the step length varied.
- Find the `ToolbarControl_NS` owner (the pod test) and the empty `World.Vessel.parts` (the reactor window test) in their own plans.
