# 191 task
Read `docs/plans/191-jet-flow-cap.md`, `AGENTS.md`. Files: `sim/Craft/StockEngineSpec.cs` and where its keys are parsed
(`DemoEngineModule.cs` ~line 250, any other parser), `sim/Craft/ActiveEngines.cs` (`JetEngineTerm` built ~line 100),
`sim/Presentation/DemoFreePlaySession.cs` ~7520, `sim/Resources/JetThrust.cs`, existing jet tests (grep `JetThrust` in tests).
- [x] parse `flowMultCap` into the spec; carry into `JetEngineTerm` (nullable cap)
- [x] soft cap in `JetThrust.EngineScale` exactly per plan (constants named, `[P]` XML doc citing OBS-2026-10-12 §1)
- [x] atmCurve input = density / 1.225 (named constant); update `AirAt`/`JetConditions` docs accordingly
- [x] readout exposes uncapped and capped product
- [x] tests per plan Verification; use the shipped turboFanEngine cfg via the corpus fixtures other jet tests use if
  available (respect `KspCorpus.InstallRoot == null` early return), otherwise build the curve from the keys parsed by
  the existing parser test fixtures and say so
- [x] `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`
Do not commit. Never read or write outside the repo except via the test corpus helper. Report.
