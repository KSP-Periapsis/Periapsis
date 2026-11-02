# Plan 1398: engine behaviours through the module registry (F7 of plan 1387): variable-Isp and power-scaled engines

**Branch:** `1398-mod-engine-behaviours`
**Builds on:** plans 1395 and 1397 (module-behaviour layer and its part-window path), 1390 (part switch kept nodes), 082 (electric engines), 092 (engine modes), 1387 (F7).
**Provenance:** **[P]**, from the mods' published MIT source read as text on 2026-11-02 (owner permission); no binary opened or decompiled.
- `VariableISPEngine`: https://github.com/post-kerbin-mining-corporation/NearFuturePropulsion/blob/master/Source/VariableIspEngine.cs
- `VariablePowerEngine`: https://github.com/post-kerbin-mining-corporation/NearFuturePropulsion/blob/master/Source/VariablePowerEngine.cs
- `ModuleDeployableEngine`: https://github.com/post-kerbin-mining-corporation/DeployableEngines/blob/master/Source/DeployableEngines/ModuleDeployableEngine.cs

The fetch tool returned prose descriptions of each method, not the text, so the formulas below are as described there; the numbers were then checked against the shipped configs (section 3), which agree.

## 1. Census (modded copy, plan 1387's `mod-census` module list)

| Module | Part count | Parts |
|---|---|---|
| `VariableISPEngine` | 3 | `vasimr-0625`, `vasimr-125`, `vasimr-25` (two `ModuleEnginesFX` modes, Argon and Xenon, under `MultiModeEngine`) |
| `VariablePowerEngine` | 3 | `pit-0625`, `pit-125`, `pit-25` (one `ModuleEnginesFX`, ArgonGas + ElectricCharge) |
| `ModuleDeployableEngine` | 2 | `nfa-vtol-0625-1`, `nfa-vtol-125-1` |
| `ModuleMultiStateEngine` | 2 | `nfa-turbofan-25-2`, `nfa-multimodal-25-1` |

## 2. Design

**The rule (generic).** A registered module may carry a numeric *setting* (`ModuleBehaviourDefinition.SettingKey`, range and step) and turn it into `EngineTuning`s of the part's engine modules (`EngineTunings(module, setting)`): max thrust, vacuum Isp and the electric charge per second at full flow. Stock engines and parts with no saved setting are untouched.

**Where it goes (stock engine path, no new engine code):**
1. The setting is saved in the part's kept module node (`KeptModules`, the place the part switch's choice already lives; `ModuleSupport.KeptNodesOf` keeps the node of a registered module that has a setting). It is therefore in craft files, flight saves, staging and docking with no new state. A craft saved by the original game, carrying `CurThrustSetting = n` in the module node, loads with that setting.
2. `PartDefinition.WithSavedB9(kept)` (what `CraftAssemblyPart.BoundDefinition` calls) also binds the settings: `ModuleEngineTuning.Tune` rewrites copies of the engine module nodes (`maxThrust`, the key `0` of `atmosphereCurve`, and `periapsisEcRateAtFull`). One definition per distinct setting (cached, so every cache keyed by a definition sees the same instance). Thrust, flow, Isp, part window, stage analysis and Δv all read the bound definition and need no change.
3. `StockEngineSpec.EcRateAtFull` (the new key): the electric charge a second at full flow. `DemoEngineModule.ElectricChargePerKg(spec, ...)` turns it into charge per kilogram, `EC * Isp * g0 / F`, independent of the propellant density; the engine's draw then scales with the flow (throttle), as the mod's `maxFuelFlow` does. Without the key the old propellant-ratio path runs unchanged.
4. Part window and action groups (plan 1397 path): fields Setting, Isp, Thrust, Power at full thrust per mode; actions Raise setting / Lower setting (step 10). `IModuleBehaviour.InvokeSetting` returns `SettingChange`s; the session writes them to the part's kept node (`ApplyModuleSetting`, controlled vessel only, as a part switch) and rebuilds the thrusters.

