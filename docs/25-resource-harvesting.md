# Resource Harvesting Data — surface drills, ore processors, animation groups, where `Ore` is found

**Status:** draft 1 (2026-10-13, plan 208 M1). Census only: this document states what the shipped configs say. The
behaviour rules a simulation needs (how a distribution becomes an abundance, when a drill works, how heat bites) are
decided in plan 208 and are `[H]` there until a reference reading agrees; they are not specified here.
**Derived from:** the bytes of the shipped part configs under `GameData/Squad/Parts` (**358** parts, none under a
deprecated folder), `GameData/Squad/Resources` (**9** `.cfg` files), `GameData/Squad/Localization/dictionary.cfg`
(`en-us` strings), `PartDatabase.cfg` (drag-cube labels), and the **59** stock `.craft` files under `Ships/VAB` and
`Ships/SPH`, read by `tests/Periapsis.Data.Tests/HarvestingCensus208Tests.cs` (corpus path found by `KspCorpus`, never
hardcoded). Rerun: `dotnet test tests/Periapsis.Data.Tests --filter HarvestingCensus208Tests --logger "console;verbosity=detailed"`.
**Deliberately not consulted:** the game's own loader, assemblies and decompiled source. Everything below is the
config text and its counts, so this stays a description of a data format, not of a program. Behaviour the configs
do not state is marked as absent.

Names such as `Ore`, `ElectricCharge`, `ModuleResourceHarvester` are data literals the loader must byte-match and
appear in backticks only. Bodies are given by role (`06-terminology.md` §3), with the literal in backticks.

## 1. Denominators

| Thing | Count |
|---|---|
| Parts loaded | 358 |
| Parts with `ModuleResourceHarvester` | **2** of 358 (`MiniDrill`, `RadialDrill`), 1 module each |
| Parts with `ModuleAnimationGroup` | **6** of 358, 1 module each (`ISRU`, `MiniDrill`, `OrbitalScanner`, `RadialDrill`, `SurveyScanner`, `groundAnchor`) |
| Parts with `ModuleResourceConverter` | **4** of 358: `FuelCell`, `FuelCellArray` (1 module each), `ISRU`, `MiniISRU` (4 each); 10 modules in all |
| Parts storing `Ore` (`RESOURCE` node) | **3** of 358 (`LargeTank`, `SmallTank`, `RadialOreTank`) |
| Resource-distribution nodes naming `Ore` | **3** (1 `GLOBAL_RESOURCE`, 2 `PLANETARY_RESOURCE`) `[C]`, all in `Ore.cfg` |
| `BIOME_RESOURCE` nodes | **0**, and no node of that name anywhere under `GameData` `[C]` (§5) |
| Stock craft parsed | 59 of 59 |
| Stock craft carrying a drill / processor module | **0** `[C]`; 1 craft carries `Ore` storage (9 `RESOURCE` blocks) |

## 2. Surface drills — `ModuleResourceHarvester` `[C]`

Both drill parts also carry `ModuleAnimationGroup`, `ModuleCoreHeat`, `ModuleOverheatDisplay`, `ModuleAsteroidDrill`,
`ModuleCometDrill` and `ModuleCargoPart`. Neither has a `RESOURCE` node of its own (no storage). The asteroid and comet
drill modules are out of scope here.

Key presence over the 2 modules: `name`, `HarvesterType`, `Efficiency`, `ResourceName`, `ConverterName`,
`StartActionName`, `StopActionName`, `ToggleActionName`, `ImpactTransform`, `ImpactRange`, `AutoShutdown`,
`EfficiencyBonus`, `GeneratesHeat`, `UseSpecialistBonus`, `SpecialistEfficiencyFactor`, `SpecialistBonusBase`,
`UseSpecialistHeatBonus`, `SpecialistHeatFactor`, `ExperienceEffect` = 2/2 each; `HarvestThreshold` = 1/2 (`MiniDrill`
only). Nodes: one `INPUT_RESOURCE`, one `TemperatureModifier`, one `ThermalEfficiency`. **No `OUTPUT_RESOURCE` node on
either** (the output is the `ResourceName` key) `[C]`.

