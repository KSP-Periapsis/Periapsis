# 434-sound-levels.md - engine sound far too loud (and clipping) at low sliders

**Status:** DONE on the Godot head (2026-10-20); shared rules in `sim/Presentation`. Unity is frozen and was not touched (its `AudioSource` volume cap of 1 never had the Godot fault below, but it does get the shared ensemble gain and trim through the director).

## Problem

Owner: with our master at 5 % and the original's at 50 %, our engines were still louder; the music was fine at the same master. So the fault was in the engine path, not the slider.

## Cause (measured, `sound` scenario, Kerbal X, Godot dummy audio driver, an `AudioEffectCapture` as the last effect of each bus)

1. **Godot's `InverseDistance` attenuation boosts near sources and caps only the sum.** An `AudioStreamPlayer3D` adds `20 log10(unit / distance)` (positive inside the unit size) to its `VolumeDb` and then caps the *total* at `MaxDb` (default +3 dB). With `UnitSize` 40 m a chase camera at 5 to 20 m added 6 to 18 dB to every engine, so the loop's -26 dB (5 % master) became about -8 dB, and the volume setting was largely overridden. At 5 % master the mixed output peaked at **+3.2 dBFS** at 5 m.
2. **Seven engines of one clip played in step.** Every loop started at sample 0 and they add as amplitudes (up to +17 dB for seven). The sum of loops had no ceiling.
3. **The stock clips are mastered near full scale** and nothing trimmed them; the music clips are far quieter (the hub track at the default music slider read -33 dBFS RMS).
4. No bus layout and no limiter: everything went straight to Master; a slider at 100 % clipped.

The slider mapping (linear amplitude into dB through `LinearToDb`, shared with the music, which the owner finds right), the cfg curves (all `volume` keys in the stock parts are 0..1; none above 1) and the 16-bit decode were checked and are not at fault.

## Solution

- **Buses** (`Scripts/Audio/AudioBuses`): `Effects`, `Interface`, `Music`, each to `Master`, made at run time; players route by `SoundCategory`. A hard limiter ends the Effects bus (ceiling -3 dBFS) and the Master bus (-1 dBFS); project choices.
- **Distance is a gain the head works out** (`SoundRules.DistanceGain(d, unit)`, never above 1: full level within the unit, 1/d beyond) for the own vessel's engines as it already was for other vessels; every 3D player has `AttenuationModel.Disabled` and `MaxDb` 0. The unit is the voice's `maxVolumeDistance` (150 in all 32 stock parts that declare one, read as the original's distance of full volume, `[P]`), else 150. A chase camera (5 to 30 m) now sits at a steady level.
- **Ensemble gain** (`SoundRules.EnsembleGain`, `1/sqrt(n)` for n engine loops, so n loops carry one loop's power) and **start offsets** (each loop starts at a repeatable point of its clip, so same-clip engines are not in step).
- **Trim** (`SoundRules.EngineTrimDb` = -6 dB, `[H]`): the original's levels are not in the data. Calibrated by measurement so master 50 % reads about -31 dBFS RMS on the effects bus (the owner's report: the original at 50 % was quieter than this build at 5 %, which read -25 dBFS RMS at the camera).
- **Sliders**: kept linear (0 is silent through the -80 dB floor). A perceptual (dB) slider map was considered and not done: the music, which sounded right, shares the map, and the engine fix above removes the reported symptom; changing it would also change the music's level.
- **Harness**: the `sound` scenario now reports `busLevels` (peak and RMS dBFS of Master, Effects and Music for windows with the listener 5, 15, 30 and 100 m from the engines, the camera's listener, and half throttle at 15 m; `FlightSound.ProbeListenerAt`, `SoundMeter`). All silent under `--audio-driver Dummy`.

## Outcome

Levels, dBFS RMS (peak) of the Effects bus, Kerbal X at full throttle, music slider 0.5, same run each time. Before = origin/main with only the meter added. The 5 m window before was disturbed by the staging clip (not comparable) and is left out.

| master | listener | before | after |
|---|---|---|---|
| 5 % | 15 m | -19.8 (-7.2) | -50.3 (-37.6) |
| 5 % | 30 m | -26.0 (-14.0) | -51.6 (-39.0) |
| 5 % | camera | -25.3 (-13.9) | -50.1 (-37.7) |
| 50 % | 15 m | -0.2 (+12.4) | -31.2 (-18.5) |
| 50 % | 30 m | -5.8 (+6.0) | -30.8 (-18.0) |
| 50 % | 100 m | -16.1 (-3.8) | -30.8 (-17.7) |
| 50 % | camera | about -5.9 (+4.5) | -30.1 (-18.7) |
| 100 % | 5 m / 15 m / 30 m / 100 m | not run | -25.2 / -24.7 / -24.9 / -24.8 (peak -11 to -13) |

Before, the effects bus clipped (+12 dBFS peak) at 50 % and was +3 dBFS at 5 %; the level fell about 6 dB per distance doubling from 5 to 30 m. After, it varies about 1 dB from 5 to 100 m and never reaches the limiter at 100 %. The hub music at master 50 % reads -33 to -39 dBFS RMS in the same runs.

- Tests: `SoundRulesTests` (hand values now include the trim; new: ensemble gain, the distance gain with a unit, seven engines carry one engine's power), the `sound` scenario (0 mismatches against the rule with the ensemble gain, trim and head distance gain).
- Not run: a listening test, Unity, 25 % and 80 % slider values.
