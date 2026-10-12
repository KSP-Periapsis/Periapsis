# 196 task
Read `docs/plans/196-eva-chute.md`, `AGENTS.md`, `docs/plans/050*` (chute cube blend), `sim/Physics/EvaMotion.cs`,
`sim/Presentation/DemoFreePlaySession.Eva.cs`, `sim/Craft/ParachuteState.cs`, `sim/Aero/DragCubeSampler.cs`,
`sim/Aero/DragCubeBlend.cs`, the EVA input/actions and harness EVA methods (`Eva`, `SetEvaInput`, `MeasureEva`, `DescribeEva`).
- [x] data: ModuleEvaChute spec from part configs; evaChute cube set (print its labels in a test, choose packed/semi/deployed)
- [x] state machine + actions (deploy, cut) + autocut + pressure/altitude rules per plan
- [x] drag in free flight from the phase cube (blend), sampled along the person's up axis
- [x] flight save round-trip
- [x] harness `DescribeEvaChute()` + `DeployEvaChute()` (C# 9) + TESTING.md rows
- [x] tests per plan (independent expected values computed in-test from the shipped cube numbers, not via the sampler under test where possible)
- [x] `dotnet test Periapsis.sln` BOTH Passed! lines; sync-plugins; Unity compile check
Do not commit. Report decisions (labels chosen, frames, how deploy is triggered).
