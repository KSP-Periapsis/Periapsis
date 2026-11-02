# Plan 1395: a generic module-behaviour layer (F4 of plan 1387), with the curved solar panel and the discharge capacitor as first users

**Branch:** `1395-module-behaviour-layer`
**Builds on:** plans 663 and 1388 (unsupported-module report), 1390 (B9 `IDENTIFIER`/`DATA` module patches), 195 and 208 (converters), 1387 (follow-ups F4, F6).
**Provenance:** behaviours are **[P]**, from the mods' published MIT source read as text on 2026-11-02 (owner permission 2026-11-02); no binary was opened or decompiled:
`NearFutureSolar/Source/ModuleCurvedSolarPanel.cs` and `NearFutureElectrical/Source/NearFutureElectrical/DischargeCapacitor.cs` (both https://github.com/post-kerbin-mining-corporation/...).

## 1. Design

**Registry.** `Periapsis.Data.Parts.Modules.ModuleBehaviourRegistry` maps a plugin `MODULE name` (matched byte for byte) to one `ModuleBehaviourDefinition`. A definition does either or both of:

1. `StockEquivalents(module)`: the module is a stock module under other key names. The registry **adds** the equivalent stock `MODULE` node after the plugin node when a `PartDefinition` is built (`PartDefinition.SourceNode`), and again after B9 subtype data is applied (`ApplyB9`), so a subtype's `DATA` for the plugin module reaches the stock node. Every stock system (solar generation, deploy state, action catalogue, craft writer, part window) then handles the part with no change to its code. Stock modules are never rewritten.
2. `Create(module)`: an immutable `IModuleBehaviour` with a fixed set of hooks:
   `Step(ctx)` (per electrical step: EC made and taken per second, changes to the tanks the part owns, switch changes), `Fields(ctx)` and `Actions`/`Invoke` (part-window readouts and actions), no state of its own.

**State.** All state lives in the vessel, so staging, docking, saving and merging need nothing new: module resources are ordinary tanks owned by the part (`StoredCharge` is in the part's `RESOURCE`), module switches are keys `partId#m:Module:Flag` in `WorldVessel.ConverterStates` (`ConverterKey.ModuleFlag`), which is already saved, partitioned by part id and merged.

**Stepping.** `DemoFreePlaySession.Modules.cs`: `StepConverters` (called on all three electrical paths: powered flight, rails of the primary, catch-up of any vessel) runs the converters as before and then `StepModuleBehaviours`; the rates join the converter rates handed to `ElectricalSystem.StepPool`. A vessel without such a part costs a cached lookup (the part-to-behaviour table is built once per part-list instance, plan 394).

**Reporting.** `ModuleSupport.Build` counts every registered name as known, so a supported module leaves the plan 663/1388 report; the others stay listed and inert.

**Limits, stated.** The layer covers: EC production and consumption, own-tank resource changes, switches, part-window fields and actions, and stock equivalence. Not yet: heat (F8), per-frame animation or colour state (F5), engine variants (F7), cross-part effects (antenna feeds), the part-window and action-group wiring of `Fields`/`Actions` (the session offers `GetModuleStatuses` and `InvokeModuleAction`; the head does not call them yet).

## 2. First slice (F6)

- **`ModuleCurvedSolarPanel`** (`CurvedSolarPanelBehaviour`, stock equivalent): `chargeRate = TotalEnergyRate` (default 5), `animationName = DeployAnimation` when `Deployable`, no tracking. Published rule: output = sum over panel transforms of cos(forward, sun) times `TotalEnergyRate / count`, times (home distance / distance) squared, nothing unless extended; no atmosphere or temperature factor. **[H] gap:** the engine does not read model transforms, so the panel faces along the stock fixed-panel axis (full rate when that axis points at the sun; overstates a curved array seen edge-on). The transform fan is a follow-up that needs the model's transform forwards.
- **`DischargeCapacitor`** (`DischargeCapacitorBehaviour`, stepped): charging takes `ChargeRate` EC/s from the pool (limited by the pool and the room) and adds `ChargeRatio` StoredCharge per unit; discharging removes `DischargeRate` StoredCharge/s and adds the same EC; the switch clears when empty; recharge starts off. **Not built:** the discharge-rate slider, `DischargeGeneratesHeat` (none of the 5 parts sets it), the load-time catch-up recharge, the group UI, the colour changer driven by the charge fraction.
- **F5 (`ModuleColorAnimator`-like) not done:** its modules (`ModuleSystemHeatColorAnimator`, `ModuleAdvancedColorChanger`, `FXModuleThrottleEffects`) are driven by heat, loop temperature or throttle, so they need the animation-state hook, which is a presentation contract change and its own plan.

## 3. Numbers (modded copy: Near Future packs, `ksp-nf`; read only)

| Check | Result |
|---|---|
| parts with an unsupported module | **118 before, 109 after** (-9: 4 curved panels, 5 capacitors; the 9 parts had no other unsupported module) |
| unsupported module names | 36 before, 34 after |
| curved panel rates through B9 `IDENTIFIER`/`DATA` (12 patches) | 2.5 m deploying: Basic 7.5, Advanced 10, Concentrating 13 EC/s = the config's `DATA`; default subtype per part: deploying 25 = 10, deploying 375 = 75, static 25 = 30, static 375 = 45; deployable: the 2 deploying ones only |
| panel in full sun (`StepPool`, 1 s) | extended 10.000 EC (config 10), retracted 0.000 |
| capacitor on a pod on the pad | starts 32000 StoredCharge (config), recharge off: no change in 0.5 s; Discharge: -3200.0 in 1 s (config 3200/s); runs dry after 10 s, switch cleared; Enable recharge: +32.00 in 1 s (config 32/s, ratio 1), pool 50.0 -> 18.0 EC |
| regression | quick tier: Data 1122 passed, Sim 5214 passed, 0 failed; stock-install targeted (converters, solar, B9, module support, electrical, catalogue, part mods): 18 + 109 passed; `godot/` builds with 0 warnings |

Tests: `tests/Periapsis.Data.Tests/ModuleBehaviourRegistryTests.cs` (6, no install), `tests/Periapsis.Sim.Tests/ModuleBehaviourFlightTests.cs` (4, modded copy; the capacitor flight takes about 80 s).

## 4. Follow-ups

1. Head: part-window fields and actions for registered modules, and action-group assignment (`ActionCatalogue` default case from `ModuleBehaviourRegistry`).
2. Curved panel: the transform fan (needs model transform forwards).
3. Capacitor: discharge slider, load-time catch-up, heat.
4. F5 hook (state-driven animation and colour), then F7, F8, F9 on the same registry.
5. A data-only route (a content file that registers a stock-equivalence mapping) through `Register`.
