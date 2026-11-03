# Resource Harvesting Data — surface drills, ore processors, animation groups, where `Ore` is found

**Status:** draft 2 (2026-11-02; draft 1 2026-10-13, plan 208 M1; §6.2 and the §10 note added 2026-11-02). Census only: this document states what the shipped configs say. The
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

### 6.2 Rock drill modules: `ModuleAsteroidDrill` and `ModuleCometDrill` (2026-11-02)

Each stock drill carries one `ModuleAsteroidDrill` and one `ModuleCometDrill` (§2 lists them). Values `[C]` from `MiniDrill.cfg` and `RadialDrill.cfg`; the asteroid and comet modules of a part have the same values for every key below.

| Key | `MiniDrill` | `RadialDrill` |
|---|---|---|
| `DirectAttach` | `false` | `false` |
| `PowerConsumption` | 0.3 | 1.5 |
| `Efficiency` | 1 | 5 |
| `ImpactRange` | 1.5 | 5 |
| `TemperatureModifier` | 0→10000, 250→5000, 500→2500, 750→250, 1000→0 | 0→10000, 250→7500, 500→5000, 750→500, 1000→0 |
| `ThermalEfficiency` | 0→0.1, 250→0.1, 500→1, 750→0.1, 1000→0 | same |

Ratios `[C]`: radial to mini is 5 on the rock drills' `PowerConsumption` (1.5 : 0.3) and `Efficiency` (5 : 1), on the surface harvester's `Efficiency` (1.5 : 0.3, §2) and on its `ElectricCharge` `Ratio` (15 : 3, §2). `ImpactRange` is not in that ratio (1.5 to 5 on the rock drills, 1.08 to 5.42 on the harvester). No rock-drill module carries `HarvestThreshold`; only the mini harvester does (§2, re-read 2026-11-02). `ModuleCoreHeat` values (`CoreTempGoal` 500, `CoreShutdownTemp` 1000, `MaxCoolant` 50 and 100) were re-read and are already in §2 and §12.1.

