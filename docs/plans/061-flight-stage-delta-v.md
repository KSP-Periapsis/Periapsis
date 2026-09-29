# 061-flight-stage-delta-v.md — Δv in the stage stack and a staged burn gauge

**Status:** PLAN (awaiting approval). Branch `059-playtest-fixes` (playtest branch) or its own `061-flight-stage-delta-v`.

## Goal

In flight, each stage in the stage stack shows the Δv it has left instead of a fuel percentage, and the craft's
total is visible. The node's burn gauge shows how the burn splits across stages: the part the active stage can
deliver in one colour, the part that needs later stages in another, and any part the whole craft cannot deliver
in red.

---

## Problem

### Observed (user, playtest 2026-09-29)
- "Percentage for remaining fuel is not really informative, I'd rather have dV there."
- "The burn gauge for a node should have a different colour for the next-stage burn, red if we are lacking dV
  left in the craft."

### Current state (from the code)
- Stage stack: `StageStackRow.FuelFraction` (fraction of the stage's propellant units left), drawn by
  `FlightHud.PositionStageFuelBar` as a bar with a percentage.
- Burn gauge (`FlightHud.UpdateBurnBar`): one fill colour; `BurnStagingRequired` from
  `BurnEstimate.Compute`, which knows only the **active** thruster's capacity (`StageDeltaVCapacity`). There is no
  flight-side figure for later stages or the craft total.
- The editor has per-stage Δv (`EditorStageAnalysis.Analyse`): stages fired highest-first, decouplers drop their
  side before the stage's engines burn, feed tanks drain between stages. It runs on an `EditorAssemblyDraft`
  with **full** tanks from the part configs, so it cannot be used in flight as is.

---

## Solution

### A. Flight stage analysis (sim)
- `FlightStageAnalysis.Analyse(assemblyParts, inventory, activatedPartIds, catalogue, densities, …)` →
  per-stage rows `(Stage, DeltaV, BurnTime)` plus the craft total. Same stage walk as the editor (firing order,
  decouple-then-burn, drain between stages) but masses and propellant come from the live `ResourceInventory`
  (tank `Amount`, dry masses of surviving parts), and already-fired stages are skipped.
- Extract the shared walk from `EditorStageAnalysis` so both callers use one implementation with a
  "mass/propellant source" seam: editor = config full tanks, flight = live inventory. The editor's numbers and
  tests must not change.
- The active stage uses the activated engines (the same set `ActiveEngines.BuildThruster` uses), so its Δv equals
  `BurnEstimate.StageDeltaVCapacity` (asserted in a test).
- Vacuum Isp (as `BurnEstimate` uses today). Atmospheric Isp is out of scope.
- Cost: recompute on staging, decoupling and resource changes, throttled (not per frame); cache on the session.

### B. Stage stack shows Δv (HUD)
- `StageStackRow` gains `DeltaVMetresPerSecond`; the fuel bar label shows `NNN m/s` (the bar can still fill by
  fraction). The stack header or the active row shows the craft total.

### C. Staged burn gauge (HUD)
- Snapshot gains `BurnActiveStageDeltaV` and `CraftTotalDeltaV` (or the per-stage list).
- The gauge splits by the node's Δv: **active stage** part in the current colour, **later stages** part in a
  second colour (amber), **beyond the craft total** in red. During a burn the split re-derives from the live
  remaining Δv, so the amber band shrinks as stages are spent.
- "> STAGE" stays; a new "SHORT n m/s" line (red) when the craft total is less than the node's Δv.

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorStageAnalysis.cs` | Modify | Extract the shared stage walk behind a mass/propellant source |
| `sim/Craft/FlightStageAnalysis.cs` | New | Live-inventory per-stage Δv and craft total |
| `sim/Craft/StageStack.cs` | Modify | `StageStackRow.DeltaVMetresPerSecond` |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Active-stage and craft-total Δv for the gauge |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Cache the analysis; fill rows and snapshot |
| `unity/.../Scripts/FlightHud.cs` | Modify | Δv label on the stage bar; three-band burn gauge; SHORT line |
| `tests/Periapsis.Sim.Tests/FlightStageAnalysisTests.cs` | New | See Verification |
| `tests/Periapsis.Sim.Tests/EditorStageAnalysis*Tests.cs` | Unchanged | Editor results must be identical |

---

## Implementation Order
1. Extract the stage walk from `EditorStageAnalysis`; editor tests green and unchanged.
2. `FlightStageAnalysis` on the live inventory + tests.
3. Session cache + `StageStackRow` / snapshot fields.
4. HUD: stage-bar Δv label, three-band gauge, SHORT line.
5. Harness in the Editor: two-stage craft on the pad and in orbit with a transfer node.

---

## Verification

**Unit:** a craft analysed full in flight equals the editor analysis (every stage, 1e-6); after burning half a
stage's propellant its Δv equals the rocket equation on the remaining mass; after decoupling, the dropped stage
is gone and the rest match; active-stage Δv = `BurnEstimate.StageDeltaVCapacity`; craft total = sum of rows.

**Harness:** on the pad the stage stack's Δv matches the VAB's for the same craft; a node larger than the active
stage shows an amber band, larger than the total shows red plus "SHORT"; the bands update during the burn and
after staging.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Refactoring the editor walk changes the VAB numbers | Medium | Editor tests unchanged and green; compare a stock craft before/after |
| Cross-feed / shared tanks between stages mis-attributed | Medium | Reuse the editor's feed-section logic, do not re-derive it |
| Recomputing every frame costs GC | Low | Recompute on change, throttled; allocation-free row reuse |
| Vacuum Isp overstates Δv in atmosphere | Low | Labelled as vacuum; atmospheric Δv is a future enhancement |

## Future Enhancements
1. Atmospheric Δv at the current altitude/pressure.
2. Per-stage burn time and TWR in the stage stack.
