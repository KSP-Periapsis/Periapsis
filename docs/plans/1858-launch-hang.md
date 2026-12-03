# 1858: the launch harness that stops after the SCANsat line

**Status:** on branch `1858-launch-hang`, from `1851-kopernicus-far` (`e71635d7`). Committed on the branch, not pushed, not merged.

## Problem

Plan 1849 (runs 6 to 8, see `docs/plans/1849-tweakscale-leftovers.md` on `1849-tweakscale-leftovers`) and plan 1855 (`docs/plans/1855-data-prefabs.md` on `1855-data-prefabs`) saw `-harness launch` with the full mod set stop logging right after SCANsat's `All Height Maps Generated`. Then either the process exited 0 with no `harness-launch.json` (1849), or it stayed alive more than 10 minutes with no JSON (1855).

## Reproduction

Command: the brief's full mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file <run>/out/godot.log`, `-harness launch -out <run>/out`, a fresh `-saves`, a temporary `-content-settings` and `-game-settings`, TEMP and TMP inside the run folder. Install: a modded copy of the reference install (`-install`). Godot: the double-precision editor console build from `godot-build`.

A first attempt failed at once with `Cannot instantiate C# script ... BootFlow.cs`: a fresh worktree needs `dotnet build godot/Periapsis.Godot.csproj` before `-harness` runs.

| run | build | watchdog env | result | wall time |
|---|---|---|---|---|
| b1 | branch, unchanged | none | JSON written, 900 frames, exit 0 | 293 s |
| b2 | branch, unchanged | `PERIAPSIS_MODHOST_WATCHDOG=30` | JSON written, exit 0 | 237 s |
| b3 | branch, unchanged | `PERIAPSIS_MODHOST_WATCHDOG=30` | JSON written, exit 0 | 296 s |
| b4 | branch, unchanged | `PERIAPSIS_MODHOST_WATCHDOG=30` | JSON written, exit 0 | 290 s |
| c0 | branch, unchanged | none | JSON written, exit 0 | about 300 s |

Before the change: **5 of 5 runs completed** with the report. The failure did not reproduce in the four runs the brief asked for, or in a fifth. The modhost's own watchdog (`PERIAPSIS_MODHOST_WATCHDOG`) logged nothing in b2 to b4.

### What the silence after SCANsat is

In every run the SCANsat line is followed by the 900 harness frames and the report line. The log has no line for those frames, so the stop after SCANsat is the frame loop running without output, not a stop of the run. Measured on the timestamps of c0: SCANsat's last line at 22:08:03, report at 22:08:57. The frames before SCANsat's line are the slow ones: the load took 104 to 142 s to `ready in`, with the longest frame at 72 to 100 s.

Frames stall in the harness too. With the stall log at 5 s (run f2) two harness frames went over 5 s: frame 1 (marked `frame start`) and frame 46 (marked `session step`). Neither was over 30 s.

## Cause

**Not found.** No run failed, so there is no exit or stack to read. The brief's two shapes were:

- An exit 0 with no report. Code paths that quit with 0 and write no report, checked against the code: the `-run` timer (set only by `-run`), the self-test, the updater's apply mode, the start menu's and the picker's Exit buttons. None runs in a `-harness launch`. The modhost's `Application.Quit` stub is a no-op, so a mod cannot quit through it. The remaining candidates are a window close request or console close event reaching Godot (Godot quits with 0), or a managed `Environment.Exit` in a mod DLL. Neither was seen.
- A hang over 10 minutes. The modhost watchdog (plan 1652) covers a mod message that runs long; it logged nothing. The harness has no per-frame timeout. In-process, the stack of another managed thread cannot be read without a debugger, and `dotnet-stack` / `dotnet-dump` are not installed (`dotnet tool list -g` is empty), so the brief's debugger route was not taken.

## Change: the harness always writes its report

New `godot/Scripts/Harness/HarnessGuard.cs` (static, no scene access from its threads):

- `Arm(scenario, path)` right after the harness is created in the load steps (`Boot.cs`); a failure before that point still leaves no report. Registers `AppDomain.ProcessExit` and `UnhandledException` once.
- `Abort(reason)` writes `harness-<scenario>.json` with `"aborted": true`, the reason, the phase last marked, the frame count and the sim time, unless the real report is already written. Called from: `Boot._Notification` (window close request), `ProcessExit` (process exit before the report), `UnhandledException` (any thread), `Leave` (the flight did not load), and the harness frame's `catch` (exception in a frame).
- `Beat` at the start of each harness frame starts the stall clock; `Mark` names the step inside a frame (`session step`, `harness advance`).
- Stall watchdog thread: logs once per stall after `PERIAPSIS_HARNESS_STALL_LOG` seconds (default 30) with the phase last marked; after `PERIAPSIS_HARNESS_STALL_ABORT` seconds (default 300) it aborts (partial report) and exits 1.
- `Reported()` at the end of `FinishHarness`, after the real report is written.

Not covered: a hard kill (`TerminateProcess`) and a native crash. No code can write a report then; the guard leaves no JSON in that case, so a run with no JSON and no `aborted` line was killed from outside or crashed natively.

## Measurements after the change (same command)

| run | what | result |
|---|---|---|
| f1 | window close request sent to the game window at the start of the harness frames | `harness-launch.json` written with `"aborted": true`, reason `window close request`, phase `harness advance`, 382 frames at sim 11 s; the process still exits 0 (Godot quits with 0) |
| f2 | normal run, `PERIAPSIS_HARNESS_STALL_LOG=5` | 900 frames, no `aborted`; two stalls over 5 s logged (frame 1, frame 46) |
| f3 | normal run, final build | 900 frames, no `aborted`, no stall line |

Normal runs complete as before: **2 of 2 completed with the report** after the change (f2, f3), plus the forced close written as a partial report (f1). The stall abort path (300 s) and the unhandled-exception and process-exit paths were not exercised by a run; they share `Abort`, which f1 exercised.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (after the change, and again after the last edit).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, with `PERIAPSIS_KSP_INSTALL` set to the reference install): three `Passed!` lines, 0 failed: Data 1335, ModHost.Native 212, Sim 6192 (1 skipped). The ModHost.Native line is the third test project of the solution; the Data and Sim lines are the two the brief asks for.

## Outcome

- The failure did not reproduce in 5 baseline runs (4 asked, 1 extra). The cause is not known.
- The harness now leaves a report on every end it can see (window close, process exit, unhandled exception, load failure, frame exception) and on a stall longer than 300 s. A run that ends without its report from now on shows the reason in its JSON, or no JSON only after a hard kill.
- If the failure comes back: read `harness-<scenario>.json`. `aborted` with a reason names the path. A stall line in the log names the phase the frame loop was in. No file at all means a hard kill outside the harness.