| Key | `MiniDrill` | `RadialDrill` |
|---|---|---|
| `HarvesterType` | `0` | `0` |
| `Efficiency` | `0.3` | `1.5` |
| `ResourceName` | `Ore` | `Ore` |
| `ImpactTransform` | `ImpactTransform` | `ImpactTransform` |
| `ImpactRange` | `1.08` | `5.42` |
| `AutoShutdown` | `true` | `true` |
| `EfficiencyBonus` | `1` (stated twice in the node) | `1` |
| `GeneratesHeat` | `true` | `true` |
| `INPUT_RESOURCE` | `ElectricCharge`, `Ratio = 3` | `ElectricCharge`, `Ratio = 15` |
| `HarvestThreshold` | `0.025` | absent |
| `UseSpecialistBonus` / `SpecialistEfficiencyFactor` / `SpecialistBonusBase` | `true` / `0.2` / `0.05` | same |
| `UseSpecialistHeatBonus` / `SpecialistHeatFactor` / `ExperienceEffect` | `true` / `0.1` / `DrillSkill` | same |
| `ConverterName` / `StartActionName` / `StopActionName` / `ToggleActionName` | `#autoLOC_502038` / `_502039` / `_502040` / `_502041` = `Surface Harvester` / `Start Surface Harvester` / `Stop Surface Harvester` / `Toggle Surface Harvester` | same |

`TemperatureModifier` (`key = temperature value 0 0`): `MiniDrill` 0→10000, 250→5000, 500→2500, 750→250, 1000→0;
`RadialDrill` 0→10000, 250→7500, 500→5000, 750→500, 1000→0.
`ThermalEfficiency` (both parts, identical): 0→0.1, 250→0.1, 500→1, 750→0.1, 1000→0. Its maximum is **1** at 500 `[C]`.

`ModuleCoreHeat` on the drills: `CoreTempGoal = 500`, `CoreToPartRatio = 0.1`, `CoreTempGoalAdjustment = 0`,
`CoreEnergyMultiplier = 0.1`, `HeatRadiantMultiplier = 0.25`, `CoolingRadiantMultiplier = 0`,
`HeatTransferMultiplier = 0`, `CoolantTransferMultiplier = 0.01`, `radiatorCoolingFactor = 1`,
`radiatorHeatingFactor = 0.05`, `MaxCalculationWarp = 1000`, `CoreShutdownTemp = 1000`; `MaxCoolant` 50
(`MiniDrill`) and 100 (`RadialDrill`). `ModuleOverheatDisplay` has only `name`.

What the config does **not** say `[C]` (absent from all 2 modules): any output ratio (so no per-second output rate
beyond `Efficiency`), any `FlowMode`, `FillAmount`, `DumpExcess`, any key naming a required deploy state, or a
"must be landed" key. Those conditions are not data.

## 3. Animation groups — `ModuleAnimationGroup` `[C]`

6 modules over 6 parts. Key presence (modules): `name` 6, `deployAnimationName` 6, `activeAnimationName` 5,
`deployActionName` 5, `retractActionName` 5, `toggleActionName` 5, `moduleType` 5, `autoDeploy` 1,
`suppressActionsEvents` 1, `displayActions` 1, `stopActiveAnimIfDisabled` 1, `deployEffectName` 1, `retractEffectName` 1,
`realTimeAnimation` 1.

