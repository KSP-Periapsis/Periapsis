# 1653: modhost polish (cloud seam, alarm warp stop, engineer staging, resource-table race, stock folders in the mod database)

**Branch:** `1653-modhost-polish`, squashed onto `experimental-native-modssupport`. **ADR:** ADR-020 (branch scope).
**Task doc:** `1653-modhost-polish-task.md`. **Builds on:** plans 1642, 1647, 1650.

## Goal
Loose ends a player would notice, in order: the home body's cloud seam (visual enhancements mod), the alarm clock's warp stop reaching our warp, the
flight engineer's delta-v reading 0, the autopilot menu open at flight start and its flaky test, ReStock's 184 "No files found" lines a run.
Owner priority: more mods working; no performance work.

## Provenance
The mods' config files and texture headers (`BoulderCo/Atmosphere/Textures/textures.cfg`, `fairN.png`, `fairP.png`, `Restock.restockblacklist`),
their published open-source code read as plain-language summaries for two behaviours (the flight engineer's staging simulation, ReStock's blacklist
walk; no code copied), reflection on the mods' own fields in tests, and the mods' own logs. No original or engine-vendor assembly opened; no decompiled
source read.

## Design and findings
- **Two-half cloud map (`TEX_CUBE_2`) [P/H].** Each half is 2048 x 2048 and looks centred on a pole. Measured (`Two_half_border_match_is_measured`):
  N's border against P's at the 8 symmetries of the square; the transpose matches best, step **50.3** against **74.0** for unrelated texels (the
  best of any inset 0 to 8 and perimeter shift: 50.3). So the borders are related but do not meet texel for texel [P]. The bake
  (`EveOverlays.BakeTwoHalf`) reads P as the north hemisphere and N transposed as the south, pole at the centre, hemi-octahedral inside [H: the
  radial map is not measured], and cross-fades the two over 6 degrees of latitude either side of the equator [H: hides the step]. Seam measured on
  the bake (`Two_half_bake_has_no_equator_seam`): worst row step within 10 degrees of the equator **15.5** against **13.6** between neighbouring rows
  at mid-latitudes; before, a side-by-side join had a column step of **57.3** against 12.2. Not settled: the true in-half map and the longitude
  origin (a meridian streak shows on the home body from the side, `clouds-home-1653.png`).
- **Alarm warp stop [C].** The stand-in `TimeWarp.SetRate(0, ...)` while warping sets `GameHooks.WarpStopRequested`; the provider's new
  `IExternalModuleProvider.TakeWarpStopRequest()` (generic, names no mod) hands it to `DemoFreePlaySession.TakeWarpKillRequest`, which both heads
  already poll (flight and space centre) to put their rate back to 1x. Measured: the alarm fired at UT 11,974.4 under 10x and the session's warp
  kill request was true (`An_alarm_fires_on_time_under_warp_and_is_saved`).
- **Flight engineer staging [C, partial].** Its simulation (its own log with `dumpTree`/`logOutput`) saw one stage of all 73 parts of the Kerbal X:
  the stand-in editor ship had no attachment nodes, every `inverseStage` was 0, the decoupler modules were not built, and `StageManager.LastStage`
  read 0. Now: `ExternalEditorCraftPart` carries the stage, surface attachment and fuel-line target (`FromDraft`); the provider links parent and
  child through stack nodes or the surface node, sets `inverseStage` and `fuelLookupTargets`; `ModuleDecouple`/`ModuleAnchoredDecoupler` are
  companions (stand-ins built on every part, like the engines); `LastStage` in the editor is one above the highest stage. Result: 9 stages (0 to 8),
  the craft split at its decouplers (stage masses 3.9, 11.3, 61.1, 17.5 t ...). **Delta-v still 0**: the engines are created (16 engine sims, flow
  0.073 t/s for the upper stage, consumptions logged), but no engine is active in any stage. The published code says engines drop out only when a
  propellant has no source; why ours find none is open [H: the flow-mode or flow-state reading of the stand-in resources]. The test asserts the
  split (4 or more stages with mass) and, once nonzero, the 10 % match against ours (6,662.4 m/s vacuum, 8 stages).
- **Resource table race [C: fix; the flake is not reproduced].** `PartResourceLibrary` is one lock over its dictionary and made once
  (`LazyInitializer`); two first asks from the flight bootstrap's parallel part build corrupted it (plan 1642's flaky test). The autopilot test
  class: see Outcome.
- **Autopilot menu open at flight start [H, not fixed].** The test keeps its double-press guard. Not found why the mod's menu window state is
  sometimes open; the harness copies keep the mod's settings between runs [H].
- **Stock folders in the mod database [C].** ReStock's blacklist (published code, summarised) resolves its lines from the database root's child of
  type GameData, which is the empty marker plan 1631 gave ModuleManager. The marker now lists the root's `Squad*` folders, and with a separate plugin
  root the install's `Squad` and `SquadExpansion` join the root (read only; the install's copy wins over a partial one). They hold no parsed configs,
  so ModuleManager still patches nothing (`ModuleManagerLoaderTests` 2 of 2). Measured: **177 to 4** "No files found" lines; the 4 name folders
  this install lacks (`zDeprecated` ones whose folders carry `_v1`), which the original logs too.

## Outcome (2026-11-14)
- Quick tier (corpus set): ModHost **36 of 36**, Sim **6,079 of 6,079**, Data **1,329 of 1,332** (the 3 are `PatchOracle669Tests` against the
  copy's rewritten cache, backlog `patch-oracle-corpus-cache.md`, not this plan's).
- Targeted: see the task doc.
- Harness (`atmosphere`, copy `C:/tmp/modcorpus-copy-eve`, `PERIAPSIS_ATMO_LIMB_BODY` new): limb pictures of the home body (id 5), the purple planet
  (3, its haze layers) and the red planet (8, its cloud layer): 3 of 3 PNGs; the red planet's run exit 0, the home and purple 0; a run on a moon (6)
  fails the limb brightness check, as it has no atmosphere (expected).
- Builds `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; Godot 0 warnings.
- `docs/43` regenerated (the visual enhancements row).

## Not done (next slice)
- The flight engineer's delta-v (its engines find no propellant source); the flight vessel's part tree for it (flight parts have no parent links).
- The autopilot menu's open-at-start cause; the ascent autopilot flying our craft (stretch, not tried).
- The two-half map's true in-half layout and longitude origin.
