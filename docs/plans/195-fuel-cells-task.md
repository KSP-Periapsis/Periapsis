# 195 task (M2)
Read `docs/plans/195-fuel-cells.md` (rules in M2), `AGENTS.md`, `docs/22-electrical-part-data.md`, `docs/09-simulation-core.md`
EC sections. Context: `sim/Resources/ElectricalSystem.cs` (`StepPool`, generators), `sim/Presentation/DemoFreePlaySession.Power.cs`
(lights: action, save, draw — follow it), the resource draw/flow code engines use for LiquidFuel/Oxidizer, flight
save/load of per-part state, the craft writer/loader.
- [x] data: parse converters from part definitions (no part names), scope rule per M2.1
- [x] sim step per M2.3–4 (pure function unit-tested; then session wiring on powered and catch-up paths)
- [x] on/off: launch from craft `IsActivated`, action, flight save, craft writer
- [x] readout: part window line + harness `DescribeConverters()` (C# 9) + `docs/TESTING.md` row
- [x] tests: rates equal config ratios (independent literals from the plan table); f limited by an empty input, by
  FillAmount 0.95; no burn when off; save round-trip
- [x] `dotnet test Periapsis.sln`: report BOTH Passed! lines; `powershell -File unity/sync-plugins.ps1`; compile-check Unity
Do not commit.
