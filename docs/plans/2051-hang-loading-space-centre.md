# 2051: the game hangs while loading the space centre (issue #22)

**Issue:** KSP-Periapsis/Periapsis#22 "BUG: Game hangs on loading". The owner's game sits at 51 % while loading the space centre and hangs. The attached log
(`godot2026-11-25T19.16.07.log`) is from build `2026.11.25.30 (22533d6)`; the owner now runs 50c32b5. The owner's repro on 50c32b5: **all bundled mods off**
(Alarm clock, Flight readouts, Scan map unticked), all external mods on.

## Problem

**Bundled mods off (the owner's repro, verified).** `-bundled-disable AlarmClock,Readouts,ScanMap` with the standard 60-entry native list
(run `C:\tmp\p2051-runs\bo1`):

- `ERROR: [Periapsis.Godot] load failed (loading-harness/): System.Collections.Generic.KeyNotFoundException: The given key 'AlarmClock/alarms' was not present in the dictionary.`
  Stack: `HubView.get_AlarmsButton` (`HubView.cs`, the `_modButtons[AlarmClockHead.Key]` indexer) <- `HubView.get_ClockButton` <- `Boot.EnterModScene`
  (`Boot.ModScenes.cs:55`) <- `Boot.EnterHub` <- `Boot.LoadSteps`.
- `FailLoad` shows the error and does not quit, so the loading screen stays up. The run then wrote no line for 126 s (the owner's "sits and hangs").

**Bundled mods on (the attached log, build 22533d6).**

- The first space-centre load: `ready in 39686 ms; longest frame 26562 ms`. The 26.5 s frame is the step `Entering the space centre`, inside the mod load barrier
  (`EnsureWorld` -> `StartModsOneByOne` -> `ModLoadBarrier.RunFrames`). The cap message was `Info`-only (`PERIAPSIS_MOD_LOG=info`), so the log showed nothing.
- After the space centre: repeated `ObjectDisposedException` from `FlightSound.PlayShot` (`AddChild`) via `PlayUiClick` and `UiKit.ActionButton`: a button kept
  the callback of a freed sound.
- The owner's build 22533d6 is an ancestor of HEAD; commits 2046 to 2050 are not in it, so the trigger is not today's pushes.

## Cause

1. **The hang with the bundled clock off:** `HubView.AlarmsButton` indexed the alarm clock's button dictionary, which has no entry when the bundled clock is
   switched off. The space-centre step threw; the failed load does not leave the loading screen. (Verified by the run above.)
2. **Unbounded barrier wait:** `ModLoadBarrier.RunFrames` ran up to 1500 frames per barrier, each with `Thread.Sleep(1)` (about 15 ms on Windows), so one
   never-quiet mod (a coroutine that never ends) held the load about 25 s per barrier, silently.
3. **Freed sound used by a live button:** a click on a button whose `FlightSound` was freed threw on every click.

## Fix (on this branch, uncommitted)

- `HubView.AlarmsButton` / `ClockButton`: `Button?`, a `TryGetValue` (null with the bundled clock off). The harness callers in `AlarmClockCheck.cs` handle
  null (`is { } ...`, and `!` in a check that runs with the clock on).
- `ModLoadBarrier.RunFrames`: a wall-clock bound `MaxSeconds = 4.0` as well as the frame cap; a capped barrier still returns `capped`.
- `NativeModuleProvider.BarrierFrames`: a capped barrier is logged as `Warning` (frames and seconds), not `Info`.
- `FlightSound.PlayUiClick` and `PlayShot`: return at once when the sound is freed (`GodotObject.IsInstanceValid`, and `IsInsideTree()` in `PlayShot`).

## Tests

- `modhost/Tests/ModLoadBarrierBoundTests.cs` (new): a mod whose task never ends is ended by the time bound and reported capped, in under 3 s; a quiet mod
  is not capped and takes one frame.
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter ModLoadBarrier`: 8 passed (the new two included).
- Quick tier on `Periapsis.sln` (before the `HubView` change): ModHost.Native 510 passed (8 skipped), Data 1389 passed, Sim 6222 passed (1 skipped).

## Open (not done in this session)

- **Verified (this commit's build, worktree `C:\tmp\p2051-wt2`, detached at the commit):** `dotnet build godot/Periapsis.Godot.csproj --no-incremental`:
  0 warnings, 0 errors. Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: ModHost.Native 510 passed (8 skipped), Data 1389
  passed, Sim 6222 passed (1 skipped); three `Passed!` lines, 0 failed.
- **Bundled clock off (`-bundled-disable AlarmClock,Readouts,ScanMap`, the owner's repro), this build:** `C:\tmp\p2051-runs\wt2run1`: `space centre: hub
  entered, 1 vessel(s) kept` and the launch step ran (`hub launch`, `load 'Launching Kerbal X': ready in 4434 ms`). Before the fix the same run raised
  `KeyNotFoundException: 'AlarmClock/alarms'` at that step. The hub picture is `loading-hub-1.png` to `-3.png` in that folder.
- **Not run:** a forced failure to show the `Boot.FailLoad` screen (ShowLoadFailure) in a harness run. The panel code is compiled and unexercised.
- **The fixed-bundled-on run** (`C:\tmp\p2051-runs\fix1`, barrier and sound fixes, `HubView` not yet changed) completed its `loading` scenario with a report
  (`harness-loading.json`: new game 102 s total, longest frame 56.7 s during the mod start; editor and launch ran; no failure line for the sound).
- **Not fixed:** a failed load leaves the loading screen up with no exit or message to the player (`Boot.FailLoad` only calls the handler). The fix here removes
  the cause; the generic failure path is a separate issue.
- The 26.5 s barrier frame on the bundled-on path is bounded to about 4 s per barrier now; the remaining cost on the owner's machine is not measured.
- Commit, worktree removal: not done (no commit while the rebuild is unverified).
