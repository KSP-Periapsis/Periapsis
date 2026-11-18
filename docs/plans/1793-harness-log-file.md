# 1793: harness runs keep their Godot log in their own run folder

**Status:** done (branch `1793-harness-log-file`).

## Problem

Every Godot run writes its log to the shared user log folder, `%APPDATA%\Godot\app_userdata\Periapsis\logs`, which keeps only five logs. Agents' harness runs pushed out the owner's own play logs.

## Diagnosis

- The engine opens its log (`godot.log`, rotating the old one) before any C# or GDScript runs. A script cannot redirect it afterwards, and a project setting read at start-up cannot be switched on for harness runs only without changing normal play.
- Godot 4.7.2 (the double-precision build in `GODOT_BIN`) has the engine argument `--log-file <file>`. It is read before the `--` separator, like `--path`. The file is absolute or relative to the project folder.
- A harness run is started with `-harness` after the separator. Nothing in the app can change where the engine already wrote.

## Change

- `data/Content/BootRouting.cs`: `EngineLogFile(engineArgs)` returns the file named by `--log-file` (null when absent or empty); `HarnessWithoutLogFile(engineArgs, userArgs)` is true when a harness request has no `--log-file`.
- `godot/Scripts/Boot/BootFlow.cs`: a harness request without `--log-file` is refused (exit 2, nothing started, with the command to use). A harness run with it prints `harness log file: <path>` at start.
- No `-log-file` user option: the engine reads its log path before the app's arguments, so a user option could not move the log. The run folder is named by `--log-file <out>/godot.log` at launch (the `<out>` folder is the run's `-out`).
- Normal play is unchanged: no harness flag, no `--log-file`, the default location.

## Limit

A run refused for the missing `--log-file` may still rotate the shared log, because the engine has opened it before the refusal. The refusal stops the run; it cannot undo a rotation. (Not tested live, so as not to touch the owner's folder.)

Found while building it: `OS.GetCmdlineArgs()` does not contain the engine's own options (`--path`, `--log-file`, `--max-fps`); only `-harness` after the separator reached it. The engine's part is therefore read from `System.Environment.GetCommandLineArgs()`. The plan 1541 check `BootRouting.HarnessBeforeSeparator` is called with `OS.GetCmdlineArgs()` and so cannot see a `-harness` before the separator; it is left as it was here (see the report).

## Tests

- `tests/Periapsis.Data.Tests/HarnessLogFileTests.cs`: the `--log-file` lookup (case, missing and empty values) and the refusal rule (harness with and without the argument, no harness).
- Quick tier: Data 1354 passed, Sim 6205 passed, 1 skipped (`Passed!` both); `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.

## Verification

- Before the run, the shared folder `%APPDATA%\Godot\app_userdata\Periapsis\logs` listed: newest `godot.log` 15:50:07.678 (owner's play log), 5 files.
- One run: `"$GODOT_BIN" --path C:/tmp/logf/godot --audio-driver Dummy --max-fps 30 --log-file C:/tmp/logf-scratch/run4/godot.log -- -harness selftest -out C:/tmp/logf-scratch/run4 -saves C:/tmp/logf-scratch/run4/saves` exited 0, start line `harness log file: C:/tmp/logf-scratch/run4/godot.log`, the log (6 lines) in the run folder.
- After the run the shared folder listing (names, sizes, times) was byte-identical to the one before.
- Earlier attempts (run1 to run3) with the first version of the check read `OS.GetCmdlineArgs()`, refused with exit 2 and wrote their logs to the run folder; the engine's argv was confirmed to be what `System.Environment.GetCommandLineArgs()` returns.

## Outcome

Done: every `-harness` run needs `--log-file <out>/godot.log` before `--` (refused otherwise); the log stays in the run folder; the shared folder untouched by a verified run. The `-log-file` user option of the original request was not added: the engine reads its log path before the app's arguments, so the launch argument is the only way.
