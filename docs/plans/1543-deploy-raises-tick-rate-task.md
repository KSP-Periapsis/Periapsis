# Task 1543: a deploying part raises the physics rate

Done as in `1543-deploy-raises-tick-rate.md`. Checklist:

- [x] `PhysicsRateReason.PartAnimation`, `PhysicsRateInputs.PartAnimating`, selector mapping.
- [x] `_deployMovingInStep` set by `StepDeployStates` when a deploy state advanced, cleared at its head and by `ResetRateTracking`.
- [x] Selector test and session test (panel extends in a 30/10 Hz session).
- [x] Drawn-clip interpolation judged unnecessary (see plan).
