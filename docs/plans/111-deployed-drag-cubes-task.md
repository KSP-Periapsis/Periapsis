# 111 task — deployables drag by their deploy state

Read `docs/plans/111-deployed-drag-cubes.md` and `AGENTS.md`.

Read: `sim/Aero/DragCubeBlend.cs` (chute labels and `Blend`), `sim/Aero/DragOcclusion.cs` (`VesselDragOcclusion`,
`CubeOverrides`), `sim/Aero/VesselAeroSampler.cs` (how an override replaces a part's cube), `sim/Craft/DeployState.cs`,
`sim/Presentation/DemoFreePlaySession.cs` `StepParachutes` and its two call sites (primary ~4440, and how the step
occlusion is built ~4527), `DeployStateOf` (in `PartActions.cs`), `sim/Presentation/DemoFreePlaySession.Debris.cs`
(the debris step's chute overrides), `data/Parts/DragCubeSet.cs` (`PartDragCubes.ByLabel`). Tests to copy:
`DescentRateTests.cs` (aero sampling with overrides), chute override tests (grep `CubeOverrides` in tests).

## Block 1

1. Resolver (in `DragCubeBlend` or a sibling static class): `PartDragCubes` + fraction → `DragCube?` per the plan's two
   families (exact, case-sensitive label names; they are data literals). Fraction clamped to [0, 1].
2. Session: a method that returns the deploy overrides for a vessel's parts (stored `DeployStates`, else the launch
   default via `DeployStateOf`), merged with the chute overrides so that a chute's own override wins. Use it for the
   primary's step occlusion and for debris pieces. Cache: if the part list and the deploy-state dictionary are the same
   references as last time and no deploy state is mid-transition, reuse the previous dictionary.
3. Tests `DeployedDragCubes111Tests.cs`: resolver cases; a session or sampler-level test showing a deployed large folding
   radiator gives more drag than stowed at the same airspeed and attitude, with the ratio matching the cubes (compute
   the expected numbers from the cube data in the test, not from the code under test). Corpus tests guarded by
   `KspCorpus.InstallRoot == null`.
4. `dotnet test Periapsis.sln` green (report any existing test whose numbers moved, and why). Then
   `powershell -File unity/sync-plugins.ps1`.

Do not commit; do not touch `unity/` or the Editor.

## Acceptance

- [x] Resolver + session overrides (primary and debris), cached
- [x] Tests pass; `dotnet test` green
- [x] Live drag check (reviewer)
