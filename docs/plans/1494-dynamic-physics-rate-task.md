# 1494 task (approved by the owner 2026-11-05)

1. `PhysicsSettings`: high 30 / low 10, 5 to 120 Hz, options 5 to 120, crossing rule, store round trip; `PhysicsTick` defaults.
2. `PhysicsRate.cs`: reasons, inputs, pure selector, governor with 3 s hold and a transition log.
3. `PhysicsClock`: settable tick between frames, cap by the high tick, catch-up cap for long ticks.
4. Session: inputs at the head of `StepFrame`, `PhysicsRateHz`/`Reasons`/`Transitions`, `SetPhysicsRates`; bootstrap and `Boot` args (`-physics-hz`, `-physics-hz-high`, `-physics-hz-low`).
5. Settings page: two drop-downs that follow each other; 7 languages.
6. Harness: `physics-rate` scenario (scripts launch, idle, orbit, runway); frame = 1/high rate.
7. Measure 30 and 50 Hz against 7feecbdb with a stock and the 600-part craft; record in the plan.
8. Tests: selector, hysteresis, low <= high, clock, orbit transitions, docking distance, long burn, SAS at 5, 10, 30/10, 50 Hz.
9. Docs: plan, project plan, AGENTS.md, docs/09, godot/README.
