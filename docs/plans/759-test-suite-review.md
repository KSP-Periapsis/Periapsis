# 759-test-suite-review.md — Review the test suite: keep what tests something, drop the fluff

## Goal
A test run the owner can afford to run often. Keep every distinct behaviour the suite guards; remove or merge the tests that guard nothing, guard the same thing twice, or cost far more than what they check. Plan only: this document and its task doc change no test.

## Findings (measured 2026-10-30 on `origin/main` 7e5d7c91: read-only analysis, `--list-tests`, a few `--filter` timings)

| Measure | Value |
|---|---|
| Test files | 831 (489 carry a plan number in the name) |
| `[Fact]`/`[Theory]` declarations | Data 1,268; Sim 4,661 (329 theories, 1,403 `[InlineData]` rows) |
| Test cases after theory expansion (`--list-tests`) | Data about 1,510; Sim about 5,560; about 7,070 total |
| Test files that read the install (`KspCorpus`) | 323 of 831 (Data 114, Sim 209); 70 touch `.assets`/`KSP_x64_Data` directly |
| Install-backed tests that `return` early with no install | about 286 `== null) return;` sites (31 more explicit `InstallRoot == null`); they report passed |
| Class/collection fixtures (`IClassFixture`, `ICollectionFixture`) | 0. Every corpus load is repeated per test |
| `Assert.NotNull` | 788 uses |
| Census / probe / survey test files | 18 files, 57 methods named `Census`, `*Probe*`, `*Dump*`, `*Print*` |
| Methods that look assertion-free (crude awk; many false positives that assert through helpers such as `Near(...)`) | 125 candidates, to confirm per file |
| Asserts on long literal strings | about 467 (`Assert.Equal/Contains` with a 25+ character literal) |
| Fixed-step loops of 20,000 to 60,000 steps | 16 (`BiomeOrientation343Tests.cs:39,71`, `CanopyHeatTests.cs:287`, `EvaChuteTests.cs:218`, `LandingPrediction386Tests.cs:166`, `FuelFlowAsparagus365Tests.cs:253`, ...) |
| Largest files | `EditorAssemblyDraftTests.cs` 83 tests, `Contracts421Tests.cs` 51, `Facilities417Tests.cs` 38; plans with most tests: 421 (89), 348 (49), 432, 417, 214 (43 each) |

No per-test timing data exists in the repo (no `.trx`, no timing file), so the 15 to 40 minute figure cannot yet be attributed. Sampled timings (install set): `ControlAuthorityTests` 30 tests in 0.6 s, `LandingPrediction386Tests` 10 in 0.5 s, `BiomeOrientation343Tests` 4 in 1 s, `SceneMeshTests` 10 in 3 s, `OldFormatMaterialCorpusTests` 5 in 10 s, `PartConfigIndexTests` 14 in 0.2 s. Pure-sim fixtures are cheap; the time sits in a minority of install-backed classes. Slice 0 measures it before anything is judged.

### Low-value patterns, with examples
1. **Census / probe tests that assert nothing.** `DragCubeLabelCensus244Tests.cs:33` (`Census()` prints, returns early without install or file); `FacilityLevels417Tests.cs:91` (`SpawnMarkersByLevel_ProbeForThePlan`, an investigation, not a guard). Instruments belong in `docs/analysis-tools/`. 18 files.
2. **Constants copied from code.** `EditorInteriorLayoutTests.cs:70-84` asserts ten numbers (`Near(28.8, plan.RoomSize.Y)`) equal to the layout's own arithmetic; `EditorLightRulesTests.cs:102` restates a formula ("a fifth of the authored scalar"). They break on deliberate tuning and catch nothing.
3. **Exact message / string asserts.** `ConfigParserTests.cs:114-122` asserts a diagnostic message contains `"Surplus"`; about 467 long-literal asserts. Keep the severity or behaviour, drop the wording.
4. **Same fact under several plan numbers.** `PartVariantsCensus209Tests` and `PartVariantsCensus380Tests`; `DragCubeSetTests` and `DragCubeLabelCensus244Tests`; `Contracts421Tests` against later contract plans (e.g. 756). Overlap is by construction (one file per plan); the review compares assertions across the files of one area.
5. **Near-identical sweeps that are not theories.** Only 329 theories exist; classes with many facts differing by one literal (`GameSettingsStoreTests` 35, `InstallFingerprintTests` 29, `PatchDialect659Tests` 26) are `[Theory]` candidates.
6. **Silent early returns.** 286 sites. `KspCorpus` prints a note, but a machine with the install still reports passed for a missing optional file (`DragCubeLabelCensus244Tests.cs:36`). They should fail or be a proper skip.
7. **`Assert.NotNull`-only and assertion-free tests** (788 uses; 125 candidates). "Does not throw" stays only when the throw was a past bug.
8. **Harness-covered behaviour tested twice.** The Godot `-harness` scenarios already measure flight, editor, career UI and performance; unit tests restating a scenario's pass condition on the same path are candidates (decided per area, never by name).

