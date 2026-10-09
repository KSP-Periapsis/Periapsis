# 085-stage-fuel-bar.md — The stage fuel bar shows the fuel that drops next

**Status:** DONE (2026-10-09). The lit row's fuel bar and `CurrentStageFuelFraction` read the tank group that drops next; the dry icon still reads the whole feed set. Deferred: a second whole-feed bar (Future 1).
**Branch:** `085-stage-fuel-bar`
**Fixes:** known-bugs "The HUD stage fuel bar sums every tank, not the current stage's".

## Goal

The fuel bar beside the running stage tells the player when to stage. It reads the fuel left in the tanks the
running engines will drop next, so it falls to zero when that group is empty. On stock `Kerbal X` it empties when
the outer booster pair runs dry, refills to the next pair's level after staging, and so on down to the core.

## Problem

**Observed in code (plan 077 entry, re-read 2026-10-09).**

- **Stage-stack rows.** `StageStack.ComputeFuelFraction` (`sim/Craft/StageStack.cs` ~303) builds the row's thruster
  groups, then sums every feed tank of those groups. Since plan 084, a core engine's feed set is the whole
  asparagus chain: on Kerbal X, tanks of stage 6, 5, 4 and 3, 42 tanks. So the bar beside the lit row moves by
  1/8 of its length while the outer pair burns from full to empty, and it says nothing about when to stage.
- **`FlightHudSnapshot.CurrentStageFuelFraction`.** `DemoFreePlaySession.BuildFlightHudSnapshot` (~1678) sums every
  non-NoFlow tank on the vessel for the thruster's propellants, which is the reported bug. No Unity code reads it
  today (grep), but it is public and tests check its range.
- **The engine "dry" icon** (`BuildIconGroups`) reads the same row fraction. It must keep meaning "these engines
  have nothing left to burn", which is the whole feed set, not the next drop group.

## Solution

**One rule, one helper.** "The tanks that drop next" for a set of feed tanks is the subset whose tank `Stage`
(istg) is the highest among those feed tanks that hold one of the engines' propellants with capacity > 0. The
fraction is the sum of amount over the sum of max for the engines' propellants in that subset, and 0 when there is
no capacity. This is plan 077 decision 6 and the drain order of plan 084 (highest stage first), so the bar empties
exactly when the drain moves on to the next group.

- Put the helper in `sim/Presentation/FlightStagingOverview.cs` (or `sim/Craft/` beside `StageStack`), pure, over
  `ResourceInventory` + a feed-tank index set + propellant names.
- `StageStack` rows: `FuelFraction` becomes the next-drop-group fraction. Add a separate field (e.g.
  `FeedFuelFraction`) for the whole feed set, and use it for the dry-engine icon state. Update the XML docs of
  both fields.
- `CurrentStageFuelFraction` in the snapshot uses the same helper over the activated engines' feed tanks
  (`GetActivatedFeedTankIndices`). With no activated engines or no assembly it falls back to today's sum, so
  probe/toy craft keep working.
- `FlightHud` is unchanged, because it already reads the row's `FuelFraction`. Update only the comment that says
  "that stage's feed-section fuel".

**Harness.** Add `PeriapsisHarness.DescribeStageStack()`. It reports the HUD snapshot's rows: stage, engine counts,
`FuelFraction`, `FeedFuelFraction`, next-to-fire, Δv, plus the snapshot's `CurrentStageFuelFraction`. That gives the
live check exactly what the HUD draws.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/FlightStagingOverview.cs` | Modify | Next-drop-group fraction helper |
| `sim/Craft/StageStack.cs` | Modify | Row `FuelFraction` = next drop group; new `FeedFuelFraction` for the dry icon |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Snapshot `CurrentStageFuelFraction` via the helper |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Comment only |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeStageStack` |
| `tests/...` | New/Modify | Below |

## Implementation Order

1. The helper + unit tests.
2. Stage-stack rows + the dry-icon split + tests.
3. Snapshot field + test.
4. Harness, `dotnet test`, sync, live check.

## Verification

| Check (Kerbal X, stage 7 lit, full throttle) | Before | Expected after |
|---|---|---|
| Lit row's fuel bar at ignition | 1.00 | 1.00 |
| After 10 s | ≈0.88 (whole chain) | ≈0.25 (outer pair 1080 → ~270 LF) |
| When the stage-6 tanks read empty (~13.3 s) | ≈0.83 | 0.00 |
| Right after staging the empty pair | ≈0.83 | the stage-5 pair's level, < 1 |
| Engine icons on the lit row while the core still has fuel | not Dry | not Dry |

The expected numbers follow from the drain order and the mass flow measured in plan 084, not from the code under
test. Read them with `BurnReport` (tank stages) beside `DescribeStageStack` (what the HUD draws).

Unit tests:
- Feed tanks of stages 6 and 3: the fraction covers only stage 6.
- Stage-6 tanks empty: still stage 6 (0.0) until they leave the vessel. An empty group is the staging cue, not a
  reason to skip ahead.
- Single-stage feed: equals the whole-feed fraction.
- Propellant filter: a tank of another resource at a higher stage does not pick the group.
- The dry icon uses the feed fraction.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Engine tiles' own fill (`UpdateTile`) now shows the drop group, not the feed | Low | Same meaning as the bar beside them; noted in the comment |
| A craft whose istg does not match its decouplers shows a group that never drops | Low | The bar then empties and stays at 0 while the engines keep running on lower tanks; the dry icon stays correct |
| `CurrentStageFuelFraction` semantics change | Low | Unused by Unity; range tests still hold |

## Outcome

- **Live (Unity, MCP), stock `Kerbal X`, stage 7, full throttle, `DescribeStageStack` beside `BurnReport`:**

  | Time | Bar (`fuel`) | Stage-6 LF | Old value (`feedFuel`) |
  |---|---|---|---|
  | 0 s | 1.000 | — | 1.000 |
  | 10 s | 0.271 | 292/1080 = 0.270 | 0.893 |
  | 14 s | 0.038 | — | 0.854 |
  | 16 s, stage 6 dry | 0.000 | — | 0.835 |
  | after staging the pair | 0.844 | stage-5 LF 911.7/1080 = 0.844 | — |

  Engines were never shown Dry while the core held fuel. LF/Ox summed over all vessels was unchanged across the drop.
- **Tests:** Sim 1642/1642 (10 new), Data 692/692.
- **Seen, not fixed:** same-stage tanks drain in list order, so the core empties one side's outer booster before the
  other side's (stage 5 on one side began draining at ~10 s while stage 6 still held fuel). Recorded in known-bugs.

## Future Enhancements

1. A second, thinner bar for the whole feed set (total burn left).
