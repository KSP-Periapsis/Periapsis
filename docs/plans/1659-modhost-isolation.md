# 1659: modhost isolation (tests never write into the corpus), flight engineer delta-v, the aerodynamics mod's flight stall, autopilot flake

**Branch:** `1659-modhost-isolation`, squashed onto `experimental-native-modssupport`. **ADR:** ADR-020 (branch scope).
**Task doc:** `1659-modhost-isolation-task.md`. **Builds on:** plans 1642, 1652, 1653.

## Goal
In order: (1) no test writes into the mod corpus, and a guard fails the run if one does; (2) the flight engineer's delta-v reads the craft's, within
10 % of ours, and flight parts get a part tree; (3) a flight with the aerodynamics mod in the layer gets through its frames, and its flight windows show;
(4) the autopilot test flake and its menu being open at start. Owner priority: more mods working; no performance work.

## Provenance
The mods' own logs, reflection on the mods' own fields in tests, the corpus's config files (`Decoupler_2.cfg`'s `fuelCrossFeed` and
`ModuleToggleCrossfeed crossfeedStatus`, `RESOURCE_DEFINITION flowMode`), and the flight engineer's published open-source code read as plain-language
summaries (how its simulation picks active engines, builds an engine, finds a propellant's tanks, links fuel lines and reads crossfeed; no code copied).
No original or engine-vendor assembly opened; no decompiled source read.

## Design and findings
- **Corpus isolation [C].** Every test that starts a provider on the corpus now gets a per-test copy of the mod folders it names (`CorpusCopy.Provider`,
  or `CorpusCopy.Folders(x, out pluginRoot)` where an object initializer follows: 43 sites in 30 files). The copy skips the files only the content side
  reads (`.mu`, `.dds`, `.mbm`, `.tga`, `.wav`, `.ogg`; the provider still reads models and textures from the corpus root) and adds `Physics.cfg`; copies
  live under `%TEMP%/periapsis-modcopy/<pid>-<id>/`. After a run the mods' writes are in the copies (seen: the toolbar wrapper's
  `PluginData/ToolbarControl.cfg`, the flight engineer's `KerbalEngineer.log` and `Settings/*.xml`). Left alone: tests that use the corpus only as content
  (`FlightSessionBootstrap` over it), and two that load a DLL directly with `NativeWorld` and no provider (`DMagicFromDllTests`,
  `NearFuturePropulsionFromDllTests`); the guard covers them. Files already written into the corpus are left for the owner.
- **Guard [C].** `CorpusGuard`: an assembly-level `BeforeAfterTestAttribute` snapshots (size, write time) every file directly in `GameData` and each mod
  folder, every file under any `PluginData`, `log`, `logs` or `Settings` folder, and each mod folder's direct subfolder names, at assembly load; after every
  test it compares and throws, naming up to 20 changed files. Parallel collections mean the failing test may be a neighbour of the writer. Plus
  `CorpusUnchangedTests.The_mod_corpus_is_not_changed_by_the_test_run` and a negative control on a scratch tree (a new `PluginData` file and a new `log`
  folder are both seen). Whole ModHost project with the corpus: see Outcome.
- **Flight engineer delta-v [C].** Its log and a reflection probe showed `allEngines` empty after its preparation: its engine builder threw a
  `NullReferenceException` for every engine and its per-part catch hid it [C: the probe called the builder directly]. The cause: the stand-in
  `ModuleEngines` filled `thrustTransforms` but left `thrustTransformMultipliers` empty, and the engine builder reads the two lists side by side [P: the
  summary]. Now `OnStart` gives each nozzle an equal share [P]. That gave 4,423 m/s (66 %); then, by the published rules: a fuel line's *fed* part lists the
  line's parent in its `fuelLookupTargets` (5,095 m/s, 76.5 %: the boosters now feed the core), and parts read their config's `fuelCrossFeed` and the
  crossfeed toggle module's `crossfeedStatus` (`Decoupler_2` says `True` and then `false`) so the core no longer drained the upper stage through its
  decoupler: **6,638.8 against our 6,662.4 m/s (99.6 %)**, per stage 301 / 350 / 419 / 3,015 / 0 / 2,553 m/s against ours 302 / 351 / 420 / 3,035 / 2,553.
  Also: `PartResourceDefinition.resourceFlowMode` comes from the `RESOURCE_DEFINITION` node (it was `ALL_VESSEL` for every resource) [C: config], and
  `StageManager.LastStage` in the editor is the highest stage, not one above it (plan 1653's +1 was a workaround for the missing engines; KER's own rule
  raises it to the highest decoupling stage + 1 anyway). The test now asserts the 10 % match.
- **Flight part tree [P].** `ExternalPartRequest` carries `ParentPartId`, `Stage`, `FuelLineTargetPartId`, `CrossFeed` from the session's assembly parts;
  the provider links parent and child through stack nodes (the craft's node keys are not carried, so a surface attachment is linked as a stack one [H]),
  sets `inverseStage` and the crossfeed, and puts a fuel line's source on the part it feeds. Only parts with a stand-in are in the tree [H: a link through a
  part without one is missing]. Not measured in flight against the engineer's flight readout.
- **Aerodynamics mod's flight stall [C].** Reproduced in a test (`A_flight_with_the_mod_in_the_layer_gets_through_its_first_frames`: the Kerbal X on the
  pad, the session on a worker, the main thread polling). No sampling tool was installed, so the loop got phase markers (`EngineRuntime.PeriapsisPhase`,
  `PeriapsisLastMessage`, provider `DiagnosticPhase`, the timing-stage callbacks). Narrowing: not in a message (plan 1652's watchdog), not in a timing
  callback, but in the next frame's start check of a `Part` right after the mod's vessel module started: `activeInHierarchy` walking up a transform
  cycle. The mod parents a vessel's transform under one of its own descendants (log: "Cannot set the parent of vessel to its own child"); the stand-in
  `Transform.SetParent` took it, and every walk up the hierarchy then never ended. Now it refuses a parent that is itself or a descendant and logs an error,
  as the engine does [P]. The test: 60 frames in 26 s (was: stalled in frame 0 for 240 s). Why the mod asks for it is not known [H: a stand-in vessel whose
  transform is a part's parent where the original's is not].
- **Its flight windows [C].** Harness `editor-part-mods -mods-aero-windows` (copy `C:/tmp/modcorpus-copy-1659`, mods `000_Harmony,ModuleManager.4.2.3.dll,
  ModularFlightIntegrator,FerramAerospaceResearch,KSPCommunityFixes`): passed, exit 0. The main flight window (18 elements: Mach, density, flight status,
  the section buttons, the assistance toggles Roll/Yaw/Pitch/AoA/DPCR), the Flight Data window (opened by "Flt Data"; only its first row, pitch and heading,
  drawn: 2 elements [H: the rest of its rows]) and the settings window ("Flt Settings": 12 elements, the settings group selector and the data items). There is
  no separate stability window button in this version; the stability-assist settings are a group of the settings window's selector, which was not
  switched.
- **Autopilot flake [P].** The engineer test stepped 60 frames and read the mod's results; the mod simulates on a worker thread and publishes when done,
  so a loaded batch could read nothing [P: not reproduced]. It now steps until the stages hold the craft's mass (up to 20 s). The autopilot menu open at
  start: not found [H]. Its settings files are not written into the copies or the corpus (none found), so plan 1653's "settings kept between runs" guess is
  refuted for the tests; the menu's window state is the mod's own field.
- **Main:** nothing found that belongs to `main`; no backlog note.

## Outcome (2026-11-14)
- Quick tier (install set, corpus unset): ModHost **36 of 36**, Data **1,332 of 1,332**, Sim **6,078 of 6,079** (1 skipped).
- Whole ModHost project with `PERIAPSIS_MOD_CORPUS`: **116 of 116**, the guard after every test and `The_mod_corpus_is_not_changed_by_the_test_run`
  included: no file in the corpus's watched places changed during the run.
- Engineer delta-v 6,638.8 against 6,662.4 m/s (99.6 %); FAR flight 60 of 60 frames in 26 s (was 0 in 240 s).
- Harness `editor-part-mods -mods-aero-windows`: passed (`C:/tmp/w1659-h2`), 4 PNGs: `editor-aero.png`, `flight-aero.png`, `flight-aero-data.png`,
  `flight-aero-stability.png` (the settings window; see above).
- Builds `--no-incremental`: `Periapsis.sln` 0 warnings, Godot 0 warnings. `docs/43` regenerated (the flight engineer row).

## Not done (next slice)
- The flight engineer's flight readout against ours (the flight part tree is built, not measured); surface attachments in the flight tree.
- The aerodynamics mod: its Flight Data rows past the first, its stability-assist group, why it parents a vessel under its own child, hosting its model.
- The autopilot menu's open-at-start cause.
