# Task 1676: contract Duration numbers are days

- [x] One conversion `ExprValues.ToDurationSeconds` (number = days, `1y 2d 3h` text parsed, `DurationValue` kept).
- [x] Applied to `deadline`, the `Duration` coercion, `duration` of `Duration`/`VesselParameterGroup`, `cooldownDuration`, the HUD row; day from `ConfigWorld.DaySeconds` (contract tuning).
- [x] Tests with the SCANsat values (deadline 300-500 x multiplier days, expiry 1-7 days) and text parsing.
- [x] Quick tier, contract tests, 0 warnings.
