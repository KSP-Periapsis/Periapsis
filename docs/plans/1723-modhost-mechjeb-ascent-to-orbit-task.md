# 1723 task: modhost, MechJeb's ascent to orbit

Plan: `1723-modhost-mechjeb-ascent-to-orbit.md`. Branch `1723-modhost-mechjeb-ascent-to-orbit` from `origin/experimental-native-modssupport`.

## Blocks
- [ ] Baseline ascent run as it is (plan Implementation Order 1).
- [ ] Apoapsis overshoot: cause found (our value, or physics).
- [ ] Propellant per phase: core versus upper stage at circularisation.
- [ ] Fix of any value we expose wrongly, with a test.
- [ ] Periapsis above 70 km, or a documented reason.
- [ ] Quick tier, targeted tests, `Periapsis.ModHost.Native.Tests` (install-backed run with `PERIAPSIS_KSP_INSTALL`).
- [ ] 0 new warnings.

## Runs
- Install: `C:/tmp/p1723-install`, a plain copy of `<modded install>` with the stock `PartDatabase.cfg`. Deleted before report.
- Engine: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe` (double precision).
- Launch: `PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer,TriggerTech,001_ToolbarControl,000_ClickThroughBlocker,StockAlarmClockDisabler`,
  `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MODHOST_WATCHDOG=5`, `--audio-driver Dummy --max-fps 30 -- -install ... -saves/-content-settings/-game-settings/-out` (temp folders
  under the session scratchpad), `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`.
- Output: `harness-editor-part-mods.json` in `-out`; `ascent.samples` (every 2 s: ap, pe, stage, thrust, twr), `switchTrace` (STAGE lines), `stageRequestLog`.

## Log
- Plan written; branch created in worktree `C:/tmp/p1723`. Install copy in progress.