### High-value tests to keep
- Whole-corpus parses with a denominator (`MuObjectTreeTests`, `MuAnimationCorpusTests`, `OldFormatMaterialCorpusTests`, `PartConfigIndexTests`): the acceptance bar of the format specs.
- Physics invariants (orbits, energy, aero force balance, mass/inertia sums, `GimbalEndToEndTests`).
- Regressions that name a fixed bug or plan (`BodyElevationSamplerAllocationTests.cs:9`, `CacheManagerTests.cs:409`, `FacilityDivergenceTests.cs:42`, `TerrainQuadtreeTests.cs:228`; 44 "regression" mentions, plus any test citing a known-bugs entry or plan Problem).
- Save/load round trips, writers, persistence.
- Bit-equality checks the AGENTS.md rules require (`RoboticsPerf469Tests`, plan 638 mirror checks).

## Heavy tests (owner addition)
The suite has no shared fixture, so every test needing the part catalogue, a texture catalogue, an asset file or the body set loads it again. Ranked by estimated cost (load size times repeats); Slice 0 timings replace the estimate.

| Rank | Where | Why heavy | Proposed cheaper form |
|---|---|---|---|
| 1 | `SceneMeshTests.cs` (10 tests, 3 s; 22 load calls), `SceneMeshRendererTests.cs` (11), `SceneMaterialTests`, `SceneHierarchyTests` | each test opens the scene asset files and walks all objects | one class fixture that opens once; one corpus-wide test, the rest assert on a small decoded subset |
| 2 | `OldFormatMaterialCorpusTests.cs` (5 tests, 10 s) and `OldFormatShaders400Tests` | each test re-enumerates and parses every `.mu` | one shared parse (collection fixture); tests read the result |
| 3 | `PartConfigIndexTests.cs` (20 loads), `PartModelPathResolverTests.cs` (41 install references), `WheelPartDataTests`, `FlagCatalogue350Tests` (16) | each test rebuilds the part index | `ICollectionFixture<InstallFixture>` exposing the index, catalogue, drag-cube set and body catalogue once per run |
| 4 | 209 Sim files using `KspCorpus` (`LiveAeroWiringTests` 8 loads, `BodyCatalogueConfigTests` 7, `BodyPropagatorTests` 6, `RotorInstall458Tests`) | whole catalogue to test one rule | the same fixture, or a small inline catalogue (`TestCraftHelper`) when the rule does not depend on stock values |
| 5 | the 16 fixed-step loops (20k to 60k steps) | minutes of simulated flight at 20 to 50 Hz | stop on the condition, coarser step where the check is geometric (`BiomeOrientation343Tests`), start near the event (`LandingPrediction386Tests`: begin low, not from orbit) |
| 6 | 18 census/probe files | install load, no assertion | delete, or a script in `docs/analysis-tools/` |
| 7 | whole-corpus sweeps repeated per test (`foreach` over all parts/files: `SceneMeshTests` 9, `RotorInstall458Tests` 6, `EditorStageAnalysisTests` 5, `LightTag23CensusTests` 5) | each test repeats the sweep for one property | one sweep collecting all failures with a denominator, or a theory over a cached list |

Rules: the shared fixture is read-only (a test that mutates takes a copy); an xunit collection runs its classes serially, so CPU-heavy simulations stay out of the install collection.

