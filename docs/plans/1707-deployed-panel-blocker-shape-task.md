# Task 1707: a deployed solar panel blocks other parts' rays from its deployed shape

- [x] `data/Parts/PartMeshBounds`: `WalkRenderMeshes` takes optional node poses by path; `ForEachVertexPosed`.
- [x] `data/Parts/PartHullPoints.BuildDeployed` (panels' hull points at the deployed end; a multi-block part keeps its stored hull).
- [x] `data/Parts/SunCatcherSurface.NodePose` reused; no change to the sun-catching surface.
- [x] `sim/Resources/SolarPanelShade`: `BuildShapes` (extended part takes its deployed hull), `Compute` overload, `IsExtended`, `DeployablePartIndices`; the cache rebuilds the shape table when a deployable panel's extended flag changes (`DeployedMoved`), at once, not on the interval.
- [x] `sim/Presentation/DemoFreePlaySession`: `_panelDeployedHulls` built at load beside the sun-catching surfaces; passed to the per-step update, `PanelShadeRays` and the catch-up path.
- [x] Tests: `SolarPanelShadeTests.Plan1707_a_deployed_panel_shades_the_panel_behind_it_...` (synthetic: A extended shades B; folded, or no deployed hull, does not; the cache re-measures on the flip); `SolarPanelShadeInstallTests.Plan1707_the_deployed_1x6_hull_lies_out_from_its_stored_hull`.
- [x] `known-bugs.md`: the entry deleted (open problem solved here).
- [x] `dotnet test --filter SolarPanelShade` (install set): 21 passed.
- [x] Harness `solar-shade` (`tools/shade/four-1x6-ra2.craft`, `-site orbit`): base craft 12 of 12 readings 1.00; cover craft unchanged from the baseline (panel 0 0.78 / 0.44 by `fuelTank_7`).
- [x] Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): two `Passed!` lines (Data 1346, Sim 6151, 0 failed).
- [x] 0 new build warnings in `sim`, `data` and `godot`.
- [ ] Not verified: the owner's craft; a flight frame cost; antennas, radiators and legs as blockers (stored hull kept).
