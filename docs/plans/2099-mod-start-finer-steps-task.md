# Task 2099: the mod start's loading text names what runs, in finer steps

Plan: `2099-mod-start-finer-steps.md`. Branch `2099-mod-start-finer-steps` (from `experimental-native-modssupport`, `3d73f77b`).

## Files touched

- `sim/World/ExternalStagedStart.cs`: new `ExternalStartPhase` members (`BodyMap`, `PartPrefabs`, `Settling`, `FinishSettling`, `SystemSettling`, `MenuAddons`, `Terrain`, `Biomes`), `ExternalStartStep.Continues`,
  `Progress` by the measured cost of each part, `StagedWork.RunSlice(..., breaksBefore)`.
- `modhost/Runtime/ModLoadBarrier.cs`: `RunFramesSteps` (the barrier as an enumerator; `RunFrames` runs it to the end), `BarrierResult`.
- `modhost/Runtime/NativeModuleProvider.cs`: `BarrierFramesSteps` (settle steps), `SpawnPSystemSteps` (three pieces and the wait), the former one-millisecond units no longer announced, `PartPrefabs`/`MenuAddons`/`BodyMap`
  steps, `TerrainSteps` (`Terrain` per body, one `Biomes` unit).
- `modhost/Runtime/ScaledSpaceTextures.cs`: `Covers` (a body has a colour map to decode).
- `godot/Scripts/Hub/Boot.ModScenes.cs`: `ModStartSteps` (a frame per announced unit, the frame cap and vsync lifted for the mod start and put back, `PERIAPSIS_MOD_START_KEEP_FRAME_CAP`,
  `PERIAPSIS_MOD_START_UNITS=1` logs every unit's time, the longest gap between two texts in the `done` line), `ModStartText`.
- `data/Strings/*.cfg`: ten new keys in all seven languages, `#PERI_boot_starting_the_mods` removed, the English `#PERI_boot_starting_body_x` reads "Preparing the bodies".
- Tests: `tests/Periapsis.Sim.Tests/StagedWorkTests.cs`, `modhost/Tests/ModLoadBarrierBoundTests.cs`.
- Docs: `docs/plans/known-bugs.md` (the plan 1841 entry rewritten).

## Acceptance

- The text names what runs: every announced unit has a frame of its own before it runs; only the turns of one wait share a frame. About 170 frames, 161 text changes in the 59-folder set.
- The added time is small: mod start +0.2 s (medians, 5 vs 4 runs), whole load +0.5 s, with the frame cap lifted for the start; +2 s with the harness's 30 fps cap kept.
- The double body pass is explained (two different works: colour map decode at the mirror pass, terrain measuring after the head's hook), with different texts. Nothing was removed.
- The warning set, the 45 `NullReferenceException`s, the 1 `ERROR` and the 32-body planet pack are the same as before.
- Quick tier, `StagedWorkTests`, the barrier, Kopernicus and spawn test classes, 0 build warnings in `Periapsis.sln` and `godot/Periapsis.Godot.csproj`.
