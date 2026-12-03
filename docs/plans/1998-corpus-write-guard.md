# 1998: the mod corpus guard covers the whole install, and the writers are measured

**Branch:** `1998-corpus-write-guard`, from `origin/experimental-native-modssupport` (d19c1121). Committed locally, not pushed.
**Finishes:** plan 1912 (the corpus is still written by the modhost tests: the brief's premise), with plans 1925, 1930 and 1996 read first.

## Goal

A test run or a harness launch against the mod corpus (`PERIAPSIS_MOD_CORPUS`, the owner's `KSP-modtest`) changes no file in it, and a test run
that does is caught where it happens, not as a neighbour's failure.

## What was measured (before any change in this plan)

Snapshot: `find` of size and mtime for every file under the install (13,007 files) before and after each run.

| Run | Scope | Result | Corpus files changed |
|---|---|---|---|
| `ModuleManagerLoaderTests` alone | 2 tests | 2 passed | 0 |
| Writer classes, one process: `KopernicusStarStartupTests`, `FerramAerospaceFromDllTests`, `ScansatFlightTests`, `MechJebCircularise1897Tests`, `FarFlightTests`, `ContractConfiguratorTests` | 34 tests | 34 passed | 0 |
| Full modhost project (`Periapsis.ModHost.Native.Tests`, serial) | 585 tests | 550 passed, 27 failed, 8 skipped, 44 min | 0 |
| Harness `-harness launch`, full 58-folder `-mods` list, `PERIAPSIS_MODHOST_NATIVE=1`, `--log-file`, `--max-fps 30`, `--audio-driver Dummy` | one launch | lifted off: altitude 4,029 m, vertical 279 m/s, `harness-launch.json` and `.png` written | 0 |

**Finding.** At origin `d19c1121` the escaping writes that plan 1912 described are not reproduced by any of these runs. The corpus is
unchanged after the full modhost project, which 1912 had found changing 119 files. Plans 1925 and 1930 (the overlay for harness installs, the
settings and the MechJeb logs) and the census and reading changes of plan 1912 close those writers. The 171 corpus files with an mtime after
2026-11-21 are therefore not written by the current code in these runs; they predate this branch (see Stale state below).

**Not identified:** the writer of the 1912 run's 119 files. It was written on a branch before the overlay fixes; this plan has no run that reproduces it.

## Change

- `modhost/Tests/CorpusGuard.cs`: the snapshot and the per-test comparison take **every file under the install root** (`TakeTree`), not only
  the watched places of `GameData` (`PluginData`, `log`, `logs`, `Settings`, the mods' top-level files). A write anywhere in the corpus fails the
  test that made it, and `CorpusUnchangedTests.The_mod_corpus_is_not_changed_by_the_test_run` fails on any change. The watched-places
  `Take` is kept for its negative control (`The_guard_sees_a_file_written_into_a_watched_folder`).

## Checks

- Full modhost run before the widened guard: 585 tests, 550 passed, 27 failed, 8 skipped. The corpus diff was empty and no guard message appeared.
- Writer classes and `CorpusUnchangedTests`, with the widened guard: 38 tests, 37 passed, 1 failed. The corpus diff was empty.
  - The failure is `ModuleManagerLoaderTests.Module_manager_starts_through_the_layer_and_its_patching_thread_ends_cleanly`:
    `Sequence contains no matching element` at line 89 (no `ModuleManager` assembly in the test domain). The same test passes 2 of 2 alone,
    and failed in the full run before the change too (27 failures there). It is an order dependency, not a write: the guard change does not touch
    the loader. Not fixed here.
- Build `Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- Build `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` = `KSP-modtest`:
  three `Passed!` lines, 0 failed: Data 1347, Sim 6211 (0 skipped), ModHost 421. The corpus diff after the run was empty.

## Stale state (for the owner to decide)

171 files in the corpus have an mtime on or after 2026-11-21 (`find -newermt`). They are not restored: the owner decides.
By family (from plan 1912's list and the file names): `GameData/ModuleManager.ConfigCache`, `ModuleManager.ConfigSHA`, `ModuleManager.Physics`,
`GameData/001_ToolbarControl/PluginData/ToolbarControl.cfg` (11-22), `Kopernicus/Cache/*` and its logs, `OPM/Cache/*`, MechJeb, SCANsat and
KerbalAlarmClock settings, `Custom_FARAeroData.cfg`, the ContractConfigurator `log/ScanSatOfficial/*` files, and the KerbalEngineer logs.
Some of them are the install's own files from the mod installs of 11-20 (CKAN history); a file-by-file check against a clean copy is the owner's call.

## Open

- The 27 full-run failures are other agents' (plan 1997 scene and space-centre, plan 1965 MechJeb) and the order dependency above.
- The 1912 writer of 119 files is not reproduced on this branch; a clean copy of the install (never the owner's) run from scratch would show whether any
  writer remains in the classes that were not run here (the DMagic, ModScenes and space-centre groups).
