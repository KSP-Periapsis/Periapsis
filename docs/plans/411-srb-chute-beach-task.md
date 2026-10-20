# 411 - task: boosters, splashed state, varied beaches

Implementation order (done, in this branch):

1. `StockEngineSpec` flags and the part actions; `StampEngineSpool` locked target; spawn fallback skips locked engines; rails gate.
2. `EditorStaging` pairing rule and `EditorStaging.Boosters.cs`; update the two tests that encoded the old rule.
3. `VesselSituation.Splashed`, `IsSplashed` and every consumer; `ParachuteState` splashed cut; `EvaMotion.StepSwim` and the person's step.
4. `SmokeRules` look, caps, thinning and budget; `SmokeNodes` budget and preset (`EffectBudget`).
5. `WaveBobRules` and the drawn root's bob.
6. `ShoreSandWidthFactor` and the shader's width noise.
7. Tests, harness measurements (launch A/B on the 600-part craft and the four-booster craft at Low, Medium, High), pictures.

Acceptance: the tests named in the plan's Verification pass; `dotnet test Periapsis.sln` prints two `Passed!` lines; `sim/` builds for all targets and `godot/` builds; the launch frame on the 600-part craft is within a few per cent of plan 401's.
