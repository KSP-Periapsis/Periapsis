# 1659 task: modhost isolation (corpus untouched), flight engineer delta-v, FAR flight stall, autopilot flake

Plan: `1659-modhost-isolation.md`. Branch `1659-modhost-isolation` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Every corpus test that starts a provider goes through `CorpusCopy` (`Provider(folders)`, or `Content` + `Folders(x, out pluginRoot)` where an
      initializer follows); the copy leaves out models, DDS/MBM/TGA textures and sounds (the content side reads them from the corpus) and adds `Physics.cfg`.
- [x] Corpus guard: `CorpusGuard` (assembly `BeforeAfterTestAttribute`, load-time snapshot of the corpus's writable places), tests
      `CorpusUnchangedTests.The_mod_corpus_is_not_changed_by_the_test_run` and `The_guard_sees_a_file_written_into_a_watched_folder` (negative control).
- [x] Flight engineer delta-v: stand-in `ModuleEngines.OnStart` fills `thrustTransformMultipliers`; `PartResourceDefinition.resourceFlowMode` from the
      `RESOURCE_DEFINITION` node; parts read `fuelCrossFeed` and the crossfeed toggle's `crossfeedStatus`; a fuel line's fed part lists the line's parent in
      `fuelLookupTargets`; `StageManager.LastStage` in the editor is the highest stage. Test asserts the 10 % match.
- [x] Flight part tree: `ExternalPartRequest.ParentPartId`/`Stage`/`FuelLineTargetPartId`/`CrossFeed`, provider `LinkFlightPart`.
- [x] Engineer test waits for the mod's worker-thread simulation (the batch flake candidate).
- [x] FAR flight stall: `Transform.SetParent` refuses a cycle; phase markers (`EngineRuntime.PeriapsisPhase`, `PeriapsisLastMessage`, provider
      `DiagnosticPhase`); test `A_flight_with_the_mod_in_the_layer_gets_through_its_first_frames`.
- [x] FAR flight windows: harness `-mods-aero-windows` clicks "Flt Data" and "Flt Settings".
- [ ] Autopilot menu open at start: not found (see the plan).

## Runs
- Quick tier: ModHost 36/36, Data 1,332/1,332, Sim 6,078/6,079 (1 skipped).
- ModHost with the corpus: 116/116 (guard on).
- Harness: `C:/tmp/w1659-h2` passed.
- `--no-incremental`: 0 warnings (sln, Godot).
