# Task 1519: TWR readout counts solid boosters

Branch `1519-twr-with-solid-boosters`. Plan: `1519-twr-with-solid-boosters.md`.

- [x] `DemoFreePlaySession.BuildFlightHudSnapshot`: TWR thrust = max(throttle-scaled rated thrust, `AppliedThrustNewtons`).
- [x] Test `TwrWithSolidBoosters1519Tests` (fails without the change).
- [x] Quick tier, build `sim/` and `godot/` with no new warnings.
