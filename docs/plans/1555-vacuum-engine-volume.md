# Plan 1555: engines are as loud in vacuum as in air (muffled, not quieter)

**Branch:** `1555-vacuum-engine-volume`. Task doc: `1555-vacuum-engine-volume-task.md`. Owner decision 2026-11-07, after plan 1552 left it open: engines in vacuum are too quiet, "make louder".

## Problem

`SoundRules.VacuumGain` (0.1, -20 dB) scaled every engine voice in vacuum, on top of plan 620's 1.5 kHz low-pass. Both were project choices, not data. The original does not cut engine volume in vacuum.

## Change

- `SoundRules.VacuumGain` is now 1.0 (`SoundSettings.DefaultVacuumEngineGain`): no cut. The low-pass (`VacuumCutoffHz`, plan 620) stays, so a vacuum burn is as loud as in air but dull.
- `SoundSettings.VacuumEngineGain` (0..1, default 1) is a setting of the settings file's `Sound` section (`Sound.VacuumEngineGain`), written only when it differs from 1, no UI row. `FlightSoundDirector` passes it to `SoundRules.AirGain(pressure, vacuumGain)`; the gain is `v + (1 - v) * sqrt(p)`, continuous in the pressure (with 1 it is 1 everywhere; with a cut it keeps the square-root rise, no jump). `SettingsService.SetSound` carries the value across a volume change.
- Harness: `FlightSound.PressureOverrideAtm` (harness only) and the `sound` scenario forces vacuum from 60 s and adds a `vacuum` read; its independent air-gain formula uses the setting.

## Outcome

`-harness sound` (Kerbal X, 3 engines burning, full throttle, 60.9 s, listener forced to vacuum), engine player `volume_db`:

| | volume_db | linear |
|---|---|---|
| before (`Sound.VacuumEngineGain` = 0.1, the old behaviour) | -32.7 | 0.0231 |
| after (default 1.0) | -12.7 | 0.2315 |

+20 dB; the in-air reads are unchanged. Both runs pass (no problems). Tests: `SoundRulesTests` (default no cut, old curve with 0.1, smooth in pressure, director uses the setting), `AudioTests.SoundSettingsClampAndRoundTrip` (default, clamp, round trip).
