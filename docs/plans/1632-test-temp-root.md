# Plan 1632: test temp files under one root, cleaned up

**Problem.** Test classes made `periapsis-*` folders and files under `Path.GetTempPath()` (`%TEMP%`) and never deleted
them; about 1.34 million had piled up on the owner's machine.

**Owner's request:** "Please set them to use c:\tmp and clean up. I take irregular cleanups of this folder".

## Design

- One helper, `TestTemp` (`tests/Periapsis.Data.Tests/TestTemp.cs`, linked into `Periapsis.Sim.Tests` like `KspCorpus.cs`).
  Base folder: `C:\tmp\periapsis-tests` on Windows, `<system temp>/periapsis-tests` elsewhere (ADR-015), or
  `PERIAPSIS_TEST_TEMP`.
- `TestTemp.Root` is a per-process `run-<pid>-<id>` folder under the base, with a trailing separator so it drops in
  where `Path.GetTempPath()` was. It is deleted at process exit (best effort); a run folder whose process no longer
  exists (a killed run) is deleted by the next run that touches `TestTemp.Root`. `TestTemp.TryDelete` never throws on a
  locked or missing path.
- Every `Path.GetTempPath()` in `tests/` (313 call sites in 230 files) now reads `TestTemp.Root`. Per-test `Dispose`
  deletes already in those classes keep working; the run folder catches everything they missed.
- `TestTempTests.No_test_source_uses_the_system_temp_folder` fails when a test source calls `GetTempPath`,
  `GetTempFileName` or `CreateTempSubdirectory` again.
- Not changed: the two Godot head sites (`periapsis-revert`, `periapsis-subassembly-preview-<pid>.png`) are fixed names
  that are overwritten, not leaked; `sim/`, `data/`, `tools/` and `mods/` make no temp folders; harness `-saves`
  conventions untouched.

## Outcome

Quick tier: Data 1332/1332, Sim 6074 passed + 1 skipped of 6075. New `%TEMP%\periapsis-*` entries after the run: 0.
Under `C:\tmp\periapsis-tests` one folder was left (`run-<pid>-…`, 3,062 entries, the Sim test host's): vstest ends the
Sim host without running `ProcessExit` handlers, while the Data host's folder was deleted. The next run that touched
`TestTemp.Root` (the targeted `TestTempTests`) deleted it as stale and left the base empty. So at most the last run's
folder stays, until the next run. `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings.
