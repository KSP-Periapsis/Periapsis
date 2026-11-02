# Task 1395: module-behaviour layer

Done (see `1395-module-behaviour-layer.md`):

- [x] `data/Parts/Modules/`: `ModuleBehaviour.cs` (contract), `ModuleBehaviourRegistry.cs`, `CurvedSolarPanelBehaviour.cs`, `DischargeCapacitorBehaviour.cs`.
- [x] `PartDefinition`: stock equivalents added at construction and after B9 binding; `ModuleSupport` counts registered names as known.
- [x] `sim/Presentation/DemoFreePlaySession.Modules.cs`: stepping on the three electrical paths, `GetModuleStatuses`, `InvokeModuleAction`; `ConverterKey.ModuleFlag`.
- [x] Tests: `ModuleBehaviourRegistryTests` (Data), `ModuleBehaviourFlightTests` (Sim, install).

Open: head wiring of fields and actions; curved-panel transform fan; capacitor slider and catch-up; F5 animation hook.
