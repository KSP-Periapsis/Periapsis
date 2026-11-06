# Task 1507: manoeuvre drag harness expectation

- [x] Confirm the game's drag is frame-rate independent (`DragAdvance` uses the frame time).
- [x] `ManoeuvreCheck.ReadDeltaVDrag` expects `PullFrames * 307.2 * Harness.FixedStepSeconds`.
- [x] Test: the same Δv for one second of pull at 10, 30, 60, 144 frames per second.
- [x] `-harness manoeuvre` passes; docs/00-project-plan.md updated.
