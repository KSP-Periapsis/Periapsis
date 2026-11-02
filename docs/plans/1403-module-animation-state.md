# Plan 1403: state-driven animation and colour through the module registry (F5 of plan 1387)

**Branch:** `1403-module-animation-state`
**Builds on:** plans 1395, 1397, 1398 (module registry, part window, engine behaviours), 295, 501, 690 (part glow), 1387 (F5).
**Provenance:** **[P]**, keys from the shipped configs of the modded copy, rules from published source read as text (owner permission, no binary opened):
- `ModuleDeployableEngine`: https://github.com/post-kerbin-mining-corporation/DeployableEngines/blob/master/Source/DeployableEngines/ModuleDeployableEngine.cs (the clip plays forward while the engine is on and below `WaitForAnimation`, the engines are shut down until the clip passes it, and the clip plays back after shutdown; `WaitForAnimation` 0 never plays it: a gap in the mod).
- `FXModuleThrottleEffects`: **source not found** in the mods' public repositories (tried the NearFutureLaunchVehicles source paths). Its rule is **[H]**: it follows the stock `FXModuleAnimateThrottle` convention (position follows the throttle while the engine runs at `responseSpeed`), which is what its keys (`fxModuleNames`, `dependOnThrottle`, `dependOnEngineState`, `responseSpeed`) say.

## 1. Design

**The hook (generic).** `ModuleBehaviourDefinition.GlowDrivers(module, part)` returns `GlowDriverSpec`s; `ModuleBehaviourRegistry.GlowDriversOf(part)` (cached per definition) and `PartGlowData.Parse` append them to the stock drivers, so the existing `PartGlow` rule (lag, mode gating, positions) and both snapshot consumers play them. Three additions to the contract:
- `GlowDriverSpec.Colour` (`ColourDriver`: shader property, three curves, included/excluded renderer): a driver with no model clip that sets a material colour. `PartGlow` builds a channel with a synthetic one-unit clip whose target carries the module's curves.
- `GlowDriverKind.ModuleState`: position = the sim's module state (`RenderPartSnapshot.ModuleState`, `GlowInputs.ModuleState`), unlagged. `GlowDriverKind.EngineMode`: clip at its start in the engine mode `EngineIDAtTimeZero` names, at its end in the other.
- `ModuleBehaviourDefinition.EngineHoldPosition(module)` / `ModuleBehaviourRegistry.EngineHoldOf(part)`: the animation position the part's engines wait for.

**Sim.** `DemoFreePlaySession.ModuleStates` (`DemoFreePlaySession.ModuleStates.cs`): per part with a hold, a position 0..1 (`ModuleEngineDeploy`: linear, 4 s for a full run, **[H]** the clip length is not known to the sim) toward 1 while the engine is activated and 0 otherwise; a first-seen running engine is open (a loaded flight). An activated engine below the hold is left out of the activated set the thruster is built from (`WithoutHeldEngines`) and out of the burning set, so a jet or a rocket burns nothing and shows no plume until it is released. The positions reach the heads through `SimPresentationAdapter.Capture(moduleStatesOfVessel)`.

**Head (Godot).** `PartGlowNodes.CaptureColour`: emissive colours go to every surface with an emissive mask (minus `excludedRenderer`, or only `includedRenderer`), base-colour properties (`_TintColor`) to the included renderer as the unlit added surface of plan 448. `VesselNodes` passes `part.ModuleState` into `GlowInputs`. A material is written only when its colour changed (existing `Slot.Applied`).

**Modules registered** (`data/Parts/Modules/StateDriverModules.cs`): `FXModuleThrottleEffects` (named `ModuleColorChanger`s by `moduleID`: the NF engine glow), `ModuleSystemHeatColorAnimator` (curves in the module; follows the part's heat ratio, **[H]**: no loop temperature before F8), `ModuleDeployableEngine` (clip follows the state, engines held until `WaitForAnimation`), `ModuleMultiStateEngine` (mode clip).

## 2. Numbers (modded copy `ksp-nf`)

| Check | Result |
|---|---|
| unsupported report | parts with an unsupported module **129 before, 112 after** (17 parts regained); module names **36 before, 32 after** |
| registry drivers | 39 parts carry registry drivers, 65 colour drivers; engine holds on `nfa-vtol-0625-1` and `nfa-vtol-125-1`, both 0.55 |
| colour vs throttle (`ModuleAnimationStateTests`, curves red 0..1, green 0..0.5) | throttle 0.25: position 0.2500, colour 0.2500 0.2188 0; 0.5: 0.5000, 0.5000 0.3750 0; 1.0: 1.0000, 1.0 0.5 0; at rest black |
| harness `glow` on NF `nflv-engine-ar1-1` (8 emissive surfaces) | brightest emission 0 at rest, 1.0 at full throttle, 0.5 at half, 0 after cut-off; max position error 0, max emission error 0, `failed: false` |
| deployable engine (test part, 10 kN on the pad) | running at start: state 1, thrust 10 kN; shut down: state 0 after 4.5 s, thrust 0; relit: held at 0.05 s (state 0.013, no thrust), still held at 1.95 s (0.488), fires at 2.55 s (0.637, 10000 N) |

Screenshot: `<scratchpad>/nf-engine-glow-full.png` (glow harness, full throttle; the sun was not overhead, the nozzle glow is modest).

## 3. Not done / follow-ups

- `ModuleRCSEmissive` (7 parts; one `alphaCurve` only, rule unread), `ModuleAdvancedLookAtConstraint`, `ModuleAdvancedColorChanger`, `ModuleSystemHeatResourceAnimator`: not registered.
- The shroud animation runs at a fixed 4 s, not the clip's length (needs the clip length in the sim); the engine fires the step it is activated on when a stage press lights it (the press is processed after the module step), then is held from the next step.
- `ModuleMultiStateEngine`'s separate animation layer and `SpeedMultiplier` are not read (a fixed lag).
