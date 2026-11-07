# Task 1521: resources panel rate smoothing

Implemented directly by the orchestrating agent (owner pre-approved, single small change).

- [x] `sim/Presentation/ResourceRows.cs`: windowed `RateTracker` (`RateWindowSeconds` 1.0, `MinRateSpanSeconds` 0.25), restart on scope, stage, capacity or time-backwards.
- [x] `tests/Periapsis.Sim.Tests/ResourceRateTrackerTests.cs`.
- [x] Build `sim/` and `godot/` with 0 new warnings; quick tier.
