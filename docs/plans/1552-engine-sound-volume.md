# Plan 1552: engines make the sound their EFFECTS ask for (stock and modded)

**Branch:** `1552-engine-sound-volume`. Task doc: `1552-engine-sound-volume-task.md`. Owner report 2026-11-07: engine noise feels a bit low, "might be because of the modded engines?".

## Problem (measured)

`EngineSoundCensusTests` lists, for every engine part of an install (`PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root))`, so ReStock's and the other mods' patches are applied), the loops that part's EFFECTS bind and each loop's volume and pitch at power 1 and 0.5 (`SoundRules.EngineLoop`). Before:

| install | engines | no sound at all | what they are |
|---|---|---|---|
| stock | 57 | 5 | Spark (`liquidEngineMini`, `_v2`), Twitch (`smallRadialEngine`, `_v2`), Cub (`LiquidEngineRV-1`) |
| modded copy | 179 | 14 | the 5 above, B9's jet pods (`B9_Engine_Jet_Pod_Small/Medium`), `B9_Engine_VA1`, `_VS1`, `B9_Engine_L2_Atlas`, `M2X_IonEngine`, 7 Firespitter parts |

Cause: `PartSoundData.TryParse` plays a group only when a module key (`runningEffectName`, `powerEffectName`, ...) names it. The stock Spark, Twitch and Cub name none and carry the groups `running`, `engage`, `disengage`; B9's engines name none and carry `power`, `running`, `engage`, `disengage`, `flameout`. 104 of 211 groups in the stock install are unnamed (`docs/29` section 2.5), and `docs/29` section 8 question 2 left it open whether they play.

Also found:

- A curve key with four numbers (`volume = 0.1 1.12 0.145 0.145`: time, value, in tangent, out tangent, B9's form) was read as a straight line between its first two numbers. At 5 % throttle B9's jet loop is 0.87 by the curve, 0.56 by the line.
- A part with two engine modes (`MultiModeEngine`: ReStock/Mk2 expansion/Near Future dual-cycle engines) played the loops of both modes at once, whichever was active: `M2X_ESTOCv2` four loops, three of them from the mode not burning; `nfa-multimodal-25-1` four loops.

Checked and found as the config says (no change): the stock and ReStock Swivel/Mainsail/Skipper etc. play at the same player level (-16.7 dB each with seven burning, master 80 %, effects 100 %, plan 434's -6 dB trim and `1/sqrt(n)`); ReStock's own groups (`fx-spark-running`, `fx-mainsail-running`, ...) are bound by the module key and follow their curves (its pitch runs 0.95 to 1.8 against the stock 0.95 to 1, so it sounds thinner, not quieter); modded clips (`Mk2Expansion/Sounds/...`, `NearFuture*/Sounds/...`) are all loaded (`clipsNotPlayable` empty). The `sound` scenario passes on the stock and the modded Kerbal X (7 engine loops, volume error 1e-4, pitch error 6e-8).

## Change

- `PartSoundData`: an engine part (a `ModuleEngines*` or `ModuleRCS*` module) whose module binds no group for a role plays the group the part keeps under the role's conventional name (`running`, `power`, `engage`, `disengage`, `flameout`), unless a module already names that group. **[P]**: the data does not say what the original does (`docs/29` section 8 question 2 stays open for the 99 other unnamed groups), but B9 and three of Squad's own engines rely on it and an engine with a sound group that never plays is not credible.
- `SoundCurvePoint` carries optional tangents; `SoundRules.CurveValue` joins two keys that both have them with the cubic Hermite of a Unity animation curve (an infinite tangent holds the value), plain two-number keys stay linear.
- `SoundVoice.Mode` (0 or 1 for the two engine modules of a `MultiModeEngine` part, by `engineID` against `primaryEngineID`/`secondaryEngineID`, else -1) and `EngineSoundInput.Secondary` (from `RenderPartSnapshot.EngineSecondaryMode`): the director plays only the active mode's voices.
- The `sound` scenario's independent curve evaluation (`SoundCheck.Interp`) knows tangents and modes.

## Not changed (open, for the owner)

- Defaults: master 80 %, effects 100 %, `EngineTrimDb` -6, `EnsembleGain`. Plan 434 set them by ear against the original; the install's own `settings.cfg` holds the owner's values (`MASTER_VOLUME = 0`, `SHIP_VOLUME = 0.5`), not a default.
- `SoundRules.VacuumGain` (0.1, -20 dB) and the 1.5 kHz low-pass of plan 620 apply to every engine in vacuum: an orbital burn is 20 dB under the same engine in air. Project choices, not data; the likeliest remaining reason a vacuum stage sounds low. Left for the owner's call (decided by plan 1555: no gain cut in vacuum, low-pass kept).
- Firespitter's engines carry no EFFECTS (the mod's plugin makes their sound) and stay silent.

## Outcome

After (same census): stock 57 engines, 0 without sound; modded copy 179, 7 without (all Firespitter). Spark, Twitch, Cub now play `sound_rocket_mini` (vol 1.0 at full power, engage and disengage one-shots); B9_Engine_VA1 plays `sound_jet_low` (1.32) and `sound_jet_deep` (1.25) at full power. Dual-mode engines list one mode's loops at a time. Tests: `EngineSoundCensusTests` (binding, key precedence, no engine module, Hermite, infinite tangent, dual mode, one-module part, stock and modded census asserts).
