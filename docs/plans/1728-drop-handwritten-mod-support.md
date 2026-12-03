# Plan 1728: drop the hand-written mod support

**Status:** done (on branch `1728-drop-handwritten-mod-support`, squash-merged into `experimental-native-modssupport`). **Follows:** plans 1522, 1525, 1531, 1532, 1533 (ADR-019: one project per mod under `mods/`), and the native host of plans 1610 to 1696 (ADR-020, `modhost/`). **Owner decision, 2026-11-16:** remove our own hand-written per-mod support and rely only on the native mod host, which runs the mods' own DLLs, for those mods too.

## Problem

Every mod we ported by hand (ADR-019) duplicates what the native host now runs from the mod's own DLL. Two implementations of one mod drift apart, and the ports are what the default build loads. The owner's decision is that the native host is the only support for these mods.

## Decision

- **Deleted:** the twelve mod support folders `mods/<ModName>/` (Sim and Head projects, their sources), `mods/Mods.props` and `mods/Heads.props`. Their `Periapsis.Mod.*` assemblies are no longer built or copied beside the program.
- **Solution and project files:** the 15 mod projects and the `mods` solution folder are out of `Periapsis.sln`. The `Mods.props` import is out of the godot head, the tools (Headless, ModdingDoc, Validate), the Data and Sim test projects and the native test project.
- **Tests removed** because they only exercised a removed port (or a port-registered module): `DMagicScienceTests`, `AeronauticsModuleTests`, `AntennaFeedFlightTests`, `AntennaFeedGeometryTests`, `AntennaFeedCapacitorTests`, `EveOverlayTests`, `FirespitterFlightTests`, `FirespitterModuleTests`, `PlanetPackTests`, `ScanSatModdedTests`, `ModPatchGuardTests`, `ReactorModuleTests`, `SystemHeatLoopTests`, `ModuleBehaviourRegistryTests` (Data); native `CustomBarnKitAgreementTests` and `NearFuturePropulsionFromDllTests` (both compared a DLL with the port). Within kept files, the methods that needed a removed port were removed (`ModuleEngineTuningTests` x2, `ModuleStateVisualsTests` x8, `ModuleAnimationStateTests` x5, `MultiJettisonTests` x1, `LaunchClampLimitsTests` x1 and its mod theory case, `PartCatalogueQueryTests` one case, `ModPartModelRulesTests` two depth-mask cases, `ScanCoverageTests` one scanner test, `ModdedCompoundPartTests` one theory case).
- **Tests rewritten to the core-only state:** `ModRegistryTests` (no mod installed; a mod's module name is no longer an alias), `ModdedCompoundPartTests` (the ReStock linked-mesh name is not compound), `FacilityLevelSourceTests` (the stock path and the hook with no source), `ModCompatibilityDocTests` (two folders now resolve to their core rows), `ModdingSurfaceDocTests` (the modules block may be empty).
- **Core notes:** the twelve folders' compatibility rows moved from their projects into `sim/Docs/ModCompatibilityNotes.cs` as "Not loaded" rows that say the hand-written support was removed and give the port's last state. `docs/42-modding-surface.md` regenerated (`tools/modding-doc.sh --write`: 59 module rows to 0). `docs/43-mod-compatibility.md` is not regenerated: its generator needs a mod copy (`--mods`), which this environment does not have.
- **Docs:** `AGENTS.md` ("Mod support lives per mod") rewritten; `modhost/README.md` notes that the `mods/` paths in its plan entries are history.

No core code was deleted. The engine-neutral infrastructure stays: `IPeriapsisMod`, `ModPlugins`, `ModuleFamilies`, `ModHeads`, `IPeriapsisModHead`, the head's mod harness host, `modhost/` and `sim/World/ExternalModules.cs`.

## Native host coverage: what is now lost

Checked against `modhost/README.md` and `modhost/Runtime` (grep, not a play test). Each item below had a port in the default build, and nothing of it runs in the default build now.

| Mod (folder) | Lost in the default build | Native host |
|---|---|---|
| ReStock | launch clamp (`ModuleRestockLaunchClamp`) and linked mesh (`ModuleRestockLinkedMesh`) are no longer stock aliases: clamp cost/limits, compound fuel lines and staging recognition read them as unknown modules; wheel and compound parts that relied on them | `Restock.dll` runs whole (plan 1653), but no alias resolves in the core; check whether the stand-in clamp reaches our `LaunchClampData` |
| FerramAerospaceResearch | the patch guard: its patches that delete the stock lift, control-surface and cargo-bay modules are applied whole in the default build (`PatchGuards` is empty) | runs from its DLL when the layer is on |
| Kopernicus | outer-planet and other body packs (the patched system node read through `IBodySystemSource`), asteroid fields, the body terrain terms (height map, simplex, crater) | the README says the system node is read natively through this port: lost too |
| EVE | cloud shells, city lights and the two-half night maps (`IBodyOverlaySource`) | the README says EVE's overlays are read natively through this port: lost too |
| CustomBarnKit | the building-level limits and prices in the career | runs from its DLL, but the career no longer reads its limits (plan 1663 read them through the port) |
| WildBlueIndustries | hover controller (`HoverControllerDefinition`) and prop spinner: the Near Future Aeronautics hover | not in the native README; the prop spinner is in one native test only |
| Animated Intakes | `AnimatedIntakeDefinition` | no native coverage found |
| Firespitter | engine mapping (`FSengine`), propeller spinner, alternator, editor aids, wheel radius and travel from the wheel collider chunk (`ResolvePartModels`) | runs from its DLL (plan 1634), so the native path is the one left; the default build no longer reads wheel radius and travel from the model (not measured) |
| SCANsat | scanner modules and the resource display (`ScanSatMod`), the map-coverage save | runs from its DLL (plans 1627 to 1631); the coverage save is refused by the restricted format (owner decision in plan 1631) |
| SystemHeat | heat-loop modules, reactors, fuel containers, colour animator (the loop model stays in the data layer) | runs from its DLL (plans 1622 to 1634) |
| Near Future | antenna feed (`IFeedModel`, `ReadsFeed`) link range, multi-jettison, engine settings, the state drivers (deployable engines, look-at constraints, RCS emissive, throttle effects) and every other module the port registered | the native README covers the curved solar panel, discharge capacitor, variable engines, colour changer, reactor and deployable engines from their DLLs; antenna feed and multi-jettison are not in it |
| DMagic | the science modules (`DMModuleScienceAnimate` family) in the default build | covered from its DLL (plans 1610 to 1687) |

Harness scenarios that lived only in the removed heads: `-harness firespitter`, `-harness science -science-script dmagic` and `-science-script scansat`. The native README's own check of DMagic and SCANsat through those scripts is gone with them.

## Unused core hooks (kept, no implementer in the default build)

- `IPeriapsisMod`: `Modules`, `Aliases`, `ModuleNotes`, `CompatibilityNotes`, `HiddenObjects`, `ResolvePartModels`, `PatchGuards`. `ModPlugins.Installed` is empty. `ModuleFamilies` resolves stock names only.
- `PatchGuard` and `ModPlugins.PatchGuards` (the data layer's patch applier reads them; the list is empty).
- `IPeriapsisModHead`, `ModHeads` (`FindScenario`, `FindScienceScript`), the head's `IModHarnessHost` and `IModScienceHost` APIs, `ModHarnessScenario`, `ModScienceScript`: `Boot.cs` and `ScienceCheck` still dispatch them, and find nothing.
- `ModuleBehaviourDefinition` hooks that only mods overrode: `ReadsFeed`, `PanelTransformName`, `DeploysLike`, `ClimbHold` (`IsEngine` also has core uses).
- `IFeedModel` and `FeedModels` (`sim/CommNet/AntennaFeedModel.cs`): the antenna feed model had one implementer, now removed.
- `IBodySystemSource` and `IBodyOverlaySource` (the body pack and overlay discovery in `data/Scene`): no implementer in the default build.
- `WheelPartData`'s wheel-geometry reader (`SetWheelModelGeometry`, fed by `ResolvePartModels`).
- `ModuleDocNote`, `ModNote`, `ModStatus` are still used by the core notes table and the doc generators.

## Test numbers

| Run | Before (base `experimental-native-modssupport`) | After |
|---|---|---|
| `dotnet build Periapsis.sln` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| `dotnet build godot/Periapsis.Godot.csproj` | 0 warnings, 0 errors | 0 warnings, 0 errors |
| quick tier, Data | 1349 passed | 1301 passed |
| quick tier, Sim | 6198 passed, 1 skipped | 6132 passed, 1 skipped |
| quick tier, ModHost.Native (in the solution run) | 55 passed | 55 passed |
| `modhost/Tests` full (no `PERIAPSIS_MOD_CORPUS` here) | 57 passed, 93 skipped, 0 failed | 57 passed, 91 skipped, 0 failed |

The owner's "4 failures pre-exist" (FlightComputerModsTests x2, DMagicSeismicTests x2) did not reproduce here: they need the mod corpus (`PERIAPSIS_MOD_CORPUS`), which this worktree cannot see, so they skip. They were not run against this change; the corpus-backed run is open.

## Not done

- `docs/43-mod-compatibility.md` table not regenerated (needs a mod copy).
- `docs/00`, `docs/07`, `docs/12` and the older plan docs still describe `mods/` as live. History stays as written.
- No replacement for the lost behaviour above: each row is a native-host gap for a later plan.
