# Plan 1810 task doc: Firespitter gaps

Branch `1810-firespitter-gaps` from `origin/experimental-native-modssupport` (a6d4f070). Corpus: a copy of `KSP-modtest` (no `registry.locked`).
Tests run with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` set to that copy. Output in `C:\tmp\fs-1810-out`.

## Probes (before the fix)

| Probe | Result |
|---|---|
| Biplane, stage, 6 s (`FirespitterPartsFromDllTests`, full battery) | propeller wrapper NONE, `engineID` null, target 0, current 0; FSengine RPM 1.6 to 201; EC 50/50 (no room) |
| Same, battery drained to 5 of 50 | EC 4.999 to 5.417 in 5 s: the alternator charges |
| Same, after the string fix | `engineID` "", wrapper FSengine, current 0.003 to 0.336 (RPM/maxRPM 0.335 at 201 RPM) |
| Fighter tail gear, FSpartTurner enabled, input +1/-1 (before the wheel steer fix) | not measured separately; the host set only `wheelThrottle`, so `wheelSteer` read 0 |
| Fighter tail gear, after the wheel steer fix | input +1: gear -25 deg; input -1: gear +25 deg |

## Brakes (not fixed)

Plan 1801 showed the brake key reaches `FSwheel`'s `brakesEngaged`, but the stop is unchanged (30 m/s stopped in 2.8 s with the throttle cut
and the brake held or not). Plan 1801 named the stop's source open. Hypothesis, not confirmed: the biplane's hull is on the runway at 30 m/s
(height above wheels 0.07 m, plan 1801), and the hull contact's friction (1.2) gives the 1.1 g stop the wheels' brake cannot improve.
To confirm: the per-element contact forces of the hull and the wheels during the stop (the harness does not expose them).
The brake torque also ramps with `TimeWarp.deltaTime * brakeSpeed` per update (plan 1801: 1.2 to 1.4 kN m in the first seconds), so the brake
is slow to build in our head; not checked against the stock wheel path.

## Open

- Steering reaches the gear's transform only. The sim's wheel contact for a mod wheel keeps its fixed heading (`WithExternalWheels` does not turn the
  element's forward axis by the mod's steer angle), so the craft does not turn on the ground from the steer input. Needs a sim change (the element's
  heading from the mod's steer angle) and a runway measurement.
- Brake stop: see above.
- Propeller visual spin: the spinner rotates its `PropTurner` transform (the probe reads its rate through `currentRPM`); a picture of the spin was not taken.
- The biplane gear has no steering module in its config (`FS_BiplaneGear`), so the biplane does not steer by design.
