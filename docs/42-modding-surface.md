# 42. The modding surface: what works today

A reference for people who write or port content for Periapsis. It says what a mod folder can contain, in which order the pieces are read, and which names and keys have a behaviour.
The tables marked "generated" are written from the registries in the code by `tools/modding-doc.sh --write` (or `tools/modding-doc.ps1 -Write`); `ModdingSurfaceDocTests` fails
when the file and the registries disagree, so a table here is never older than the code. Everything outside the markers is hand-written and dated 2026-11-03 (plan 1446).
Labels follow `04`: `[C]` measured, `[P]` probable, `[H]` not tested.

## 1. Counts at a glance

<!-- BEGIN GENERATED: counts (tools/ModdingDoc, do not edit by hand) -->
| What | Count |
|---|---|
| Plugin modules with a behaviour (module registry) | 59 |
| Part-switch modules accepted | 4 |
| Contract parameter types known / with a runtime body | 27 / 26 |
| Contract requirement types known / with a runtime body | 26 / 26 |
| Contract behaviour types known / with a runtime body | 11 / 11 |
| Expression global functions known / implemented | 87 / 75 |
| Expression method names known / implemented | 127 / 102 |
<!-- END GENERATED: counts -->

## 2. GameData layout and load order

Periapsis reads the player's install; nothing is bundled. Mods are folders under `GameData/` (one top-level folder per mod, by convention `GameData/<ModName>/`), the same layout as the reference
install (`12` §1.1). Content found there:

| File | Read as |
|---|---|
| `*.cfg` | config trees (`01`); parts, resources, bodies, contracts, science, strategies, patches |
| `*.mu`, `*.dds`, `*.png`, `*.mbm` | models and textures (`02`, `03`, `20`) |
| `*.wav`, `*.ogg` | sounds |
| `*.dll` | never opened; the file name only counts as "this plugin is present" for a `:NEEDS` gate |

Order of a boot (`12` §1.2, `40` §10):

1. Every `.cfg` under `GameData/` is parsed into a tree. A file that does not parse is reported and skipped; it does not stop the boot.
2. Plain gated nodes and `:NEEDS` are settled, then the patch pass runs on the trees: `:FIRST`, statements with no pass, then per mod in name order `:BEFORE`, `:FOR`, `:AFTER`, then `:LAST`, then `:FINAL`
   (`40` §10). Inside one stage the order is file path, then document order.
3. The typed catalogues are built from the patched trees: resources, parts, bodies, contracts, science definitions.
4. Models and textures resolve against `GameData` paths (`PartAssetResolver`); modules are matched to behaviours by name (sections 4 and 5).

A mod that needs another mod says so with `:NEEDS[Name]`; "present" means a `GameData` top-level folder of that name (spaces removed, case ignored), a `.dll` of that name, or a `:FOR[Name]` anywhere.

### 2.1 Mod lists per game (plan 1449, 2026-11-03)

A mod is a top-level folder of `GameData/`. `Squad` and `SquadExpansion` are always on, and so is a plugin file that sits directly in `GameData/` (it only counts as present for a `:NEEDS` gate). Each game
keeps its own list of enabled mods in `<saves>/<game>/mods.txt` (one folder name per line, `#` lines ignored). A game made before the list existed has none and takes whatever is loaded; the first time it is
opened it is given the loaded set, so a mod installed later is then reported as "not in this game".

A game can also hide single parts from its editors (plan 1452): `<saves>/<game>/hidden-parts.txt`, one part name per line, `#` lines ignored. A right click on a tile of the editor's part grid hides the part
(or shows it again); "Show hidden parts" lists the hidden ones dimmed. It only keeps the part out of that game's grid: a craft that has it still loads, and another game is not touched.

- **What a list leaves out.** A boot reads only the enabled folders (`ConfigDatabase.Build(..., mods)`, `ModSelection.Loaded`): parts, resources, tech nodes, experiments, contracts, strategies, traits and
  the localisation dictionary of a disabled folder are not read, and the patch pass runs with the enabled set, so a `:NEEDS[Mod]` patch of a disabled mod does not run (its edits to stock parts are not
  applied). On the modded test copy: no mods 516 parts, every mod 928 parts. Textures and models of a disabled folder stay on disk; nothing asks for them once their parts are gone. A disabled mod that
  another enabled mod needs leaves that mod's parts in place without the module (reported as unsupported, `4.1`).
- **The mod menu.** The start menu's New Game page has a Mods button (a check box per mod folder with its part count, default: what is loaded); the main menu's Mods page shows the same list and offers a restart with
  a different selection.
- **One set per process.** The data of a boot is built once, so a game whose list differs from the loaded set takes a restart (owner, 2026-11-03). The game restarts itself with `-mods A,B -open-game <slug>`
  (`ModRelaunch`, `GameRelauncher`: no shell, no restart in a scripted run) and opens that game. `-mods ""` loads no mod. A new game made with other mods than the loaded ones asks first (Restart creates the game with its
  list and restarts; Cancel creates nothing).
- **The warning on load.** Loading a game (the Load page, Continue, Start this game) compares its list with what is installed and loaded (`ModSetDiff`). When they differ a dialog lists *missing* mods (in the
  game, not installed), *not loaded* mods (in the game, installed) and *not in this game* mods (loaded, not in the game), with Load anyway, Restart with this game's mods (only when a restart would change
  what is loaded; a missing mod is left out of the restart) and Cancel. After a restart for that game the dialog is not shown again. Load anyway never rewrites the game's list, so what the game was made with is not lost.
- **Craft and saves with parts of a missing mod** load as plan 663 says: without the part, with a notice, the rest joined (`623` phase 6).
- **Not done:** a per-game list of hidden parts in the editor; a mod's own dependency list (a mod that needs another is not switched on with it).

## 3. Patching

