# Plan 1504: allocation of a burning large craft

**Branch:** `1504-burn-allocation`. **Status:** implemented. **Follows:** plan 1487 (CPU audit), which measured 4.3 MB a frame and a 1.3 ms GC pause for a burning 601-part craft and left it for its own plan.

## Goal

Owner (2026-11-05): CPU cost is a high priority, most players have modest computers. A burning 601-part craft (`tools/gen-big-craft.py ... 8`) allocated about 4.2 MB a frame, so the garbage collector ran
1.3 times a frame and paused 2 to 3 ms. Find the allocating sites with `PERIAPSIS_FRAME_PROF=alloc` and remove them without changing what the sim computes (bit for bit), and make the HUD's thrust-to-weight and
fuel readouts cheap.

## 1. Where the allocation was (KiB a frame after the warm-up, `-harness launch`, 601 parts, burning)

| Scope | KiB | What allocated |
|---|---|---|
| `x.drain` inside `fs.step-with-attitude` (`PoweredPhysics.StepWithThrusterAttitude`) | **2463** | one `DrainMix` per thruster group (51 groups) and per propellant, and each one copied the whole tank array (about 20 KB) plus a sort list, a closure and a comparer |
| `BuildThrusterGroups` (`pw.thruster-groups` 292, `hud.twr` 230, `hud.fuel-fraction` 275, `an.thruster-groups`, stage rows) | **about 1000** | called 3.7 times a frame with the same inputs, each call built 51 groups (a `HashSet`, a dictionary and a thruster each) |
| `capture-frame` | 287 | the 601 `RenderPartSnapshot`s built again every frame: one 220 KB array on the large object heap |
| `EngineModes.TryReadMultiMode` (in `StepEngineAutoSwitch`) | 81 | walked the part config's nodes and built value lists for every activated engine on every tick |
| `StageWalk.CollectDescendants` (`hud.flight-analysis`, every 0.25 s) | 78 | the descendant set of every decoupler built again on every analysis (164 sets, 600 KiB a run) |

## 2. Fixes

1. **One copy of the tanks for all groups** (`sim/Resources/ResourceInventory.cs`). `Drain` to a set of tank indices now works through `DrainInto` on an array the caller owns, and `DrainBatch` applies the
   drains of every group to one copy (`PoweredPhysics` uses it in `StepWithThrusterGroups` and `StepWithThrusterAttitude`). The sort of the drain order uses one comparer and one list per thread. The result
   is the fold of the single drains, value for value; an inventory that nothing drained from is returned as it is. Test: `DrainBatchTests` (bitwise equal to the fold over 25 random inventories with drop
   stages, nothing-drained returns the source, the source is not changed).
2. **`BuildThrusterGroups` keeps its last answers** (`sim/Craft/ActiveEngines.cs`). Six per thread, each with copies of the inputs it was built from: the part list (reference and count), the catalogue and the
   decoupler set (reference), the activated set, the engine limits, modes, densities and flame-outs (by value) and the owner and resource name of every tank (not the amounts, which the groups do not read).
   Equal inputs give the same list; any difference builds a new one. Test: `ThrusterGroupMemoTests` (equal inputs give the kept list and it equals a fresh build, and each of the activated set, a limit, a
   mode, a flame-out, a tank owner and the part list changing gives a new, correct answer).
3. **Render parts kept while their inputs stand still** (`sim/Presentation/SimPresentationAdapter.cs`). The static part data was already kept per part list; the last built `RenderPartSnapshot` list is now kept
   in it with copies of the twelve per-frame inputs (wheel, chute, deploy, variant, deflection, mode, broken, servo, module-state maps, the burning and deployed sets, the control frame). A missing map and an
   empty one are one state. The lists are never edited, so a frame that still holds the older one sees the same contents. Test: `RenderPartsMemoTests`.
4. **`EngineModes.TryReadMultiMode` read once per part definition** (`ConditionalWeakTable`), as `ListModes` already was.
5. **`StageWalk.CollectDescendants` keeps each answer per part list** (keyed by `PartListLineage.RootOf`, as the children index is); the sets are read-only to every caller.

The HUD's thrust-to-weight (`hud.twr`) and fuel fraction (`hud.fuel-fraction`) needed no throttle: they were `BuildThrusterGroups` calls and are now a comparison of inputs.

