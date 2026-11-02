# Task 1403: state-driven animation and colour through the module registry

Done in one branch (see `1403-module-animation-state.md`):

- [x] `GlowDriverSpec.Colour`, `GlowDriverKind.ModuleState` and `EngineMode`, registry `GlowDrivers` and `EngineHoldPosition`.
- [x] `StateDriverModules`: `FXModuleThrottleEffects`, `ModuleSystemHeatColorAnimator`, `ModuleDeployableEngine`, `ModuleMultiStateEngine`.
- [x] `PartGlow` colour channels, mode and state targets; snapshot `RenderPartSnapshot.ModuleState`.
- [x] Session module states and the engine hold (`ModuleEngineDeploy`).
- [x] Godot `PartGlowNodes.CaptureColour`, `VesselNodes` state input, `glow` harness reads the new kinds.
- [x] Tests `ModuleAnimationStateTests` (5 without install, 1 with the modded copy); `glow` harness on an NF engine.