The patch dialect (`@`, `!`, `%`, `&`, `+`, `$`, `-` operators, `:HAS`, `:NEEDS`, `:FOR`, `:BEFORE`, `:AFTER`, `:FIRST`, `:LAST`, `:FINAL`, `#$path$` references, arithmetic and regex values, `key[N]` list
elements) is specified in `40`; read §10 there for the application rules. Plan 1442 added, and these now work: a path across levels in a header (`@PART[a]/MODULE[b]/RESOURCE[c]`), `#` node copy,
`|_ = New` rename (not on a top-level node), value copy (`+k`, `$k`), numeric `:HAS` compares (`#key[>n]`, `#key[<n]`), and an indexed insert (`MODULE,0 { }`, `key,1 = v`). Still read and skipped with a
reported reason: negated names `[!x]`, `!=`, unknown directives, malformed text. A skipped statement never stops the boot; the boot log lists the first 20 skips with file and line.

## 4. Part modules

A `MODULE { name = X }` on a part either has a behaviour (listed below), is a stock module the engine already implements (see `01` to `03`, `21`, `22`, `29`), or is **accepted but inert**: the part loads, the module
is kept in the part's config and saved, the part window lists it as unsupported, and nothing else happens. This is the rule for any plugin module not in the tables (`12` §0.1 layer C). A module with an unknown name
never makes a part fail to load.

### 4.1 Plugin modules with a behaviour (generated)