## Criteria
- **Delete** when the test (a) is a census/probe with no assertion, (b) restates a constant or formula of the code under test, (c) is exactly covered by another test (same path, same input class, same claim), or (d) guards behaviour that no longer exists. Each deletion is listed with its cover or "not worth covering".
- **Merge** when tests differ only by data: one `[Theory]`, keeping every row that was a boundary or a past failure.
- **Rewrite** when the claim is real but the assertion pins incidental detail (message, order, copied constant): assert the behaviour (severity, membership, monotonic, conserved, within 10 %).
- **Cheapen** when the claim is real and the cost is load or run length.
- **Keep** all of "High-value". **Never delete** a test that names a fixed bug (comment, name, plan reference, a plan's Fixes line) without a named covering test, recorded in the ledger.
- A test returning early for a missing optional file fails or is a proper skip.

## Target
**Owner, 2026-10-30:** the test count does not matter; the time does (a full run takes up to 40 minutes today; 8 is long but
much better). And: census/probe tests move to `docs/analysis-tools/`, not deleted.
- **Two tiers.** A **quick tier** of about 1 minute that every agent runs before handing back, and the **full suite** the
  orchestrator runs about once per 3 merges (before pushing that batch). Tiers by xUnit trait: `[Trait("Tier", "Slow")]` on
  every class that loads the install's big files, runs a long simulation or sweeps the corpus; the quick tier is
  `dotnet test Periapsis.sln --filter "Tier!=Slow"` plus the agent's own targeted tests (which may be slow). A test without
  the trait must stay fast: a CI check or a timing script flags any untagged test over a threshold (e.g. 200 ms).
- Full `dotnet test Periapsis.sln` with the install: at most 8 minutes (from 15 to 40); the quick tier at most about 1 minute.
- The case count is not a goal; deletions are only for tests that check nothing (constants copied from code, message text,
  duplicates).
- Distinct behaviours covered do not fall; at most one load per run of the part catalogue and of each big asset file.
Adjust after Slice 0.

## Slices (each a reviewable diff, one commit or branch per slice)
0. **Measure.** Run each project with the trx logger in a worktree with the install; commit `tools/test-timing.ps1`/`.sh` listing the 100 slowest tests and per-class totals; baseline into the Outcome. No test change.
1. **Shared install fixture.** Add the collection fixture, move the heavy classes (ranks 1 to 4); nothing deleted; measures the pure load saving.
2. **Census / probe tests** (18 files): delete or move to `docs/analysis-tools/`.
3. **Heavy sweeps and long loops** (ranks 5 and 7): own slice; one sweep per property, shorter runs; same claims.
4. **Data: formats and parsing** (config, `.mu`, assets, cache, patch): theories, drop constant and message asserts.
5. **Data: editor, terrain, UI rules.**
6. **Sim: orbit, flight, aero, physics** (duplicates across plans merged).
7. **Sim: editor and assembly** (`EditorAssemblyDraftTests` and neighbours).
8. **Sim: career and economy** (contracts 421, facilities 417, funds 415, strategies 424, crew 408, comm net 428/429 and later overlaps).
9. **Sim: the rest** (electrical, thermal, sound, updates, persistence).
10. **Early-return policy:** replace the 286 silent returns by one helper (conditional fact or failure).
Order: 0, 1, 2, 3 first (largest saving, least risk), then 4 to 9 by measured cost, 10 last.

## Safety
- Per slice a ledger per file: kept, merged (into which), deleted (reason and covering test, or "not worth covering"), rewritten, cheapened.
- One commit per area so any removal can be reverted alone.
- Fixed-bug tests: the reviewer greps removed names against `known-bugs.md`, plan Fixes lines and `git log -S`.
- Mutation spot check per merged or deleted group: break the code under test temporarily and confirm a surviving test fails.
- Reviewer runs the full suite once at completion (AGENTS.md).

## Measurement
Before/after table in the Outcome: test cases per project (`--list-tests`), wall time per project with and without install, the Slice 0 top 100, install loads per run. Behaviour coverage: coverlet line and branch coverage of `sim/` and `data/` (one-off, not committed to the build) may not drop more than 0.5 points per slice, and the covered-method set from the cobertura files loses nothing except code only the deleted tests reached (listed). Mutation spot checks as above.

## Fake test data instead of the install (owner, 2026-10-30)

"Tests are to test our code, not the install." Every test whose subject is our logic moves off the install onto
project-authored fixture data; only tests whose subject is the install's content (whole-corpus format coverage such as
the `.mu` byte-exact walk, and the stock-craft behaviour checks) stay install-backed.
- **Text formats** (`.cfg`, `.craft`, `.sfs`): a small committed fixture set written by us — an invented pod, tank, engine,
  decoupler, wheel, wing and so on with invented numbers, invented bodies (a home body with atmosphere and spin, a moon),
  invented resources with real-scale densities — extending what `TestCraftHelper` already does. Never a copy or an
  excerpt of a shipped file (AGENTS.md: no game content in the repo).
- **Binary formats** (`.mu`, DDS/MBM, `.assets`): generated in the test by a small writer (a few triangles, a 4x4 texture),
  so a reader test needs no shipped file.
- **Three tiers:** `Unit` (fixture data only, about 1 minute, every agent and later CI without an install); `Install`
  (`[Trait("Tier", "Install")]`, the corpus checks, run by the orchestrator about once per 3 merges); the harness (as now).
