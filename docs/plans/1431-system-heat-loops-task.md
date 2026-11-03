# Task 1431: generic heat loops through the module registry

Done in one branch (see `1431-system-heat-loops.md`):

- [x] `HeatLoopModel` (loop temperature, flux balance, overheat), `HeatSimulation` (state between steps, readouts), `IHeatModule`.
- [x] Modules: `ModuleSystemHeat`, `ModuleSystemHeatRadiator`, `ModuleSystemHeatExchanger`, `ModuleSystemHeatSink`, `ModuleSystemHeatConverter` (heat only), registered in the registry.
- [x] `IModuleStepContext` gets `Heat`, `HeatState`, `PartMaxTemperature` (defaults, no other implementer changes); the session runs `StepHeatLoops` after the module behaviours.
- [x] Part-window rows and actions through plan 1397's module fields.
- [x] Tests: `SystemHeatLoopTests` (11), `SystemHeatFlightTests` (2, modded copy); counts in the plan.
- [ ] Open (F9 and follow-ups): reactor, fuel container, engine, harvester; converter recipes; loop temperature saved; atmosphere convection; colour animator on the loop temperature.
