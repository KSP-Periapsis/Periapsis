# 436 - Plume spread curve, navball place and size, SAS without overshoot, fine low throttle, landing frame, Alt physics warp

**Status:** DONE (2026-10-20). Shared `sim/` and the Godot head (Unity frozen, ADR-017). Branch `436-plume-navball-sas`. Builds on plans 414 (plume expansion), 321/412 (HUD layout), 386 (SAS holds, landing aids), 355 (braking capacity), 416 (Auto frame).

## Goal

Owner requests: (1) the vacuum plume widens with the logarithm of the pressure, narrow in the lower atmosphere and opening fast above 20 to 30 km, wider for sea-level nozzles, paler and fainter at the edges; (2) navball position and size sliders in the settings, as the original; (3) SAS holds that turn without overshooting; (4) fine low throttle (owner design choice, improves on the original); (5) the surface-retrograde landing blend must work on any body, with Auto switching to Surface on a landing trajectory; (6) physics warp needs Alt with the warp keys, as the original.

## Solution

1. **Plume.** `ExhaustRules.Expansion` is now the fraction of the way, in log pressure, from the nozzle's exit pressure to `FullExpansionPressureAtm` (0.001, about 48 km), raised to `ExpansionCurveExponent` (1.5). Sea-level nozzle vacuum spread 6.0 to `SeaLevelNozzleVacuumSpread` 8.0 (vacuum nozzle 1.8 unchanged). Shader: `FAN_RIM_EXPONENT` 4.2 (was 2.2) thins the fan toward its rim and `FAN_EDGE_WHITE` fades the edges to pale white, the core near the nozzle unchanged. Constants named in `ExhaustRules` and at the top of the plume shader.
2. **Navball.** `NavballRules` (shared): size 0.6 to 1.6, position 0..1 of the room along the bottom (unset keeps plan 321's place). Settings (General page): "Navball position", "Navball size" sliders stored in the Godot head section (`navballX`, `navballSize`). The instrument is scaled about its corner (`NavballView.SetUserScale`), so the readouts, burn arc and throttle label scale with it; the burn, target and landing boxes beside it scale and move with it; the board prompt follows. `HudLayoutCheck` measures the position by the shared rule; `PERIAPSIS_NAVBALL_PREFS="x,size"` sets it for a harness run. The throttle gauge reads the precise percent to one decimal.
3. **SAS overshoot.** In `FlightControls.ControlTorque` the braking rate limit now solves `v^2 / (2 a) + v * tau = angle` (the stopping distance plus the distance the rate loop's lag covers) with only `AttitudeHoldBrakingMargin` (0.6) of the braking torque counted on, instead of `sqrt(2 a angle)` with all of it. Measured in `SasOvershoot436Tests` (Kerbal X, Kerbal 1, Science Jr, Orbiter One in a 100 km orbit, prograde hold, turned 90 and 180 degrees from rest; overshoot is the largest angle after the nose first came within 0.5 degrees):

   | Craft, turn | Before: overshoot / settled | After: overshoot / settled |
   |---|---|---|
   | Kerbal X 90 | 0.49 deg / 34.3 s | 0.50 deg (the arrival band) / 40.8 s |
   | Kerbal X 180 | 6.13 deg / 57.1 s | 0.48 deg / 51.4 s |
   | Kerbal 1 90 | 1.55 deg / 15.1 s | 0.49 deg / 15.4 s |
   | Kerbal 1 180 | 5.69 deg / 22.7 s | 0.48 deg / 21.1 s |
   | Science Jr 90 | 0.48 deg / 24.8 s | 0.49 deg / 29.4 s |
   | Science Jr 180 | 5.49 deg / 41.7 s | 0.48 deg / 38.5 s |
   | Orbiter One 90 / 180 | not measured | 0.49 deg / 20.3 s, 0.47 deg / 27.4 s |

   (The 0.5 degree values are the arrival threshold: no swing back.)
4. **Fine low throttle.** `FlightInputRules.ThrottleRampFactor`: the held Shift/Ctrl ramp rate is `0.1 + 0.9 * throttle` of the full rate (`FineThrottleMinimumRateFraction`), so a second of Shift from zero gives 8.9 percent instead of 100, full throttle takes about 2.6 s, and Z and X are unchanged. Setting "Fine low throttle" (Settings, General, default on, stored `fineLowThrottle`).
5. **Landing frame.** `DemoFreePlaySession.EffectiveViewMode`: Auto takes Surface also when the plan 386 prediction of the present path meets this body and it is within `LandingViewEnterSeconds` (240 s) of impact or under the surface-frame ceiling, latched until it is past `LandingViewLeaveSeconds` (360 s) and above the ceiling. Surface retrograde (and the Up blend, 3 m/s to 1 m/s) then applies as plan 386 built it. Cause of the reported Mun failure: the blend only runs in the Surface and Rover frames, and Auto chose Orbit by the periapsis and altitude rule alone, so a descent still above the ceiling or on a periapsis above the space line kept the orbital retrograde; the blend itself (speed, hold mode) was not gated on anything else.
6. **Warp keys.** `FlightInputRules.NextWarp(..., physicsModifier)`: plain keys walk the on-rails rates (faster from 1x or a physics rate goes to 10x, slower to 1x), Alt with the keys walks 1x to 5x. An on-rails rate the session refuses (atmosphere, under thrust) is shown as refused ("10x refused") and the rate stays. The bar reads PHYS for 2x to 5x (accent colour kept for rails). Alt is read as a modifier (not remappable), no conflict with Alt+F12.

## File Changes Summary

| File | Change |
|---|---|
| `sim/Presentation/ExhaustRules.cs`, `godot/Scripts/EffectShaders.cs` | Plume curve and shader |
| `sim/Presentation/NavballRules.cs` (new), `godot/Scripts/Hud.cs`, `Ui/NavballView.cs`, `Settings/SettingsService.cs`, `Ui/SettingsGeneralPage.cs`, `Boot.cs`, `HudLayoutCheck.cs` | Navball place and size, fine throttle setting |
| `sim/Physics/FlightControls.cs` | Braking rate |
| `sim/Presentation/FlightInputRules.cs`, `godot/Scripts/FlightInput.cs`, `Ui/TimeWarpBar.cs`, `AscentCheck.cs` | Fine throttle, modal warp keys |
| `sim/Presentation/DemoFreePlaySession.cs`, `.Landing.cs` | Auto landing frame |
| `godot/Scripts/PlumeCensus.Expansion.cs`, `EffectsCheck.cs` | `PERIAPSIS_EXPANSION=2` Swivel set; the census-only run no longer ends at the altitude limit |
| `tests/Periapsis.Sim.Tests/Plan436Tests.cs`, `SasOvershoot436Tests.cs`, `PlumeExpansion414Tests.cs` | Tests |

## Verification

- Plume: `PERIAPSIS_EXPANSION=2 PERIAPSIS_PLUME_CENSUS_ONLY=1 -harness plumes -site orbit`: `expansion-swivel-6km|20km|40km|vacuum.png`, before and after (at 20 km the before fan was wide, after it is a narrow tube; vacuum paler and fainter at the edges).
- `hud-layout` 1600x900: default pass; with `PERIAPSIS_NAVBALL_PREFS=0.35,0.7` pass (navball centre within 0.01 px of the rule); 0.12,1.4 draws the instrument larger at the left.
- Tests: `Plan436Tests` (throttle curve, navball rules, Auto landing frame, descent through the surface hold, warp keys), `SasOvershoot436Tests` (install-backed; set `PERIAPSIS_KSP_INSTALL`).
