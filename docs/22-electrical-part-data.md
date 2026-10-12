# Electrical Part Data — generation, storage and draw of electric charge

**Status:** draft 1 (2026-10-07, plan 076 Block A). Derived from the bytes of the shipped part configs in the
reference install's `GameData`, read by `docs/analysis-tools/ecmodulecensus.py` (corpus path as its argument).
Denominators are **live** `PART` nodes: **489**. A further 76 `PART` nodes under `zDeprecated` are counted
separately and excluded. ModuleManager patch nodes are not parts and are ignored. Behaviour the configs do not
state (how draw scales with use, what happens at zero charge) is out of scope here. Where plan 076 needs it, it
is marked `[H]` there.

Rerun: `python docs/analysis-tools/ecmodulecensus.py <GameData> [--values N]`.

## 1. Generation

### 1.1 Solar panels — `ModuleDeployableSolarPanel` `[C]`

11 parts of 489, one instance each. `ModuleSolarPanel` occurs on **0 of 489**.

| Key | Present | Values |
|---|---|---|
| `chargeRate` | 11/11 | 8.25 ×4, 1.64 ×4, 24.4, 0.35, 2.8 |
| `resourceName` | 11/11 | `ElectricCharge` ×11 |
| `animationName` | 9/11 | (the 9 deployables, docs/21 §3.1) |
| `isTracking` | 2/11 | `false` ×2 (the two static panels) |
| `pivotName` | 2/11 | `suncatcher` ×2 (the two static panels) |
| `retractable` | 4/11 | `false` ×4 |
| `breakName` | 7/11 | `sunParent` ×4, `rootHinge`, `sunPivot`, `base` |
| `secondaryTransformName` | 11/11 | various leaf names |

**Negative results:** no panel carries a sun-distance curve (`powerCurve` on **0 of 11**) and no panel carries
`trackingSpeed` (**0 of 11**). An engine must supply both behaviours itself. The tracking pivot of the 9
deployables is `sunPivot` about its local Y (docs/21 §6.1, `[P]`).

### 1.2 Generators — `ModuleGenerator` `[C]`

2 parts of 489. Both are `isAlwaysActive = true`, with one `OUTPUT_RESOURCE` each and no `INPUT_RESOURCE`:

| Part | Output | `isGroundFixture` |
|---|---|---|
| `rtg` | `ElectricCharge` 0.75 /s | absent |
| `launchClamp1` | `ElectricCharge` 1 /s | `true` |

### 1.3 Converters producing charge — `ModuleResourceConverter` (recorded, not modelled by plan 076)

4 parts, 10 instances (`FuelCell`, `FuelCellArray`, `ISRU`, `MiniISRU`). `OUTPUT_RESOURCE` names
`ElectricCharge` on 2 of 12 outputs (the fuel cells, from `LiquidFuel` + `Oxidizer` inputs). `INPUT_RESOURCE`
names `ElectricCharge` on 8 of 20 inputs (ISRU conversions).

## 2. Storage — part `RESOURCE ElectricCharge` `[C]`

37 nodes over 489 parts. `amount == maxAmount` on **37 of 37**: stock parts always start full. Values
(`maxAmount`): 50 ×8, 150 ×4, 10 ×4, 200 ×3, 100 ×3, 1000 ×3, 4000 ×2, 5.0 ×2, … (15 distinct). Batteries and
command parts alike carry charge this way. There is no separate battery-capacity key to read.

## 3. Draw

### 3.1 Command — `ModuleCommand` nested `RESOURCE` `[C]`

30 parts. A nested `RESOURCE { name = ElectricCharge; rate }` appears on **14 of 30**, with `minimumCrew` 0 on
exactly 14 of 30 (uncrewed command parts). Rates: 0.05 ×4, 0.025 ×3, 0.03 ×2, 0.04 ×2, 0.020, 0.08, 0.02777778.
Crewed command parts (`minimumCrew = 1`, 16 of 30) carry no draw. Hibernation keys appear on 14 of 30
(`hasHibernation`) and 8 of 30 (`hibernationMultiplier`); modelled by plan 197 (below).

**Hibernation (plan 197).** Census of all of `GameData` (35 parts with `ModuleCommand`): `hasHibernation = True` on 17,
absent on 18, never `False`; every crewed part lacks it. `hibernationMultiplier` is on 9 of the 17 (0.001 x2, 0.00125,
0.002 x2, 0.004, 0.2, 0.25 x2) `[C]`. A hibernating part draws its normal `RESOURCE` rate times the multiplier; with no
key the multiplier is 0.001 `[H]` (the low end of the values the data gives). A hibernating part gives no control
authority. The craft's `ModuleCommand` block carries `hibernation` and `hibernateOnWarp` (stock craft: `hibernation`
True in 1 of 65 blocks, `hibernateOnWarp` never) `[C]`. That hibernate in warp means "asleep while time is warped" and
wakes at 1x is `[H]`: nothing in the data says how the original wakes.

### 3.2 Reaction wheels — `ModuleReactionWheel` nested `RESOURCE` `[C]`

24 parts. A nested `RESOURCE { name = ElectricCharge; rate }` appears on **24 of 24**. Rates span 0.03–1.0
(15 distinct). The config states a rate, not how it scales with torque in use: `[H]` in plan 076.

### 3.3 Lights — `ModuleLight` `[C]`

14 parts. `resourceAmount` on 12 of 14 (0.02 ×4, 0.005 ×2, 0.01 ×2, 0.04 ×2, 0.03 ×2), and `useResources = true`
on the same 12 (casing `true` ×8, `True` ×4).

### 3.4 Engines — `PROPELLANT ElectricCharge` `[C]`

