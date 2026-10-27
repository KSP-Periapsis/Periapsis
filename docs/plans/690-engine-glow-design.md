# 690-engine-glow-design.md - engine and heat glow designed to look good (owner design)

**Status:** DONE (2026-10-27). Branch `690-engine-glow-design`. Godot head only (Unity frozen, ADR-017).
**Fixes:** the known-bugs.md entry "Engine and heat glow: what plan 295 left out" (both bullets: the clips the models lack and the fan spin; the lag unit and heat ramp), deleted.

## Decision (owner, 2026-10-27)

Engine and heat glow is visual, so it is designed to look nice and is not measured against the original: no reference readings are needed. Every number that shapes it is in one place, `sim/Presentation/GlowDesign.cs`, each labelled owner design.

## What changed

- **Lag (`GlowDesign.EffectiveSpeed`).** A glow clip's lag is still the config's `responseSpeed` (time constant `1 / (responseSpeed * 60)`, 16.7 s for the stock 0.001), scaled: rising by `WarmUpScale` 0.15 (2.5 s for the stock value: orange after about 3 s at full throttle, fully lit after about 8 s), falling by `CoolDownScale` 0.4 (6.7 s: still red after 5 s, dark after about 25 s). A time constant is not scaled below 0.3 s or below the config's own when that is already shorter (the Ion engine's 0.5 stays near instant). The nozzle and flap clips of plan 501 keep the config's lag (they are mechanical).
- **Heat ramp.** `HeatGlowStartRatio` 0.6: a heat glow is dark up to 0.6 of the temperature limit and full at the limit (was 0.5, the heat tint's start; the tint itself is unchanged).
- **The project's own glow for a part whose model lacks the clip** (`PartGlow.Channel.Own`, `GlowDesign.OwnClip`). Seven channels on seven stock parts name a clip the model does not carry: the v2 Mainsail (`mainsailEmissive`), `solidBooster_v2` (`heatAnimation`), the Thoroughbred (`S2-17Emissive_ESA`), the deprecated LV-909 (`HeatAnimatioEmissiveLiquidEngine3`) and the pointy nose cones A and B and the standard nose cone (`Cone_Heat`). Each gets a synthetic one-second clip (a ramp black, deep red, orange, yellow, hot white-yellow, `GlowDesign.OwnRamp`) driven by the same input as the clip it replaces (throttle, engine state or heat). The head draws it on a copy of the material of the part's meshes with the emission on, multiplied by the surface's own texture (`PartGlowNodes.CaptureOwn`): an engine's meshes whose centre lies in the lowest 40 percent of the part's height (the bell), a cone's every mesh. A light's clip is never replaced. The earlier census said eight clips; the install has seven channels on these parts.
- **The turbofan's fan spin** (`TF2FanSpin`, `affectTime = false`). Its clip is a one-second rotation of `FanCone` about Z with a key every 1/60 s about 160 degrees apart, which no interpolation turns into a smooth spin, so the head does not sample it: the clip only names the node and the axis. `PartGlow.MotionChannel.Spins` loops a phase (0..1 of a turn) at `FanSpinLoopsPerSecondAtFull` 2.5 turns a second times a speed that follows the throttle (`FanSpinIdleFraction` 0.2 while the engine runs, up with time constant 1.5 s, down with 4 s after cut-off). `PartGlowNodes.ApplyMotion` writes the rest rotation turned about Z by the phase, only when the phase changed.

## Tests and checks

- `PartGlow690Tests`: the lag numbers, the own clip's colours, the census (four engines on their bells, three cones), the Mainsail's warm-up and cool-down against closed forms, the fan's idle, full speed, coast-down and stop. `PartGlow295Tests` and `PartGlow501Tests` follow the new lag and heat ramp (closed forms with the design's time constants); the fan test now expects the spin.
- `-harness glow`: the reference lag and heat ramp in `GlowCheck` use `GlowDesign`, with two new reads: `warm` (4 s after the stage) and `cool5` (5 s after cut-off).
