# 295-engine-throttle-glow.md — Engines glow with throttle, nose cones and intakes with heat (both heads)

**Status:** DONE (2026-10-16), merged. Godot measured in the harness; Unity compiled offline and not run: the play-mode glow check (`PeriapsisHarness.GlowReport()`) awaits the Unity bridge.

## Goal

A stock engine glows red-orange while it burns, brighter at higher throttle, and cools slowly after cut-off; nose cones, intakes and jet nacelles glow when
they get hot. At rest nothing glows (plan 284's check still holds). The part configs say which animations do this; the heads follow them.

## Problem

Plan 284 fixed the glow at rest (every authored `_EmissiveColor` in the stock models is black) and noted that no runtime driver exists in either head. In the
original game the colour is runtime state: a module plays an animation on the model whose curves animate the material's `_EmissiveColor`. Neither head
played them, so a firing Mainsail looks the same as an idle one.

## Census (stock install, `GameData`, whole catalogue; test `Stock_census_every_clip_is_dark_at_position_zero`)

Modules that can drive a glow, by how the part configs declare them:

| Module | Count | What it does |
|---|---|---|
| `FXModuleAnimateThrottle` | 43 modules on the catalogue (38 on 29 parts outside `zDeprecated`, 5 inside); 41 with `dependOnThrottle`, 2 without | Plays a named model clip from the engine's throttle (or running state). `responseSpeed` is on every one; of the 38 live: 0.001 (27), 0.002 (3), 0.05 (2), 0.0005 (2), 0.00025, 0.08, 0.5, 1 (one each) |
| `ModuleAnimateHeat` (`ThermalAnim`) | 16 modules on 16 parts | Plays a named model clip from the part's temperature. `Cone_Heat` on 7, the intakes, nacelles and turbofans on the rest |
| `ModuleColorChanger` | 36 modules on 33 parts | 28 are `_EmissiveColor` with `animRate` 0.8 and `useRate`: cabin, pod and docking-port **lights** toggled in flight; 8 are heat-shield char (`_BurnColor` / `moduleID shieldChar`, a colour from the ablator). Not driven here, see below |

The clips are model animations (`.mu` animation chunks, kind-1 material curves). Of the clips the glow modules name: **47 channels on 46 parts** animate
`_EmissiveColor.r/g/b` on **66 target objects** (a Rapier clip also carries 60 other curves on `_SpecColor`, `_Shininess`, nozzle transforms; ignored). Seven
named clips are not in the part's model at all (`mainsailEmissive` on the v2 Mainsail, `heatAnimation` on `solidBooster_v2`, `Cone_Heat` on the two pointy
cones and the standard cone, `S2-17Emissive_ESA`, the deprecated LV-909's); five more exist but animate no `_EmissiveColor` (turbojet nozzles dry and wet, the turbofan's
nozzle and fan spin move transforms and a light; the Ion engine's `colorAnimation` animates `_Color` of its glow plane). Those get no emissive glow.

Every clip is black at position 0 (worst colour 0.0000 over all 66 targets). Of the 55 authored `_EmissiveColor` colours on those parts' models, 51 are
black; four are not: the ion glow plane (above) and the **white** of `ShrimpMite` (Shrimp, Mite) and `Pollux`, whose clips start from black. So a head must
write the driven colour at rest too, not only while glowing, or those three would show a white emissive mask at rest.

## Solution

One shared rule, two thin appliers.

- **`data/Parts/PartGlowData`** reads the glow modules from the part config: kind (throttle, engine state, heat), clip name, `responseSpeed`.
- **`sim/Presentation/PartGlow`** is the rule. Per part: the declared clips found in the model's animations (owner path kept), the emissive curves of each
  clip per target object, a position 0..1 per clip that follows the input, and the colour of each target at that position.
  - A throttle clip's target position is the thrust fraction while the engine runs, 0 otherwise. An engine-state clip's is 1 while it runs, 0 otherwise [C: the module names both inputs].
  - The position approaches its target by an exponential lag: each 1/60 s tick closes `responseSpeed` of the gap, so `responseSpeed 0.001` is a time constant of 16.7 s and 0.5 is a third of a second [H: the config gives the number, the unit is chosen; not measured against the original].
  - A heat clip's position is the heat tint's ramp (0 up to half the temperature limit, 1 at the limit), unlagged because the temperature already is [H].
  - The clip is sampled at position times its length, so a clip longer than its emissive keys (the Rapier's 8.3 s clip with emissive keys in the first second) reaches full glow at a fraction of the throttle [H: Unity's normalised animation time].
  - Colours are summed per material when two clips colour one, clamped at 1, never negative (the stock Skipper curve dips to -0.011).
  - A solid motor burns at full thrust whatever the throttle says, so its thrust fraction is 1.
- **Inputs, both heads:** `part.EngineRunning` (as plumes and gimbals read it), the vessel throttle, the part's temperature ratio (the readout the heat tint reads; the `heat` harness's forced ratio too).
- **Godot** (`PartGlowNodes`): `ModelBuilder` shares one material per part model between all instances, so each driven surface gets its own copy (surface override on the part's own mesh) and `Emission` is set on it; the multiply operator of plan 284 makes colour times mask. Only surfaces with an emissive mask are driven (an unmasked material draws no emission today).
- **Unity** (`PartGlowPresenter`): a `MaterialPropertyBlock` on the target object's renderer, `_EmissiveColor` for the install's shaders and `_EmissionColor` for the Standard fallback, like `PartHeatTint`. Written at rest too (black).
- **Staging:** both heads rebuild the part nodes when the layout changes; a surviving part keeps its glow positions across the rebuild (keyed by part instance id), so dropping a booster does not cut every other engine's glow.
- **Not done, on purpose:** `ModuleColorChanger` lights and char (no sim state for a cabin light toggle or the ablator char; a plan of its own), nozzle and fan transform clips of `FXModuleAnimateThrottle` (not glow), the Ion `_Color` clip.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartGlowData.cs` | New | Reads the glow modules from a part config |
| `sim/Presentation/PartGlow.cs` | New | The rule: position follows input, colour from the clip |
| `sim/Presentation/ClipPose.cs` | Modify | `BuildCurve` made public (the curve evaluator the glow reuses) |
| `tests/Periapsis.Sim.Tests/PartGlow295Tests.cs` | New | Hand values, stock parts, census |
| `godot/Scripts/PartGlowNodes.cs`, `VesselNodes.cs` | New / Modify | Godot applier, per-frame inputs, carry over rebuilds |
| `godot/Scripts/GlowCheck.cs`, `Boot.cs`, `Harness.cs`, `AnimationCheck.cs` | New / Modify | `glow` scenario; `heat` reads emission through the override copies and at ratio 0 |
| `unity/Assets/Periapsis/Scripts/PartGlowPresenter.cs` (+ `.meta`), `PartVesselRenderer.cs`, `PeriapsisHarness.cs` | New / Modify | Unity applier and `GlowReport` |
| `godot/README.md`, `docs/plans/known-bugs.md` | Modify | Scenario table; open items |

## Verification

- **Unit (hand values):** target position by driver and input; heat ramp; the lag (`1 - e^-0.06` after 1 s at 0.001, `e^-1` after one time constant, 600 small steps equal one big step); the Terrier's `TerrierGlow` colours at the clip's own keys (red 0.5294 / green 0.1205 at 1.0000153 s, 1 / 0.8069 / 0 at 1.4999924 s); the turbofan's two clips; a nose cone's heat clip; a part at rest never glows however long it idles, full throttle, half throttle settles at half the clip, cut-off decays by the same lag; the census above.
- **Godot `glow` (Kerbal X on the pad, throttle 0, then staged with full / half throttle / cut-off):** position against a reference integrated in the check, material emission against the clip colour at that position, closed form at the end of each phase, whole-craft emission at rest. Screenshots viewed.
- **Regression:** `heat` (plan 284's emission check at ratio 0), `launch`, `plumes`, `gearlights`, `mirror-parity`, `selftest`; `dotnet test Periapsis.sln`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| `responseSpeed` unit and the clip-length mapping are chosen, not measured | Medium | Marked [H] in the rule and here; one constant (`PartGlow.TicksPerSecond`) and one sampling line change them |
| Glow follows real frame time, not sim time | Low | Under 1x it is the same; under time warp the glow lags in real seconds, as plume and sun tracking do |
| Unity not run | Medium | Offline compile (C# 9) and the same shared rule; the harness method `PeriapsisHarness.GlowReport()` is ready for a play-mode read |
| Unmasked emissive materials draw no glow | Low | Same as at rest today; the harness reports targets with no masked surface |

## Outcome

Built and measured 2026-10-16. `dotnet test Periapsis.sln` (once, at the end, `PERIAPSIS_KSP_INSTALL` set, no "no reference install" note): Data 994 passed, Sim 2756 passed (8 new in `PartGlow295Tests`). Unity offline compile (C# 9, real Unity 6000.3.21f1 DLLs, plugins built from this worktree into a temp dir): 0 errors.
Godot build: no new warnings.

**Census** (above): 38 live `FXModuleAnimateThrottle` modules on 29 parts (43 with the deprecated), 16 `ModuleAnimateHeat`, 36 `ModuleColorChanger` (not driven). Catalogue-wide, 53 parts name a glow module; **46 parts, 47 channels, 66 target objects** animate `_EmissiveColor`; 7 named clips are absent from their model and 5 animate no `_EmissiveColor`.

**Rules tested by hand** (all pass): throttle and state targets; heat ramp 0 / 0 / 0.5 / 1 / 1 at ratios 0.15 / 0.5 / 0.75 / 1 / 2.5; the lag `1 - e^-0.06` after 1 s at 0.001 and `e^-1` after one time constant, 600 steps of 1/60 s equal to the closed form to 1e-9; the Terrier's clip at its own keys (red 0.5294, green 0.1205 at 1.0000153 s; 1, 0.8069, 0 at 1.4999924 s; 1, 1, 1 at 2 s); the turbofan's heat clip as an engine-state channel (0.0005) with its nozzle clip dropped; a nose cone dark below half the limit and full at the limit; a part idling 10 s never glows, full throttle for 16.7 s sits at `1 - e^-1`, half throttle settles at 0.5, cut-off decays by `e^-1` per time constant. Every clip colour at position 0 over the 66 targets: 0.0000.

**Godot `glow`** (Kerbal X on the pad, 61 s, 3660 frames, `-harness glow`; JSON `partState`; failed false):

| Reading | Result | Held to |
|---|---|---|
| Rest, t = 0.9 s: 7 parts with glow (1 Poodle, 6 Swivels), 8 driven materials | 0 of 64 emission-enabled surfaces of the whole craft glow; maximum emission 0 | 0 |
| Position of every channel against the independent reference, every frame | max error 0 | 1e-6 |
| Material emission against the clip colour at the position, every frame | max error 0 | 1e-5 |
| Full throttle, t = 20.95 s: a burning Swivel | position 0.697901 (closed form 0.697901), emission (0.4347, 0.1595, 0.0235), brightest 0.43 | closed-form error 0 |
| Half throttle, t = 40.95 s: a burning Swivel (target 0.5) | position 0.560059 (closed form 0.560059), emission (0.2896, 0.1088, 0.0313); the trace falls from 0.68 at 20 s to 0.56 at 40 s | error 0 |
| Cut-off, t = 60.95 s: engines off for 20 s | positions 0.1693, 0.0333, 0.1505, emission 0.0635 at most, equal to the closed form (error 0); stopped engines that were never lit stay at 0 | error 0 |
| Throttle ramp of one engine (trace) | 0.166, 0.344, 0.484, 0.594, 0.681 at 4, 8, 12, 16, 20 s of full throttle (`1 - e^-0.06 t` from the first burning frame) | |

The Poodle stays dark throughout (upper stage never lit). Screenshots viewed: `glow-rest.png` (the lower stack on the pad, bells dark), `glow-full.png` (bells red-orange under the plumes), `glow-cutoff.png` (bells dark, a faint residual red), `glow-half.png`.
`heat` (plan 284's check): Kerbal X emission-enabled materials 14, glowing at ratio 0: 0 (within true); with `-craft Aeris 4A -site runway` 23 materials, 0 glowing at ratio 0 and 2 glowing at ratio 1 (the heat clips of its intake and cone), within true.
Regression: `launch` altitude 3895.4963 m, vertical speed 264.8435 m/s, stage 6, 70 parts (plan 265: 3895.4942, 264.8431, the sim is untouched); `plumes`, `gearlights`, `mirror-parity` exit 0, `selftest` 53 checks passed.

**Decisions.** Each driven Godot surface gets a copy of the shared material (the part model's materials are shared by every instance). The driven colour is written at rest too, because three stock materials (Shrimp, Mite, Pollux) author a white emissive colour that their clips start from black. A staging rebuild carries glow positions by part instance id. `AnimationCheck.ReadEmission` now looks through the override copies.

**Not run / not done.** Unity was not run: the Editor opens the main checkout, which this plan must not touch, so no play-mode `GlowReport()` read exists; the Unity applier is compiled and shares the tested rule only. No stock craft with an Ion engine, Rapier or nose cones was flown (their clips are covered by the unit census, not the harness); the heat glow was seen on Aeris 4A at a forced ratio only, not on a real reentry. `ModuleColorChanger` lights and char, the Ion `_Color` clip and nozzle/fan transform clips are not driven; see `known-bugs.md`. The lag unit, the heat ramp and the clip-length mapping are [H].

