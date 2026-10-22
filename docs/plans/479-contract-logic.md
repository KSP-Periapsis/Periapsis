# 479 - part-test contract logic

**Fixes:** the known-bugs entries dated 2026-10-21 "Part-test contracts can combine a ground situation with flight ranges, so they can never be completed" (including the launch-site case), "Part-test tracker says 'not activated' when the real problem is the situation" (including the activation-timing bug), "Part-test contracts: the part has no 'Run test' button", and "Part-test contracts give an experimental part that can't work without parts the player lacks" (decided fix only).

## Outcome

- **Generator.** `ContractGenerator.PlanTest` leaves altitude and speed limits out of the ground situations (landed, splashed, launch site) and refuses a limit set the situation cannot hold (`Satisfiable`: flying is inside the air, the space situations are above it, no air above it, no flying without an atmosphere). A test over every module shape, body, situation and prestige checks each plan with an independent witness. In the install, the ion engine (altitude bands of 1000-8000 m on the space situations) can no longer be planned at the home body (65 of 66 parts are; all 66 at some body).
- **Dependencies.** `ContractWorldInfo.PartCanWork`: the session answers false for an engine whose propellant is gathered by a part (intake air) when no available part gathers it, read from the engine's propellants and the intake modules.
- **Tracker.** `EvaluateTest` names the first unmet condition (place: "needs: splashed down at X, now flying at Y", then "not activated", then the limit). A part counts only if it is activated while the vessel is inside the parameters; a part active outside them is spent until it stops being active and is activated again.
- **Run test.** New part action `RunTest` for a part an accepted contract tests whose test does not use staging; greyed with the reason (not controlled, or the first unmet parameter). `ContractEngine.RunTest` completes the contract.
- Tests: `Contracts421Tests` (new cases for each) and the pinned install count in `ContractsInstall421Tests`.
