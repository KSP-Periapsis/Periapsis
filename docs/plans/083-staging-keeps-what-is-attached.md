# 083-staging-keeps-what-is-attached.md — Staging hands tanks to the piece they are attached to

**Status:** DONE (2026-10-09). A stage press no longer deletes tanks that belong to a part; dropped pieces take their own tanks. Deferred: debris engines do not burn (Future 1); the "two quick presses" report stays unreproduced.
**Branch:** `083-staging-keeps-what-is-attached`
**Fixes:** a new finding (below). Re-examines known-bugs "Two quick stage presses can leave the primary as a dropped
stage".

## Goal

Pressing stage never deletes fuel. A booster pair dropped full falls away with its fuel aboard. A tank that is still
bolted to the rocket keeps its contents, whatever its stage number says. The only things that leave the rocket at
staging are the parts a decoupler actually cut off, and they take their own tanks with them.

## Problem

**Observed (live, 2026-10-09, stock `Kerbal X` on the pad).** Stage 7 releases the clamps and lights the engines.
Stage 6 fires the first radial decoupler pair. After that press, both dropped boosters report **`tanks=0`**
(`PeriapsisHarness.DescribeStageLayout(4)` and `(5)`). Each should hold three `fuelTank` sets (180 LF / 220 Ox each).
The primary went from 49 tanks to 37: the 12 booster tanks are gone from both vessels.

**Root cause.** The stage press in `DemoFreePlaySession.Step` (around line 2575) does two things, in this order:

1. `World.ReplaceInventory(PrimaryVesselIndex, Staging.ActivateStage(staged))`. `Staging.ActivateStage`
   (`sim/Resources/Staging.cs`) is the pre-tree rule from before decoupler splits existed. It lowers the stage
   counter **and jettisons every tank whose `Stage` is greater than the new counter**.
2. `SplitAtParts(...)` → `World.DecouplerSplit`. This splits the inventory by tank owner (plan 045 Phase C), but
   the boosters' tanks were already deleted in step 1, so the debris gets none.

Step 1 removes tanks by **stage number**, not by attachment. Two consequences:

- A dropped piece always arrives empty. Its mass is dry mass only. Its engines, which keep their activated state,
  have nothing to burn.
- A tank whose `istg` is higher than the counter, but which no decoupler in the fired stage cut off, loses its
  contents while staying on the rocket. This happens when the player reorders stages, when a decoupler was destroyed,
  or with any craft whose `istg` does not match its decouplers. That is fuel deleted from a tank that is still
  attached.

**On the "two quick presses" entry.** Measured on this branch: presses are not lost or merged. Two presses one frame
apart fired stage 7, then stage 6 (counter 7 → 5; three clamp fixtures and two 7-part boosters split off). The
primary kept the pod (`mk1-3pod` root) and its EC. The reported "primary had no EC pool" was not reproduced. The
jettison-by-number rule above is the only mechanism found that removes tanks from a vessel that keeps their part. It
is the likely cause, but this is unconfirmed: that report's 49 → 42 → 30 tank counts do not match Kerbal X's stage
groups.

## Solution

**Tanks with an owner part leave only with that part.** The stage press lowers the counter. It no longer jettisons
any tank that has an `OwnerPartInstanceId`. The decoupler split that follows already gives each piece the tanks its
parts own, and the catalogue dry mass of its parts (plan 062).

**Tanks with no owner keep the old rule.** Probe-fallback and toy inventories built without an assembly have no
owners. For those, stage number is the only information there is, and existing tests rely on it. The rule becomes
"jettison by stage, unowned tanks only".

Design points:

- Put the change in `Staging` as an option, with the default unchanged. Either use a flag ("only unowned tanks"),
  or add a second method that `ActivateStage` and the session both call. `Staging.ActivateStage`'s existing unit
  tests keep their meaning. The session's stage press opts into the owner-aware form.
- `droppedDryMass` is not passed by the session today, so dry mass is untouched. The split already re-derives dry
  mass from the catalogue.
- The debris's `CurrentStage` is the parent's, as today.
- Nothing changes in `World.DecouplerSplit`.