<!-- BEGIN GENERATED: modules (tools/ModdingDoc, do not edit by hand) -->
| Module name | Pack | Behaviour | Config keys read |
|---|---|---|---|
| `AnimatedIntake` | Near Future Aeronautics | Accepted: the door clip follows the intake's off switch, which the intake here does not have, so the door stays open | CloseAnimationName |
| `DMAnomalyScanner` | DMagic Orbital Science | As DMModuleScienceAnimate; runs only within 250 m of a surface anomaly or named place, filed under its name (the first biome); the distance hints from further out are not given | the DMModuleScienceAnimate keys |
| `DMAsteroidScanner` | DMagic Orbital Science | As DMModuleScienceAnimate; runs on a craft that holds an asteroid with two scanners on it, in space low; the result is the share the distance between the two scanners makes of the rock's size class width (4, 8, 14, 20, 26, 40 m); the rock's type is not simulated | the DMModuleScienceAnimate keys |
| `DMBathymetry` | DMagic Orbital Science | As DMModuleScienceAnimate with the mod's situation: splashed in the sea, in space high elsewhere, the biome with a Shallow suffix (part depth is not simulated) | the DMModuleScienceAnimate keys |
| `DMBioDrill` | DMagic Orbital Science | As DMModuleScienceAnimate, refused over an airless body unless it is one of seven the mod's code names; the doubling of the value at one of them is not applied | the DMModuleScienceAnimate keys |
| `DMEnviroSensor` | DMagic Orbital Science | Accepted: the gauge needle animation of a stock-style sensor has no behaviour here; the sensor's experiment is a DMModuleScienceAnimate | sensorType |
| `DMMagBoomModule` | DMagic Orbital Science | Takes its ElectricCharge RESOURCE rate only while the boom is deployed and runMagnetometer is true; nothing while it is stowed. The field readout has no behaviour here; the boom's experiment is a DMModuleScienceAnimate | runMagnetometer, RESOURCE (ElectricCharge rate) |
| `DMModuleScienceAnimate` | DMagic Orbital Science | Stock equivalent: a stock experiment (the keys it shares are copied) plus a deploy clip the experiment opens and the reset closes; animation timing, several stored samples and asteroid reports are not read | experimentID, animationName, xmitDataScalar, dataIsCollectable, rerunnable, usageReqMaskInternal, usageReqMaskExternal, interactionRange, experimentActionName, resetActionName, collectActionName, customFailMessage |
| `DMReconScope` | DMagic Orbital Science | As DMModuleScienceAnimate with in space low reaching five times the body's space threshold; the planet scan for contracts is not applied | the DMModuleScienceAnimate keys |
| `DMRoverGooMat` | DMagic Orbital Science | Same as DMModuleScienceAnimate (the sample clips are not played) | the DMModuleScienceAnimate keys |
| `DMSIGINT` | DMagic Orbital Science | As DMModuleScienceAnimate with in space low reaching ten times the body's space threshold; the Deploy Dish button works in flight once (a one-shot clip is never retracted, a reset leaves it out) and the part's relay (`DeployFxModules`) works only while it is out; breaking of the dish and the survey contracts are not applied | the DMModuleScienceAnimate keys |
| `DMSeismicHammer` | DMagic Orbital Science | As DMModuleScienceAnimate on the ground; the result is scaled by the score of the pods within 15 km (base score, the pod count, near and far pod distance and bearing apart); the arming state and the thump animation timing are not read | the DMModuleScienceAnimate keys, baseExperimentValue |
| `DMSeismicSensor` | DMagic Orbital Science | As DMModuleScienceAnimate on the ground; the result is the best score of the hammers within 15 km (its own base score alone); a pod counts whether armed or not | the DMModuleScienceAnimate keys, baseExperimentValue |
| `DMSoilMoisture` | DMagic Orbital Science | Same as DMModuleScienceAnimate (the transmission switch and dish spin are cosmetic); noScience makes it only an antenna | the DMModuleScienceAnimate keys, noScience |
| `DMSolarCollector` | DMagic Orbital Science | Same as DMModuleScienceAnimate (the looping clip is not played) | the DMModuleScienceAnimate keys |
| `DMUniversalStorageScience` | DMagic Orbital Science | Same as DMModuleScienceAnimate (the ray transform for the storage rack is cosmetic) | the DMModuleScienceAnimate keys |
| `DMUniversalStorageSoilMoisture` | DMagic Orbital Science | Same as DMSoilMoisture | the DMModuleScienceAnimate keys, noScience |
| `DMUniversalStorageSolarCollector` | DMagic Orbital Science | Same as DMSolarCollector | the DMModuleScienceAnimate keys |
| `DMXRayDiffract` | DMagic Orbital Science | Same as DMModuleScienceAnimate; the drill's ground contact is the experiment's landed situation | the DMModuleScienceAnimate keys |
| `DischargeCapacitor` | Near Future Electrical | Stepped: stores charge, discharge action and rate slider (half to full), heat while discharging, recharge catch-up on load, status readout | ChargeRate, ChargeRatio, DischargeRate, MaximumCharge |
| `FSalternator` | Firespitter | Stock equivalent: an alternator making chargeRate times 50 a second (the module asks for it every fixed step) at the rotor's speed | resourceName, chargeRate |
| `FSengine` | Firespitter | Stock equivalent: a stock engine (thrust, thrust transform, propellant rows with the intake air flagged as on the jets, an Isp that gives the published fuel flow, speed and density curves in Mach and density ratio) plus the rotor model: the rotor winds up by powerProduction a second while fed, down by engineBrake plus throttle times powerDrain, and the thrust is throttle times throttleThrust times the rotor share | maxThrust, maxRPM, thrustTransformName, powerProduction, engineBrake, powerDrain, velocityLimit, fuelConsumption, atmosphericThrust, throttleThrust, resources |
| `FSengineMenuCleaner` | Firespitter | Accepted: hides stock engine and intake rows of the part window, nothing to follow | none |
| `FSinfoPopup` | Firespitter | Accepted: a pop-up window of part information, nothing to follow | none |
| `FSinputVisualizer` | Firespitter | Accepted: a pop-up window of the control input, nothing to follow | none |
| `FSmaintenanceInfo` | Firespitter | Accepted: the cockpit's maintenance counters, nothing to follow | none |
| `FSpartDirectionGuide` | Firespitter | Accepted: guide lines in the editor, nothing to follow | none |
| `FSplanePropellerSpinner` | Firespitter | State driver: the propeller transform turns about its Z with the engine's rotor speed, blades swap for the blur copies or a disc above the fade-in share (heads turn the transforms) | propellerName, rotationSpeed, useRotorDiscSwap, rotorDiscName, rotorDiscSpeed, rotorDiscFadeInStart, duplicatedBlades, blade1 to blade6, spinUpTime |
| `FSradarAltitude` | Firespitter | Accepted: a part window row of the radar altitude, which is not shown (the flight data has the altitude) | none |
| `FSwheel` | Firespitter | Stock equivalent: a wheel (free, or motorised with a torque curve) with suspension, brakes and a retract clip when the config names one; radius, travel and the direction of the suspension come from the wheel collider chunk of the model; the mesh rolls about its Z at rotationAdjustment over 6 of the true roll | wheelColliderName, wheelMeshName, hasMotor, motorTorque, maxSpeed, brakeTorque, rotationAdjustment, animationName |
| `FSwheelAlignment` | Firespitter | Accepted: an editor guide (lines and angles), nothing to follow | none |
| `FXModuleThrottleEffects` | Deployable Engines and Near Future | State driver: a colour changer follows throttle or engine state | fxModuleNames, dependOnThrottle, dependOnEngineState, responseSpeed, engineName; the named colour module's moduleID, shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer |
| `ModuleAdvancedColorChanger` | Near Future Spacecraft | Stock equivalent: a cabin light colour changer (emissive colour on the Light group) is written as a stock ModuleColorChanger beside the module | shaderProperty, defaultActionGroup, animRate; redCurve, greenCurve, blueCurve nodes |
| `ModuleAdvancedLookAtConstraint` | Deployable Engines and Near Future | Model constraint: a transform is aimed at another every frame (the Near Future engines' mount links) | CONSTRAINLOOKFX { rotatorsName, targetName } |
| `ModuleAntennaFeed` | Near Future Exploration | Stepped: a ray from the feed point finds a deployed reflector's dish and adds its range to the feeder's own; part window rows | FeedTransformName, RayDistance, FeedScale |
| `ModuleCurvedSolarPanel` | Near Future Solar | Stock equivalent: written as a stock solar panel beside the module | TotalEnergyRate, ResourceName, Deployable, DeployAnimation |
| `ModuleDataTransmitterFeedeable` | Near Future Exploration | Transmitter whose range takes the reflector bonus its feed finds (also the spelling ModuleDataTransmitterFeedable) | the stock transmitter keys |
| `ModuleDeployableEngine` | Deployable Engines | State driver and engine hold: the engines wait for the deploy animation | EngineAnimationName, WaitForAnimation |
| `ModuleDeployableReflector` | Near Future Exploration | Deployable antenna part (extend and retract) whose dish colliders give the feed its added range | AddedRange, DishColliderName, animationName |
| `ModuleMultiJettison` | Near Future Electrical | Generic debris spawn: the named panel transforms leave as a debris vessel of their own on staging or the part action, their mass off the part | fairingTransformName, fairingTotalMass, jettisonDirection, jettisonForce |
| `ModuleMultiStateEngine` | Deployable Engines | State driver: the engine-mode animation | EngineAnimationName, EngineIDAtTimeZero |
| `ModuleRCSEmissive` | Near Future Propulsion | State driver: the meshes under an RCS block's thruster transforms glow with the block's thrust | redCurve, greenCurve, blueCurve, alphaCurve, shaderColorParameter; thrusterTransformName of the block's RCS module |
| `ModuleSCANresourceScanner` | SCANsat | Scanner (the same rule as SCANsat) of the mod's patch on the stock survey and orbital scanners; part window, start and stop | sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate) |
| `ModuleSystemHeat` | SystemHeat | Heat loop member: loop volume and loop id; part window readouts and loop actions | moduleID, volume, currentLoopID |
| `ModuleSystemHeatColorAnimator` | SystemHeat | State driver: a colour follows a heat scalar | moduleID; shaderProperty, redCurve, greenCurve, blueCurve, includedRenderer, excludedRenderer |
| `ModuleSystemHeatConverter` | SystemHeat | Adds heat to a loop for a resource converter, by efficiency curve | moduleID, systemHeatModuleID, systemPower, systemOutletTemperature, shutdownTemperature, GeneratesHeat; systemEfficiency node |
| `ModuleSystemHeatExchanger` | SystemHeat | Moves heat between two loops | moduleID, systemHeatModuleID1, systemHeatModuleID2, ToggleSource, HeatRate, OutletAdjustment (OutletAdjustement too); temperatureDeltaHeatCurve, temperatureDeltaCostCurve, heatFlowCostCurve nodes |
| `ModuleSystemHeatFissionFuelContainer` | SystemHeat (fission) | Fuel and waste container: transfer between fuel and waste by engineer level | ResourceNames, EngineerLevelForTransfer |
| `ModuleSystemHeatFissionReactor` | SystemHeat (fission) | Reactor: core temperature and damage, throttle (automatic or manual), fuel in and waste out, electricity, repair | moduleID, systemHeatModuleID, GeneratesElectricity, Efficiency, NominalTemperature, CriticalTemperature, MaximumTemperature, CoreDamageRate, InternalCoreTemperatureResponseScale, MinimumThrottle, ThrottleIncreaseRate, ThrottleDecreaseRate, RepairAmountPerKit, MaxRepairPercent, MinRepairPercent, MaxTempForRepair, FuelName; INPUT_RESOURCE and OUTPUT_RESOURCE nodes (ResourceName, Ratio) |
| `ModuleSystemHeatRadiator` | SystemHeat | Rejects loop heat by temperature curve; animation scalar | moduleID, systemHeatModuleID, scalarModuleID, draperPoint, maxTempAnimation, heatAnimationRate; temperatureCurve node |
| `ModuleSystemHeatResourceAnimator` | SystemHeat (fission) | Animation scalar driven by a resource's fill | ResourceName, ScalarModuleID |
| `ModuleSystemHeatSink` | SystemHeat | Stores loop heat up to a maximum; dump action | moduleID, systemHeatModuleID, maxHeatRate, heatStorageMaximum, heatStorageMass, heatStorageSpecificHeat |
| `SCANexperiment` | SCANsat | Science from the coverage of the body below; collect action | experimentType |
| `SCANresourceDisplay` | SCANsat | Part window row: the resource's abundance under the vessel (percent with the high-resolution resource scan, a five-point band with the low one, no data without, too high above the scanner's limit) | ResourceName |
| `SCANsat` | SCANsat | Scanner: scans the body below whenever on and charged; coverage, part window, start and stop | sensorType, fov, min_alt, max_alt, best_alt, requireLight, scanName; RESOURCE node (ElectricCharge rate) |
| `VariableISPEngine` | Near Future Propulsion | Engine setting (slider 0 to 100) that retunes the part's engine modules, per mode | CurThrustSetting, EnergyUsage; VARIABLEISPMODE nodes with an IspThrustCurve node |
| `VariablePowerEngine` | Near Future Propulsion | Engine setting (slider 0 to 100) that retunes the part's engine module | CurPowerSetting, ConstantThrust; PowerCurve and IspCurve nodes |
| `WBIHoverController` | Near Future Aeronautics | Stepped: vertical-speed hold for the part's own engine (full thrust below the target climb rate, none at or above it, the engine ignores the main throttle); part window actions toggle, target up and down, kill | verticalSpeedIncrements |
| `WBIPropSpinner` | Near Future Aeronautics | State driver: the rotor transform turns while the engine runs, blades swap for a blurred disc at high thrust (heads turn the transforms) | rotorTransformName, standardBladesName, blurredRotorName, rotorRotationAxis, rotorRPM, blurredRotorRPM, blurredRotorFactor, rotorSpoolTime, minThrustRotorBlur |
<!-- END GENERATED: modules -->

