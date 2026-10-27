# 694: every engine's flame starts at its bell's exit, as wide as the bell

**Fixes:** the known-bugs entry "Mainsail v2 plume is wider than its bell" (owner, 2026-10-27, from plan 690's glow screenshot), deleted from `known-bugs.md`.

## Method (owner's)

`-harness plumes` with `PERIAPSIS_PLUME_FIT=1` (`PERIAPSIS_PLUME_CENSUS_ONLY=1` skips the ascent; `PERIAPSIS_PLUME_FIT_ONLY=<name,name>` runs a few parts; `PERIAPSIS_PLUME_FIT_SOURCES=1` adds the diagnostic lines). Every engine part of the catalogue, in every variant and in the secondary mode of every multi-mode engine (`VesselNodes.EngineFitModes`: 91 entries, 114 nozzles), is built alone, fired at full throttle at sea level and photographed side-on from one fixed distance (`fit-<part>[-<variant>][-secondary].png`, HUD hidden). The numbers come from the picture, not from the rule that sized the flame: three frames per engine (flame, flame hidden, part hidden), and the width of what differs along the row at the exit plane gives the flame's drawn width and the part's drawn width (`fitTable` in the report: `drawn flame/bell`, `bell drawn`, `widths` at 0.05, 0.25, 0.5, 1 m below the exit). The start of the flame against the lowest vertex of the bell is `startOffset` (positive: a gap under the bell; negative: the flame starts inside it).

## Cause

Two rules of `ExhaustRules.TryMeasureBellExit`, both measuring from model vertices:

1. **The rim window was the last 10 cm of the bell** (plan 385). The Mainsail v2's nozzle mesh has a lug 6 to 25 cm behind its mouth that is 1.109 m from the axis while the mouth is 0.85 m: the flame was 1.109 m a side, the drawn bell 0.85 (flame 1.32 times the bell, every variant). The window is now at most 4 cm (`RimWindowMaxMetres`).
2. **The mouth rule (plan 518) refused most large engines.** A thrust transform that sits below the bell (no vertex under it) was only handled within 15 cm and only for a bell that flares to its lip. The booster and large-engine nozzles sit under a wider body (the flare test failed) up to 0.65 m under the bell, so the plume took the thrust-based radius at the transform: a gap of 0.1 to 0.64 m between the bell and the flame and a width off by up to 2x. The rule now takes the lowest ring of vertices wider than 40 percent of the thrust-based radius (a thin gimbal rod or nozzle throat under the transform is no bell), within 0.7 m above the transform, without the flare test, and starts the plume there (`exitOffset` negative).

## Result (`drawn flame/bell`, the picture's ratio of the flame's width at the exit to the bell's, 1.00 = fits)

Mismatching nozzles (width ratio outside 0.8 to 1.2 for a lone bare nozzle, or the flame start off the bell's end by more than 10 percent of the radius): **29 of 114 before, 5 of 114 after** (the five are in `known-bugs.md`: one real, four limits of the measurement).

| Engine (every variant) | drawn flame / bell before | after | start against the bell's end before | after |
|---|---|---|---|---|
| Mainsail v2 (Full, Mid, Bare) | 1.32 | 0.99 | 0 | 0 |
| Rhino (Size3AdvancedEngine) | flame 0.47 m under the bell, 0.78x wide | 1.01 | gap 0.48 m | 0 |
| Size3EngineCluster (4 nozzles) | gap 0.64 m | fits | 0.64 | 0 |
| Size2LFB, Size2LFB_v2 | 1.93 | 1.03 | gap 0.58 | 0 |
| MassiveBooster (both) | gap 0.57 m | fits | 0.57 | 0 |
| Thoroughbred | 1.19 | 1.0 | 0.24 | 0 |
| Pollux | gap 0.32 m | fits | 0.32 | 0 |
| sepMotor1 | 1.40 | 0.83 | 0.10 | 0 |
| LiquidEngineKE-1 (Full, Mid, Bare) | 1.00 | 1.00 | gap 0.13 | 0 |
| LiquidEngineRE-I2 (Skiff) | 0.56 | 1.02 | gap 0.13 | 0 |

Every other engine that was within 10 percent stays there (Swivel, Reliant, Skipper, Terrier, Poodle both bells, Vector 1.10, Nerv, Mainsail v1 1.00, the solids, the radials). Pictures: `<scratchpad>/fit-before3` and `fit-after3` (`fit-<part>.png`, the same camera; before3 is `origin/main`'s rule with this plan's harness).

## Also

- `-harness plumes` with `PERIAPSIS_PLUME_FIT=1` is the new standing check (`PlumeCensus.Fit.cs`); a nozzle that does not fit adds to `fails`.
- Tests: `ExhaustRulesTests` (the rim of the last 4 cm), `Plume518Tests` (the mouth rule without the flare test, a rod under the transform, the 0.7 m limit, the Mainsail lug).

## Not changed

Mirroring, the plume look and length, the jets' smoke trails. Residuals are in `known-bugs.md`.
