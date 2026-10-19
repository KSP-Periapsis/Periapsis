# 396-deployed-drag-cubes-task.md - task document

Read `docs/plans/396-deployed-drag-cubes.md`, `docs/plans/111-deployed-drag-cubes.md`, `docs/plans/209-part-variants.md`.

## Blocks

- [x] `sim/Aero/ServoDragCubes.cs`: `InitialFraction`, `ForFraction`.
- [x] `DragCubeBlend.WithShroud`.
- [x] `VesselDragOcclusion.StaticCubes`; `DragOcclusion.Compute` fills it; `VesselAeroSampler.ResolveCube` reads it.
- [x] Tests: `tests/Periapsis.Sim.Tests/DeployedDragCubes396Tests.cs`, `tests/Periapsis.Data.Tests/DragCubeStateless396Tests.cs`.
- [x] Backlog stub trimmed, `questions.md` items 1 to 3 removed.
- [x] Build `sim/` all targets and `godot/`; `dotnet test` (two `Passed!` lines).
