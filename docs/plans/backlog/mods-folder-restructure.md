# Mod support into per-mod folders: what is left (backlog)

**Done (plan 1522, ADR-019):** the registry (`IPeriapsisMod`, `ModPlugins`, `ModuleFamilies`), `mods/Mods.props`, `mods/DMagic/Sim` and `mods/ReStock/Sim` (`Aliases.cs`: clamp and linked mesh).
**Done (plan 1525):** `mods/WBI/Sim` (hover controller, prop spinner), `mods/AnimatedIntakes/Sim`, `mods/SCANsat/Sim` (the resource display), `DepthMaskData` in `mods/ReStock/Sim`; core hooks `ClimbHold`, `ReadsScanWhenLanded`, `IPeriapsisMod.HiddenObjects`, `IPeriapsisMod.ModuleNotes` (each mod's modding-surface rows); the five mod projects are in `Periapsis.sln`.
**Done (plan 1531):** `mods/Firespitter/Sim` (modules, wheel collider reader, doc rows); core hooks `EngineRotor`, `WheelModelKeys`/`WheelModelGeometry`, `PropSpinSpec.FollowsEngineRotor`, `IPeriapsisMod.ResolvePartModels`.

**Goal of the rest.** Apply the AGENTS.md rule "Mod support lives per mod, in one top-level folder" (owner, 2026-11-06) to what still sits in the core. Acceptance as before: no behaviour change; quick tier, install tier and the `PERIAPSIS_MOD_CORPUS` mod tests pass unchanged; `-harness firespitter` and the editor mod-part checks pass; 0 warnings on Windows, macOS and Linux (ADR-015); a grep for mod names in `sim/` and `godot/` finds none.

Left, in the order that is cheapest first:

- **Firespitter's harness:** `FirespitterCheck` (`godot/Scripts/Harness/Flight`, wired in `Boot` and `Harness`) moves to `mods/Firespitter/Head` with the `Head/` mechanism below.
- **Families still in the core**, each to the mod it supports: the SCANsat scanner, coverage and experiment modules (`ScanSatModules.cs`; the sim's scan layer names `ScanSatModuleDefinition` and `ScanExperimentModuleDefinition`, so it needs hooks like plan 1525's first), and the heat, reactor, antenna-feed and state-driver families (`SystemHeat`, `AntennaFeedModules`, `StateDriverModules`; the session reads the feed module by name in `ContextFor`).
- **ReStock modules the core still names:** `ModuleRestockModifyFairingMaterials` and the other ReStock plugin modules (inert today; only the compatibility notes name them).
- **`Head/` projects** for what a mod draws (`ScienceCheck.DMagic.cs`, the Firespitter harness, mod-specific node scripts such as `LinkedMeshNodes`, `PartSpinNodes` reading Firespitter keys): `mods/<ModName>/Head/`, listed in `mods/Mods.props` for the head only.
- **Mod names in prose and tables:** `sim/Docs/ModCompatibilityNotes.cs` holds the per-mod-folder rows (`ModNote` lives in `sim`; it moves to `data` with a `IPeriapsisMod` property like `ModuleNotes`); mentions of a mod in `data/Science` doc comments and `ScienceModuleRules` (the DMagic rules) move with the DMagic project.
