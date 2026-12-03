# 1725 task: modhost, MechJeb's attitude controller throws on the pad

Plan: `1725-modhost-mechjeb-nan.md`. Branch from `origin/experimental-native-modssupport` (90f5b3e6).

## Blocks
- [x] Baseline ascent run: 203 exceptions in `MechJebModuleAttitudeController.Drive` at `System.Math.Sign`, all before ignition.
- [x] Cause found: NaN `RequestedAttitude` from the pre-launch `VerticalHeadingTo` heading, from a zero landed orbit (run 5 and run 6 probes).
- [x] Fix: landed orbit velocity from the body's spin; `Vessel.angularMomentum` = MOI ∘ ω.
- [x] Unit tests: `modhost/Tests/NativeVesselMotionTests.cs` (5).
- [x] Ascent rerun: 0 exceptions (run 7).
- [ ] Quick tier, full `Periapsis.ModHost.Native.Tests` with `PERIAPSIS_KSP_INSTALL`, 0-warning builds (`--no-incremental`).
- [ ] Squash-merge into `experimental-native-modssupport`, push, cleanup.

## Runs
- Install: `C:/tmp/p1725b-install`, a plain copy of `<modded install>` with the stock `PartDatabase.cfg` at its root.
- Engine: `<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`.
- Launch: `PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MODHOST_NATIVE=1`,
  `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer,TriggerTech,001_ToolbarControl,000_ClickThroughBlocker,StockAlarmClockDisabler`,
  `PERIAPSIS_QUALITY=0`, `PERIAPSIS_MODHOST_WATCHDOG=5`, `--audio-driver Dummy --max-fps 30 -- -install ... -saves/-out` (fresh folder per run),
  `-content-settings <file>` and `-game-settings <file>`, `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`.
- Run 7 (the fix): exceptions 0, passed, launch heading finite.
- Reused `-saves` folders stall the harness at "new game" (runs 2 and 3 stopped after the crew figures); use a fresh folder each run.

## Log
- Runs 1 to 7 as above. Diagnostic probes (`ProbeAttitudeQuaternions`, `ProbeLaunchHeading`, harness keys `attitudeProbe*`,
  `probeAtEngage`, `launchHeadingAtEngage`) were used to find the cause and are removed before commit.
- Mid-run, a Godot launch with `-content-settings` set to a directory was denied access (fixed: a file path).
- The lead's unlit-engine/CoT theory was checked against MechJeb2's published source (`VesselState.cs`, `EngineInfo.AddNewEngine`) and is wrong.
