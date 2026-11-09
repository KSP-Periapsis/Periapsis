# 43. Mod compatibility: which mods were tested and how they stand

One row per mod folder of the test copy (a read-only copy of the reference install with the owner's mods added through CKAN; never shipped).
`42` says what a mod can contain and which modules have a behaviour (its section 4 tables, section 9 history); this page says how each *tested mod* stands. It does not repeat 42's per-module
tables: a module named below is looked up there.

Dated 2026-11-04 (plan 1477). Statuses are judged from the recorded outcomes of the plans in the last column and the census below, not from a fresh play-through of every part. Labels follow `04`:
`[H]` means a rule that was not measured.

## 1. Statuses

| Status | Meaning |
|---|---|
| Works | Everything the mod's parts and files are for runs. The Open column may list a minor setting or an invisible module. |
| Works with gaps | The parts load and are placeable and usable, but a function the player can see or use is missing or wrong (an inert module with a visible job, a clip that does not play, a known open bug). |
| Broken | Most of the mod's parts load but the behaviour they exist for is absent, so they do not work as designed. |
| Not loaded | Nothing of what the mod is for runs: a code-only library (a DLL is never opened), or content that needs a system this engine does not have (IVA monitors). Its parts, if any, are inert. |

"Unsupported module" is the engine's own word (`ModuleSupport`, `42` section 4): a `MODULE` on a part that no stock part declares and no behaviour is registered for. The part still loads, is placeable
and saved; the module does nothing and the part window lists it.

## 2. The dependency rule (owner)

**Popular mods first. A dependency is supported only as far as the popular mods use it.** The Near Future packs, B9 Aerospace, ReStock, SCANsat, Contract Configurator and the like come first; a library they
need is built for the pieces they call and nothing more. Examples: of Kerbal Actuators the hover controller and the rotor spinner are built (Near Future Aeronautics uses them) and the sample arm and crane
are left out; of Firespitter the engine, propeller, alternator and wheel modules are built (plan 1484: the owner ranks it a top-ten mod in its own right and plays its biplane, fighter and bomber parts as they are, so it is
supported as a mod and not only as a dependency); of RasterPropMonitor nothing (it is IVA only). A row marked "by decision" follows this rule, it is not an oversight.

## 3. The table

<!-- BEGIN GENERATED: mod-table (tools/ModdingDoc --mods, do not edit by hand) -->
| Mod (folder) | Version | Status | Parts | With an unsupported module | Unsupported modules (parts) | Open bugs and gaps | Plans |
|---|---|---|---|---|---|---|---|
| Harmony (`000_Harmony`) | 2.2.1 | Not loaded | 0 | 0 | none | Code library for other mods (a DLL); nothing in it is data. Never opened. | none |
| B9 Animation Modules (`B9AnimationModules`) | 1.7.0 | Not loaded | 0 | 0 | none | Code library (a DLL). Its modules `ModuleB9AnimateEngineMultiMode`, `ModuleB9AnimateIntake`, `ModuleB9AnimateThrottle` stay inert on the B9 Aerospace parts that use them (engine mode, intake and throttle clips do not play). | none |
| `B9PartSwitch` | 2.21.0.4 | Works with gaps | 0 | 0 | none | Code library whose subtype switching is reimplemented (42 section 4.2): 188 of 907 parts carried it when measured, 187 of 188 had every subtype key read, the one left is not read. | 673, 678, 679, 1388, 1390 |
| B9 Aerospace (`B9_Aerospace`) | 6.6.0 | Works with gaps | 148 | 18 | `FSVTOLrotator` (2), `FSpropellerAtmosphericNerf` (2), `ModuleB9AnimateEngineMultiMode` (1), `ModuleB9AnimateIntake` (4), `ModuleB9AnimateThrottle` (3), `RasterPropMonitorComputer` (9), `SCANRPMStorage` (9) | Propeller spin (`FSplanePropellerSpinner`, plan 1484) works; rotor and VTOL tilt (`FSVTOLrotator`) and the engine, intake and throttle clips do nothing; the rest of the parts work. Firespitter is a dependency of the pack only (rule below). RPM computer and `SCANRPMStorage` are IVA-only and invisible. | 1387, 1388, 1484 |
| B9 Aerospace HX Parts (`B9_Aerospace_HX`) | 6.6.0 | Works with gaps | 38 | 1 | `ModuleB9AnimateEngineMultiMode` (1) | One engine's mode clip (`ModuleB9AnimateEngineMultiMode`) does not play. | 1387, 1388 |
| Community Resource Pack (`CommunityResourcePack`) | 112.0.1 | Works | 0 | 0 | none | Resource definitions and harvest definitions are read; nothing open. | 22, 25, 1387 |
| `CommunityTechTree` | 3.4.5 | Works | 0 | 0 | none | Tech tree 63 nodes without it, 145 with it (82 added); no code gap found. | 1392 |
| Contract Configurator (`ContractConfigurator`) | 2.13.4 | Works with gaps | 0 | 0 | none | 105 of 105 contracts of the copy ready and playable. Expression functions and methods with no body (tech tree, launch sites, agencies, vessel mass and size, orbit period, part engine numbers; the tables in 42 section 5.4 and 5.5) make a contract using them unavailable; the mod's other packs' own contract types (DMagic's) are not built. | 1405, 1441, 1442 |
| `DeployableEngines` | 1.3.1 | Works | 0 | 0 | none | Engine hold on the deploy animation and the engine-mode clip work; look-at constraints of the Near Future mount links work. | 1403, 1447 |
| DMagic Orbital Science (`DMagicOrbitalScience`) | 1.4.3 | Works with gaps | 36 | 0 | none | 36 of 36 parts work. Gaps `[H]`: animation timing, several stored samples, asteroid reports, bathymetry depth always Shallow, the anomaly scanner's distance hints, seismic pods count whether armed or not, the asteroid scan has no rock type and takes its chord from the distance between two scanners on a craft that holds the rock, DMagic's own contract types. | 1476, 1596 |
| `DynamicBatteryStorage` | 2.3.7 | Not loaded | 0 | 0 | none | Code (a DLL) with a settings file and localisation; no part of the copy carries a module of it, so there is nothing to load. | 1387 |
| `Firespitter` | 7.17.0 | Works with gaps | 83 | 57 | `FSVTOLrotator` (2), `FSairBrake` (1), `FSanimateGeneric` (3), `FSanimateManually` (1), `FSbuoyancy` (6), `FScopterThrottle` (2), `FSengineBladed` (3), `FSengineHandCrank` (5), `FSengineSounds` (13), `FSexternalLandingGearControl` (1), `FSfuelSwitch` (2), `FSgroundParticles` (1), `FSliftSurface` (4), `FSmeshSwitch` (2), `FSmimickRotation` (1), `FSmoveCraftAtLaunch` (1), `FSmultiAxisEngine` (1), `FSpartTurner` (5), `FSpropellerAtmosphericNerf` (8), `FSpropellerTweak` (4), `FSrotorTrim` (1), `FSrudder` (1), `FSswitchEngineThrustTransform` (8), `FStextureSwitch` (18), `FStextureSwitch2` (1), `FStrimAdjustment` (1), `FSwing` (4), `SCANRPMStorage` (4) | Built (plan 1484): engines (`FSengine`: stage, activate, rotor wind-up, throttle, fuel, air), propeller spin and blur (`FSplanePropellerSpinner`), alternator, wheels (`FSwheel`: radius, travel, brakes, motor, roll of the mesh) and the editor-only aids. Not built: wings (`FSwing`, `FSliftSurface`), engine sounds, texture, mesh and fuel switches, thrust-transform switch, propeller tweaks and atmospheric nerf, hand crank, floats, part turners and the rest (see plan 1484 section 4). | 1387, 1471, 1484 |
| Fuel Tanks Plus (FTP) (`FuelTanksPlus`) | 2.2.1.1 | Works with gaps | 48 | 3 | `FSfuelSwitch` (3), `FStextureSwitch2` (3) | 3 parts carry `FSfuelSwitch` or `FStextureSwitch2` (fuel mix and texture switch inert); the other 45 work. Titles were raw names before plan 1471 (48 of 591), 0 after. | 1471 |
| RasterPropMonitor (`JSI`) | 1.1.0.1 | Not loaded | 2 | 2 | `JSIExternalCameraSelector` (2) | RasterPropMonitor: the IVA monitor props and the computer are not read, so the 2 external-camera parts load with `JSIExternalCameraSelector` inert. Used by other packs only for IVA, so left out by the dependency rule. | 1387 |
| `Mk2Expansion` | - | Works with gaps | 91 | 10 | `ModuleSystemHeatFissionEngine` (2), `RasterPropMonitorComputer` (4), `SCANRPMStorage` (8) | 2 parts with `ModuleSystemHeatFissionEngine` (the Mk2 fission engines) have no behaviour; RPM computer and `SCANRPMStorage` are IVA-only. Lift fans and turboprop list under Engine since plan 1471. | 1471, 1472 |
| `NearFutureAeronautics` | 2.1.2 | Works with gaps | 31 | 0 | none | Hover hold, rotor spin and blur work; `AnimatedIntake` is accepted but the intake door stays open (no intake switch); rotors have no reverse toggle or tilt clip. | 1464, 1472 |
| `NearFutureConstruction` | 1.3.3 | Works | 49 | 0 | none | Every part has a behaviour for every module; nothing open. | 1387, 1388 |
| `NearFutureElectrical` | 2.0.1 | Works with gaps | 36 | 10 | `FissionGenerator` (6), `FissionReactor` (6), `ModuleCoreHeatNoCatchup` (6), `ModuleUpdateOverride` (6), `RadioactiveStorageContainer` (10) | 10 legacy reactor and fuel parts (hidden in the original too, `category = none`) are inert: replaced by the SystemHeat reactors. The 8 `nfe-reactor-*` parts throw off their aeroshell panels as a debris piece when staged or from the part menu (`ModuleMultiJettison`, plan 1534; the rule is read from key names `[H]`, the push strength is a design value, and a part is not put in a stage by default). Capacitors and the SystemHeat reactors work. | 1440, 1445, 1452, 1464 |
| `NearFutureLaunchVehicles` | 2.2.2 | Works with gaps | 78 | 6 | `ModuleRestockDepthMask` (4), `ModuleRestockModifyFairingMaterials` (2) | 6 parts carry the ReStock shader hints `ModuleRestockDepthMask` (4) and `ModuleRestockModifyFairingMaterials` (2); cosmetic and inert. | 1389, 1390, 1472 |
| `NearFutureProps` | 0.7.2 | Not loaded | 0 | 0 | none | IVA props only (264 configs, no parts); they need RasterPropMonitor and an interior view that is not read, so nothing of it runs. | 1387 |
| `NearFuturePropulsion` | 1.3.6 | Works | 51 | 0 | none | Variable engines, RCS glow per nozzle, model emitters and all engine settings work; the RCS glow curve is one value per part `[H]`. | 1389, 1444, 1447, 1452, 1478, 1480 |
| `NearFutureSolar` | 1.3.3 | Works | 33 | 0 | none | Curved panels written as stock panels; nothing open. | 1387, 1395 |
| `NearFutureSpacecraft` | 1.4.6 | Works | 39 | 10 | `SCANRPMStorage` (10) | `SCANRPMStorage` on 10 pods is RasterPropMonitor's data store and does nothing without it. Cabin light colour changer works; the mirrored RCS nozzles of the pods fire the right way since plan 1480 (`command-ppd-1` and 9 other modded parts). | 1452, 1478, 1480 |
| `ReStock` | 1.5.1 | Works with gaps | 0 | 0 | none | Replacement models and textures of stock parts (patches, no parts of its own): visual bugs of modded part models are open under plan 1472. Its plugin modules are inert (see ReStockPlus). | 660, 1471, 1472 |
| `ReStockPlus` | 1.5.1 | Works with gaps | 124 | 25 | `ModuleRestockConstraints` (2), `ModuleRestockDepthMask` (14), `ModuleRestockEnhancedLight` (1), `ModuleRestockModifyFairingMaterials` (3), `ModuleRestockRCSGlow` (2), `SCANRPMStorage` (5) | Cosmetic modules inert on 25 parts: depth mask, fairing materials, RCS glow, enhanced light, constraints. Visual bugs of modded part models are open under plan 1472. | 1471, 1472 |
| `SCANsat` | 21.1.0.0 | Works | 20 | 0 | none | Scanners, coverage, maps, palettes, export and the three contracts. The resource display's own settings (hide zero, biome lock) are not read. | 1400 to 1406, 1414, 1443, 1464 |
| `SmokeScreen` | - | Not loaded | 0 | 0 | none | Particle plugin (a DLL); the effect models' own emitters are drawn instead (plans 1389, 1444). | 1389, 1444 |
| `SystemHeat` | 0.9.1.0 | Works | 3 | 0 | none | Loops, radiators, exchangers, sinks, converters, reactors, fuel containers and animators: 68 of 68 module instances have a behaviour. | 1431, 1440 |
| Kerbal Actuators (`WildBlueIndustries`) | 1.9.0 | Works with gaps | 2 | 2 | `WBILightController` (1), `WBIMagnetController` (2), `WBIRotationController` (2), `WBIServoManager` (2), `WBITranslationController` (1) | Kerbal Actuators: the hover controller and rotor spinner work (used by Near Future Aeronautics). The sample arm and crane (2 parts, 5 modules) are left out by decision (dependency rule). | 1464 |
| `XenonHallThrusters` | - | Works | 0 | 0 | none | Patches only: Near Future Propulsion's Hall thrusters switch to xenon; the Waterfall file is gated and not run. | 660, 1387 |

30 mod folders: Works 10, Works with gaps 14, Broken 0, Not loaded 6. Parts 912, of which 144 declare a module with no behaviour.
<!-- END GENERATED: mod-table -->

Parts are counted by the folder their config sits in after the patch pass (a patch that adds a part counts for the folder of the patch file; the 516 stock parts are not in the table). A mod with 0 parts is
a library, a patch-only pack, or content without parts (resources, tech tree, contracts, props).

## 4. How to regenerate

The table is written by a committed tool from a copy of the install, so the numbers are never typed by hand:

```
tools/modding-doc.ps1 -Mods <copy-root> -Write     # or tools/modding-doc.sh --mods <copy-root> --write
tools/modding-doc.ps1 -Mods <copy-root>            # check only: exit 1 when the table is stale
dotnet run --project tools/ModdingDoc -- --mods-census <copy-root>   # the raw counts, tab separated, no notes needed
```

`<copy-root>` is the folder holding `GameData` (for the owner's copy, `KSP-modtest`). The census (`ModCompatibilityDoc.Census`) boots the config database with every mod enabled, builds the part
catalogue, and counts per folder. Version is the `VERSION` of the folder's first `.version` file (shallowest, then by name), `-` when the folder has none.
`ModCompatibilityDocTests` checks that the table equals the census when `PERIAPSIS_MOD_CORPUS` names a copy (skipped otherwise) and that `Apply` is idempotent.

The status, Open and Plans columns are hand-written in `sim/Docs/ModCompatibilityNotes.cs`; a folder with no note there makes the generator throw, so a newly installed mod has to be written up.
When a plan changes a mod's standing, change its note and regenerate in the same branch.

## 5. Bugs that are open, by source

- `docs/plans/known-bugs.md` holds no mod entry (sound that is missing, and the unrun observation queue).
- Plan 1472 (modded part visuals) was still open when this page was written: the visual bugs of modded part models (ReStock, ReStockPlus, Near Future Launch Vehicles, Near Future Aeronautics,
  Mk2 Expansion) are listed against it in the table and are to be replaced by its outcome once it merges. Plan 1481 (Mk3b frame cost, by its branch name) is open too and changes no status here.
- Closed by the plans the owner asked about: raw part names and engines filed with tanks (1471), pods that cost 41 to 59 ms a frame (1478), mirrored RCS nozzles that pushed the wrong way (1480), the
  DMagic experiments (1476), hidden parts and the mod list (1449, 1452), the module queue (1464).
