# 365 task - asparagus fuel flow

Read `AGENTS.md`, `docs/plans/how-to-implement-a-plan.md`, plans 084 (directed cross-feed), 291 (flight dV), 336 (fuel lines and struts, its open item), `sim/Craft/{EditorStaging,EditorStageAnalysis,FlightStageAnalysis,StageWalk,ActiveEngines}.cs`, `sim/Resources/ResourceInventory.cs`. Branch `365-fuel-flow-asparagus`; shared `sim/` and the Godot head (Unity frozen). Agents 362 and 363 run in parallel: do not touch the crew, EVA, window or pause-menu files.

## Blocks

1. Flow priority: `FeedTankSet`, `ActiveEngines.ComputeDropStages`, `BuildThrusterGroups`, `ResourceInventory.Drain`, `FlightStagingOverview`.
2. Segmented walk: `StageBurn`, `StageWalk`, `FlightStageAnalysis` rows, `EditorAssemblyDraft.Snapshot` stage.
3. Editor staging for fuel-line craft: `EditorStaging.FuelLines.cs`.
4. Tests `FuelFlowAsparagus365Tests`; harness `fuel-flow` (`FuelFlowCheck`, README row); `DemoFreePlaySession.DescribeTankLevels`.
5. Finish: targeted tests while working; `dotnet test Periapsis.sln` once with `PERIAPSIS_KSP_INSTALL`; harness `fuel-flow`, `editor-staging`, `editor-links`, `editor-gizmo`.

## Report

Per owner item: the numbers, tests, harness table, merge hash.
