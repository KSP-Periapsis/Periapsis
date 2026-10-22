# 503-parts-breaking-task.md

Plan: [`503-parts-breaking.md`](503-parts-breaking.md).

- [x] `JointsBreak`, `JointBreakCount`, `JointSeparationCuts`, `BreakOverloadedJoints` in `sim/Presentation/DemoFreePlaySession.ServoDynamics.cs`; the step's tail split out as `StepServosDynamicApply` so the cut runs after the re-pose and base reaction.
- [x] `Create` sets `JointsBreak` with `ArticulatedServos`.
- [x] Tests in `tests/Periapsis.Sim.Tests/ServoDynamics449Tests.cs` (two `Plan503_` facts).
- [x] Stub `plans/backlog/parts-breaking.md` and its README row deleted; references in plan 449, the robotics roadmap and the step doc updated.
