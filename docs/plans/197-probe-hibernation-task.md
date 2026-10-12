# 197 task
Read `docs/plans/197-probe-hibernation.md`, `AGENTS.md`, `docs/22-electrical-part-data.md` §3.1. Context: command-part EC draw
and the control-loss rule (`DemoFreePlaySession.Power.cs`, `ElectricalSystem`), lights pattern for actions/save
(plan 121), fuel-cell converter state (plan 195) as the newest per-part state example, warp rate in the session,
craft loader/writer, flight save.
- [x] spec from data (no part names); rules 1–5; readout + harness `DescribeHibernation()` + `SetHibernation(bool)` (C# 9) + TESTING.md
- [x] tests per plan Verification (expected values as literals from the census)
- [x] `dotnet test Periapsis.sln` BOTH Passed! lines; sync-plugins; Unity compile check
Do not commit. Report decisions and counts.
