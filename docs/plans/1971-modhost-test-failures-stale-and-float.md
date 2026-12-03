# 1971: modhost corpus test failures (stale wiring, float, empty collections)

**Status:** investigation only; **no code fix made.** Branch `1971-modhost-test-failures-stale-and-float`, from `origin/experimental-native-modssupport` at 30e80ac9 (plan 1969's doc). Part of the 43 failures recorded by plan 1969; timing-under-load and single-failure classes are left to plan 1972.

## Goal

Take the failing modhost corpus tests of groups 1 (float or culture), 2 (`Sequence contains no ...`) and 3 (stale wiring after plans 1959, 1961, 1967) one class at a time, and fix each cause that is ours.

## Method

Each class run alone: `PERIAPSIS_MOD_CORPUS=<corpus> dotnet test modhost/Tests --filter "FullyQualifiedName~<Class>"`. Class runs were not repeated on a quiet machine.

## Results by class

| Class | Before (plan 1969, full suite) | After (class alone, no code change) | Notes |
|---|---|---|---|
| TweakScaleFromDllTests | 3 failed | 3 failed of 11 | Order dependent, see below |
| EditorShipTests | 2 failed | 0 failed of 5 (passes alone) | Not a fix: failed only in the full suite |
| FlightComputerModsTests | 2 failed | 2 failed of 4 | Causes partly located |
| ModGuiWindowTests | 1 failed | 1 failed of 2 | Cause not located |
| EditorDllActionTests, DMagic*, B9* | not run in this pass | not run | Left open |

## Causes found

### TweakScaleFromDllTests (group 1): not a float or culture comparison

The three failures are `mass 0,25 vs 0,25`, `node top ... vs stock (...)` and `slider 1,25`. They are not a float equality: the scaled tank reports its stock mass, stock node positions and the stock slider value (1.25). The 2.5 setting is never applied.

- Each test passes when run alone. Within the class, `Tank_set_to_2_5_holds_eight_times_its_stock_fuel` followed by `Tank_set_to_2_5_moves_its_attach_nodes_with_it` is enough to fail the second. The failing run's reloaded saved node holds `currentScale=1.25`, `defaultTransformScale=(0.0, 0.0, 0.0)` and stock resource amounts; the passing run's holds `currentScale=2.5`, `defaultTransformScale=(1.0, 1.0, 1.0)` and 8x resource amounts.
- Culture is ruled out as the cause: the saved and parsed texts of the float are invariant (`2.5`, parsed with `InvariantCulture` in the stand-in's `ConfigNode` and `PartModule`).
- Tried and reverted, no change: setting the editor scene flag before the world is built (`WithEditorPart`); creating a fresh `EditorLogic.fetch` in each test.
- Not established: the state carried between worlds in one process. Candidates are the static `PartLoader.LoadedPartsList` with the light prefabs of plan 1928 and the prefab built under the loader's flags (plan 1923). Neither is confirmed.

### EditorShipTests (group 2): passes alone

Five of five pass with no change. The two baseline failures appear only in the full suite, so they belong with the order-dependent group (plan 1972 or a full-suite run).

### FlightComputerModsTests (group 3): two causes

- `After_the_editor_the_flight_autopilot_menu_opens` (line 149): after an editor flight, the MechJeb menu window (`Ascent Guidance`) is not in the window list. Plan 1961 (`c8da7ced`) changed `EndSceneBeforeFlightParts` to call `RemoveEditorShip` first, which removes the editor ship and its MechJeb core before the flight starts. The menu window's absence is consistent with that change; not verified against the commit before it. MechJeb itself is plan 1965's scope.
- `The_pod_modules_run_in_flight_and_their_toolbar_buttons_open_windows` (line 86): the toolbar lists the Kerbal Engineer and MechJeb module-menu buttons but no `ToolbarControl_NS` owner button. The assertion dates from plan 1642. No changed file in plans 1959, 1961 or 1967 touches the toolbar listing (`ToolbarButtons` reads `ApplicationLauncher.PeriapsisCurrent.Buttons`). Cause not located.

### ModGuiWindowTests (group 2): empty vessel

`The_reactor_control_window_is_drawn_from_its_dll_and_answers_input` (line 58): the reactor's window is drawn and found (line 52), but `provider.World.Vessel.parts` is empty, so `Single()` throws `Sequence contains no elements`. Plan 1967's two-line change in `NativeWorld.Tick` (`Input.PeriapsisEndFrame`) does not touch parts. Cause not located.

## Fixes

None. No cause was confirmed as ours and clear-cut within this pass. The "after" counts equal the "before" counts for the classes that still fail.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed, ModHost.Native 402 passed (7 skipped), Sim 6216 passed (1 skipped). Three `Passed!` lines, no failures.

## Next steps

- Reproduce the TweakScale order dependence with a single prior test and a fresh process per world: the question is which static (PartLoader list, prefab, TweakScale statics) survives from the first world.
- For FlightComputerMods line 149, run the test at `c8da7ced^` and at `c8da7ced` to confirm plan 1961.
- Look at `ModGuiWindowTests` line 58: print the vessel's parts and the window's owner vessel.
- Examine EditorDllActionTests and the DMagic and B9 failures, which this pass did not reach.