### 4.2 Part-switch modules (generated)

<!-- BEGIN GENERATED: b9-modules (tools/ModdingDoc, do not edit by hand) -->
| Module name | Pack | Behaviour | Config keys read |
|---|---|---|---|
| `ModuleB9AssignUiGroups` | B9PartSwitch | Accepted, no effect (this project's part window has no context menu to order) | none |
| `ModuleB9DisableTransform` | B9PartSwitch | Hides the model objects its transform lines name, for good | transform |
| `ModuleB9PartInfo` | B9PartSwitch | Part-window information only | none |
| `ModuleB9PartSwitch` | B9PartSwitch | Subtypes: model, texture, resources, nodes, mass and cost, heat tolerance (docs/26 and plans 1390 and 673) | see plan 1390 |
<!-- END GENERATED: b9-modules -->

## 5. Contract Configurator contracts

Contract files (`36`) are read by `ConfigContractValidator`: a contract is *ready* when every name it uses is known and every expression evaluates, and *playable* when every type it uses has a runtime body.
A name that is listed but has no body is reported, and the contract is offered only when the rest allows it. The tables give, per type, the keys it reads beyond the generic ones of its kind and the sub-nodes it
accepts. A key not listed is ignored.

### 5.1 Parameters (generated)

<!-- BEGIN GENERATED: contract-parameters (tools/ModdingDoc, do not edit by hand) -->
| Name | Runtime body | Slice | Keys beyond the generic ones | Sub-nodes |
|---|---|---|---|---|
| `All` | yes | 1 | none | none |
| `Any` | yes | 1 | none | none |
| `CollectScience` | yes | 5 | biome, experiment, location, recoveryMethod, situation, subject, targetBody | none |
| `Docking` | yes | 1 | vessel | none |
| `Duration` | yes | 1 | completionText, duration, parameter, preWaitText, startCriteria, waitingText | none |
| `HasAntenna` | yes | 1 | antennaType, minAntennaPower | none |
| `HasCrew` | yes | 1 | kerbal, maxCrew, minCrew, minExperience, trait | none |
| `HasCrewCapacity` | yes | 1 | minCapacity | none |
| `HasPassengers` | yes | 4 | count, index, kerbal | none |
| `HasResource` | yes | 1 | minQuantity, resource | none |
| `Monolith` | yes | 7 | none | none |
| `NewVessel` | yes | 1 | none | none |
| `Orbit` | yes | 1 | maxAltitude, maxApA, maxPeA, minAltitude, minApA, minEccentricity, minInclination, minPeA, situation, targetBody | none |
| `PartValidation` | yes | 1 | minCount, part, partModule | VALIDATE |
| `PerformOrbitalSurvey` | no (listed, not run) | 5 | targetBody | none |
| `PlantFlag` | yes | 1 | none | none |
| `ReachSpecificOrbit` | yes | 3 | deviationWindow, index | none |
| `ReachState` | yes | 1 | failWhenUnmet, maxAltitude, maxSpeed, maxTerrainAltitude, minAltitude, minSpeed, situation, targetBody | none |
| `RecoverKerbal` | yes | 4 | index, kerbal | none |
| `Rendezvous` | yes | 1 | distance, vessel | none |
| `ReturnHome` | yes | 1 | none | none |
| `SCANsatCoverage` | yes | 7 | coverage, scanType, targetBody | none |
| `Sequence` | yes | 1 | hiddenParameter | none |
| `VesselDestroyed` | yes | 1 | mustImpactTerrain | none |
| `VesselIsType` | yes | 1 | vesselType | none |
| `VesselParameterGroup` | yes | 1 | define, defineList, dissassociateVesselsOnContractCompletion, duration, hideVesselName, targetBody, vessel | none |
| `VisitWaypoint` | yes | 3 | distance, hideOnCompletion, horizontalDistance, index, showMessages | none |
<!-- END GENERATED: contract-parameters -->

### 5.2 Requirements (generated)

<!-- BEGIN GENERATED: contract-requirements (tools/ModdingDoc, do not edit by hand) -->
| Name | Runtime body | Slice | Keys beyond the generic ones | Sub-nodes |
|---|---|---|---|---|
| `All` | yes | 2 | hideChildren | none |
| `Any` | yes | 2 | hideChildren | none |
| `AtLeast` | yes | 2 | count | none |
| `CompleteContract` | yes | 2 | contractType, cooldownDuration, minCount | none |
| `Docking` | yes | 2 | none | none |
| `Escape` | yes | 2 | targetBody | none |
| `Expression` | yes | 2 | expression | none |
| `Facility` | yes | 2 | facility, minLevel | none |
| `FirstLaunch` | yes | 2 | none | none |
| `FlyBy` | yes | 2 | targetBody | none |
| `HasAstronaut` | yes | 2 | minExperience | none |
| `Landing` | yes | 2 | targetBody | none |
| `Orbit` | yes | 2 | targetBody | none |
| `PartModuleTypeUnlocked` | yes | 2 | partModuleType | none |
| `PartModuleUnlocked` | yes | 2 | partModule | none |
| `PartUnlocked` | yes | 2 | part | none |
| `ReachSpace` | yes | 2 | none | none |
| `Rendezvous` | yes | 2 | none | none |
| `ReturnFromOrbit` | yes | 2 | checkType, targetBody | none |
| `ReturnFromSurface` | yes | 2 | checkType, targetBody | none |
| `SCANsatCoverage` | yes | 7 | maxCoverage, minCoverage, scanType, targetBody | none |
| `SCANsatLocationCoverage` | yes | 7 | latitude, longitude, pqsCity, scanType, targetBody | none |
| `Spacewalk` | yes | 2 | none | none |
| `SplashDown` | yes | 2 | targetBody | none |
| `SurfaceEVA` | yes | 2 | targetBody | none |
| `TechResearched` | yes | 2 | part | none |
<!-- END GENERATED: contract-requirements -->

### 5.3 Behaviours (generated)

<!-- BEGIN GENERATED: contract-behaviours (tools/ModdingDoc, do not edit by hand) -->
| Name | Runtime body | Slice | Keys beyond the generic ones | Sub-nodes |
|---|---|---|---|---|
| `AwardExperience` | yes | 4 | awardImmediately, experience, kerbal, parameter | none |
| `ChangeKerbalType` | yes | 4 | kerbal, kerbalType | KERBAL_INFO |
| `ChangeVesselOwnership` | yes | 4 | owned, vessel | none |
| `DialogBox` | yes | 6 | none | DIALOG_BOX |
| `Expression` | yes | 2 | none | CONTRACT_ACCEPTED, CONTRACT_COMPLETED_FAILURE, CONTRACT_COMPLETED_SUCCESS, CONTRACT_OFFERED, PARAMETER_COMPLETED |
| `OrbitGenerator` | yes | 3 | none | ORBIT, RANDOM_ORBIT |
| `RemoveKerbal` | yes | 4 | kerbal | none |
| `SpawnKerbal` | yes | 4 | none | KERBAL, KERBAL_INFO |
| `SpawnPassengers` | yes | 4 | count, kerbal, kerbalType, removePassengers | none |
| `SpawnVessel` | yes | 4 | deferVesselCreation | VESSEL |
| `WaypointGenerator` | yes | 3 | none | PQS_CITY, RANDOM_WAYPOINT, RANDOM_WAYPOINT_NEAR, WAYPOINT |
<!-- END GENERATED: contract-behaviours -->

### 5.4 Expression language: global functions (generated)

<!-- BEGIN GENERATED: expr-globals (tools/ModdingDoc, do not edit by hand) -->
| Function | Arguments | Status |
|---|---|---|
| `Acos` | 1 | implemented |
| `Agent` | 1 | implemented |
| `AllAgents` | - | not supported: agencies are not part of ConfigWorld yet |
| `AllBodies` | 0 | implemented |
| `AllEnabledLaunchSites` | - | not supported: launch sites are not part of ConfigWorld yet |
| `AllExperienceTraits` | 0 | implemented |
| `AllExperienceTraitsNoTourist` | 0 | implemented |
| `AllExperiments` | 0 | implemented |
| `AllKerbals` | 0 | implemented |
| `AllLaunchSites` | - | not supported: launch sites are not part of ConfigWorld yet |
| `AllNonStockLaunchSites` | - | not supported: launch sites are not part of ConfigWorld yet |
| `AllParts` | 0 | implemented |
| `AllScienceSubjects` | 0 | implemented |
| `AllScienceSubjectsByBiome` | 1 | implemented |
| `AllScienceSubjectsByBiomeExperiment` | 2 | implemented |
| `AllScienceSubjectsByBody` | 1 | implemented |
| `AllScienceSubjectsByBodyExperiment` | 2 | implemented |
| `AllScienceSubjectsByExperiment` | 1 | implemented |
| `AllStockLaunchSites` | - | not supported: launch sites are not part of ConfigWorld yet |
| `AllTech` | - | not supported: the tech tree is not part of ConfigWorld yet |
| `AllVessels` | 0 | implemented |
| `Asin` | 1 | implemented |
| `Atan` | 1 | implemented |
| `AvailableExperiments` | 1 | implemented |
| `AvailablePart` | 1 | implemented |
| `CelestialBody` | 1 | implemented |
| `ContractMultiplier` | 0 | implemented |
| `Cos` | 1 | implemented |
| `Cosh` | 1 | implemented |
| `DifficultScienceSubjects` | 0 | implemented |
| `DifficultScienceSubjectsByBody` | 1 | implemented |
| `Duration` | 1 | implemented |
| `EscapedBodies` | 0 | implemented |
| `ExperienceTrait` | 1 | implemented |
| `Format` | - | not supported: Localizer.Format needs the localization tables in the expression layer |
| `Funds` | 0 | implemented |
| `HomeWorld` | 0 | implemented |
| `IteratorCurrentIndex` | 0 | implemented |
| `KSC` | - | not supported: a PQS city (a launch site's building group) has no model here |
| `KSCBiomes` | 0 | implemented |
| `KSCLocation` | 0 | implemented |
| `Kerbal` | 1 | implemented |
| `LandedBodies` | 0 | implemented |
| `Log` | 1 to 2 | implemented |
| `MainKSCBiomes` | 0 | implemented |
| `Max` | 2 | implemented |
| `MaxTechLevelUnlocked` | - | not supported: the tech tree is not part of ConfigWorld yet |
| `Min` | 2 | implemented |
| `NewKerbal` | 0 to 3 | implemented |
| `NewKerbalWithTrait` | 1 | implemented |
| `NewKerbals` | 1 to 2 | implemented |
| `NextKerbalHireCost` | - | not supported: the hire cost needs the roster's hire counter (a career-roster query, not in ConfigWorld) |
| `NextUnreachedBodies` | 1 | implemented |
| `NextUnreachedBody` | 0 | implemented |
| `Orbit` | 1 | implemented |
| `OrbitedBodies` | 0 | implemented |
| `OtherKerbinBiomes` | 0 | implemented |
| `Pow` | 2 | implemented |
| `Prestige` | 0 | implemented |
| `Random` | 0 to 2 | implemented |
| `RandomKerbalName` | 1 | implemented |
| `ReachedBodies` | 0 | implemented |
| `Reputation` | 0 | implemented |
| `Resource` | 1 | implemented |
| `ReturnedFromBodies` | 0 | implemented |
| `Round` | 1 to 2 | implemented |
| `Science` | 0 | implemented |
| `Sin` | 1 | implemented |
| `Sinh` | 1 | implemented |
| `StartingFunds` | 0 | implemented |
| `StartingReputation` | 0 | implemented |
| `StartingScience` | 0 | implemented |
| `Sun` | 0 | implemented |
| `Tan` | 1 | implemented |
| `Tanh` | 1 | implemented |
| `Tech` | - | not supported: the tech tree is not part of ConfigWorld yet |
| `UniversalTime` | 0 | implemented |
| `UnlockedTech` | - | not supported: the tech tree is not part of ConfigWorld yet |
| `Vessel` | 1 | implemented |
| `VesselIdentifier` | 1 | implemented |
| `bool` | 1 | implemented |
| `double` | 1 | implemented |
| `float` | 1 | implemented |
| `int` | 1 | implemented |
| `long` | 1 | implemented |
| `uint` | 1 | implemented |
| `ulong` | 1 | implemented |
<!-- END GENERATED: expr-globals -->

### 5.5 Expression language: methods (generated)

<!-- BEGIN GENERATED: expr-methods (tools/ModdingDoc, do not edit by hand) -->
| Method | Receiver types | Arguments | Status |
|---|---|---|---|
| `.Add()` | List`1 | 1 | implemented |
| `.Altitude()` | VesselObservation, WaypointValue | 0 | implemented |
| `.AntennaRelayPower()` | VesselObservation | 0 | implemented |
| `.AntennaTransmitPower()` | VesselObservation | 0 | implemented |
| `.Apoapsis()` | OrbitValue | 0 | implemented |
| `.AtmosphereAltitude()` | ContractBodyInfo | 0 | implemented |
| `.Biome()` | LocationValue, ResearchSubjectOption | 0 | implemented |
| `.Biomes()` | ContractBodyInfo | 0 | implemented |
| `.CanHaveKolniyaOrbit()` | ContractBodyInfo | 0 | implemented |
| `.CanHaveSynchronousOrbit()` | ContractBodyInfo | 1 | implemented |
| `.CanHaveTundraOrbit()` | ContractBodyInfo | 0 | implemented |
| `.Category()` | PartValue | 0 | implemented |
| `.CelestialBody()` | BiomeValue, ResearchSubjectOption, VesselObservation | 0 | implemented |
| `.Children()` | ContractBodyInfo | 0 | implemented |
| `.CollectedScience()` | ResearchSubjectOption | 0 | implemented |
| `.Concat()` | List`1 | 1 | implemented |
| `.Contains()` | List`1, String | 1 | implemented |
| `.Cost()` | PartValue | 0 | implemented |
| `.Count()` | List`1 | 0 | implemented |
| `.Crew()` | VesselObservation | 0 | implemented |
| `.CrewCapacity()` | PartValue, VesselObservation | 0 | implemented |
| `.CrewCount()` | VesselObservation | 0 | implemented |
| `.Description()` | PartValue | 0 | implemented |
| `.DifficultLocations()` | BiomeValue | 0 | implemented |
| `.Eccentricity()` | OrbitValue | 0 | implemented |
| `.ElementAt()` | List`1 | 1 | implemented |
| `.EmptyCrewSpace()` | VesselObservation | 0 | implemented |
| `.EndsWith()` | String | 1 | implemented |
| `.EngineAtmosphereISP()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.EngineAtmosphereThrust()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.EngineVacuumISP()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.EngineVacuumThrust()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.Exclude()` | List`1 | 1 | implemented |
| `.ExcludeAll()` | List`1 | 1 | implemented |
| `.Experience()` | KerbalValue | 0 | implemented |
| `.ExperienceLevel()` | KerbalValue | 0 | implemented |
| `.ExperienceTrait()` | KerbalValue | 0 | implemented |
| `.Experiment()` | ResearchSubjectOption | 0 | implemented |
| `.First()` | List`1 | 0 | implemented |
| `.FirstCap()` | String | 0 | implemented |
| `.FirstName()` | KerbalValue | 0 | implemented |
| `.FirstWord()` | String | 0 | implemented |
| `.FlyingAltitudeThreshold()` | ContractBodyInfo | 0 | implemented |
| `.FreeDockingPorts()` | VesselObservation | 0 | implemented |
| `.FullName()` | BiomeValue | 0 | implemented |
| `.Gender()` | KerbalValue | 0 | implemented |
| `.HasAtmosphere()` | ContractBodyInfo | 0 | implemented |
| `.HasOcean()` | ContractBodyInfo | - | not supported: the body info does not say whether there is an ocean |
| `.HasSurface()` | ContractBodyInfo | 0 | implemented |
| `.HaveEscaped()` | ContractBodyInfo | 0 | implemented |
| `.HaveLandedOn()` | ContractBodyInfo | 0 | implemented |
| `.HaveOrbited()` | ContractBodyInfo | 0 | implemented |
| `.HaveReached()` | ContractBodyInfo | 0 | implemented |
| `.HaveReturnedFrom()` | ContractBodyInfo | 0 | implemented |
| `.ID()` | ExperimentValue | 0 | implemented |
| `.Inclination()` | OrbitValue | 0 | implemented |
| `.Index()` | ContractBodyInfo | 0 | implemented |
| `.IsHomeWorld()` | ContractBodyInfo | 0 | implemented |
| `.IsKSC()` | BiomeValue | 0 | implemented |
| `.IsLanded()` | VesselObservation | 0 | implemented |
| `.IsMoon()` | ContractBodyInfo | 0 | implemented |
| `.IsOrbitalSurveyComplete()` | ContractBodyInfo | 0 | implemented |
| `.IsOrbiting()` | VesselObservation | 0 | implemented |
| `.IsPlanet()` | ContractBodyInfo | 0 | implemented |
| `.IsSplashed()` | VesselObservation | 0 | implemented |
| `.IsSun()` | ContractBodyInfo | 0 | implemented |
| `.IsUnlocked()` | PartValue | 0 | implemented |
| `.Kerbals()` | NodeRefValue | 0 | implemented |
| `.LAN()` | OrbitValue | - | not supported: the longitude of the ascending node is not in the vessel observation |
| `.LargestDimension()` | VesselObservation | - | not supported: the vessel observation carries no bounding box |
| `.Last()` | List`1 | 0 | implemented |
| `.LastName()` | KerbalValue | 0 | implemented |
| `.Latitude()` | LocationValue, WaypointValue | 0 | implemented |
| `.Location()` | VesselObservation, WaypointValue | 0 | implemented |
| `.Longitude()` | LocationValue, WaypointValue | 0 | implemented |
| `.MET()` | VesselObservation | - | not supported: the vessel observation carries no mission time |
| `.Manufacturer()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.Mass()` | ContractBodyInfo, PartValue | 0 | implemented |
| `.Mass()` | VesselObservation | - | not supported: the vessel observation carries no mass |
| `.MassWet()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.Multiplier()` | ContractBodyInfo | 0 | implemented |
| `.Multiplier()` | EnumValue | - | not supported: the prestige factor is a game variable that ConfigWorld does not carry |
| `.Name()` | BiomeValue, ContractBodyInfo, ExperimentValue, WaypointValue | 0 | implemented |
| `.NextScienceReportValue()` | ResearchSubjectOption | 0 | implemented |
| `.Orbit()` | VesselObservation | 0 | implemented |
| `.OrbitApoapsis()` | VesselObservation | 0 | implemented |
| `.OrbitEccentricity()` | VesselObservation | - | not supported: the vessel observation carries no eccentricity |
| `.OrbitInclination()` | VesselObservation | 0 | implemented |
| `.OrbitPeriapsis()` | VesselObservation | 0 | implemented |
| `.PQSCities()` | ContractBodyInfo | - | not supported: a PQS city (a named ground site) has no model here |
| `.Parent()` | ContractBodyInfo | 0 | implemented |
| `.Parts()` | VesselObservation | 0 | implemented |
| `.Periapsis()` | OrbitValue | 0 | implemented |
| `.Period()` | OrbitValue | - | not supported: the orbital period is not in the vessel observation |
| `.PrimarySituation()` | BiomeValue | - | not supported: which situation a biome is mostly studied in needs the biome map |
| `.Print()` | Double | 0 | implemented |
| `.Radius()` | ContractBodyInfo | 0 | implemented |
| `.Random()` | List`1 | 0 to 2 | implemented |
| `.RemainingScience()` | BiomeValue, ResearchSubjectOption | 0 | implemented |
| `.RemoteTechCoverage()` | ContractBodyInfo | - | not supported: RemoteTech is another mod |
| `.ResourceCapacity()` | PartValue, VesselObservation | - | not supported: the vessel observation carries amounts, not tank capacities |
| `.ResourceQuantity()` | VesselObservation | 1 | implemented |
| `.Resources()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.RosterStatus()` | KerbalValue | - | not supported: the roster status (available, assigned, dead, missing) is not part of KerbalValue yet |
| `.RotationalPeriod()` | ContractBodyInfo | 0 | implemented |
| `.SCANsatCoverage()` | ContractBodyInfo | 1 | implemented |
| `.SelectUnique()` | List`1 | 0 | implemented |
| `.SemiMajorAxis()` | ContractBodyInfo | 0 | implemented |
| `.Situation()` | ResearchSubjectOption | 0 | implemented |
| `.SituationString()` | ResearchSubjectOption | 0 | implemented |
| `.Size()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.SmallestDimension()` | VesselObservation | - | not supported: the vessel observation carries no bounding box |
| `.SpaceAltitudeThreshold()` | ContractBodyInfo | 0 | implemented |
| `.SphereOfInfluence()` | ContractBodyInfo | 0 | implemented |
| `.StartsWith()` | String | 1 | implemented |
| `.TechRequired()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.ToLower()` | String | 0 | implemented |
| `.ToString()` | Double, EnumValue | 0 to 1 | implemented |
| `.ToUpper()` | String | 0 | implemented |
| `.TotalScience()` | ResearchSubjectOption | 0 | implemented |
| `.Type()` | KerbalValue | 0 | implemented |
| `.UnlockCost()` | PartValue | - | not supported: PartValue carries name, title, cost, mass, crew capacity, unlock state and category only |
| `.VesselName()` | VesselObservation | 0 | implemented |
| `.VesselType()` | VesselObservation | 0 | implemented |
| `.Waypoints()` | NodeRefValue | 0 | implemented |
| `.Where()` | List`1 | 1 | implemented |
| `.XDimension()` | VesselObservation | - | not supported: the vessel observation carries no bounding box |
| `.YDimension()` | VesselObservation | - | not supported: the vessel observation carries no bounding box |
| `.ZDimension()` | VesselObservation | - | not supported: the vessel observation carries no bounding box |
<!-- END GENERATED: expr-methods -->

## 6. Other surfaces a mod can use

| Surface | Where | State |
|---|---|---|
| Science definitions (`EXPERIMENT_DEFINITION`) and results text | `33` | read, including a mod's own experiments |
| Tech tree, strategies | `34`, `37` | read |
| Resources (`RESOURCE_DEFINITION`) and harvesting | `22`, `25` | read |
| Part variants and effects | `26`, `29` | read; effect models are plumes and puffs from `.mu` |
| Bodies (custom planets) | `09`, `41` | stock body schema; a total conversion is layer E of `12` §0.1, not promised |
| Scan-data maps and palettes (a scanner mod's own colour files) | plans 1400 to 1443 | read from the mod's files |
| Code plugins | none | `.dll` files are never loaded (`12` §0.1 layer D) |

## 7. Content-only mods

A mod made only of parts, models, textures, resources and patches often loads unchanged: keep the stock key names, the `GameData` roots and the shader-name literals (`12` §0.1 layers A to C).
The caveat of `12` §3 stands: a mod that ships a plugin DLL gets its data loaded and its code ignored, so any behaviour that lives in the DLL is absent unless the module is in section 4's tables.
Nothing promises that every pack works; a part whose model cannot be read is skipped with a log line, not a crash.

## 8. Reporting a problem

The pause menu's **Report bug** saves the pre-menu screenshot and the last 200 log lines (paths and user name removed) beside the saves root, opens the folder and opens a prefilled issue page (plan 641).
Say which pack and which part or contract file; the log's first line carries the build version.

## 9. Status by popular mod (hand-written, 2026-11-03)

Numbers are from the modded copy named in each plan; `[H]` is untested. **The per-mod status of the owner's test copy (status, parts, unsupported modules, open bugs, plans) is
`43-mod-compatibility.md`**, generated by `tools/modding-doc.ps1 -Mods <copy-root>`; the table below is the older history. It predates ReStock and Firespitter being installed: its last row is superseded by `43`.

| Mod | State | Source |
|---|---|---|
| ModuleManager patches | The dialect of `40` runs; 604 of 604 statements of the Near Future packs supported, 630 of 630 patched parts equal to the original patcher's cache (older copy); plan 1442's constructs added, `[H]` for packs that use them (the test copy uses none) | `40`, plans 660, 669, 1442 |
| B9PartSwitch | 188 of 907 parts carry it; 187 of 188 have every subtype key read; 91 of 91 module patches found their module | plan 1390 |
| Near Future packs (Aeronautics, Construction, Electrical, Exploration, Launch Vehicles, Propulsion, Solar, Spacecraft) | 391 of 391 parts enter the catalogue; modules per section 4.1; `[H]` for any part whose modules are not all in the table | plans 1387, 1431, 1440 |
| SystemHeat | Loops, radiators, exchangers, sinks, converters, reactors, fuel containers, animators: 68 of 68 module instances have a behaviour, 21 of 21 parts | plans 1431, 1440 |
| Antenna feeds and discharge capacitors (Near Future Exploration, Electrical) | 52 of 52 feed-family module instances (feed, feedable transmitter, reflector) have a behaviour, 29 of 29 parts leave the unsupported list (82 to 53 parts); a feed facing an extended reflector adds its range (`[P]`, published source); the capacitor has its rate slider, recharge catch-up and heat | plan 1445 |
| SCANsat | Scanners, coverage, big and small maps, palettes, CSV and PNG export; the three SCANsat contracts are playable | plans 1400 to 1406, 1443 |
| Contract Configurator | 105 of 105 contracts of the test copy ready and playable; types in section 5 | plans 1405, 1441 |
| Engine and RCS effect models (Near Future, classic packs) | Particle emitters inside the effect `.mu` models are drawn: 70 of 928 parts, 77 of 77 models; `PERIAPSIS_MODEL_EMITTERS=off` disables | plans 1389, 1444 |
| Deployable Engines | Engine hold on the deploy animation (the shroud runs as long as its model's clip) and the engine-mode animation; the look-at constraints of the Near Future engines' mount links (11 of 11 parts) | plans 1403, 1447 |
| Near Future Propulsion RCS blocks | `ModuleRCSEmissive`: the nozzle meshes glow with the block's thrust (7 of 7 parts; one value per part, `[H]`) | plan 1447 |
| ReStock, Firespitter, Kerbal Engineer, visual mods (EVE, Scatterer, Parallax) | `[H]` not installed or tested; ReStock needs the patch semantics of section 3, Firespitter modules are not in the tables, the visual mods are out of scope | plan 1387 §7 |
