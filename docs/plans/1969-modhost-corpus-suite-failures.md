# 1969: modhost corpus suite failures (43 failed of 567)

**Status:** investigation and grouping done; **no code fix made in this pass.** Branch `1969-modhost-corpus-suite-failures`, from `origin/experimental-native-modssupport` at 0238c198 (plan 1967's head).

## Goal

Plan 1967 ran the full modhost test suite against the corpus and got 43 failures. This plan records the real count on a quiet machine, groups the failures by cause, and fixes the causes that are ours and clear-cut.

## Baseline (before)

Command, run on this worktree with no other run of ours going:

`PERIAPSIS_MOD_CORPUS=<corpus> dotnet test modhost/Tests` (corpus = the `KSP-modtest` install, read only)

- **Failed 43, Passed 516, Skipped 8, Total 567**, duration 37 min 7 s.
- The plan 1967 hand-back said 564 tests. This run has 567; the 8 skipped are counted in the total and the difference is not explained here.
- The run was long (21 to 48 s for many single tests) and other agents were running `dotnet` and harness processes on the same machine during it, so the timing-sensitive tests cannot be read as clean results.

## Failures by test class (43)

| Class | Failed |
|---|---|
| NativeFlightWorldTests | 5 |
| TweakScaleFromDllTests | 3 |
| EditorDllActionTests | 3 |
| B9PartSwitchFromDllTests | 3 |
| AlarmClockModTests | 3 |
| SmokeScreenEffectsTests | 2 |
| FlightHookTests | 2 |
| FlightComputerModsTests | 2 |
| EditorShipTests | 2 |
| DMagicSeismicTests | 2 |
| DMagicLaserFlightTests | 2 |
| RestrictedBinaryFormatTests | 1 |
| TerrainStandInTests | 1 |
| RasterPropMonitorTests | 1 |
| ModWriteOverlayHarnessTests | 1 |
| ModuleManagerLoaderTests | 1 |
| ModSetRoundTripTests | 1 |
| ModSetEditorTests | 1 |
| ModGuiWindowTests | 1 |
| DMagicFromDllTests | 1 |
| DeployableEnginesFromDllTests | 1 |
| CustomBarnKitFromDllTests | 1 |
| ContractConfiguratorTests | 1 |
| BundleTextureCorpusTests | 1 |
| B9AnimationFromDllTests | 1 |

## Causes (grouped; all still hypotheses unless marked)

The failure messages were read from the run's output. Which message belongs to which test was matched by order in the output, so the per-test mapping is **not confirmed** for every row.

1. **Missing corpus file in a test's copy (one confirmed message).** `Sharedassets9.assets not found` under the shared `periapsis-modhost-mm` folder (`KSP_x64_Data`). The folder is the fixed temp root that `ModuleManagerLoaderTests` writes, and the stand-in reads the install root from `GameHooks.InstallRoot`. The file is 526 MB and is deliberately not copied (plan 461), so a test that points the install root at a copy without it fails. Which test raised this message is **not confirmed**: it sits next to `ModWriteOverlayHarnessTests.Plan_1930` in the output, but that test's own assertion is on the assembly location. Candidate fix: the test should not change the shared install root while another test reads it, or should use a folder that holds only what it reads. Not changed here.

2. **"Sequence contains no matching element" / "no elements" (about 11).** Seen in the DMagic, B9 and editor-ship tests, and a flight-window test. It means a part, module or window the test looks for is not there. Candidates: a stand-in gap, a part that did not load under this corpus, or a window that a recent plan renamed. Not split further here.

3. **Stale expectation or wiring after plans 1948 to 1967 (candidate, about 8).** `FlightComputerModsTests` (the autopilot menu and pod toolbar), `ModGuiWindowTests`, `EditorShipTests` and `EditorDllActionTests` read MechJeb, KIS and editor windows that plans 1959, 1961 and 1967 changed. Not checked against those plans' diffs in this pass. MechJeb `RunSimulation` (plan 1965) and culture/Guard code in EngineRuntime (plan 1968) are out of scope here; any failure in those is listed only.

4. **Timing sensitive under load (candidate, about 13).** Long single tests that fail on a timed condition: `NativeFlightWorldTests` (21 to 26 s each, the vessel-switch and load-range ones), `AlarmClockModTests` (`the alarm's warp stop did not reach the session`), `SmokeScreenEffectsTests` (24 to 29 s), `FlightHookTests` (21 and 48 s), `DMagicLaserFlightTests` (16 to 18 s). Not repeated on a quiet machine yet, so the cause is not established.

5. **Float comparison in a test (candidate, 3).** `TweakScaleFromDllTests` reports `mass 0,25 vs 0,25`, `node top ... vs stock (...)` and `reloads at twice the drawn size`. Equal-looking values failing a check suggests an exact `==` on doubles, which AGENTS.md forbids. Not read yet.

6. **Other single failures:** `RestrictedBinaryFormatTests` (`Only_scansat_is_rewritten_across_the_corpus`, a rewrite-set assertion over the corpus), `TerrainStandInTests` (planetarium camera target list not empty), `RasterPropMonitorTests`, `ModuleManagerLoaderTests` (the patching thread ends with an exception count), `ModSetRoundTripTests` and `ModSetEditorTests` (the sixteen-mod set: a career save or every part through the editor), `CustomBarnKitFromDllTests` (buildings take the mod's prices), `ContractConfiguratorTests` (contract types offered), `BundleTextureCorpusTests` (dynamic battery window images have no pixels). Each needs its own read; none is confirmed as ours or as clear-cut.

## Fixes

None in this pass. None of the causes above is confirmed as clear-cut and ours. The "after" count is therefore the same as the baseline: **43 failed of 567**.

## Next steps

- Re-run the suite on a machine with no other agents running, to separate load-sensitive failures (group 4) from real ones.
- For group 1, identify which test raised the `sharedassets9` message (run the test filter alone) and give it a folder without a shared install root, or make the copy hold what it reads.
- For group 5, read the three `TweakScaleFromDllTests` assertions and replace any exact double `==` with an epsilon comparison.
- For group 3, diff plans 1959, 1961 and 1967 against the failing window tests before deciding a fix.

## Checks

- Baseline suite run: 43 failed, 516 passed, 8 skipped (567), recorded above.
- Quick tier and `dotnet build Periapsis.sln --no-incremental`: see the hand-back.
