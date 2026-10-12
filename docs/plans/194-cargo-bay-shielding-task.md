# 194 task
Read `docs/plans/194-cargo-bay-shielding.md`, `docs/plans/131-fairing-aero-shell.md`, `docs/plans/193-animate-generic-deploy.md`, `AGENTS.md`.
Reuse plan 131's enclosure and shielding plumbing (`sim/Aero/FairingAero.cs`, `DragOcclusion.cs` `ShieldedParts`,
`DemoFreePlaySession.Fairings.cs`, the thermal exposure path) and plan 193's deploy fraction and cube labels
(`sim/Craft/AnimateGenericDeploy.cs`, `DragCubeBlend`). Read `ModuleCargoBay` keys from the part definition (no part names).
- [x] cargo bay spec from data + enclosure computation (pure, unit-tested)
- [x] session: merge bay-shielded parts into ShieldedParts and thermal exposure, closed per fraction, cached per assembly
- [x] harness `PeriapsisHarness.DescribeCargoBays()` + `docs/TESTING.md` row (C# 9)
- [x] tests per plan; `dotnet test Periapsis.sln` shows BOTH Passed! lines; `powershell -File unity/sync-plugins.ps1`
Do not commit. Report decisions and counts.
