# Plan 1676: a contract pack's Duration number is days, not seconds

**Status:** done. **Fixes:** owner report (career with SCANsat): a multispectral scan contract around the home planet's second moon was accepted at Y4 D256 04:40:02 with a deadline of 04:53:22, 13 min 20 s, which expired before any craft could arrive.

## Problem

SCANsat's contract pack (`GameData/SCANsat/Resources/Contracts/Trivial|Significant|Exceptional.cfg`) writes `deadline = Random(300, 500) * @/targetBodyValidN.Multiplier()` with `minExpiry = 1`, `maxExpiry = 7`. `ConfigContractMaker` stored the evaluated number as `DeadlineSeconds`, and the `Duration` coercion (`ExprValues.Coerce`) made a plain number into that many seconds. In the contract pack format a plain number in a Duration field is days [P: the pack's values only make sense as days: 300 to 500 s is no mission, 300 to 500 days is], and Duration text such as `1y 2d 3h` exists. `minExpiry`/`maxExpiry` were already read as days.

## Change

- `ExprValues.ToDurationSeconds(value, daySeconds)` / `ParseDurationText`: a `DurationValue` is seconds as before; a number (or numeric text) is days; text is `<n>y|d|h|m|s` terms (a year is 426 days). One conversion for every Duration.
- `ConfigWorld.DaySeconds` (set from the contract tuning's `DaySeconds` in `ContractEngine.ConfigWorldNow`, the game calendar's day) is the day used by the `Duration` coercion, the `Duration` parameter's and `VesselParameterGroup`'s `duration` (`ConfigRun.Seconds`), `CompleteContract`'s `cooldownDuration` and the HUD row text; `deadline` uses the `daySeconds` `TryMake` already gets.
- The game has one calendar day today (6 h); there is no 24-hour setting in `sim/` to follow. If one is added, it goes into `ContractTuning.DaySeconds` and reaches all of these.

## Outcome

- `ConfigContractRuntimeTests`: a SCANsat-shaped type (`deadline = Random(300, 500) * 1.5`, expiry 1 to 7) gives a deadline of 450 to 750 days and an offer expiry of 1 to 7 days; duration text and number cases (3 + 1 + 1 new tests).
- Contract tests (`ConfigContract*`, `Contracts421`, `ContractsInstall*`) 148 of 148; quick tier two `Passed!` lines; build 0 warnings.
