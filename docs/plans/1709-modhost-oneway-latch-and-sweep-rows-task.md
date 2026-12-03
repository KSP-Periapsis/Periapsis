# 1709 task: modhost one-way latch across save and load, and the sweep's single-press rows

Plan: `1709-modhost-oneway-latch-and-sweep-rows.md`.

## Blocks
- [x] Latch: `NativePart.SaveState` writes `periapsisOneWayStarted = True` on each latched module's MODULE node; the constructor reads it back
      (`modhost/Runtime/NativeModuleProvider.cs`).
- [x] Test: `Opened_laser_stays_open_after_save_and_load` in `modhost/Tests/DMagicLaserFlightTests.cs` (corpus, Install tier). Passes with the two
      existing laser tests (`PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to the install copy).
- [x] Single-press rows, each read against the run:
      - TransferResources (Near Future reactor, Firespitter engine, stock fuselage): dead? No. The session only checks the press; the head's window
        button opens the panel. The sweep never pressed the button, so the state it compared did not change. Fixed in the sweep (presses the window's
        button, reads the panel, closes it).
      - SystemHeat slider (exchanger `OutletAdjustement`): misread. The sweep set the slider to its middle, which was its value (range -1000 to 1000,
        value 0). Fixed in the sweep (`PartSweepSliderTarget`: three quarters of the range when the middle is already the value).
      - Not changed in the sim: the session already moves both (the field reads 500 after the press).
- [x] Sweep harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`): panel state in the compared state; slider row names its value.
- [x] Known-bugs: new entry for the blanket arm launch crash (open problem, not fixed here).
- [x] Plan doc.

## Runs
Install copy `C:/tmp/mc1709` (robocopy of the owner's `KSP-modtest`, 8.06 GB; the copy stopped on `CKAN/registry.locked`, which CKAN holds, and
GameData is complete). Godot double-precision editor
`<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`, head built Debug.
Flags: `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp `-saves`, `-content-settings`, `-game-settings`, `-out` under `C:/tmp/w1709-run`.
`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=DMagicOrbitalScience,NearFutureElectrical,NearFutureSolar,SystemHeat,Firespitter,B9PartSwitch,B9AnimationModules,WildBlueIndustries,SmokeScreen,DynamicBatteryStorage`.

- Run 1 (the 12-part list with `nfs-panel-deploying-blanket-arm-1`, a quick-tier run beside it): `launched 0`; discarded as contended.
- Run 2 (the same list, alone): `launched 0`. The log shows the craft "destroyed: Impact at 15.3 m/s" after the hub launch, before any press.
- Run 3 (same list without `nfs-panel-deploying-blanket-arm-1`), **the rerun for the outcome**: `passed: true`, `launchedParts 13`, `swept 11`,
  `leftInQueue 0`, `modExceptions 0`, `failures []`, no engine errors. 33 presses: 0 threw, 1 refused (dmscope ScienceRun in atmosphere, correct),
  2 nothing visible (that refusal and nfe-reactor `External:4:e:Jettison`). Output `C:/tmp/w1709-run/out3/harness-editor-part-mods.json`.
  Rows of the fixed kinds: `nfe-reactor-0625-1 | button TransferResources | transfer panel: resource transfer`; `FSnoseEngine | button
  TransferResources | transfer panel: resource transfer`; `B9_Body_Mk1_Fuselage_100m | button TransferResources | transfer panel: resource transfer`;
  `systemheat-exchanger-1 | slider ExternalField:2:f:OutletAdjustement to 500 | sliders: ...=500; fields: 2:f:OutletAdjustement=500`.

## Checks
- Quick tier, three `Passed!` lines: Modhost 48, Data 1349, Sim 6174 + 1 skipped.
- Install-tier targeted: `DMagicLaserFlightTests` and `DMagicFromDllTests`: 3 passed (the new test included).
- Build warnings: head (`godot/Periapsis.Godot.csproj`) 0; modhost test project rebuilt `--no-incremental`: 0 warnings, 0 errors.
- Negative control: not run (the new test's first assertion, that the saved text carries the latch, fails without the save, and the reloaded
  `Deployed(0)` fails without the restore; neither was run against the old code).

## Hand-back
See the report.
