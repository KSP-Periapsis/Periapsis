# Task 1495: robotics raise the physics rate

1. Add `PhysicsRateReason.Robotics` and `PhysicsRateInputs.RoboticsMoving`; map in `PhysicsRateSelector.Reasons`.
2. Set `_servoMovedInStep` in `StepServos` and `StepServosDynamic`, `_rotorSpinningInStep` in `StepRotors`; feed `ReadPhysicsRateInputs`; clear in `ResetRateTracking`.
3. Tests: selector theory case; hinge swinging in vacuum session test.
4. Docs: AGENTS.md reasons list, project plan.