- A slice per area converts its install-backed tests whose subject is our logic; the plan's ledger names, per test, which
  tier it lands in and why.

## Owner answers (2026-10-30)
1. Target: time, not count (see Target): about 1 minute for the unit tier, at most 8 minutes for the full run.
2. Census/probe tests move to `docs/analysis-tools/`, not deleted.
3. No install found: install-tier tests report **skipped**, not passed or failed.
4. Shared install loads serialise those classes: accepted.
5. Coverlet as a one-off measurement: yes, not committed to the build.
6. Tests may be merged across plan files.
7. Unit tests that a harness scenario also covers are kept (the harness is not in `dotnet test`).
8. One branch per slice.

## Slice 0 outcome: measured baseline (2026-10-30, `origin/main` 987426d4, install present, Windows, `tools/test-timings.ps1`)

| Measure | Value |
|---|---|
| Wall time, `dotnet test Periapsis.sln` (build included) | 1,078 s (about 18 min) |
| Data tests | 1,511 cases, 1 m 9 s |
| Sim tests | 5,579 cases, 17 m 15 s |
| Sum of per-test durations | 1,835 s (xUnit runs classes in parallel, so the sum exceeds wall time) |
| Classes that reference the install (`KspCorpus`, `KSP_x64_Data`) | 327 classes, 2,376 cases, 1,652 s of the 1,835 s (90 %) |
| Classes that do not | 505 classes, 4,714 cases, 183 s (10 %) |
| Non-install classes with a test over 0.5 s or a total over 1.5 s | 17 classes, about 120 s of that 183 s: `ProceduralFlats349Tests` (39.5 s, one test 38 s), `PlaneHandling355Tests` (38.5 s), `InterplanetaryTransferTests` (23 s, one test), `JetAltitude368Tests` (18 s), `PlannedPathDuringBurn705Tests` (8 s), `TerrainChunkSchedulerTests` (5.8 s), `JetFlameout369Tests`, `SourceHeaderTests`, `TerrainBuildQueueTests`, `CacheManagerTests`, `CacheManifestTests`, `Targeting414Tests`, `NextPatchPeriapsis603Tests`, `TerrainChunkCacheTests`, `ModHostTests`, `PadDeck294Tests`, `TerrainChunkTests` |

Slowest classes (ms, cases): `AudioTests` 59,179 (12); `CrewFigure348Tests` 50,689 (10); `OldFormatMaterialCorpusTests` 49,330 (5); `StagingOrder392Tests` 48,431 (1); `RoboticsPerf469Tests` 44,014 (7); `ProceduralFlats349Tests` 39,509 (3); `PlaneHandling355Tests` 38,496 (12); `RotorInstall458Tests` 35,351 (7); `FacilityModelExtractorTests` 33,092 (8); `FacilityAnimation398Tests` 33,068 (7); `AscentDrag413Tests` 31,421 (2); `FacilityTextureDecoderTests` 30,852 (5); `Asteroids688Tests` 30,023 (21); `RunwaySeating611Tests` 28,558 (13); `CommNetSession429Tests` 26,063 (16). The full top 100 tests and top 100 classes come from the script (`tools/test-timings.ps1 Periapsis.sln`); the slowest single tests are `StagingOrder392Tests.Stock_craft_first_Space_fires...` 48 s, `OldFormatMaterialCorpusTests.Bump_slot_textures_satisfy_the_unit_normal_constraint` 48 s, `AudioTests.EveryEmbeddedVorbisClipDecodesToItsDeclaredLength` 40 s, `ProceduralFlats349Tests.LevelFloor_...` 38 s, `AscentDrag413Tests.Munsplorer_ascent_per_band_losses_and_drag_by_hand` 30 s.

Reading: the time is in install-backed classes (90 %), as the plan assumed, with 17 install-free classes of long simulations as the remaining part. Tiering by trait (slice 1) therefore removes almost all the time from the quick tier. No test changed in this slice.

## Slice 1 outcome: tiers, skip policy, shared loads (2026-10-30)

