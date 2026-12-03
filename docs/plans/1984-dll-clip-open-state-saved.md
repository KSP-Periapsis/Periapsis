# 1984: a DLL clip's open state is saved with the flight

**Status:** done on branch `1984-dll-clip-open-state-saved` from `origin/experimental-native-modssupport`. Committed, not pushed.

## Goal

Plan 1981 left `DMagicLaserFlightTests.Opened_laser_stays_open_after_save_and_load` failing at the save-and-load assertion: the laser's one-way latch (`periapsisOneWayStarted`) was not in the saved state. The part must stay open after a save and a reload, as stock deploy states do.

## Cause

The latch is set in `NativePart.Deployed` (`modhost/Runtime/NativeModuleProvider.cs`) when a one-way clip (`oneWayAnimation`) is seen playing. It is not one of the DLL's persistent fields, so it does not change what `PersistentFieldWatch` compares (plan 1867 / 1982). `NativePart.SaveState` therefore took its fast path: `_savedText is not null && unchanged` returned the text of the last full save, taken before the clip started. The latch was written only into full saves, so the saved text never carried it.

The session side (`DemoFreePlaySession.ExternalModules.cs`, the sync loop that stores `SaveState` text into `World.Vessels[i].ExternalModuleStates`) was correct: it stores whatever `SaveState` returns, and only when the text changes.

## Change

- `modhost/Runtime/NativeModuleProvider.cs`, `NativePart.Deployed`: when the latch is newly set, `_savedText` is cleared, so the next `SaveState` is a full save that writes `periapsisOneWayStarted` on the module's node.

The latch is only ever set for a module with `oneWayAnimation = True`, so stock modules (no one-way clip) take no new path.

## Measurements

| Test | Before | After |
|---|---|---|
| `DMagicLaserFlightTests.Surface_laser_systems_check_opens_the_part_and_collect_files_the_result_after_the_clip` | pass | pass |
| `DMagicLaserFlightTests.Opened_laser_stays_open_after_save_and_load` | fail at line 96 (`periapsisOneWayStarted` not in the saved text) | pass |

Line 96 is the assertion in the current file; plan 1981 recorded line 107 before the 1982 watch changed the earlier lines.

## Checks

- Class run alone, corpus `KSP-modtest`: 2 of 2 pass.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1347 passed, ModHost.Native 407 passed (7 skipped, MechJeb install-tier), Sim 6216 passed (1 skipped). Three `Passed!` lines, 0 failed.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not in this plan

- Plan 1983 (clip-pose / stand-in `Animation` sampling and `MirrorUnloaded`), and MechJeb (1965).
- The seismic hammer and the nearby-vessel unload recorded in plan 1981.
