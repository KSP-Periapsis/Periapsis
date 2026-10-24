# 620: listener sound effects (air density, cockpit)

**Fixes:** the "No listener effects (cockpit versus outside, vacuum low-pass)" sentence of known-bugs "Sound that is still missing".

## Problem

Plan 434 already lowers each voice's level in thin air (`SoundRules.AirGain`), but nothing dulled it: in vacuum the craft's own sound kept its full spectrum, and the cockpit view sounded like the outside.

## Change

- `SoundRules.ListenerCutoffHz(pressureAtm, inCockpit)` and `ListenerGainDb(inCockpit)`: a low-pass cutoff of 1500 Hz in vacuum rising on a log scale with the square root of the pressure to 20 kHz at one atmosphere; in the cockpit view 0.4 of that and -6 dB. All values `[H]` project choices: the install holds none.
- `AudioBuses`: an `AudioEffectLowPassFilter` first on the effects bus (before the limiter); `SetListener` writes only when a value moved.
- `FlightSound.ApplyListener`, called once per update (not per part) from the session's ambient pressure and `CockpitProbe` (the IVA view's `Active`, set in `Boot`). Interface and music buses are untouched.

## Verification

`-harness sound` `listenerRows`: live pad (0.9886 atm: 19705 Hz, 0 dB), air outside (20000, 0), vacuum outside (1500, 0), air cockpit (8000, -6), vacuum cockpit (600, -6), each read back from the audio server and checked against the rule. `SoundRulesTests.ListenerCutoff_*` covers the rule.

## Not done

Occlusion; the missing clips listed in known-bugs.