**The two modules:**
- `VariableISPEngine`: `t = CurThrustSetting / 100` (default `CurThrustSetting` of the node, 50). Per `VARIABLEISPMODE` (mode i tunes the i-th engine module): `Isp = IspMin + (IspMax - IspMin) t` over the first and last key of `IspThrustCurve`, `Thrust = IspThrustCurve(Isp)`. Full-flow draw = `EnergyUsage`. Not built: `UseDirectThrottle = true` (none of the 3 parts sets it), engine linking.
- `VariablePowerEngine`: `x = CurPowerSetting / 100` (default 0: the shipped engine numbers equal the curves at x = 0, shown in section 3). `Isp = IspCurve(x)`, full-flow draw `PowerCurve(x)`, thrust `ConstantThrust`. Not built: `HeatCurve` (engine heat stays the stock rule), the source's rewrite of the 1 atm and 4 atm Isp keys (only the vacuum key is replaced), engine linking. **[H]** the source reads the slider default as 0; the config does not say.
- Curve evaluation uses the project's `HermiteCurve` (the tangent rule of docs/01 s6, itself `[P]`); the checks below sit on key points and on the curve itself.

**`ModuleDeployableEngine` / `ModuleMultiStateEngine`: not registered, on purpose.** The published rule: the module only holds the engine off (re-issuing a shutdown each frame) until the shroud animation reaches `WaitForAnimation` (0.55 of the clip) and then lets it run; it does not block the engine for good and changes no number. Without an animation clip length there is nothing to wait for; both parts fire at once through the stock path. They stay in the unsupported report as animation (F5) items.

## 3. Numbers (modded copy `ksp-nf`)

| Check | Result |
|---|---|
| unsupported report | parts with an unsupported module **109 before, 106 after** (-3: the others of the 6 engine parts carry `FXModuleThrottleEffects` or the like); module names **34 before, 32 after** |
| shipped engine node vs formula at the default setting (EC/s at full flow from the propellant ratios) | vasimr-0625 100.00 (formula 99.999), vasimr-125 399.99 (399.99), vasimr-25 1999.90 (1999.9), pit-0625 200.00 (199.99), pit-125 500.00 (499.99), pit-25 999.99 (999.99) |
| VASIMR 2.5 m, Argon mode, thrust / Isp / EC at full flow, setting 0, 25, 50, 75, 100 | 134.60 kN / 3500 s; 109.81 / 4750; 73.50 / 6000; 52.24 / 7250; 42.50 / 8500; draw 1999.90 EC/s at every setting |
| VASIMR 2.5 m, Xenon mode | 279.00 kN / 2000 s; 214.99 / 3000; 124.45 / 4000; 82.36 / 5000; 66.80 / 6000 |
| PIT 2.5 m (thrust 41.1 kN at every setting), setting 0, 25, 50, 75, 100 | Isp 5500, 6106, 7440, 8774, 9380 s; draw 999.99, 1156.23, 1499.95, 1843.66, 1999.90 EC/s |
| flown VASIMR 0.625 m (probe, battery, argon tank), 50 % then two raises to 70 % | flow 0.062373 kg/s (formula F/(Isp g) = 0.062373), EC 100.05/s (EnergyUsage 99.999); at 70 %: Isp 6600 s, 3.09 kN, flow 0.047725 kg/s (formula 0.047725), EC 100.05/s |
| window | fields Setting 50 %, Isp 6000 s, Thrust 3.67 kN, Power at full thrust 99.999 EC/s (and the second mode); actions Raise setting, Lower setting |

All 54 engine/setting combinations of the first three rows are asserted equal to the formulas to 6 decimals in `ModuleEngineBehaviourFlightTests`. In air the thrust is throttled by the engine's Isp curve (stock rule), so the flown thrust is not compared; the flow and the draw are.

Tests: `tests/Periapsis.Data.Tests/ModuleEngineTuningTests.cs` (7, no install), `tests/Periapsis.Sim.Tests/ModuleEngineBehaviourFlightTests.cs` (4, modded copy; the flown one about a minute).

## 4. Not done / follow-ups

- `UseDirectThrottle` Isp following the live throttle; engine linking (one slider for several engines); `HeatCurve`; the throttle-driven emissive animation (`FXModuleThrottleEffects`, F5).
- The deploy delay of `ModuleDeployableEngine` (needs a clip length: F5).
- The setting is an 11-step control (step 10), not the 1 % slider (a numeric field control in the module contract, as the capacitor slider of plan 1397).