1 instance in the corpus: `ionEngine`, module `ModuleEnginesFX`, `ratio = 1.8`, with `XenonGas` `ratio = 0.1`
(0.1 kg/unit), max thrust 2,000 N, Isp 4,200 s vacuum.

**Ratio rule (plan 082)** `[P]`: `PROPELLANT` ratios are per unit of resource, as for every engine. For a mass flow
ṁ, resource *i* is drawn at `ṁ · ratio_i / Σ_j(ratio_j · density_j)` units per second. `ElectricCharge` has
density 0, so it adds nothing to the mass mix, and its draw per kilogram of propellant is
`ratio_EC / Σ(ratio · density)`: 1.8 / (0.1 · 0.1) = 180 EC/kg for the ion engine. At full thrust
ṁ = 2000 / (4200 · 9.80665) = 0.04856 kg/s, so 0.486 xenon units/s and 8.74 EC/s; the draw scales with thrust
fraction (throttle × limiter). `[P]` because the arithmetic follows the config's ratio convention but the
in-game draw has not been compared against the original. With no charge in the pool the engine does not run.

### 3.5 Rover wheel motors — `ModuleWheelMotor`, `ModuleWheelMotorSteering` `[C]`

5 parts (`roverWheel1`, `roverWheel2`, `roverWheelM1-F`, `wheelMed`; `roverWheel3` uses the steering variant).
A nested `RESOURCE ElectricCharge` `rate` on **5 of 5** (2.5, 1, 3.5, 1.0, 5.0) and `idleDrain = 0.0` on
**5 of 5**. The config's own split between a rate and a separate idle drain implies draw while driving and
nothing at rest; how the rate scales with the drive command is `[H]` in plan 076 (proportional, same rule as
reaction wheels).

### 3.6 Recorded here, modelled in plan 076 Block F (constant producers and consumers)

- `ModuleDataTransmitter` (42 parts): `requiredResource = ElectricCharge` 42/42, `packetResourceCost`
  12.0 ×34, 24.0 ×4, 20.0 ×2, 18.0 ×2.
- `ModuleActiveRadiator` (6 parts): nested `RESOURCE ElectricCharge` 6/6, rate 0.025 ×4, 0.5, 0.125.
- `ModuleResourceHarvester` (2 parts, drills): `INPUT_RESOURCE ElectricCharge` 2/2, ratio 3 and 15.
- `ModuleScienceConverter` (1 part, `Large_Crewed_Lab`): `powerRequirement = 5` alongside the research keys
  (`researchTime = 7`, `scienceCap = 500`, `dataProcessingMultiplier = 0.5`, `scienceMultiplier = 5`,
  `scientistBonus = 0.25`). `[P]`: 5 EC/s while research runs (the key's unit is not stated in the config).
- `ModuleScienceLab` (same part): a nested `RESOURCE_PROCESS { name = ElectricCharge; amount = 10 }` beside the
  experiment-reset keys (`canResetConnectedModules`, `canResetNearbyModules`). `[H]`: a one-off charge per
  experiment reset, not a rate.

## 4. Everything else that names charge `[C]`

The census's catch-all pass lists every other module that names `ElectricCharge` or has a power-like key.

- **Science experiments (`ModuleScienceExperiment`): 40 parts, 64 instances, no charge key on any of them**
  (0 of 64). Gathering data costs no EC in the configs. The only reset cost is `resourceToReset = Supplies`
  (24 of 64, `resourceResetCost = 5`), a different resource.
- **Engine alternators (`ModuleAlternator`): 25 parts, 26 instances**, a nested `RESOURCE ElectricCharge` `rate`
  on 26 of 26 (5.0 ×6, 8.0 ×4, 3.0 ×3, 12.0 ×3, 7 ×2, 6.0 ×2, and 6 others, range 0.4–16). They sit on liquid
  and jet engines (e.g. `LiquidEngineLV-T91`, `JetEngine`). An engine produces charge while it runs, and
  **the output is linear in thrust %** (`rate` × thrust fraction; nothing when not burning) — `[P]`, the owner's
  observation in the original, 2026-10-07 (behavioural, not in the configs; amounts not recorded). The project
  takes thrust fraction as throttle × the engine's thrust limiter.
- **SAS module (`ModuleSAS`)**: 1 part (`avionicsNoseCone`), nested `RESOURCE ElectricCharge` rate 0.03.
- **Docking ports (`ModuleDockingNode`)**: nested `RESOURCE ElectricCharge` rate 1 on 6 of 7, the 6 with
  `canRotate = True` and `maxMotorOutput`. `[P]`: the draw belongs to rotating the port, not to docking.
- **Drills** also carry `PowerConsumption` (0.3, 1.5) on `ModuleAsteroidDrill` / `ModuleCometDrill`.
- **Robotics** (`ModuleRoboticServoHinge` ×5, `…RotationServo` ×4, `…Piston` ×4, `…Rotor` ×8,
  `ModuleRoboticController` ×1, `ModuleRobotArmScanner` ×3): `RESOURCE ElectricCharge` plus
  `baseResourceConsumptionRate` / `referenceConsumptionVelocity` (draw scaling with motion).
- **Deployed surface science** (`ModuleGroundExperiment` ×4, `ModuleGroundExpControl`, `ModuleGroundCommsPart`,
  `ModuleGroundSciencePart` ×2): `powerUnitsRequired` / `powerUnitsProduced`, a separate power-unit budget, not EC.
- Not charge: `KerbalEVA` (`linPower`, `rotPower`, `PropellantConsumption`), `ModuleRCSFX` (`thrusterPower`),
  `ModuleResourceAutoShiftState` (names `ElectricCharge` as its affected resource on 19 robotics parts).
