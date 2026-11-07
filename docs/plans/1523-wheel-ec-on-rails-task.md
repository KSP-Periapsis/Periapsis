# Task 1523: reaction wheels draw no charge in rails warp

Implemented directly by the orchestrating agent (owner pre-approved, single small change).

- [x] `sim/Presentation/DemoFreePlaySession.cs`: `_railsWarpStep`, zero the held wheel torque on a rails-warp step, `WheelDemandFraction` returns 0 there.
- [x] `tests/Periapsis.Sim.Tests/AttitudeEc370Tests.cs`: rails-warp drain test, physics-warp still draws test.
- [x] Build `sim/` and `godot/` with 0 new warnings; quick tier.