**What changed.** No test was removed and no assertion changed.
- `[Trait("Tier", "Install")]` on every class (322 files, all col-0 classes) of `tests/` that references `KspCorpus`, `KSP_x64_Data` or `PERIAPSIS_KSP_INSTALL`; `[Trait("Tier", "Slow")]` on the 17 install-free classes the Slice 0 timings flagged (list above).
- **Skip mechanism (xunit 2.9.3 has no `Assert.Skip`; that is xunit v3):** `InstallFactAttribute` / `InstallTheoryAttribute` (`tests/Periapsis.Data.Tests/InstallTier.cs`, linked into the Sim tests, `Periapsis.Testing` is a global using of both test projects) derive from `FactAttribute` / `TheoryAttribute` and set `Skip` when `KspCorpus.Present` (new, quiet) is false. All `[Fact]`/`[Theory]` in tagged files became `[InstallFact]`/`[InstallTheory]`. A theory skips as one case, so the case count without an install is lower than with one. The old `== null) return;` sites remain (they never trigger now; slice 10 removes them).
- **Shared loads:** `InstallCache` (`tests/Periapsis.Data.Tests/InstallCache.cs`): `PartCatalogueFrom(dir)` (replaces 208 `PartCatalogue.FromDirectory` sites; cached only for a path inside the install, a test's own temp folder is never cached), `BodiesFromInstall(dataDir)` (replaces 43 `BodyCatalogue.BuildFromInstall`), `StockBodiesText(dataDir)` (the `Generate(BuildFromInstall(d), d)` pair). 167 files were changed to call it. Not shared: `PartConfigIndex.BuildFromGameData` (its tests read the parse count) and `SerializedFile.Open` (file-backed already); the per-class re-sweeps of `.mu` and scene objects (ranks 1, 2, 7) belong to slice 3.
- README and AGENTS.md: quick tier command, the agents' test rule (quick tier plus targeted tests), tier and skip rules.

**Measured** (same machine, `tools/test-timings.ps1`; wall time includes the build):

| Run | Cases | Wall |
|---|---|---|
| Baseline full, install set (slice 0) | 7,090 passed | 1,078 s |
| Quick tier (`Tier!=Install&Tier!=Slow`), install set | 4,622 passed (Data 779, Sim 3,843) | 53 s (test time 38 s) |
| Full, install set, after slice 1 | 7,090 passed, 0 skipped | 1,362 s (see note) |
| Full, no install | 4,771 passed, 1,924 skipped, 0 failed | 114 s |

Note on the full run: it ran while the machine was busy (every class, including ones that load nothing shared such as `ProceduralFlats349Tests`, took 1.6 to 1.8 times its slice 0 time), so the shared-load saving is not visible in that wall time and is not claimed; the part catalogue and body catalogue are now built once per run (previously 208 and 43 times). The quick tier meets the 1 minute target. The Install tier is what remains of the 8 minute goal: it is dominated by per-class sweeps of `.mu` and assets (slice 3) and long simulations on the stock crafts.

Counts per tier (with install): Install 327 classes (about 2,376 cases, 1,652 s in the slice 0 baseline), Slow 17 classes (about 120 s), quick 4,622 cases.

## Slice 2 outcome: census and probe tests (2026-10-30)

Of the 18 files / 57 methods named `Census`, `*Probe*`, `*Dump*`, `*Print*`, only three methods assert nothing (checked per method, assertions through helpers counted); the rest assert on the corpus (denominators, shape) and are guards, so they stay (install tier). The three moved to the instrument `docs/analysis-tools/installprobes` (`dotnet run --project docs/analysis-tools/installprobes -- <install-root> <mode>`), output checked against the old test output (498 entries, 155 multi-label, 18 label sets):

| Was | Now | Cover |
|---|---|---|
| `DragCubeLabelCensus244Tests.Census` (whole file) | mode `drag-cube-labels` | none needed: it asserted nothing; plan 396 cites its numbers, which the tool reproduces; `DragCubeSetTests` covers the parser |
| `FacilityLevels417Tests.SpawnMarkersByLevel_ProbeForThePlan` | mode `spawn-markers` | none needed: printed only; spawn marker offsets are asserted by the facility site tests |
| `FacilitySeating510Tests.Print_the_gap_between_each_building_level_and_the_ground_plane` (13 s) | mode `facility-gap` | none needed: printed only; `Print_the_ground_surface_of_each_building_level` in the same class asserts the ground plane (kept) |

Removed helpers: `FacilitySeating510Tests.LowestVertex` and `GroundY` (used only by the moved print).

## Status after slices 0 to 2 (2026-10-30)

Done: slice 0 (`759-0-test-timings`), slice 1 (`759-1-test-tiers`, stacked), slice 2 (`759-2-census-to-tools`, stacked). Not started: slices 3 to 10.

Finding for slice 3: the long times in the slice 0 table are largely cold load under parallel contention, not the loops. `ProceduralFlats349Tests.LevelFloor_...` took 38 s in the parallel full run and 3 s alone (the whole class 3 s). So slice 3 should first time each heavy class alone (`dotnet test --filter` per class) and fix what still costs seconds; the fixed-step loops of the plan table are unmeasured until then.
