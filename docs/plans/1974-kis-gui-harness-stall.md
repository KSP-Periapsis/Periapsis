# 1974: the KIS GUI harness run does not stall at step 1965 (and each script step names its source line)

**Status:** done as far as it goes. Branch `1974-kis-gui-harness-stall` (from `origin/experimental-native-modssupport`), committed, not pushed. Follow-up of plans 1970, 1967 and 1959.

## Goal

Plan 1970 reported that `-mods-kis-gui -mods-skip-presses` blocked at harness step 1965 of 1969, so the KIS drop, the landing (1943), the pick-back (1937) and the craft's surface height (1951) were never reached. This plan identifies that step, finds the blocking call, and re-runs the check.

## What was found

- **The step counter is `EditorCheck.Tick`** (`godot/Scripts/Harness/Editor/EditorCheck.cs`). Steps are `Do`, `Add` and `Wait` closures in one list. The timeout and the watchdog printed only the step number, not what the step is.
- **Step identity was not recoverable from the log.** The change below records the source line of every step.
- **The stall did not reproduce.** The same flags as plan 1970 (`-mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-gui -mods-kis-drop 0 -mods-skip-presses -sun-elevation 70`, the standard `-mods` list of `modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings`) finished in 72.5 s (run r1) and 70.2 s (run r2). Both reported `passed: true` with no failures. Neither wrote `harness-stalled.txt`. Plan 1959's 60 s run and these runs agree, so the hang plan 1970 saw is not in the current code under these flags.
- **Not established:** the blocking call. No hang was observed, so there is no call to name. The plan 1970 runs may have differed in a flag or in the install (the report of plan 1970 names neither), or the hang may depend on machine load (other agents' runs share the machine). The 15 min run of plan 1970 with `-harness-stall 900` was never reproduced.

## Changes

- `godot/Scripts/Harness/Editor/EditorCheck.cs`: `Add`, `Do` take `[CallerFilePath]` and `[CallerLineNumber]`, and each step's `file:line` goes into `_scriptSources`. `StepSource(index)` returns it. The timeout failure and the stall file read `stopped at step N of M, source <file>:<line>, ...`.
- `godot/Scripts/Harness/Editor/EditorCheck.Tools.cs`: `Wait` passes the caller location through, so a wait step is named by its caller.

Nothing else changed. The KIS GUI block, the drop, the landing and the pick-back are as plan 1970 left them.

## Measurements (`-mods-kis-gui`, plan 1970's flags, this branch)

Both runs ended with the world release over open ground and the wrench still in hand. No drop, so the landing, the pick-back and the surface height were not measured.

| item | r1 | r2 |
|---|---|---|
| kerbal takes the wrench from the container | yes | yes |
| kerbal's slot press picks it up (`item in hand KIS_wrench`) | yes | yes |
| world release at 576,596 (no window) | after: `item in hand KIS_wrench`, `part in hand none` | same |
| second press at the placement aim 576,324 | no change, wrench still in hand | same (not repeated in r2 output, read the same) |
| `new []` (no part made) | yes | yes |
| 10 s landing read (1943) | not reached (no dropped part) | same |
| pick-back into the kerbal (1937) | refused: no dropped part to take back | same |
| `close-up: no sim vessel named last-dropped` | yes, so the 1951 surface reading was not taken | same |
| kerbal items after the pick back | `[0=KIS_wrench]` | same |
| run time | 72.5 s | 70.2 s |

So the wrench does **not** drop from the world release, and the second click (the placement click at the screen centre) does not place it either. This is plan 1970's open question, and it is still open.

## Not done

- The drop (the wrench still in hand after the release and after the placement click) is not fixed. The next step is to read what `KISAddonPointer` needs to put the item down (its `OnPointerClick` check and the distance from the kerbal), by IL token scan only.
- The 1943 landing, 1937 pick-back and 1951 height (root against the lowest part) need a drop first.
- The step 1965 stall: not reproduced under these flags. If it returns, the new log line names the step's file and line.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost.Native 403 passed (7 skipped); Data 1347 passed; Sim 6216 passed (1 skipped). 0 failed.
