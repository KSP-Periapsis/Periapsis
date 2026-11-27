# Plan 2079: a harness run never hangs

## Problem

A Godot harness run (`-harness <scenario>`) could sit forever instead of exiting. Seen in one week:

- **(a)** an exception during boot: `BootFlow` threw because `-content-settings` was given a folder. The window stayed up and the process never exited. The engine had caught the exception in a signal callback and printed it as an error line.
- **(b)** the content settings file had no `InstallPath`: the run sat on the install-folder picker waiting for a click.
- **(c)** a scenario's own timeout counted summed frame delta, which barely advances when frames are stuck, so it never fired.
- **(d)** a scenario threw the same exception every frame (`ObjectDisposedException`) and never ended.

Nothing in the harness layer ended a run for any of these. The only way out was to kill the process.

## Decision

One guard in the harness layer ends every harness run that cannot go on, and says why.

- `godot/Scripts/Harness/Common/HarnessRunGuard.cs` is static. It reads `-harness`, `-out` and `-harness-wallclock` once at the start of boot. Outside a harness run every call does nothing.
- `godot/Scripts/Harness/Common/HarnessWatchdog.cs` is a node added under `BootFlow` in a harness run. It runs every frame. It quits the tree when a failure came from another thread, and it fails the run when the wall-clock limit has passed.
- `Fail(reason, exitCode)` is idempotent. It logs `harness run FAILED`, writes `harness-<scenario>.json` with `"status": "failed"`, `reason`, `exitCode`, `lastStep` (the last engine log line), `lastLog` (the last eight lines), `wallclockSeconds` and `wallclockLimitSeconds`, then quits with the exit code. A failure on the main thread quits at once.

### Cases

| Case | Where it is caught | Exit code |
|---|---|---|
| A screen waits for a player: the install-folder picker (`BootFlow.ShowPicker`) or a choice dialog (`BootFlow.Mods.ShowModDialog`), unless the flow check declares it answers it (`IBootFlowCheck.PicksInstall`: `boot`; `AnswersDialogs`: `modlist`) | Fails at once | 1 |
| An exception escapes boot or scenario setup | The first one fails the run. Caught by `BootFlow._Ready`, `Boot._Ready`, the frames of `BootFlow` and `Boot` (wrappers around the old `_Process` bodies, now `ProcessFrame`), and the engine's error log (`LogRing._LogMessage` and `_LogError` forward lines that start `System.…Exception: `, which is how a signal callback's exception reaches us) | 1 |
| The same exception escapes a scenario's frame more than `RepeatLimit` (100) times, counted by phase, type and message | Fails on the 101st | 1 |
| The wall-clock limit (`-harness-wallclock <s>`, default 900 s, `0` turns it off) passes, measured with `Time.GetTicksMsec` | The watchdog, every frame | 124 |

A scenario's own catch in `Boot.RunHarnessFrame` now calls `Fail` instead of quitting, so its failure report is the same shape. A scenario that is not a harness run is untouched: every wrapper rethrows when the guard is not active (`catch ... when (HarnessRunGuard.Active)`).

### Not done, and why

- The owner's note mentioned an existing `-harness-stall`. There is no such argument in the repository (searched `godot/`, `sim/`, `data/`, `docs/`), so the wall-clock limit is the only time limit added.
- A main thread stuck inside one call (an infinite loop, not a frame loop) is not caught: the watchdog runs in the frame loop. A separate timer thread could end it, but it would have to kill the process, and no case seen this week needed it.
- The check of case (d) uses an injected fault (`PERIAPSIS_HARNESS_FAULT=repeat`, thrown by the watchdog every frame). The scenario-frame path (`Boot._Process`) goes through the same `Record` function, but no real scenario was made to throw every frame.

## Files

- `godot/Scripts/Harness/Common/HarnessRunGuard.cs` (new): the guard.
- `godot/Scripts/Harness/Common/HarnessWatchdog.cs` (new): the per-frame node.
- `godot/Scripts/Boot/BootFlow.cs`: `_Ready` and `_Process` wrappers; `ShowPicker` guard.
- `godot/Scripts/Boot/BootFlow.Mods.cs`: `ShowModDialog` guard.
- `godot/Scripts/Boot.cs`: `_Ready` and `_Process` wrappers; `RunHarnessFrame` marks the scenario running and fails through the guard.
- `godot/Scripts/LogRing.cs`: forwards exception-shaped engine error lines to the guard.
- `godot/README.md`: the "A run always ends" paragraph at the top of the Harness section.

## Acceptance

Each run was launched with `--audio-driver Dummy`, `--log-file <run>/godot.log`, `--max-fps 30`, a temporary `-saves`, `-game-settings` and `-out`, against the stock install. Build: `godot/Periapsis.Godot.csproj --no-incremental`, 0 errors, 0 warnings, and `Periapsis.sln --no-incremental`, 0 errors, 0 warnings.

| Run | Command (the change under test) | Result | Exit code | Duration |
|---|---|---|---|---|
| (a) content settings is a folder | `-harness boot -content-settings <folder> -pick-install <install>` | `harness run FAILED`: "an exception escaped engine during boot or scenario setup: System.UnauthorizedAccessException ..."; `harness-boot.json` written | 1 | 3 s |
| (b) content settings has no InstallPath | not reproduced (see below) | n/a | n/a | n/a |
| (c) wall-clock limit | `-harness launch -harness-wallclock 20` (30 s of sim time) | `the wall-clock limit of 20 s ... passed`, `harness-launch.json` with `"status": "failed"`, `lastStep`, `lastLog` | 124 | 23 s |
| (d) same exception every frame | `PERIAPSIS_HARNESS_FAULT=repeat -harness pad-idle` (watchdog throws each frame after the scenario started) | `the same exception escaped watchdog 101 times (more than 100)` | 1 | 18 s |
| Normal | `-harness pad-idle` with a correct content file | passes: `harness-pad-idle.json` and PNG written, no `FAILED` line | 0 | 26 s |

Notes from the runs:

- The first (a) run, before the engine-log hook existed, hung on the picker's own callback: Godot printed the `UnauthorizedAccessException` as an error line and went on, so no `AppDomain` or `_Process` wrapper saw it. The run ended only on the wall-clock limit (900 s, exit 124, with the failure JSON), which shows that limit works at its default too. The engine-log hook (`LogRing`) is what fixed (a).
- (b) could not be reproduced end to end. The flow checks that need no `-install` (`modlist`, `boot`) write their own `InstallPath` into the content file before the picker is decided (`modlist` used its own folder, `boot` drives the picker itself), and every other flow check needs `-install`, which writes it too. So no scenario in this repo reaches the picker unanswered from a file with no `InstallPath`. The guard in `ShowPicker` is the code that runs in that case; it is not exercised by a run.
- The injected fault in (d) starts only once the scenario is running (`HarnessRunGuard.Running`); before that the first exception ends the run, which is case (a)'s rule.

Not done: a real scenario that throws every frame was not made (no existing one does). The repeat limit is checked through the watchdog's injected fault only.

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1378 passed, Sim 6202 passed with 1 skipped, both `Passed!`. The change is in `godot/` only, so no test project covers the guard; it is covered by the runs above.
