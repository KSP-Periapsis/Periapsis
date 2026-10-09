# 085 task — the stage fuel bar shows the fuel that drops next

Read `docs/plans/085-stage-fuel-bar.md` first. Follow `AGENTS.md`: stay inside the repo, C# 9 under `unity/Assets`,
no `==` on floats, no trademarks. Branch `085-stage-fuel-bar` is checked out. **Do not commit.** Leave
`unity/clamp-test.craft` alone.

## Context to read

- `sim/Craft/StageStack.cs`: `BuildStageStack`, `BuildIconGroups` (the dry state), `ComputeFuelFraction`, and the
  `StageStackRow` fields
- `sim/Presentation/FlightStagingOverview.cs`
- `sim/Presentation/DemoFreePlaySession.cs`: `BuildFlightHudSnapshot` (~1675-1735), `GetActivatedFeedTankIndices`
  (~4594)
- `sim/Craft/ActiveEngines.cs`: `BuildThrusterGroups`, `FeedTankIndices` (plan 084 added fuel-line reach)
- `sim/Resources/ResourceInventory.cs`, `ResourceTank.cs` (`Stage`, `MaxAmount`)
- `unity/Assets/Periapsis/Scripts/FlightHud.cs`: `PositionStageFuelBar`, `UpdateIconRow`
- Tests: `StageStackTests*.cs` (grep `BuildStageStack` under `tests/`), `FlightStagingOverviewTests.cs`,
  `FlightHudSnapshotTests.cs`
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `BurnReport`, `FuelLineReport`, `StageSequenceReport`

## Block A — helper

- [x] A pure helper: given an inventory, a set of feed tank indices and the propellant names, return the fraction
      over the tanks of the highest tank `Stage` among those feed tanks that hold a listed propellant with
      `MaxAmount > 0` (sum amount / sum max over listed propellants in that subset; 0 without capacity). NoFlow tanks
      are excluded, as in the existing sums. Add an XML doc citing plan 085 and plan 077 decision 6.
- [x] Unit tests (plan, Verification): only the top stage counts; an empty top group gives 0 and does not skip
      ahead; a single stage equals the whole sum; an unrelated resource at a higher stage does not select the group.

## Block B — stage-stack rows

- [x] `StageStackRow.FuelFraction` = the helper over the row's groups' feed tanks and mix names.
- [x] A new `StageStackRow.FeedFuelFraction` = today's whole-feed value. `BuildIconGroups` decides Dry from it.
- [x] Update both XML docs. Existing tests that assert `FuelFraction` on single-stage fixtures should still pass; if
      one fails, read whether its fixture has several tank stages before changing it, and report it.
- [x] A test with two tank stages in one feed set: `FuelFraction` covers the top stage only, `FeedFuelFraction`
      covers both, and the engine icon is not Dry while the lower stage holds fuel.

## Block C — snapshot

- [x] `CurrentStageFuelFraction` uses the helper over `GetActivatedFeedTankIndices()` and the active thruster's mix
      names. When that returns null (no activated engines / no assembly), keep today's computation as the fallback.
- [x] A test on a session fixture with two tank stages feeding the lit engine (follow `AGENTS.md` "Writing a flight
      test"; plan 083's `StagingKeepsAttachedTanksTests.cs` has a usable fixture).

## Block D — HUD comment and harness

- [x] `FlightHud.PositionStageFuelBar`: update the comment "that stage's feed-section fuel" to say what the bar now
      shows. No behaviour change.
- [x] `PeriapsisHarness.DescribeStageStack()`: build the HUD snapshot the way the HUD does (find how `FlightHud`
      gets it) and list each row's stage, engine/activated/burning counts, `FuelFraction`, `FeedFuelFraction`,
      `IsNextStageToFire` and Δv, plus the snapshot's `CurrentStageFuelFraction`. XML doc citing plan 085.

## Acceptance

- [x] `dotnet test Periapsis.sln` green; report counts.
- [x] `powershell -File unity/sync-plugins.ps1` was run.
- [x] `unity/Assets` compiles as C# 9 (the offline compile project per `AGENTS.md`); grep your edits for broken
      string literals.
- [x] No commit. Report files changed, test counts, any existing test changed and why.
