# 1653 task: modhost polish

Plan: `1653-modhost-polish.md`. Branch `1653-modhost-polish` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Cloud seam: `EveOverlays.BakeTwoHalf` (two pole-centred hemispheres, equator cross-fade); tests `Two_half_border_match_is_measured`,
      `Two_half_bake_puts_P_north_and_N_south`, `Two_half_bake_has_no_equator_seam`; harness `PERIAPSIS_ATMO_LIMB_BODY` (Boot.cs).
- [x] Warp stop: `IExternalModuleProvider.TakeWarpStopRequest`, `GameHooks.WarpStopRequested`, `TimeWarp.SetRate`, session `TakeWarpKillRequest`;
      test in `AlarmClockModTests`.
- [x] Engineer staging: `ExternalEditorCraftPart.Stage`/`SurfaceAttached`/`FuelLineTargetId`, provider `LinkAttachment`, decoupler companions,
      `StageManager.LastStage`; test `The_flight_engineer_stages_the_craft_like_our_staging` (delta-v left open).
- [x] Resource table lock (`PartResourceLibrary`).
- [x] Stock folders in the database root and its GameData marker; test `The_stock_folders_are_in_the_database_root_for_a_separate_plugin_root`.
- [ ] Engineer delta-v nonzero; autopilot menu cause; ascent autopilot.

## Runs
- Quick tier: ModHost 36 of 36, Sim 6,079 of 6,079, Data 1,329 of 1,332 (3 known `PatchOracle669Tests`).
- Targeted (corpus): `FlightComputerModsTests`, `AlarmClockModTests`, `ModSetEditorTests`, `ModuleManagerLoaderTests`, `EveOverlayTests`,
  `ModCompatibilityDocTests`: see the hand-back.
- Builds `--no-incremental`: 0 warnings, 0 errors (sln and Godot).
