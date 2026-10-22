# 501-jet-glow.md - the jets' throttle clips (nozzle, flaps, exhaust light) and the engine mode a glow clip follows

**Status:** DONE (2026-10-22). Branch `501-jet-glow`. Godot head only (Unity frozen, ADR-017).
**Fixes:** the known-bugs.md entry "Engine and heat glow: what plan 295 left out", its first bullet (the turbojet, turbofan and ramjet throttle clips moving transforms and a light: not played) deleted; the bullet about the lag and heat constants and the clips the models lack is rewritten with what the install does and does not say. Also deletes the entries "Harness windows may come to the front again" and "Editor cost line sits in the middle of the view" (plan 485 handled both; see its **Fixes:** line).

## Problem

Plan 295 played only the clips that animate `_EmissiveColor`. Reading the install at run time (the `FXModuleAnimateThrottle` and `ModuleAnimateHeat` fields and the clips' curves) shows what else the jets declare:

- `turboJet`: `TurboJetNozzleDry` (`engineName = Dry`) and `TurboJetNozzleWet` (`engineName = Wet`), throttle clips of nozzle and flap transforms and (`Point light` intensity), and `TurboJetHeat` (`engineName = Wet`, engine state, `responseSpeed 0.0005`, emissive). 
- `turboFanEngine` (the ramjet, turbo-ramjet model): `TurboRamJetNozzle` (responseSpeed 1: nozzle scale 1.15 / 0.9 / 1.15, two flap rotations, a point light with intensity 0 to 0.9 and a colour 0.42, 0.42, 1 to 1, 0.75, 0.51) and `TRJ_Heat` (emissive).
- `turboFanSize2`: `TF2FanSpin` with `affectTime = false`, `baseAnimSpeed 0.01`, `baseAnimSpeedMult 100`, `animWrapMode 2`: a spin speed, not a position.

None of the transform or light curves were played, and the `engineName` of a clip was ignored, so a turbojet's Wet-mode heat glow showed in Dry mode.

## Change

- `data/Parts/PartGlowData`: `GlowDriverSpec` carries `EngineName` (`engineName`) and `PlaysByPosition` (false for `affectTime = false`).
- `sim/Presentation/PartGlow`: `Channel.EngineMode` (the clip's `engineName` read against the part's `MultiModeEngine` ids: 0 primary, 1 secondary, -1 every mode); `GlowInputs.SecondaryMode`; a clip follows its own mode only (the other mode's target is 0). New `MotionChannel` (a throttle or engine-state clip with transform curves or a light's `m_Intensity` / `m_Color` curves, not `affectTime = false`): the same lagged position as an emissive channel, sampled at position times the clip's length `[H]`; `Positions`/`Restore` cover both lists.
- Godot: `PartGlowNodes` poses the clip's transform targets through `ClipPose.SampleAll` (as `DeployNodes`) and drives the model's light nodes (energy, colour, visible above 0.001); the clip of the mode that is not running leaves the model as the running mode's clip posed it. `VesselNodes` passes `part.EngineSecondaryMode`.
- `GlowCheck` (`-harness glow`): a `motions` list per read with the position against a reference lag integrated in the check, the first target's model scale and the light's energy.

## Labels

`[C]` from the install's files: which clip, which engine mode (`engineName` against the `MultiModeEngine` ids, tested), `responseSpeed`, the curves. `[H]`: the lag unit (`responseSpeed` per 1/60 s tick), the clip sampled at position times its length, the heat ramp (the tint's, 0.5 to 1 of the limit; `ModuleAnimateHeat` has `ThermalAnim` and no number), the engine light's Godot energy equal to the model's Unity intensity, and the fan spin (not played: the three numbers of `TF2FanSpin` do not say a rate).

## Verification

- `PartGlow501Tests` (5, with `PERIAPSIS_KSP_INSTALL` set): mode matching; the turbojet's engine names and each clip in its own mode (Dry running: the Wet heat clip and Wet nozzle clip stay at 0, the Dry nozzle reaches 0.9; Wet running: heat follows `1 - e^(-0.0005 x 60 t)` to 1e-6); the ramjet nozzle clip's light (0 at rest, 0.9 and colour 1, 0.7456, 0.5147 at full throttle, half throttle settles at 0.5, cut-off returns to 0); the fan spin is not played by position; a census. `PartGlow295Tests` unchanged and green.
- Godot `-harness glow -craft Ships/SPH/Aeris 4A.craft -site runway`, 61 s, 3660 frames, normal quality, `--audio-driver Dummy`, temp saves and settings: `failed false`, `maxPositionError 0` over every glow and motion channel against the reference, `maxEmissionError 0`, nothing glowing at rest; the two turbofans' motion rows read position 0 at rest (nozzle scale 1.15, light 0 and hidden) and 1.0 at full throttle (light 0.9, visible); heat glow `brightestAtFull 0.269`. Screenshot `glow-full.png` viewed: both engines glow red-orange, the exhaust light tints the nozzle blue-violet.