| Part | `deployAnimationName` | `activeAnimationName` | Other keys | Drag-cube labels (face area each) |
|---|---|---|---|---|
| `MiniDrill` | `Deploy` | `Drill` | `moduleType` = `Drill` | `DEPLOY_A`, `DEPLOY_B`, `ACTIVE_A`, `ACTIVE_B` (all 2.3724) |
| `RadialDrill` | `Drill_Deploy` | `Drill_Running` | `moduleType` = `Drill` | `DEPLOY_A`, `DEPLOY_B`, `ACTIVE_A`, `ACTIVE_B` (all 10.5806) |
| `ISRU` | *(empty)* | `ProcessorLarge_running` | `autoDeploy = true`, `moduleType` = `Converter` | `ACTIVE_A`, `ACTIVE_B` (36.2120); **no** `DEPLOY_*` |
| `OrbitalScanner` | *(empty)* | `miniscanner` | `moduleType` = `Scanner`; `deployActionName`/`retractActionName` stated twice (`Activate`/`Deactivate`, then `Deploy <<1>>`/`Retract <<1>>`) | `ACTIVE_A`, `ACTIVE_B` (3.3678) |
| `SurveyScanner` | `deploy` | *(empty)* | `moduleType` = `Scanner` | `DEPLOY_A`, `DEPLOY_B` (9.3256) |
| `groundAnchor` | `Deploy` | absent | `suppressActionsEvents = true`, `displayActions = false`, `stopActiveAnimIfDisabled = true`, `deployEffectName = Deploy`, `retractEffectName = Retract`, `realTimeAnimation = false` | `DEPLOY_A` 1.2348, `DEPLOY_B` 1.2336 |

Action names (`en-us`): `deployActionName` = `Deploy <<1>>`, `retractActionName` = `Retract <<1>>`, `toggleActionName` =
`Toggle <<1>>` on every part that has them; `<<1>>` takes the part's `moduleType` string (`Drill`, `Converter`,
`Scanner`). `[C]` for the counts; that `<<1>>` is the `moduleType` is `[P]` (it is the only string the module carries).

Facts that matter to the drills `[C]`: the deploy and the active animations are two clips; the drag-cube set carries a
`DEPLOY_*` cube **and** an `ACTIVE_*` cube for each drill. The two cubes of a part have identical total face area on both
drills (the cubes differ in shape, not in total area). Whether the drill stays deployed while running is not stated by
the data `[H]`. `ISRU` has no deploy clip (`deployAnimationName` empty) but `autoDeploy = true`: its only clip is the
running animation. `MiniISRU` has **no** `ModuleAnimationGroup`.

Plan 193's deploy machinery already reads `ModuleAnimateGeneric`; this module's keys are a different shape
(`deployAnimationName`/`activeAnimationName` rather than `animationName`/`startEventGUIName`).

## 4. Converters — `ModuleResourceConverter` `[C]`

4 parts, 10 modules. Key presence (modules): `name`, `ConverterName`, `StartActionName`, `StopActionName`,
`AutoShutdown`, `GeneratesHeat`, `UseSpecialistBonus` = 10 each; `ToggleActionName` 2 (fuel cells), `FillAmount` 2
(fuel cells); `DefaultShutoffTemp`, `EfficiencyBonus`, `ExperienceEffect`, `SpecialistBonusBase`,
`SpecialistEfficiencyFactor`, `SpecialistHeatFactor`, `UseSpecialistHeatBonus` 8 each (ore processors);
`resourceOutputName` 8 (ore processors).

### 4.1 Fuel cells (already read, plan 195) — 2 modules

Both: `FillAmount = 0.95`, `AutoShutdown = false`, `GeneratesHeat = false`, `UseSpecialistBonus = false`; no thermal keys.
Inputs `LiquidFuel` and `Oxidizer` with `FlowMode = STAGE_PRIORITY_FLOW`; output `ElectricCharge`, `DumpExcess = false`.

| Part | `LiquidFuel` | `Oxidizer` | `ElectricCharge` out |
|---|---|---|---|
| `FuelCell` | 0.0016875 | 0.0020625 | 1.5 |
| `FuelCellArray` | 0.02025 | 0.02475 | 18 |

### 4.2 Ore processors — 8 modules over 2 parts

Common to all 8: `AutoShutdown = true`, `GeneratesHeat = true`, `DefaultShutoffTemp = .8`, `UseSpecialistBonus = true`,
`SpecialistEfficiencyFactor = 0.2`, `SpecialistBonusBase = 0.05`, `UseSpecialistHeatBonus = true`,
`SpecialistHeatFactor = 0.1`, `ExperienceEffect = ConverterSkill`, `EfficiencyBonus = 1`. **`FillAmount` and
`ToggleActionName` are absent on all 8** `[C]`, so the fill ceiling the fuel cells state (0.95) has no stated value for
these (`[H]`: the same default). Every module has two inputs (`Ore` then `ElectricCharge`) and 1 or 2
outputs, all `DumpExcess = false`. `ElectricCharge` input never carries a `FlowMode`; `Ore` input and every non-charge
output carry `FlowMode = STAGE_PRIORITY_FLOW`, **except** `ISRU` module 1 (`Monoprop`) where
no `FlowMode` appears on `Ore` or on the output `[C]`.

