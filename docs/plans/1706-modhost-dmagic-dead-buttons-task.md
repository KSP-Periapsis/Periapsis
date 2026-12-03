# 1706 task: modhost DMagic dead buttons

Plan: `1706-modhost-dmagic-dead-buttons.md`.

## Blocks
- [x] Sweep on the head (`-mods-part-sweep`, install copy): DMagic's 3 non-refused dead presses found (surface laser Systems Check; laser Collect and
      Toggle Shutter read as nothing by the sweep's window check); the laser's Systems Check was the real dead button (the part never opened).
- [x] Probe of the DLL route over time (temporary test, deleted before the commit): clip plays for the laser (5.29 s) and the telescope (2.08 s); the laser
      files its result after its 4 s wait; `IsDeployed` stays False for the laser.
- [x] Fix: `NativePart.Deployed` latches a one-way clip (`modhost/Runtime/NativeModuleProvider.cs`).
- [x] Test: `modhost/Tests/DMagicLaserFlightTests.cs`.
- [x] Harness: part sweep reads a press at 0.3 s or up to 6 s while nothing changed; deploy phase in the compared state; 1500 s budget.
- [x] Sweep rerun (`-mods-part-sweep`, install copy): `passed: true`, 0 threw.
- [x] Quick tier, three `Passed!` lines.
- [x] Head build, 0 warnings.
- [x] Rebased onto `origin/experimental-native-modssupport` (71fe7a5d). Conflict in `EditorCheck.cs` with plan 1693's `_timeoutSeconds`: kept both
      (the part sweep sets `_timeoutSeconds` in `AddModPartSweepScript`).
- [x] Re-run after the rebase (`59ab3a9f`-era base 71fe7a5d): quick tier three `Passed!` lines (Data 1349, Modhost 48, Sim 6173 + 1 skipped), head
      build 0 warnings, `DMagicLaserFlightTests` + `DMagicFromDllTests` 2 passed. The sweep ran before the rebase (on f5ce8382); the rebase brought
      plans 1700, 1703, 1704, and nothing in those touches the part sweep or the one-way clip.

## Runs
Install copy `C:/tmp/mc1706` (robocopy of the owner's `KSP-modtest`, 8.1 GB, deleted after the run). Godot double-precision editor
`<godot-build>/godot/bin/godot.windows.editor.double.x86_64.llvm.mono.console.exe`, head built Debug.
Flags: `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp `-saves`, `-content-settings`, `-game-settings` under `C:/tmp/w1706-run`.
- Sweep attempts: run 1 (1691's code): 3 dead presses. Run 2 (flat 6 s wait): `did not finish in time` (600 s budget). Run 3 (6 s, 1500 s budget,
  with targeted tests running beside it): `did not finish in time` at 1500 s. Run 4 (conditional wait): `passed: true`.

## Checks
- Quick tier (before the rebase): Modhost 48 passed, Data 1349 passed, Sim 6171 passed (1 skipped). Three `Passed!` lines.
- Targeted (install-tier, `PERIAPSIS_MOD_CORPUS`): `DMagic*`, `NativeFlightWorldTests`, `FlightHookTests`: 12 passed.
- Build warnings: 0 (head and the test projects).
