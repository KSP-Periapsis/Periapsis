# 1708 task: modhost, the core stage's flameout at circularisation

Plan: `1708-modhost-mechjeb-core-flameout.md`. Branch `1708-modhost-mechjeb-core-flameout` from `origin/experimental-native-modssupport`.

## Blocks
- [x] Step 1: `fuelCrossFeed` on `liquidEngine1-2` and `Rockomax32_BW`: none set in the stock configs (default on).
- [x] Step 2: `DumpActiveVesselParts` prints `xf`, the crossfeed set and `lookup` per part; baseline run 2 read at each stage change.
- [x] Step 3: crossfeed rule (`BlocksFuelFlow` in `PeriapsisRebuildCrossfeed`), tests `Crossfeed_off_*` (new) and the decoupler test (fills `children`).
- [ ] Step 4: periapsis above 70 km: NOT met. Cause of the core drop not found; suspect the stand-in's `ExplosiveNode` fallback (plan Findings).
- [x] Quick tier: Data 1,349; Sim 6,173 (1 skipped); ModHost 49. Three `Passed!` lines, 0 failed.
- [x] Warnings: 0 (solution and Godot, `--no-incremental`).

## Runs
- Setup: install copy `C:\tmp\ksp1708` made from the corpus (hard links for files over 50 MB; one locked CKAN file skipped) with the reference `PartDatabase.cfg`.
  Launch: `PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer,TriggerTech,001_ToolbarControl,000_ClickThroughBlocker,StockAlarmClockDisabler`,
  `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MODHOST_WATCHDOG=5`, `godot --path godot --audio-driver Dummy --max-fps 30 -- -install C:/tmp/ksp1708 -harness editor-part-mods ...`.
- Run 1: launched without `-install`; the harness refused at boot. No data.
- Run 2 (baseline, before the crossfeed change): the STAGE dumps at 11,940.04, 11,965.11, 11,965.64 (`harness-editor-part-mods.json` under the run's out folder). `failures: []`.

## Not done
- The flameout cause (see plan). A second ascent run with the crossfeed change was not done.
