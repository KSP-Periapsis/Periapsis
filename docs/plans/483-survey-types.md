# Plan 483 - Survey types (loose and precise)

**Fixes:** known-bugs entry "Focused survey contracts are too hard for their reward (500 m waypoints)" (2026-10-21; removed).

## Problem
Survey waypoints asked for readings within 500 m (the install's `MinimumTriggerRange`, so the number is the data's, not ours), which is too tight for the reward.

## Change (owner design choice, an improvement over the original)
- Every waypoint is **loose** or **precise**. Precise keeps the data's radius. Loose is the data's radius times a per-band factor (ground 10, so 5,000 m; low and high 2).
- By distance from the launch site (`ContractGenerator.DistanceFromSite`): nearer than 30 km is always loose with the normal reward. Beyond it a waypoint is precise with chance 0.5 and pays a factor on funds, science and reputation that rises from 2.0 (at 30 km) to 3.0 (at 300 km, and at a body with no known launch site). Failure and advance amounts are not scaled. A contract's reward factor is the mean of its waypoints' factors.
- Stars: a contract with a precise waypoint has its `Prestige` raised one step (cap Exceptional); a loose one keeps its prestige. The rewards are worked from the unraised prestige, so the bonus is not paid twice. The contract panel shows the existing prestige field; there was no separate difficulty field on main.
- All numbers are in `ContractTuning` (`SurveyLooseRadiusFactor`, `SurveyPreciseMinDistanceMetres`, `SurveyPreciseChance`, `SurveyPreciseRewardMultiplier`, `SurveyPreciseMaxRewardMultiplier`, `SurveyPreciseFullDistanceMetres`, `SurveyPreciseStarBonus`) and listed in `Rows()`.
- The radius is already in the Mission Control text ("Within N m"), so it shows the type's radius.

## Tests
`SurveyTypes483Tests` (distance, type by distance, reward ramp, radii, reward scaling, stars); `Contracts426Tests` updated for the loose radius.
