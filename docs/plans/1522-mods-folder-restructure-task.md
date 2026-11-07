# Task 1522
1. ADR-019 in `docs/07-architecture-decisions.md`.
2. Core registry: `IPeriapsisMod`, `ModPlugins`, `ModuleFamilies`; the built-in module set includes installed mods' modules.
3. Move the DMagic modules to `mods/DMagic/Sim`; add `mods/ReStock/Sim` with `Aliases.cs`; route `LaunchClampData`, `LinkedMeshData` and `PartStagingEligibility` through `ModuleFamilies`.
4. `mods/Mods.props` imported by the head, tools and tests.
5. `ModRegistryTests`; quick tier plus the mod tests green; 0 warnings.
6. Stub lists the rest.
