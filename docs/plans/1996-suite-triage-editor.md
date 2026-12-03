# Plan 1996: full modhost suite triage, editor and craft group

**Status:** triage done, no code change needed. Branch `1996-suite-triage-editor` (from `origin/experimental-native-modssupport`).

## Problem

The full modhost corpus suite at `0923ef7b` gave 26 failed of 584. Six classes of the editor and craft group account for 10 of them:
`EditorShipTests` (2), `EditorDllActionTests` (3), `B9PartSwitchFromDllTests` (3), `B9AnimationFromDllTests` (1),
`DeployableEnginesFromDllTests` (1) and `BundleTextureCorpusTests` (1, of 2 tests in the class).

## Method

- Each class run alone (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the mod-test install, `<install>` below), on the branch head.
  The branch head is `9724aba0`, later than the suite's `0923ef7b`; the failing commit range was not re-run.
- The six classes together in one process, then with three more classes from the same run (`ModuleManagerLoaderTests`, and
  `ModScenesTests`, `ModAutopilotTests`, `ModWriteOverlayHarnessTests`) added, to look for an order effect.
- Suite failure messages and stacks were read from the suite log (read-only).

## Result per test

Suite column: the suite's failure at `0923ef7b`. Alone column: the class run alone on this branch.

| Class | Test | Suite (0923ef7b) | Alone (this branch) | Cause | Fix |
|---|---|---|---|---|---|
| EditorShipTests | A_flight_part_takes_the_editor_ship_parts_away | Fail: `Assert.NotNull` on the flight part (line 52), no part made | Pass | Order effect, not reproduced. The editor ship's catalogue lacked `capacitor-0625` in the same run (see the next test) | None (order) |
| EditorShipTests | The_editor_ship_holds_the_editor_craft | Fail: 5 `NullReferenceException` in DynamicBatteryStorage (`Settings.get_HandlerCategories`, `SupportedModules`); `capacitor-0625` reported missing from the catalogue | Pass | Order effect. DBS's static settings unset, and the catalogue lacked the NearFutureElectrical part, in that run only | None (order) |
| EditorShipTests | The_tracking_station_and_main_menu_scenes_start | not in the suite's failures | Pass | n/a | n/a |
| EditorShipTests | The_part_loader_lists..., The_part_loader_fills..., An_unloaded_vessels... | not in the suite's failures | Pass | n/a | n/a |
| EditorDllActionTests | A_dll_action_assigned_in_the_editor_is_saved_in_the_craft_and_fires_in_flight | Fail: `KeyNotFoundException` for `dmmagBoom` in the catalogue (line 32) | Pass | Order effect. The catalogue read in that run lacked the DMagic part | None (order) |
| EditorDllActionTests | A_dll_field_edited_in_the_editor_is_saved_in_the_craft_and_restored_in_flight | Fail: `Sequence contains no matching element` (line 148, `capacitor-0625` entry) | Pass | Order effect, same catalogue cause | None (order) |
| EditorDllActionTests | Dll_editor_fields_are_the_editor_part_windows_lines | Fail: `KeyNotFoundException` for `capacitor-0625` (line 104) | Pass | Order effect, same catalogue cause | None (order) |
| B9PartSwitchFromDllTests | Fuel_switch_starts_and_switches_from_the_dll | Fail: `Assert.NotNull` on the switcher part (line 58) | Pass | Order effect. No stand-in part with the module was in the world | None (order) |
| B9PartSwitchFromDllTests | Subtype_switch_in_the_editor_reaches_the_dll | Fail: `Sequence contains no matching element` (line 117, the tank's entry) | Pass | Order effect, catalogue/draft missing the tank | None (order) |
| B9PartSwitchFromDllTests | Subtype_switch_on_a_part_with_several_switchers_saves_each_once | Fail: same as above (line 117) | Pass | Order effect, same | None (order) |
| B9AnimationFromDllTests | Jet_pod_heat_animation_follows_the_throttle_from_the_dll | Fail: `Assert.NotNull` on the throttle-animation part (line 57) | Pass | Order effect, no stand-in part with the module | None (order) |
| DeployableEnginesFromDllTests | Lift_fan_shroud_opens_when_the_engine_ignites_from_the_dll | Fail: `Assert.NotNull` on the deployable-engine part (line 55) | Pass | Order effect, no stand-in part with the module | None (order) |
| BundleTextureCorpusTests | Dynamic_battery_storage_window_images_have_pixels | Fail: DBS `NullReferenceException` in `Settings.get_HandlerCategories` (from `ToolbarPanel.Awake`) | Pass | Order effect, same DBS state as EditorShipTests | None (order) |
| BundleTextureCorpusTests | (the other test in the class) | not in the suite's failures | Pass | n/a | n/a |

Alone totals: EditorShipTests 6/6, EditorDllActionTests 3/3, B9PartSwitchFromDllTests 3/3, B9AnimationFromDllTests 1/1,
DeployableEnginesFromDllTests 1/1, BundleTextureCorpusTests 2/2. All 16 pass alone.

Together: the six classes in one process, 16/16. With `ModuleManagerLoaderTests` added, 18/18. With `ModScenesTests`,
`ModAutopilotTests` and `ModWriteOverlayHarnessTests` added, 31/31. None of the candidates reproduced the suite failures.

## Likely cause (not confirmed)

Every failure is "the part or its definition is absent" (catalogue lookups, stand-in parts not made) or DBS's static settings are unset.
These states come from the run, not from the code of these tests: each test passes alone, and the group passes together.

The leak is not named. The mod-test install (`<install>`) is written by the modhost tests, and that state persists between runs
and reaches later tests. `docs/plans/1912-modhost-tests-no-corpus-writes.md` records the corpus guard failing with 119 changed files
and the writer not identified. At the time of this triage the install's `GameData` had changed since 2026-11-20 in ways the tests
cause: `ModuleManager.ConfigCache`, `ModuleManager.ConfigSHA`, `ModuleManager.Physics`, `001_ToolbarControl/PluginData/ToolbarControl.cfg`,
`Kopernicus/Cache/*`, `OPM/Cache/*`, MechJeb, SCANsat and KerbalAlarmClock settings, `Custom_FARAeroData.cfg`, and about 660 files in all, most of them
ContractConfigurator logs (counted by modification time, not by content). The suite at `0923ef7b` ran against that state. A corpus that a previous run had written into can give a different catalogue or
different mod start-up than a clean one, which fits every symptom above.

This is a hypothesis: it is consistent with the evidence, but the suite's corpus state at the time was not recorded, and the writer is not identified.

## Follow-ups

- Re-run the full suite on a clean copy of the install (a fresh copy per run, never the owner's install), and compare the 26 names.
- Plan 1912 stays open: the corpus is still written by the modhost tests. That is the likely polluter of this group and of the others.
  Record the corpus snapshot before and after the suite, so a failing run names which files changed.
- Not checked: the DMagic, ModScenes, ModAutopilot and space-centre groups were not run in the same process as these classes, except for the three named above.

## Checks

- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: see the hand-back for the warning count.
- Quick tier: see the hand-back.
- No code changed.