What the configs do not give for a rock drill, `[C]`: a rate per unit time. `PowerConsumption` is named as a charge rate, but nothing names an ore rate. *(2026-11-02, plan 1383: the community wiki gives it, `[P]`: `Efficiency` is the base rate in ore per second, 5.0 for the radial drill on an asteroid, and `PowerConsumption` 1.5 EC/s is a flat charge rate; §10.1. Plan 1385 the same day: the rock drill's ore is B x c x T x m like the surface drill's and its heat is the core's, both through the one shared harvester step; plan 1383 had left it at B x c with no T, m or heat.)* The remaining unsettled points are in the §10 note.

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

1. How a distribution becomes an abundance at a position. Not derivable from the data `[H]`; what the data does fix
   (the per-save `GameSeed`, percent display, threshold as a fraction) and what it does not is in §11, the readings
   that would settle it in `observations/QUEUE.md` Q-25-abundance. Periapsis uses an owner-designed seeded field meanwhile (§11.8, plan 684). *(Corrected 2026-10-27: this item said the
   install does not contain the seed. It does — every save with resource state stores one, §11.1; the earlier census
   read part configs and craft only, never `.sfs` files.)*
2. `FillAmount` default for the processors (absent on all 8 modules) `[H]`.
3. Whether a drill's running requires its animation group deployed, and landed state: not data `[H]`.
4. Unit and meaning of `Efficiency` (0.3 / 1.5), `Variance`, `Dispersal`: stated as numbers only `[H]`.
   `HarvestThreshold` (a fraction shown as percent) and `ImpactRange` (metres) are `[P]` in §11.3–11.4.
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

1. (Plan 394's two time constants, 20 s and 60 s, were replaced by a heat balance in plan 687: §12.7.)
2. Efficiency T = the module's curve (Hermite, automatic tangents, clamped to 0..1) at the core temperature. It scales what a module
   **makes**, so a cold ore processor draws its full charge and ore for a fraction of the fuel. *(Corrected 2026-11-02, plan 1383: for a
   surface **drill** the earlier reading, that T scales the ore only and the charge stays fixed, was a guess made when no source gave the
   rate. The wiki page on the drill gives ore = B x c x T x m and charge = config charge x T x m `[P]`, so a cold drill takes less charge
   too. Processors are not covered by that page and keep the earlier reading `[H]`.)* **m**, the best engineer aboard, is in §10.1.
   *(Corrected again 2026-11-02, plan 1386: the Convert-O-Tron 250 wiki page says an ore converter's effective rate, T x m, "affects energy, ore
   consumption, and fuel production" `[P]`, so a processor's inputs scale by T x m as well as its outputs. The reading above, outputs by T only, was
   a guess made with no source; it is replaced, §10.2.)*
3. A core at or above `CoreShutdownTemp` runs nothing until it has cooled below it.
4. Plan 687 now models the core-to-part flow (`CoreToPartRatio`), `TemperatureModifier`, `MaxCoolant`, radiators and the saved core
   (§12.7). Still not modelled: `HeatRadiantMultiplier`, `CoreTempGoalAdjustment`. Full key, radiator and saved-state census, and what the
   data does not give: §12.

### 10.1 Drill rate from the community wiki (2026-11-02, plan 1383) `[P]`

Source (secondary, owner-opened; not shipped data): https://wiki.kerbalspaceprogram.com/wiki/%27Drill-O-Matic%27_Mining_Excavator. This
settles points (a) and (b) of the note below as `[P]`, not `[C]`; Q-25-coreheat's rate reading would promote it.

- Ore per second = **B x c x T x m**. B is the base rate: the radial drill 1.5 ore/s on a planet or moon and 5.0 ore/s on an asteroid, i.e. the
  surface harvester's `Efficiency` (1.5) and the rock drill's `Efficiency` (5), so the config's `Efficiency` is B in ore per second. The mini
  drill uses its own config values. c is the local ore concentration (0..1), T the thermal efficiency of §10 (100 % at the 500 K optimum), m
  the engineer multiplier.
- **m** is the level of the highest-level engineer aboard (one engineer only counts; a seat in an external command seat counts): none 5 %,
  level 0 25 %, 1 45 %, 2 65 %, 3 85 %, 4 105 %, 5 125 %. Code: `DrillEngineer.Multiplier`.
- The drill window shows B x c as "Ore rate" and T x m as "X% load".
- Planetary charge = config charge x T x m (radial: 15 EC/s x T x m, 0.75 with no engineer to 18.75 with a level 5 at T = 1). Asteroid mode
  takes a flat 1.5 EC/s (the rock drill's `PowerConsumption`) while there is room for ore.
- Heat produced also scales with m, and the drill needs 100 kW of cooling and shuts down at 1000 K. The config says the same: `CoreTempGoal` 500,
  `CoreShutdownTemp` 1000, `MaxCoolant` 100 on `RadialDrill` (§12.1), so the 500 K optimum, the 1000 K shutdown and the 100 kW cooling cap are the
  install's `[C]` values and agree with the owner's reading of the wiki. (The wiki page itself could not be fetched by the agent that did plan 1385, behind a bot
  check; these three were checked against the config only, the m-scaling of heat is the owner's quote `[P]`.)
- **Plan 1385 (2026-11-02): one drill path.** The rock drill is the same part, the same module family and the same computation as the planetary one, not a second
  system. `ResourceConverterSystem`'s harvester step does B x c x T x m, the room limit and the charge limit for both; a rock drill is a `HarvesterRun` whose B is
  `ModuleAsteroidDrill.Efficiency` (5 / 1), c the rock's ore share, charge flat (`FlatCharge`), and whose ore comes from the rock (`HarvestSource`: the
  units above `massThreshold`, shared by every drill on that rock). `AsteroidDrillSystem` keeps only the adapter (`ToRun`) and the rock's book-keeping
  (`TakeFromRock`: mass falls toward the threshold, dry mass with it). The earlier reading (rock ore = B x c, no T, no m, and no core heat for a rock drill: the
  rock drill never entered `ApplyCoreHeat`) is replaced: rock ore = B x c x T x m, the rock drill heats the same core as the surface harvester and uses
  the same `ThermalEfficiency` curve, charge unchanged (flat 1.5 EC/s radial, 0.3 mini).
- Heat made scales with m (`CoreHeatModel.ModuleHeatKw` takes a load: 1 per running converter, m per running drill module, planetary or rock). Converters keep
  1 (plan 1386 relabels this `[P]`, was `[H]`: the converter wiki page says heat is "produced at a fixed rate of 200 kW per running conversion, regardless of engineer
  staffing"; `UseSpecialistHeatBonus` / `SpecialistHeatFactor = 0.1` are on those modules too, §12.3; nothing here uses them).
  Effect on the §12.7 balance below.
- The mini drill goes through the same path with its own config values (B 1 on rock, 0.3 on a surface; charge 0.3), no special case.

### 10.2 The engineer on ore converters (plan 1386, 2026-11-02) `[P]`

Source: https://wiki.kerbalspaceprogram.com/wiki/Convert-O-Tron_250 (owner-opened; the wiki blocks automated fetches). With no crew the nominal load of each recipe is
5 % of the listed rate; the highest-level engineer aboard sets it by the same table as the drill (§10.1: level 0 25 % up to level 5 125 %); one engineer serves
any number of converters. The effective rate (T x m) multiplies **every** input and output of the recipe: electric charge, ore, and the fuel made.
`ResourceConverterSystem.Step` takes `load = ConverterRun.Efficiency x ConverterRun.EngineerMultiplier` for both sides; the session gives m
(from the module's own keys, plan 1458: `SpecialistBonus`, base `SpecialistBonusBase` 0.05 plus `SpecialistEfficiencyFactor` 0.2 x (level + 1) of the best person aboard whose trait has the module's `ExperienceEffect`, in `Traits.cfg` the engineer's `ConverterSkill` and `DrillSkill`; the fuel cells say `UseSpecialistBonus = false` and get 1).
Check, large converter, three Lf+Ox recipes, level 5, T = 1: 3 x 30 x 1.25 = 112.5 EC/s, 3 x 0.45 x 1.25 = 1.6875 LF/s, 3 x 0.55 x 1.25 = 2.0625 Ox/s
(`ConverterEngineerTests`). A module with load 0 (T = 0) takes and makes nothing (the earlier reading still drew its full charge and ore).
Heat does **not** scale with m for a converter: the wiki gives 200 kW per running conversion whatever the staffing (the config's `MaxCoolant` 200, goal 1000 K
and shutdown 4000 K for the large converter are the install's values, §12.1), and the core load stays 1 per running conversion. The part window's
rates are T x m times the listed ones.

**Note, 2026-11-02: the drill rate per unit time is not in the data `[C]`** (confirmed by the rock-drill census of §6.2: no key gives ore per second, and `Efficiency` is unitless). Unsettled `[H]`: (a) ore per second, and whether `Efficiency` is that rate in ore units; (b) whether `ThermalEfficiency` multiplies the rate, or only the heat (its name says efficiency, and no key says what it multiplies); (c) whether `massThreshold` on the rock (`41-space-objects.md` §3.3, `mass` x (1 - ore share) on 3 of 4 saved rocks) stops the drill, and whether it is the same quantity as the surface harvester's `HarvestThreshold`; (d) the heat units (the modifier and the balance are read as watts and kW, §12.7). Owner drill test pending.

## 11. From distribution to abundance at a position (2026-10-27, Q-25-abundance)

**Derived from:** the bytes of every `.sfs` under the install's `saves/` (**75** files: 16 under `saves/scenarios`, 14
under `saves/training`, 45 in the owner's own careers, some modded, counted apart below), the `Missions` folder (1 file,
`steam_autocloud.vdf`, no save), every `.cfg` under `GameData` (`Squad`, `SquadExpansion`), a byte search of every file
under `GameData`, file names under `GameData`, and the `en-us` strings in `dictionary.cfg`. Read by throwaway scripts that
take the install path as an argument. No loader, assembly or decompiled source consulted.

**Summary: the install stores one integer seed per save and the distribution numbers. It stores no field, map, per-body
or per-biome value, and no rule that joins the seed and the numbers.**

### 11.1 The seed in saves `[C]`

Resource state in a save is one `SCENARIO` node, `name = ResourceScenario` (`scene = 7, 6, 5, 8`), with exactly one
child node `RESOURCE_SETTINGS`. Full key census, 58 of 58 nodes:

| Key | Present | Values |
|---|---|---|
| `GameSeed` | 58 of 58 | non-negative integers below 2^31; **15 distinct** |
| `MaxDeltaTime` | 58 of 58 | `21600` on all 58 |
| `ROCMissionSeed` | 45 of 58 | owner careers only; equal to `GameSeed` in 3 of 4 career lineages |

The node is in 11 of 16 stock scenarios, 2 of 14 training saves and 45 of 45 owner saves. Every save and backup of one
career carries the same `GameSeed` (16 of 16, 16 of 16, 12 of 12, 1 of 1 per lineage); two scenarios that are the
same flight at two moments share one, as do two training saves; every other scenario's differs. Nothing else is in
`ResourceScenario`: **no per-body, per-biome or per-position value, no survey state, no map** `[C]`. No key named for
a survey or resource scan appears elsewhere in the stock saves (searched by key name, so "nowhere" is `[P]`).

`GAME/PARAMETERS/DIFFICULTY/ResourceAbundance` is `1` in 63 of 63 saves that have it (the 12 without are training
saves) `[C]`: a game-wide multiplier with one observed value, its effect not measurable from data `[H]`.

Reading `[P]`: the abundance at a position is recomputed from (`GameSeed`, body, position, the `Distribution` numbers),
not stored. That `GameSeed` enters it at all is not shown by data; Q-25-abundance step A tests it.

### 11.2 Distribution nodes and `ResourceType` `[C]`

`GLOBAL_RESOURCE`, `PLANETARY_RESOURCE` and `BIOME_RESOURCE` occur, as bytes, in no file under `GameData` except
`Ore.cfg` (3 nodes, §5; bundles included in the search). `ResourceType` occurs in no other `.cfg`. The module
siblings: `HarvesterType = 0` on 2 of 2 `ModuleResourceHarvester`, `ScannerType = 0` on 2 of 2
`ModuleResourceScanner`. `0` is the only value observed for all three, so the data cannot say what others select
`[H]`. "0 = the surface/crust kind" is `[P]` from co-occurrence with ground drills; the surface module's text names
"soil, atmospheric, and oceanic" sampling (`#autoLOC_500677`), hinting at kinds stock data never uses `[H]`.

### 11.3 Units: percent on screen, fraction in the threshold `[P]`

- `MiniDrill` stores `HarvestThreshold = 0.025`; its description (`#autoLOC_500659`) says it suits concentrations above
  2.5 %. `RadialDrill` has no `HarvestThreshold` (1 of 2 drills carry it) `[C]`.
- Strings: `Resource Abundance: <<1>>%` (`#autoLOC_189847`), `Insufficient resource abundance - need at least <<1>>%`
  (`#autoLOC_6001069`), `insufficient abundance` (`#autoLOC_259819`) `[C]`.

So abundance is a fraction of 1 shown ×100 `[P]` (two independent texts agree; no reading has tested it).
`MinAbundance = 1` and `MaxAbundance = 15` are then most likely percent, 0.01–0.15 as fractions `[P]`: the 0.025
threshold falls inside that range, as a working drill threshold must. "Percent of what" is not stated `[H]`.
`Variance = 50` and `Dispersal = 3`: no key, comment or text names their meaning `[H]`.

Saved module values: `ModuleAnalysisResource` (4 blocks in 2 stock scenarios, all `resourceName = Ore`) saves
`abundance = 0` and `displayAbundance = 0` on 4 of 4 — the slot for a sampled value exists, no stock save holds a
nonzero one `[C]`. `ModuleAsteroidResource` (10 blocks) saves fractions (0.84 ×7, 1 ×3) but belongs to the asteroid
system, not the surface field.

### 11.4 Scanner and drill keys bearing on position `[C]`

| Module (part) | Keys |
|---|---|
| `ModuleResourceScanner` (`OrbitalScanner`) | `ScannerType = 0`, `ResourceName = Ore`, `MaxAbundanceAltitude = 500000`, `RequiresUnlock = true` |
| `ModuleResourceScanner` (`SurfaceScanner`) | `ScannerType = 0`, `ResourceName = Ore`, `MaxAbundanceAltitude = 1000`, `RequiresUnlock = false` |
| `ModuleOrbitalSurveyor` (`SurveyScanner`) | `ScanTime = 5`, `SciBonus = 10` |
| `ModuleBiomeScanner` / `ModuleAnalysisResource` (`SurfaceScanner`) | none / `resourceName = Ore` |
| `ModuleGPS` (both scanners) | none |
| `ModuleKerbNetAccess` (`OrbitalScanner`) | `DISPLAY_MODES/Mode = Resources,…`, `MinimumFoV 5`, `MaximumFoV 90`, `RequiresAnimation = True` |
| `ModuleResourceHarvester` (`MiniDrill` / `RadialDrill`) | `ImpactRange` 1.08 / 5.42, `Efficiency` 0.3 / 1.5, `HarvestThreshold` 0.025 / absent |

`MaxAbundanceAltitude` is metres by magnitude (500 km orbital, 1 km surface) `[P]` and bounds where a scanner reads,
not the field. `ImpactRange` sits beside `ImpactTransform` and is the ground-contact probe distance in metres `[P]`; it
does not enter the field. Stock saves hold these modules with `isEnabled`/`stagingEnabled` only (`ModuleResourceScanner`
10, `ModuleGPS` 10, `ModuleOrbitalSurveyor` 6, `ModuleBiomeScanner` 4 blocks): no stored reading. No stock save or
craft carries a `ModuleResourceHarvester` (0 of 75 saves, 0 of 59 craft).

What the strings say (descriptions of behaviour, `[P]`): an orbital survey needs a stable polar orbit in a band whose
bounds are filled at run time (`#autoLOC_6001056`); the narrow-band scanner reads "the spot directly below"
(`#autoLOC_500665`); landing a surface scanner enhances "data accuracy for a biome" (`#autoLOC_439019`). So **biomes
enter the knowledge model** (accuracy per biome); whether they enter the field itself is not stated `[H]`. Nothing in
the data ties abundance to altitude or latitude `[C]` (no key, no curve).

### 11.5 No stored map

`Overlay.cfg` holds three `RESOURCE_OVERLAY_CONFIGURATION_*` nodes (solid, lines, dots), each with `MapResolution = 256`
("should be power of 2"), `InterpolationLevel = 4`, `CapPixels = 32` ("to extrapolate polar caps"), `FilterMode`, and
opacity and contrast keys; `ResourceDefaults.cfg` picks one (`OverlayStyle = 1`). A resolution, an interpolation count
and polar-cap patching only make sense for a latitude–longitude raster **generated at run time** `[P]`. No file under
`GameData` is named for a resource map (file-name search, `[P]`); the matches are part icons, `Overlay.cfg`, and seven
`kspedia_resources*.ksp` bundles (`UnityFS`, engine 2019.2.2f1) whose payloads are not parsed (`08`). Those may hold
explanatory pictures or text — an open lead, not a map source.

### 11.6 Negative results (do not redo)

- No `BIOME_RESOURCE`, no other resource with a distribution (0 of the 9 other `RESOURCE_DEFINITION`s), no per-body
  override but the two of §5 — byte search of all of `GameData`.
- No per-body, per-biome or per-position resource value in any of 75 saves. 5 of 16 scenarios and 12 of 14 training
  saves have no `ResourceScenario` at all.
- No config giving a field's frequency, octave count or biome weighting; no texture named for resources.

### 11.7 What Periapsis must choose

Fixed by data, for a compatible save: the seed lives at `ResourceScenario/RESOURCE_SETTINGS/GameSeed`, an integer per
game `[C]`; a body with `PresenceChance = 0` and `MaxAbundance = 0` has none anywhere `[C]`; values plausibly span
1–15 % `[P]`; a drill with a `HarvestThreshold` refuses below it `[P]`. Not in the data `[H]`, so an owner design
choice unless Q-25-abundance settles it: the noise function, what `Variance` and `Dispersal` do, whether biomes
modulate the field, whether the seed enters it, and the difficulty multiplier's effect.

### 11.8 What Periapsis does (plan 684, 2026-10-27): an owner design `[H]`

**Everything in this section is the owner's design choice, not a reading of the original. Refit it from the Q-25-abundance readings when they exist.**
The tuning numbers are in one place, `ResourceAbundanceField.Design` (`sim/Resources/ResourceAbundanceField.cs`).

From the data (§11.7): the seed is `SCENARIO ResourceScenario / RESOURCE_SETTINGS / GameSeed` (read from a save, a random one written for a new
game; `MaxDeltaTime = 21600`, `ROCMissionSeed` and any other key round-trip because the node is kept whole); `PresenceChance = 0` or
`MaxAbundance = 0` means none anywhere on that body; values lie in `MinAbundance`..`MaxAbundance` percent, stored as a fraction and shown x100.

Our design: the value at a point is smooth three-dimensional value noise on the body-fixed unit vector (no seam at the poles or the date line), three
octaves, deterministic for (seed, body, resource, position). `Dispersal` is the lattice frequency (`max(0.5, Dispersal)` cells per radius), `Variance` the share of
the Min..Max span used (50 = all, 0 = the midpoint, more saturates), `PresenceChance` under 100 one roll per (seed, body, resource). No biome or altitude term.
The difficulty `ResourceAbundance` multiplies the result `[H]` (`GameDifficulty.ResourceAbundance`, default 1). A drill reads the value at its
vessel's position when a run is stepped (cached while the vessel sits still) and makes nothing below its `HarvestThreshold`; switching it on there posts
`#autoLOC_6001069`.

### 11.9 The scanners and the overlay (plan 685, 2026-10-27)

From the install's keys `[C]`/`[P]` (§11.4, §11.5): `ModuleOrbitalSurveyor` (the survey scanner: `ScanTime = 5`, `SciBonus = 10`); `ModuleResourceScanner` with
`RequiresUnlock = true` and `MaxAbundanceAltitude = 500000` (the narrow-band scanner, "limited to the spot directly below"); `RequiresUnlock = false` and
`MaxAbundanceAltitude = 1000` (the surface scanner); `Overlay.cfg` `MapResolution = 256`, `InterpolationLevel = 4`, `CapPixels = 32`; the survey text
`#autoLOC_6001056` ("a stable polar orbit between <<1>> km and <<2>> km", used with our band). The surveyor's `ScanTime` and `SciBonus` are read and not used `[H]`.

What we built `[H]` (the rest is not in the data): an orbital survey (the part's "Perform orbital survey" action) of the body a vessel orbits needs a closed orbit within
10 degrees of polar whose whole path lies between the band's floor (the atmosphere top, at least 10 km) and the largest scanner `MaxAbundanceAltitude` (500 km)
(`OrbitalSurveyRules`); it completes at once and is saved per body and resource as a `SURVEY` child (`body`, `resource`) of the `ResourceScenario` node, so it
round-trips with the seed and a save from the original keeps its keys. A surveyed body gets an overlay in the map: the field sampled on a 256 x 128 raster
(`MapResolution` wide, 2:1; laid out like the colour and elevation maps), filtered by the GPU (our reading of `InterpolationLevel`; the field is seamless over
the poles so `CapPixels` is not needed), drawn blue (the distribution's minimum) through green to red (its maximum) on a slightly larger unlit sphere, switched by a
button that names the scale. The narrow-band scanner reads the value below as a percent up to its altitude once the body is surveyed; the surface scanner reads the
exact local value when landed. The original's accuracy-per-biome text (`#autoLOC_439019`) is not modelled: the field has no biome term.

**Plan 689 (owner observations, 2026-10-27).** The overlay is not a new button: it is a row of the rail's Overlays tool (the network's mode is another; a new overlay is one
`OverlayRegistry.Register`), with a scale legend at the top centre while it is on. Owner observation: the original draws the abundance in stripes, bands with gaps between
them, and the bands are themselves somewhat transparent, so terrain shows both in the gaps and through the colour. Ours: a shader over the raster, diagonal screen-space stripes
(`MapView.AbundanceStripePeriod` 14 px, `AbundanceStripeDuty` 0.55) at `AbundanceBandOpacity` 0.3 (plan 692; it was 0.55) on top of the ramp's own alpha. The pattern and its exact numbers are `[H]`
(only "stripes, see-through" is the owner's observation). **Plan 692:** the blend is in linear light, so over dark terrain 0.55 made an opaque-looking stripe (a sea pixel 12,33,60 became
44,130,84); the gaps were measured pixel-identical to the view without the overlay, so the overlay sphere does not hide or darken anything (unshaded, no depth write). The dark body of
plan 689's shot was the night side: the harness now looks from the sun's side. The tracking station has no rail: its right-hand column starts with the same Overlays panel.

### 11.10 What is still open

Whether the original's overlay and survey progress match this (the survey's duration, the "polar" and band limits, the colour scale): needs shipped-game readings.
The narrow-band scanner's own readout in the original (a KerbNet window) is not built; the part window row stands for it.

## 12. Core heat and radiators: full census (2026-10-27, Q-25-coreheat)

**Derived from:** every `.cfg` under `GameData` (`Squad`, `SquadExpansion`), the `en-us` strings in `dictionary.cfg`,
`Physics.cfg`, and every `.sfs` and `.craft` in the install (**295** files), read by throwaway scripts taking the
install path as an argument. No loader, assembly or decompiled source consulted. This extends §10; §10's `[H]` rules
stand until Q-25-coreheat is run.

**Summary: the data fixes every key and curve, the on-screen units (K, kW, %) and one saved energy number per core.
It does not fix the time constants, the core's heat capacity, or how energy moves core → part → radiator.**

### 12.1 `ModuleCoreHeat` key census `[C]`

5 parts carry it (5 of 358, one block each); all 5 blocks have the same 14 scalar keys:

| Key | `rtg` | `MiniDrill` | `RadialDrill` | `MiniISRU` | `ISRU` |
|---|---|---|---|---|---|
| `CoreTempGoal` | 350 | 500 | 500 | 1000 | 1000 |
| `CoreShutdownTemp` | 10000 | 1000 | 1000 | 1500 | 4000 |
| `CoreToPartRatio` | 0.1 | 0.1 | 0.1 | 0.1 | 0.1 |
| `CoreTempGoalAdjustment` | 0 | 0 | 0 | 0 | 0 |
| `CoreEnergyMultiplier` | 0.01 | 0.1 | 0.1 | 0.1 | 0.1 |
| `HeatRadiantMultiplier` | 0.01 | 0.25 | 0.25 | 0.25 | 0.05 |
| `CoolingRadiantMultiplier` | 0 | 0 | 0 | 0 | 0 |
| `HeatTransferMultiplier` | 0 | 0 | 0 | 0 | 0 |
| `CoolantTransferMultiplier` | 0 | 0.01 | 0.01 | 0.01 | 0.01 |
| `radiatorCoolingFactor` | 0 | 1 | 1 | 1 | 1 |
| `radiatorHeatingFactor` | 0 | 0.05 | 0.05 | 0.05 | 0.05 |
| `MaxCalculationWarp` | 1000 | 1000 | 1000 | 1000 | 1000 |
| `MaxCoolant` | 0 | 50 | 100 | 75 | 200 |
| curve | `PassiveEnergy` 0→25000, 200→10000, 250→50, 300→25, 350→0 | — | — | — | — |

Part fields beside it: `mass` 0.08 / 0.25 / 1.25 / 1.25 / 4.25 t; `maxTemp` 1200 / 2000 ×4; none of the 5 sets
`thermalMassModifier` or `heatConductivity`. `Physics.cfg`: `standardSpecificHeatCapacity = 800` ("kJ / tonne-K").

Negative results `[C]`: **no `TemperatureModifier` or `ThermalEfficiency` curve inside any `ModuleCoreHeat`** — both
live on the converter/harvester modules (§12.3). No key is named for a time constant, a core heat capacity or a warm-up
rate. Only `rtg` has `PassiveEnergy`. `M3X_Reactor` (one craft block, §4.3) has no config in the install; its keys
are unknown.

### 12.2 Radiator modules `[C]`

6 parts. Every `ModuleActiveRadiator` has `overcoolFactor = 0.25`, `isCoreRadiator = true` and one `RESOURCE`
`ElectricCharge` node:

| Part | `maxEnergyTransfer` | EC `rate` | `parentCoolingOnly` | `ModuleDeployableRadiator` | `mass` t |
|---|---|---|---|---|---|
| `foldingRadSmall` | 2500 | 0.025 | absent | yes | 0.05 |
| `foldingRadMed` | 12500 | 0.125 | absent | yes | 0.25 |
| `foldingRadLarge` | 50000 | 0.5 | absent | yes | 1.0 |
| `radPanelSm` | 2500 | 0.025 | true | no | 0.01 |
| `radPanelEdge` | 7500 | 0.025 | true | no | 0.03 |
| `radPanelLg` | 10000 | 0.025 | true | no | 0.05 |

All six: `maxTemp = 2500`, `emissiveConstant = 0.90`, `heatConductivity = 0.001` (config comment: built-in
insulators), `skinInternalConductionMult = 2000`; `thermalMassModifier` 2.5 (folding) / 5 (panels). On the 3 folding
parts EC `rate` / `maxEnergyTransfer` = 1/100000; the panels do not follow it. `ModuleDeployableRadiator` carries the
solar-panel tracking keys (`pivotName`, `raycastTransformName`, `trackingSpeed = 0.1`, `windResistance = 2.5`,
`retractable = true`). `isCoreRadiator = false` and `parentCoolingOnly = false` never occur, so those cases are unobserved.

Saved form: 24 `ModuleActiveRadiator` blocks (`IsCooling` `False` ×23, `True` ×1) and 2 `ModuleDeployableRadiator`
blocks (`deployState = RETRACTED`, `storedAnimationTime`, `storedAnimationSpeed`, `currentRotation`) in 2 `.sfs` files.
No saved energy or temperature key on a radiator.

### 12.3 Converter and harvester curves `[C]`

All 14 heat-generating modules (`ISRU` 4, `MiniISRU` 4, and on each drill the harvester, asteroid drill and comet drill)
have `GeneratesHeat = true`, `UseSpecialistHeatBonus = true`, `SpecialistHeatFactor = 0.1`, `TemperatureModifier` and
`ThermalEfficiency`; the 8 processor modules also have `DefaultShutoffTemp = .8`. The 2 `FuelCell` converters have
`GeneratesHeat = false` and neither curve. Curves are identical on every module of a part:

| Part | `TemperatureModifier` | `ThermalEfficiency` |
|---|---|---|
| `MiniDrill` | 0→10000, 250→5000, 500→2500, 750→250, 1000→0 | 0→0.1, 250→0.1, 500→1, 750→0.1, 1000→0 |
| `RadialDrill` | 0→10000, 250→7500, 500→5000, 750→500, 1000→0 | as `MiniDrill` |
| `MiniISRU`, `ISRU` | §4.2 table | §4.2 table |

Readings `[P]`: each `ThermalEfficiency` peaks at 1 exactly at its part's `CoreTempGoal` (500 / 1000). Each
`TemperatureModifier` falls monotonically and reaches 0 at a temperature ≥ `CoreShutdownTemp`. That is the shape of a
heat input that is large while the core is cold and vanishes when it is hot: the module's heat output against core
temperature. That it is a power in kW is suggested only by magnitude and by `Req'd cooling: <<1>>kW` `[H]`.
`DefaultShutoffTemp = .8` reads as a fraction (of `CoreShutdownTemp`?) `[H]`.

### 12.4 What the on-screen text says (strings `[C]`, mapping to keys `[P]`/`[H]`)

| Tag | Text | Likely key |
|---|---|---|
| `#autoLOC_205093` | `Optimum Temp: <<1>>K` | `CoreTempGoal` `[P]` |
| `#autoLOC_205094` | `Shutdown Temp: <<1>>K` | `CoreShutdownTemp` `[P]` |
| `#autoLOC_205095` | `Insulation: <<1>>%` | `CoreToPartRatio` (0.1 → 10 %?) or `HeatRadiantMultiplier` `[H]` |
| `#autoLOC_205100` | `Req'd cooling: <<1>>kW` | `TemperatureModifier` at the goal `[H]` |
| `#autoLOC_205103` | `Max Cooling: <<1>>kW` | radiator capacity reaching the core `[H]` |
| `#autoLOC_232038` | `Core Heat xFer: <<1>>kW` | `maxEnergyTransfer`; scale unknown (2500 → 2.5 kW if ÷1000) `[H]` |
| `#autoLOC_232057`, `232060` | `Max Cooling: <<1>>kW`, `Transfer Rate: <<1>>%` | radiator part cooling `[H]` |
| `#autoLOC_232065` | `Cools up to <<1>>x part temp.` | `overcoolFactor` `[P]` |
| `#autoLOC_232067`, `232071` | `Active cooling for all parts`, `- Cools only nearby parts.` | `parentCoolingOnly` absent / true `[P]` |
| `#autoLOC_204715` | `Core Overheating - shutting down` | `CoreShutdownTemp` reached `[P]` |

Displayed units are kelvin for temperatures and kW for heat flows `[C]`. The drill and processor descriptions
(`#autoLOC_500653`, `500659`, `500662`, `500668`) say they "operate best at their ideal operating temperatures", shut
down automatically on overheating, and that radiators help — qualitative only.

### 12.5 Saved core state `[C]`

39 `ModuleCoreHeat` blocks in 295 files (21 in 10 `.craft`, 18 in 3 `.sfs`). Keys on 39 of 39: `name`, `isEnabled`,
`stagingEnabled`, `CoreThermalEnergy`, `CoreTempGoalAdjustment`, `lastUpdateTime`. `CoreTempGoalAdjustment = 0` on 39
of 39; on `.craft` all three values are 0. **All 18 `.sfs` blocks belong to `rtg`; 0 of 75 saves hold a drill or
processor core**, so no pair of saves of a running drill or processor exists.

`.sfs` values: `lastUpdateTime` equals the save's `UT` on 10 of 18 and is earlier (by 595–11517 s) on 8, those on
other vessels than the active one `[P]`. `CoreThermalEnergy` is **15848.53 ± 0.01** on 11 of 18 and 15852.23–.24 on 3,
across three unrelated scenarios whose part `temp` spans 203–311 K: the core value does not follow the part temperature
`[C]`. The other 4: 24884.81 ×2 (part 95 K) and 392277.15 ×2 (part 203 K).

Arithmetic, not evidence `[H]`: `rtg` thermal mass by `Physics.cfg` is 0.08 × 800 = 64 kJ/K, and 15848.53 / 64 =
247.6 K, on the knee of `PassiveEnergy` (250 → 50). That would make energy = core temperature × part thermal mass and
the core a steady 248 K. It gives 389 K and 6129 K for the other two values; the second is unexplained, as is why a
350 K goal sits above the steady value. One part type and one hypothesis do not fix a heat capacity.

### 12.6 Not in the data

1. Time constants of warm-up and cool-down, and the core's heat capacity (§12.5 is one hypothesis on one part).
2. How `TemperatureModifier`, `CoreEnergyMultiplier`, `HeatRadiantMultiplier`, `CoreToPartRatio`,
   `CoolantTransferMultiplier`, `radiatorCoolingFactor`, `radiatorHeatingFactor` and `MaxCoolant` combine.
3. The scale of `maxEnergyTransfer` against the kW shown; what `CoreTempGoalAdjustment` and `MaxCalculationWarp` do.
4. Whether a radiator draws `ElectricCharge` while it has nothing to cool.

Q-25-coreheat (`observations/QUEUE.md`) is the reading that replaces the `[H]` numbers of §12.7.

### 12.7 What the engine does with it (plan 687) `[H]` except where it reads a key

Every key and curve of §12.1 to §12.3 is read from the install (`CoreHeatData`, `CoreRadiatorData`); the numbers below are the engine's `[H]`, all in
`CoreHeatModel`, none per part.

1. Heat capacity: the saved energy is temperature times the part's mass times 800 (`standardSpecificHeatCapacity`), the one convention §12.5 supports;
   the core's own temperature moves against 1 % of that (`CoreShareOfPartCapacity`), which warms a mini drill from 300 K in about two minutes.
2. Units: `TemperatureModifier`, `PassiveEnergy` and `maxEnergyTransfer` are read as watts (x 0.001 = kW), the scale where the mini drill's modifier at its
   goal (2500) equals the smallest radiator's transfer (2500, 2.5 kW).
3. Balance in kW into the core: modifier of every running module + passive (`PassiveEnergy` x `CoreEnergyMultiplier`) - flow to the part
   (`CoreToPartRatio` x 0.01 kW/K x temperature difference) - radiators.
4. A radiator takes nothing at or below its target (goal while a module runs, part temperature while idle) and its full transfer at `overcoolFactor` x goal
   above it, linearly between; all radiators of a core together at most `MaxCoolant` (kW); a radiator's transfer is shared by the cores it serves
   (`parentCoolingOnly`: the cores attached to it; otherwise every core with a `MaxCoolant` above 0). A folding radiator must be deployed; a broken
   radiator or an empty electric pool cools nothing. The radiators' electric draw stays the constant line of plan 394 (§12.6 item 4 is unobserved).
5. Result for a mini drill: with a 12.5 kW radiator the core settles about 20 K above its goal (efficiency above 0.85); with none it settles near
   730 K (efficiency below 0.2). Shutdown at `CoreShutdownTemp` ends the module until the core is below it, with `Core Overheating - shutting down`; the
   install's curves go to 0 heat at the shutdown temperature of a drill, so only an externally heated core (or the mini processor, whose modifier stays
   at 2500 up to 2000 K) reaches it.
5a. *(Plan 1385, 2026-11-02 [P]/[H].)* Item 5's numbers were fitted with every running module weighing 1. A drill's heat now weighs m (best engineer aboard,
   none 0.05, level 4 1.05, level 5 1.25), so the fit above stands for m = 1 only. The core's goal, shutdown and `MaxCoolant` are unchanged; the heat the
   modifier curve gives is multiplied. Consequences, measured in `DrillEngineerTests` (a mini-drill core, no radiator, 6000 s): the core settles in order
   with no engineer < m = 1 < level 5, and with **no engineer** (m = 0.05) it settles between 400 and 500 K, well under the 730 K of m = 1, so a drill
   flown without an engineer neither overheats nor needs a radiator but digs at 5 % x T. With a level 5 engineer (m = 1.25) the heat at the goal is 1.25 times the curve's (a mini drill 3.1 kW instead of 2.5), so it needs more cooling. The one engineer level whose weight is nearest 1 is level 4 (1.05); the
   flight tests of §10 fly at that level (`DemoFreePlaySession.EngineerLevelOverride`). Nothing was re-fitted: no constant of `CoreHeatModel` changed,
   and no reading exists to fit against (Q-25-coreheat), so the unchanged constants stay `[H]`.
6. Saved as `PERIAPSIS_CORE_ENERGY` (part id = kJ), the original's `CoreThermalEnergy`; an original save's RTG value (about 15848) reads as 248 K.
7. Not modelled: the heat that leaves the core does not warm the part's own temperature (under 1 kW), `CoreTempGoalAdjustment`,
   `MaxCalculationWarp`, `HeatRadiantMultiplier`, `radiatorCoolingFactor`, `radiatorHeatingFactor`, `DefaultShutoffTemp`.
