# 208-drills-and-isru-task.md

Read `docs/plans/208-drills-and-isru.md` for the design, `AGENTS.md` for the rules (stay inside the repo, no
trademarks in prose, C# 9 under `unity/Assets`, two `Passed!` lines), and these for the patterns to follow:

- Census pattern: plan 193 M1 (`AnimateGenericCensus193Tests`), `tests/Periapsis.Data.Tests/KspCorpus.cs`.
- Converters: `data/Parts/ResourceConverterData.cs`, `sim/Resources/ResourceConverterSystem.cs`,
  `sim/Presentation/DemoFreePlaySession.Converters.cs`, plan 195 (plan + Outcome).
- Deploy: plans 111 and 193, `sim/Craft/CraftDeployStates.cs`, `DragCubeBlend.ForDeployFraction`,
  `DeployAnimationPresenter`, `sim/Presentation/PartActions.cs`.
- Electrical paths: `ElectricalSystem.StepPool` and every caller of `StepConverters`.
- Harness: `unity/Assets/Periapsis/Scripts/**/PeriapsisHarness*.cs`, `docs/TESTING.md`.

## Blocks

**M1 — census.** New corpus-gated test in `tests/Periapsis.Data.Tests/` (`HarvestingCensus208Tests`) printing
everything the plan's M1 lists, with denominators. New spec `docs/25-resource-harvesting.md` (header and confidence
labels per `docs/04-specification-standard.md`; resource and part names are byte-matched literals; no body names in
prose — use `docs/06-terminology.md` substitutes, quoting config names only as literals). Stop and report the numbers.

**M2 — data.** Readers for the harvester, the animation-group deploy entry, the widened converter scope (module index,
`ConverterName`, charge inputs, any outputs, `DumpExcess`, `AutoShutdown` read and kept), and the abundance table. Unit
tests plus a corpus test counting what is read against the M1 denominators.

**M3 — sim.** Per the plan's Rules. Converter `f` generalised; fuel-cell tests must stay green unmodified. Harvester
step. Animation-group deploy through the existing deploy state. Per-module converter state, saved and partitioned;
pre-208 fuel-cell saves still load (test). Part actions and readouts.

**M4 — unity + harness.** Part window lines and buttons through the existing pipeline; drill animation; harness
methods named in the plan. Positive compile check: call a new harness method from `Unity_RunCommand`.

## Acceptance

- [x] `dotnet test Periapsis.sln` prints two `Passed!` lines; counts reported.
- [x] Fuel-cell tests unchanged and green.
- [x] Every stock drill and ore-processor module read (count against M1).
- [x] `unity/sync-plugins.ps1` run after sim/data changes.
- [x] No commit. Report changed files and any rule you had to decide yourself.
