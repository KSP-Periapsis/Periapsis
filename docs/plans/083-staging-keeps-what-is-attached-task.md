# 083 task — staging hands tanks to the piece they are attached to

Read `docs/plans/083-staging-keeps-what-is-attached.md` first. Follow `AGENTS.md`:

- stay inside the repo;
- C# 9 under `unity/Assets`;
- no `==` on floats;
- kg in the sim;
- no trademarks.

Branch `083-staging-keeps-what-is-attached` is checked out. **Do not commit.**

## Context to read

- `sim/Resources/Staging.cs`, `sim/Resources/ResourceInventory.cs` (`Jettison`, `WithCurrentStage`), and
  `sim/Resources/ResourceTank.cs` (`OwnerPartInstanceId`, `Stage`)
- `sim/Presentation/DemoFreePlaySession.cs`: the `if (_controls.StageRequested)` block (~2575)
- `sim/Presentation/PartActions.cs`: `SplitAtParts` (~491)
- `sim/World/World.cs`: `DecouplerSplit` (~919), the inventory split by owner (~1117)
- Tests: `tests/Periapsis.Sim.Tests/HandoffAndStagingTests.cs`, `FlightStagingOverviewTests.cs`, and any session
  staging test (grep `StageRequested: true` under `tests/`). Read `AGENTS.md` "Writing a flight test" before
  building a session fixture.
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `DescribeStageLayout` (already added on this branch),
  `LaunchStock`, `RequestStage`, `StepSim`, `HoldThrottle`, `LaunchClampTest` (copy its shape)

## Block A — owner-aware stage step (sim)

- [x] `Staging` gets an owner-aware variant. It lowers the counter by one and removes only tanks that have **no**
      `OwnerPartInstanceId` and a `Stage` above the new counter. Use an optional parameter defaulting to today's
      behaviour, or a separate method; either is fine. Document why (XML doc, citing plan 083).
- [x] The session's stage press uses the owner-aware variant. Update the comment there.
- [x] Unit tests: owned tanks with a high stage are kept; unowned tanks with a high stage are removed; the counter
      drops by one; stage 0 is a no-op. Existing `ActivateStage` tests remain untouched and pass.

## Block B — session tests

- [x] Decoupler test (plan, Implementation Order step 2). Two pieces split by a decoupler in the fired stage. Assert:
      the debris holds the lower tank, full; the primary holds the upper tank; LF+Ox summed over all
      `World.Vessels` inventories is equal before and after (epsilon). Build the fixture from existing staging/split
      tests and use real stock densities.
- [x] Mis-staged tank test (step 3). An owned tank with `Stage` above the counter, and no decoupler in the fired
      stage. After the press it is still on the primary, with its amount unchanged.
- [x] Run the whole suite. If an older test asserted that an **owned** tank vanishes at a stage press without being
      cut off, report it in your summary with the test name. Do not quietly rewrite it. If it is clearly asserting
      the old bug, update it and say so.

## Block C — harness

- [x] `PeriapsisHarness.StageSequenceReport(string craftName, int presses, int stepsBetween = 10)`. It does:
      - `LaunchStock(craftName, "pad")`, then return "launching" if the session is not ready yet. `Launch` reloads
        the scene, so the caller polls. Alternatively, mirror how `LaunchClampTest` handles it.
      - When ready: `HoldThrottle(0)`, then for each press call `RequestStage()` and `StepSim(stepsBetween, 0.02)`.
      - After each press, report: the counter; the vessel count; per vessel, its parts, its tanks and the `Kind`;
        the total `LiquidFuel` and `Oxidizer` summed over every vessel's inventory; and whether vessel 0 contains a
        part whose catalogue definition is a command part. If that check is awkward, use "contains the original
        root part id".
      Use the C# 9 rules (no `with` on structs). Put an XML doc on it, citing plan 083.
      Easier alternative: split it into `StageSequenceReport(int presses, int stepsBetween)`, run on an already
      launched craft. That is acceptable, and preferred if the launch handshake is awkward.

## Acceptance

- [x] `dotnet test Periapsis.sln` is green. Report the counts.
- [x] `powershell -File unity/sync-plugins.ps1` was run.
- [x] `unity/Assets` compiles as C# 9. Use the compile-check recipe in `AGENTS.md` "Compile-checking without the
      Editor", or report that it was not run.
- [x] No commit.

Report the files changed, the test counts, and anything surprising.