`ConverterName` and its strings (`en-us`), then ratios per second:

| Part | idx | `ConverterName` | `Ore` in | `ElectricCharge` in | Outputs | Start / Stop action text |
|---|---|---|---|---|---|---|
| `ISRU` | 0 | `Lf+Ox` | 0.5 | 30 | `LiquidFuel` 0.45, `Oxidizer` 0.55 | `Start ISRU [Lf+Ox]` / `Stop ISRU [Lf+Ox]` |
| `ISRU` | 1 | `Monoprop` | 0.5 | 30 | `MonoPropellant` 1 | `... [Monoprop]` |
| `ISRU` | 2 | `LiquidFuel` | 0.45 | 30 | `LiquidFuel` 0.9 | `... [LqdFuel]` |
| `ISRU` | 3 | `Oxidizer` | 0.55 | 30 | `Oxidizer` 1.1 | `... [Ox]` |
| `MiniISRU` | 0 | `Lf+Ox` | 2.5 | 30 | `LiquidFuel` 0.225, `Oxidizer` 0.275 | `... [Lf+Ox]` |
| `MiniISRU` | 1 | `LiquidFuel` | 2.25 | 30 | `LiquidFuel` 0.45 | `... [LqdFuel]` |
| `MiniISRU` | 2 | `Oxidizer` | 2.75 | 30 | `Oxidizer` 0.55 | `... [Ox]` |
| `MiniISRU` | 3 | `MonoPropellant` | 2.5 | 30 | `MonoPropellant` 0.5 | `... [MonoProp]` |

The `ConverterName` strings are localisation tags (`#autoLOC_502026` `Lf+Ox`, `_502029` `Monoprop`, `_502032`
`LiquidFuel`, `_502035` `Oxidizer`, `_502045` `MonoPropellant`); `StartActionName`/`StopActionName` are `_502027/8`,
`_502030/1`, `_502033/4`, `_502036/7`, `_502046/7`. `resourceOutputName` tags `_8012033` `LF+Ox`, `_8012026` `Monoprop`,
`_8012032` `LqdFuel`, `_8012027` `Ox`. `ISRU` module names differ only by tag; module order is the order above `[C]`.

Derived arithmetic `[C]` (output per unit of `Ore`): `ISRU` `Lf+Ox` 0.9 `LiquidFuel` + 1.1 `Oxidizer`; its single-output
modules 2.0 each (`LiquidFuel` 0.9/0.45, `Oxidizer` 1.1/0.55, `MonoPropellant` 1/0.5). `MiniISRU` `Lf+Ox` 0.09 + 0.11;
its single-output modules 0.2 each (0.45/2.25, 0.55/2.75, 0.5/2.5). Every module draws 30 `ElectricCharge`/s.

Thermal keys on the processors `[C]`:

| Part | `TemperatureModifier` (temp -> value) | `ThermalEfficiency` (temp -> efficiency) | `ModuleCoreHeat` |
|---|---|---|---|
| `ISRU` | 0→100000, 750→50000, 1000→10000, 1250→500, 2000→50, 4000→0 | 0→0, 500→0.1, 1000→**1.0**, 1250→0.1, 3000→0 | `CoreTempGoal = 1000`, `HeatRadiantMultiplier = 0.05`, `CoreShutdownTemp = 4000`, `MaxCoolant = 200` |
| `MiniISRU` | 0→50000, 750→25000, 1000→5000, 1250→2500, 2000→2500, 4000→0 | 0→0, 500→0.9, 1000→**1.0**, 1250→0.9, 1500→0.5, 3000→0 | `CoreTempGoal = 1000`, `HeatRadiantMultiplier = 0.25`, `CoreShutdownTemp = 1500`, `MaxCoolant = 75` |