**Harness (expanded on this branch).** `PeriapsisHarness.DescribeStageLayout(vesselIndex)` is already added. It
lists every part with its `istg`, its parent, and the tanks it owns (resource @ tank stage, amount/max), plus the
counter. Add `PeriapsisHarness.StageSequenceReport(craftName, presses)`, which:

- launches a stock craft on the pad;
- presses stage N times, stepping between presses;
- after each press, reports the counter, the vessel count, each vessel's part count and tank count, the total LF/Ox
  across all vessels, and whether vessel 0 still holds a command part.

The conservation line is what proves the fix.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Resources/Staging.cs` | Modify | Owner-aware form of the stage step: unowned tanks only |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Stage press uses the owner-aware form |
| `tests/Periapsis.Sim.Tests/HandoffAndStagingTests.cs` (or a new `StagingKeepsAttachedTanksTests.cs`) | Modify/New | Unit + session tests below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `DescribeStageLayout` (done), `StageSequenceReport` |
| `docs/plans/known-bugs.md` | Modify | New Resolved entry; update the "two quick presses" entry with the measurement |

## Implementation Order

1. `Staging`: owner-aware stage step, with unit tests (owned tanks stay; unowned tanks above the new counter go; the
   counter drops by one; stage 0 is a no-op).
2. Session: the stage press calls it. Add a session-level test: a two-piece assembly with a decoupler in stage 1, a
   tank owned by the lower piece with `Stage = 1`, and a tank on the upper piece. After the press, the debris holds
   the lower tank with its full amount, the primary holds the upper tank, and the total propellant across both
   vessels equals the total before.
3. Add a second session test with a mis-staged tank: an owned tank with `Stage` above the counter and **no**
   decoupler in the fired stage. After the press it is still on the primary, with its amount unchanged.
4. Harness: `StageSequenceReport`.
5. `dotnet test`, `unity/sync-plugins.ps1`, and a live check (below).

## Verification

| Check | Before | Expected after |
|---|---|---|
| Kerbal X: tanks on each dropped booster after the stage-6 press | 0 | 6 (3 × LF + Ox), full |
| LF + Ox summed over all vessels, before vs after each press (zero throttle) | drops by the booster load | equal (± 1e-6) |
| Primary after the stage-6 press | 37 tanks, pod with EC | 37 tanks, pod with EC (unchanged) |
| Existing `Staging.ActivateStage` unit tests | pass | pass, unchanged |
| A mis-staged attached tank (session test) | emptied | kept |

- **Live (Unity, MCP + harness):** `StageSequenceReport("Kerbal X", 3)` at zero throttle. The conservation line must
  hold after every press. Each dropped booster pair's tanks must be listed on the debris (`DescribeStageLayout(i)`).
- **Regression:** the full `dotnet test`. Staging, flight-HUD and stage-stack tests must still pass. Any test that
  asserted a tank vanishes at staging gets read carefully: if its tank has an owner that is not cut off, the old
  assertion was the bug.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Some flight path relied on the jettison to lighten the primary when no decoupler is in the stage | Medium | The primary now stays heavier, which is physically right. The session test for the mis-staged tank pins the intended behaviour |
| Debris now has fuel, so its activated engines could burn | Low | Debris has no thruster path today (`StepDebrisInBubble` applies no thrust). Note it under Future |
| The "two presses" report stays unexplained | Low | The entry is updated with the measurement and kept open as not reproduced |

## Outcome

- **Live (Unity, MCP), stock `Kerbal X` on the pad, zero throttle, `StageSequenceReport(4)`:** LF 8280 / Ox 10120 summed over every vessel, unchanged after each of the four presses. Each dropped booster has 6 tanks (was 0). The pod stays on vessel 0 throughout. Primary tanks 49 → 49 → 37 → 25 → 13. The Unity console had no errors.
- **Tests:** Sim 1618/1618, Data 692/692. The two new session tests fail with the old rule and pass with the new one, so they pin the fix (checked by the implementer, who flipped the rule back and saw both fail).
- **Not checked:** `tools/Headless/Program.cs` still uses the stage-number rule for its own staging. That is out of scope.

## Future Enhancements

1. Debris with a lit engine and fuel should keep burning (real booster separation behaviour).
2. Dropped pieces are named "<name>-debris", and stock craft names show as a localisation key (`#autoLOC_…`). Both
   are naming issues, out of scope here.
