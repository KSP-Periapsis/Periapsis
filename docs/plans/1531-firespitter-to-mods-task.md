# Task 1531
1. Make the core hooks generic: `EngineRotor` (was `FsRpm`), `WheelModelKeys`/`WheelModelGeometry`, `PropSpinSpec.FollowsEngineRotor`, `IPeriapsisMod.ResolvePartModels`.
2. Move `FirespitterModules.cs` and `FirespitterWheelGeometry.cs` to `mods/Firespitter/Sim` with a `FirespitterMod : IPeriapsisMod` (modules, model reader, doc notes).
3. Drop the Firespitter rows from `ModdingSurfaceDoc`, the registry call from `ModuleBehaviourRegistry`; add the project to `Periapsis.sln` and `mods/Mods.props`.
4. Quick tier, Firespitter and mod tests with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` (none skipped); `-harness firespitter` JSON compared with an `origin/main` run; 0 warnings.
5. Update the stub to what is left.