Other `ModuleCoreHeat` keys are the drills' values (§2). The maximum of every `ThermalEfficiency` curve is **1** `[C]`.
Some modules write the curve keys with two extra zero tangents (`key = t v 0 0`) and some without; the numbers are the same `[C]`.

### 4.3 A converter in stock craft but not in the parts catalogue

Stock craft carry 6 `ModuleResourceConverter` blocks: **5 on `FuelCell`**, **1 on `M3X_Reactor`**, a part name that
is not among the 358 loaded parts `[C]` (a part from another content folder; the catalogue here does not hold it).
Likewise 12 `ModuleCoreHeat` blocks (11 on `rtg`, 1 on `M3X_Reactor`) and 1 `ModuleOverheatDisplay`.

## 5. Where `Ore` is found — `Ore.cfg`

`GameData/Squad/Resources` holds 9 `.cfg` files: `CometDefs`, `FireworkFXDefinitions`, `Ore`, `Overlay`,
`ResourceDefaults`, `ResourcesGeneric`, `ScienceDefs`, `StoryDefs`, `TechTree`. Node names found there (counts): 
`GLOBAL_RESOURCE` 1 (+ child `Distribution` 1), `PLANETARY_RESOURCE` 2 (+ `Distribution` 2), `RESOURCE_CONFIGURATION` 1,
`RESOURCE_DEFINITION` 10 (each with one `RESOURCE_DRAIN_DEFINITION`), `RESOURCE_OVERLAY_CONFIGURATION_DOTS` /
`_LINES` / `_SOLID` 1 each. No other file under `GameData` contains `PLANETARY_RESOURCE`, `BIOME_RESOURCE` or
`RESOURCE_DEFINITION` `[C]`.

