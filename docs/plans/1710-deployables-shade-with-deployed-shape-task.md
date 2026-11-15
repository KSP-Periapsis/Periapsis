# Task 1710: every deployable part blocks the sun from its deployed shape

- [x] `data/Parts/PartHullPoints.BuildDeployed` and `sim/Presentation/DemoFreePlaySession`: the deployed hull is built at load for every catalogue part with a deploy clip (`DeployAnimationData.TryParse`), not only solar panels; the table is `_deployedHulls`.
- [x] `sim/Resources/SolarPanelShade`: `UsesDeployedShape(state)` (fraction toward extended at least `DeployedShapeFraction` = 0.5) replaces the "fully extended" test in `BuildShapes`, `DeployablePartIndices` and the cache's flag check (`DeployedMoved`); a part switches shape once, at the halfway point.
- [x] Retracted panels: no power and no shade reading already (`ElectricalSystem`, the part window's `!retracted` guard); no folded sun-catcher surface added. Recorded in the plan.
- [x] Tests: `SolarPanelShadeTests.Plan1710_a_deployed_antenna_blocks_...`, `Plan1710_the_shape_switches_at_the_halfway_point_of_a_transition`; `SolarPanelShadeInstallTests.Plan1710_the_deployed_RA2_antenna_hull_lies_out_from_its_stored_hull`.
- [x] `dotnet test --filter SolarPanelShade` (install set): 24 passed.
- [x] Harness `solar-shade`: base craft 12 of 12 readings 1.00, no failures; cover craft 0.78 / 0.89 / 0.44 by `fuelTank_7`, unchanged (the scenario exits 1 on that craft by design).
- [x] Quick tier: two `Passed!` lines (Data 1346, Sim 6153 passed, 1 skipped pre-existing, 0 failed).
- [x] No-incremental build of `sim`, `data` and `godot`: 0 warnings.
- [ ] Not verified: a flight with a deployed antenna, leg or radiator in the sun; the owner's craft; frame cost of the load-time build for all deploy-clip parts.
