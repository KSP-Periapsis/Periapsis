# Task 1440: reactors and radioactive fuel, and plan 1431's three gaps

Done in one branch (see `1440-reactors.md`):

- [x] `ReactorModules.cs`: `ModuleSystemHeatFissionReactor` (heat, electricity, throttle, fuel burn, core damage, meltdown, safety shutdown, repair), `ModuleSystemHeatFissionFuelContainer`, `ModuleSystemHeatResourceAnimator`; registered.
- [x] `IModuleStepContext.PoolCapacity` (default 0), set by the session.
- [x] (a) `HeatSimulation.Export` / `Import`, `World.PartStateWriter`, `PeriapsisHeatState` MODULE node, read back by `ModulePartsOf`.
- [x] (b) `HeatStepResult.DestroyedParts` (loop above the part's limit for 5 s), applied by the thermal step through `ApplyOverheat`.
- [x] (c) `GlowDriverKind.Scalar`, `GlowDriverSpec.ScalarId`, `GlowInputs.Scalars`, `IScalarModule` (radiator, resource animator), `DemoFreePlaySession.ModuleScalars`, Godot `VesselNodes.ModuleScalars`.
- [x] Tests: `ReactorModuleTests` (11), `ReactorFlightTests` (5), `ModuleAnimationStateTests` (+1); `SystemHeatFlightTests` counts now all 68.
- [x] Plan 1387 rows F8 and F9 updated.
- [ ] Open: engineer-gated transfer for the fuel container, repair kits and engineer level, atmosphere convection of radiators, converter recipes, SystemHeat engine and harvester modules (not in the modded copy).