All `Ore` entries (verbatim, the whole of `Ore.cfg`'s distribution data) `[C]`:

| Node | `ResourceName` | `ResourceType` | `PlanetName` | `PresenceChance` | `MinAbundance` | `MaxAbundance` | `Variance` | `Dispersal` |
|---|---|---|---|---|---|---|---|---|
| `GLOBAL_RESOURCE` | `Ore` | 0 | *(none)* | 100 | 1 | 15 | 50 | 3 |
| `PLANETARY_RESOURCE` | `Ore` | 0 | `Sun` (the star) | 0 | 0 | 0 | 0 | 0 |
| `PLANETARY_RESOURCE` | `Ore` | 0 | `Jool` (the outer gas giant) | 0 | 0 | 0 | 0 | 0 |

Findings `[C]`: there is **no biome-level entry** for `Ore` and no `BIOME_RESOURCE` node anywhere; there is one
global distribution (min 1, max 15, variance 50, dispersal 3, presence 100) and exactly two per-body overrides, which
zero out the star and the outer gas giant. Every other body inherits the global entry. The data contains no field,
seed or map: the install describes the *distribution*, not a value for any place. Whether `Variance` is a percentage,
what `Dispersal` does and what `ResourceType = 0` selects are not stated in the data `[H]`; the units of the abundance
(percent of what) are likewise absent.

## 6. The `Ore` resource and the parts that store it

`RESOURCE_DEFINITION` for `Ore` (in `ResourcesGeneric.cfg`) `[C]`: `displayName = #autoLOC_501007` (`Ore`),
`abbreviation = #autoLOC_6002103` (`Ore`), `density = 0.010`, `unitCost = 0.02`, `flowMode = ALL_VESSEL`,
`transfer = PUMP`, `hsp = 1000`, `isTweakable = true`, `color = 1,0,1`, `volume = 5`; one `RESOURCE_DRAIN_DEFINITION`
(`isDrainable = true`, `showDrainFX = true`, `drainFXPriority = 9`, `drainForceISP = 5`,
`drainFXDefinition = particlesDraining`).

Parts with an `Ore` `RESOURCE` node (3 of 358) `[C]`:

| Part | `amount` | `maxAmount` |
|---|---|---|
| `SmallTank` | 0 | 300 |
| `RadialOreTank` | 0 | 75 |
| `LargeTank` | 0 | 1500 |

No other part stores `Ore`; the two processors and the two drills have no `RESOURCE` node.

## 7. Saved keys in stock `.craft` files

59 of 59 craft parsed; counts are module blocks `[C]`.

- `ModuleResourceHarvester`: **0 blocks**. No stock craft has a drill, so the saved form of a drill is not observed.
- `ModuleAnimationGroup`: **3 blocks** (`OrbitalScanner` 2, `SurveyScanner` 1). Keys, each on all 3: `name`
  (`ModuleAnimationGroup`), `isEnabled` (`True`), `stagingEnabled` (`True`), `_isActive` (`False`), `isDeployed`
  (`False` x2, `True` x1).
- `ModuleResourceConverter`: **6 blocks** (`FuelCell` 5, `M3X_Reactor` 1). Keys, each on all 6: `name`, `isEnabled`
  (`True`), `stagingEnabled` (`True`), `IsActivated` (`False`), `EfficiencyBonus` (`1`), `lastUpdateTime` (`0`). No
  ore-processor block exists. The converter is distinguished only by module order on the part (no name key) `[P]`.
- `ModuleCoreHeat`: 12 blocks: `name`, `isEnabled`, `stagingEnabled`, `CoreThermalEnergy` (`0`),
  `CoreTempGoalAdjustment` (`0`), `lastUpdateTime` (`0`).
- `ModuleOverheatDisplay`: 1 block: `name`, `isEnabled`, `stagingEnabled`.
- `RESOURCE` `Ore`: 9 blocks in 1 craft.

## 8. Open and `[H]`

1. How a distribution becomes an abundance at a position (the original draws from a seeded field this install does
   not contain). Not derivable from the data `[H]`.
2. `FillAmount` default for the processors (absent on all 8 modules) `[H]`.
3. Whether a drill's running requires its animation group deployed, and landed state: not data `[H]`.
4. Unit and meaning of `Efficiency` (0.3 / 1.5), `Variance`, `Dispersal`, `HarvestThreshold`, `ImpactRange`: stated as
   numbers only `[H]`.
5. Saved form of a drill and an ore processor: unobserved in stock craft (§7).

## 9. Corpus claim

Over the 358-part catalogue and 59 craft: every `ModuleResourceHarvester` (2), `ModuleAnimationGroup` (6) and
`ModuleResourceConverter` (10) module is listed above with every key; every `Ore` distribution node (3) and every
`Ore`-storing part (3) is listed; every localisation tag the modules use (56) resolved in `en-us` (56 of 56). The gaps in §8 are
things the data does not state, not constructs left unread.

## 10. Core heat (plan 394) `[H]`

What the data gives `[C]`: each drill and processor part has a `ModuleCoreHeat` with `CoreTempGoal` (500 K on both drills, 1000 K on
both processors) and `CoreShutdownTemp` (1000 K drills, 4000 K `ISRU`, 1500 K `MiniISRU`), and each module a `ThermalEfficiency`
curve (§2, §4.2) whose maximum is 1. The reader is `CoreHeatData` and the curves are on the converter and harvester entries
(test `CoreHeat394DataTests`, 10 of 10 drill and processor modules, 4 of 4 parts).

What the install does not give, chosen here `[H]` (a reading of a running drill's core temperature against time would replace them):

1. The core relaxes exponentially, 20 s time constant toward `max(goal, part temperature)` while a module of the part runs, 60 s toward
   the part's temperature otherwise (`CoreHeatModel.WarmSeconds`, `CoolSeconds`).
2. Efficiency = the module's curve (Hermite, automatic tangents, clamped to 0..1) at the core temperature. It scales what a module
   **makes** and not what it takes, so a cold ore processor draws its full charge and ore for a fraction of the fuel.
3. A core at or above `CoreShutdownTemp` runs nothing until it has cooled below it.
4. Not modelled: heat passing from the core into the part (`CoreToPartRatio`, `HeatRadiantMultiplier`), `TemperatureModifier`,
   `MaxCoolant`; the core temperature is not saved.