## 3. Not done, with the number

Allocated a frame after the change (KiB): `pose-nodes` 176 (`vessel-update` 103, `pn.bodies` 49), the stage analysis 100 when it runs on the main thread (189 before the descendants cache; the game runs it on a worker,
`AsyncFlightAnalysis`; the harness does not), `pw.advance-powered` 85 (`aero.sample` 24, `fs.surfaces-find` 20, `pw.rcs-build` 27, `pw.gimbal-build` 17), `fp.*` 33, `hud.fuel-fraction` 40
(a `HashSet` of the feed tanks). None is over 0.2 MB.

## 4. Files

| File | Change |
|---|---|
| `sim/Resources/ResourceInventory.cs` | `DrainInto`, `DrainBatch`, per-thread drain comparer and order list |
| `sim/Physics/PoweredPhysics.cs` | the two group drains go through `DrainBatch` |
| `sim/Craft/ActiveEngines.cs` | `BuildThrusterGroups` memo (`GroupsMemo`), the old body is `BuildThrusterGroupsUncached` |
| `sim/Presentation/SimPresentationAdapter.cs` | `RenderPartsMemo` in `StaticParts` |
| `sim/Craft/EngineModes.cs` | `TryReadMultiMode` cached per definition |
| `sim/Craft/StageWalk.cs` | `CollectDescendants` cached per list |
| `tests/Periapsis.Sim.Tests/DrainBatchTests.cs`, `ThrusterGroupMemoTests.cs`, `RenderPartsMemoTests.cs` | new |

## 5. Verification

Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` and, with `PERIAPSIS_KSP_INSTALL` set, the stage, fuel, engine, thruster, render, drain, spool, snapshot, propellant, burn, intake
and jet classes (765 tests, 1 skipped). Harness `launch`, `staging` and `fuel-flow` exit 0. `godot/` and the solution build with 0 warnings.

## Outcome

Before is a worktree of `origin/main`, after is this branch, run in turn on the same machine (`-harness launch -craft <601-part craft>`, `PERIAPSIS_QUALITY=0`, no frame cap, `PERIAPSIS_FRAME_PROF=1`
for milliseconds and `=alloc` for allocation, 900 frames of 1/30 s, a fresh `-saves`/`-content-settings`/`-game-settings` each; two runs of each for milliseconds).

| Measure (a frame, after the warm-up) | Before | After |
|---|---|---|
| Allocated (KiB) | 4219, 4203 (4203 in the allocation run) | **584, 585** (577) |
| `session-step` (ms) | 14.1, 8.4 | **6.6, 6.5** |
| `pw.advance-powered` (ms) | 8.7, 4.3 | **3.0, 3.1** |
| `pw.thruster-groups` (ms) | 1.39, 1.07 | **0.37, 0.35** |
| `hud-update` (ms) | 3.10, 2.34 | **1.24, 1.24** |
| `hud.twr` / `hud.fuel-fraction` (ms) | 0.84 and 0.75, 0.60 and 0.58 | **0.06 and 0.13, 0.06 and 0.17** |
| `capture-frame` (ms) | 0.79, 0.54 | **0.24, 0.23** |
| GC pause of the last collection (ms) | 2.7, 2.3 | **0.7, 0.7** |
| Collections in 900 frames (gen0 / gen1 / gen2) | 1202, 1166 / 303, 306 / 9, 10 | **473, 473 / 150, 143 / 9, 9** |
| Wall frame mean (ms, vsync and the shared machine bound it) | 46.6, 33.3 | 32.7, 31.0 |

At 60 frames a second the collections are 78 a second before and 32 after (gen0). Allocation is 86 % lower, the step's main-thread time is about 40 % lower on this craft, and the HUD readouts that were
0.7 ms are 0.1 to 0.2 ms.

Tests: quick tier Data 1294 passed, Sim 5692 passed and 1 skipped (two `Passed!` lines); the targeted install-backed set above 765 passed, 1 skipped; `DrainBatchTests` (3), `ThrusterGroupMemoTests` (6),
`RenderPartsMemoTests` (4). Warnings: `godot/Periapsis.Godot.csproj` 0, solution 0.
