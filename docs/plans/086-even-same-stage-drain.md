# 086-even-same-stage-drain.md — Tanks of one stage drain together

**Status:** DONE (2026-10-09). Equal-stage tanks in a feed set drain in proportion to their contents. The vessel-wide drain overload still drains in list order, on purpose.
**Branch:** `086-even-same-stage-drain`
**Fixes:** known-bugs "Same-stage tanks drain one after another, not evenly".

## Goal

Within an engine's feed set, tanks that drop at the same stage drain together, each in proportion to what it holds,
so they all run dry at the same moment. On stock `Kerbal X` both outer boosters of a pair empty together, the
lateral centre of mass stays on the axis, and the pair burns out at the same time.

## Problem

**Observed in code (plan 085 review, re-read 2026-10-09).** `ResourceInventory.Drain(resourceName, units,
allowedTankIndices)` (`sim/Resources/ResourceInventory.cs` ~190) sorts the allowed tanks by `Stage` descending, then
by list index, and drains them one after another until the request is met. Tanks of equal stage are therefore
emptied one at a time in list order. Plan 084 made a core engine's feed set the whole asparagus chain, so on
Kerbal X the core empties one side's outer booster before the other's: one side goes light first, and that side's
next pair starts draining while the opposite outer booster still holds fuel.

Every assembly-built craft burns through this overload (`PoweredPhysics` ~443 and ~574 via `DrainMix(...,
FeedTankIndices)`). The vessel-wide `Drain(name, units, mode)` overload (toy craft, RCS, EC fallback) is out of
scope. Its doc defines list order on purpose, and nothing reported against it.

## Solution

**One rule.** In the feed-set overload, walk stage groups from highest stage to lowest. Within a group (tanks of
the requested resource, not `NoFlow`, `Amount > 0`), let `total` be the group's summed amount. Take
`min(remaining, total)` from the group and split it across the group's tanks in proportion to `Amount`. When the
take equals the group's total, empty every tank exactly, with no floating residue. Move to the next group only for
what is still unmet. Stage ordering between groups is unchanged (plan 084).

- Because each tank loses a share proportional to its contents, the tanks' amounts keep their ratios, so all tanks
  in a group reach zero on the same step. Full tanks of different sizes stay at equal fill fraction.
- Ordinary stacks (several tanks of one stage under one engine) also drain together now, not top tank first.
  Their combined centre of mass moves down the axis as before, but more smoothly. This is the torque check the
  known-bugs entry asked for. A stack is symmetric about its own axis, so it adds no lateral offset. Verify
  live anyway (below).
- Update the overload's XML doc and the `ResourceInventory` class docs where they say "then list order".
- `DrainablePropellantMass`, `HasDrainablePropellant` and `MixBurnTimeAvailable` sum the same set and need no change.

**Harness.** Add `PeriapsisHarness.DrainBalanceReport(double seconds, double dt = 0.02)`. Turn stability assist off,
burn at full throttle (the same way `BurnReport` does), then report for LiquidFuel per tank stage the number of
tanks, summed amount/max, and the **min and max fill fraction** across that stage's tanks. Also report the vessel's
attitude change in degrees over the burn (`EffectiveAttitude` before vs after) and `|AngularVelocity|` at the end.
Restore stability assist to its previous state afterwards.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Resources/ResourceInventory.cs` | Modify | Proportional drain within an equal-stage group, feed-set overload only |
| `tests/Periapsis.Sim.Tests/EvenStageDrain086Tests.cs` | New | Unit tests below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DrainBalanceReport` |

## Implementation Order (one commit each)

1. Proportional drain + unit tests; `dotnet test` green.
2. Harness `DrainBalanceReport`; sync plugins; live check on Kerbal X.

## Verification

Unit tests:
- Two equal tanks of stage 6 (400 each), drain 200: both at 300.
- Unequal amounts 300 and 100 in stage 6, drain 200: 150 and 50 (proportional), so both empty together on a
  further drain of 200.
- Request larger than the stage-6 group: stage 6 empties exactly (both 0, no residue), the rest comes from stage 5
  proportionally.
- `NoFlow` tank and a tank of another resource in the group are untouched and do not count in `total`.
- Stage ordering from plan 084 still holds: stage 3 is untouched while stage 6 holds fuel.
- The existing 084 tests stay green, unchanged.

Live (Unity, MCP), stock `Kerbal X`, released from the clamps, stage 7 lit, full throttle, SAS off:

| Check | Before (085 review) | Expected after |
|---|---|---|
| Stage-6 LF min vs max fill fraction after 8 s | one booster ~0, the other ~full | equal within 0.01 |
| Stage-5 LF while stage 6 still holds fuel | already draining on one side | untouched (full) |
| Attitude drift over 8 s with SAS off | (not measured) | report the number; must not exceed the pre-change value |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A stack's tank presenters show fuel leaving every tank at once | Low | Matches the stage-group meaning; no presenter assumes order |
| Floating residue leaves a tank at 1e-12 and keeps a group "non-empty" | Medium | Empty the whole group exactly when the take equals its total; test it |
| Per-step allocation in the hot path | Low | Group with a small reused list; no LINQ in the loop |

## Outcome

- **Live (Unity, MCP), stock `Kerbal X` on the pad, stage 7 (engines + clamps), full throttle, SAS off,
  `DrainBalanceReport`:**

  | Time | Stage 6 LF (6 tanks) | Stage 5 LF (6 tanks) | Nose drift / spin |
  |---|---|---|---|
  | 8 s | 428.8/1080, fill 0.3970 to 0.3970 | 1080/1080 (untouched) | 0.02° / 0.0002 rad/s |
  | 15 s | 0/1080, all six empty on the same step | 960.4/1080, fill 0.8893 to 0.8893 | 0.07° / 0.0003 rad/s |

  Spread across a stage's tanks stayed 0.0000. Before the change, one side's booster emptied while the other was
  still full (085 review). The pre-change drift was not A/B'd; 0.07° over 7 s with SAS off is negligible.
- **Tests:** Sim 1647/1647 (5 new; one 084 test that asserted list order now asserts the shared drain), Data 692/692.
- **One 084 test changed:** `Drain_keeps_list_order_within_a_stage…` became `Drain_shares_within_a_stage…` (75/75
  instead of 50/100). It encoded the behaviour this plan removes.
