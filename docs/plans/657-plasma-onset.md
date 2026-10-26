# 657 - Plasma onset: a climb is not a re-entry

**Fixes:** known-bugs entry "Re-entry plasma shows on an ascent at 1,000 m/s, 50 km" (removed).

## Problem
Plan 646 drove the plasma from the Mach pair (2.5 to 3.75) and a square-root thin-air fade. Mach is high in thin cold air, so a climb at 1,000 m/s through 50 km (Mach about 2.9) was dressed as a re-entry. The owner: real launchers never show plasma on the way up; mind the scale (home planet about a tenth of real size, orbit 2.3 km/s, atmosphere top 70 km).

## Change (`sim/Presentation/AeroFxRules.cs`)
The plasma level is now `saturating strength * Mach band * HeatRamp * SpeedRamp`. The collars (condensation) are untouched.
- `HeatFlux(rho, v) = sqrt(rho) (v/1000)^3` (Sutton-Graves form of the convective flux; the thermal model's own proxy is `rho v^3`, which cannot tell a thick-air climb from a re-entry that has slowed). `HeatOnset 0.1`, `HeatFull 0.4` `[H]`.
- `SpeedOnset 1400`, `SpeedFull 2000` m/s `[H]`: 0.6 to 0.85 of orbital speed. A climb through thick air at 1,200 m/s has the heating of a slow re-entry, so the flux alone would glow it.
- Densities (read in the harness from the plasma/warmth values): about 2.1e-4 kg/m3 at 50 km, 5e-4 at 45 km, 7.4e-4 at 42 km, 1.5e-3 at 40 km. Flux: climb 1,000 m/s at 50 km 0.015; fast climb 1,800 m/s at 50 km 0.085; re-entry at 2.3 km/s 0.18 (50 km), 0.27 (45 km), 0.47 (40 km); capsule 2.5 km/s at 42 km 0.43. The ascent figures at other heights are estimates (`[H]`), not a flown profile.

## Outcome (`-harness pad-idle -site orbit`, `PERIAPSIS_AEROFX_SCENE`, plasma level before -> after)
| Case | Before | After |
|---|---|---|
| Climb, 1,000 m/s at 50 km | 0.005 | 0.000 |
| Low-orbit re-entry, 2.3 km/s at 45 km | 0.315 | 0.183 |
| Plan 646 capsule, 2.5 km/s at 42 km | 0.543 | 0.534 |

Tests: `AeroFx610Tests.Plan657_a_climb_shows_no_plasma_and_a_low_orbit_reentry_does`.
