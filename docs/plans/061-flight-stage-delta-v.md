# 061-flight-stage-delta-v.md — Δv in the stage stack and a staged burn gauge

**Status:** DONE (squash-merged to `main` as `1c9e04e`; status line corrected in plan 063 — it was never updated from the approval stage). Branch `061-flight-stage-delta-v`. Researched 2026-09-29. This revises the
first draft of the same date, and three of that draft's claims turned out not to hold against the code (marked
**Correction** below).

## Goal

In flight, each stage in the stage stack shows how much Δv it has left instead of a fuel percentage, and the
craft's total Δv is visible. The burn gauge for a node shows how the burn splits across stages. The part the
active stage can deliver is drawn in one colour, the part that needs later stages in amber, and any part the
whole craft cannot deliver in red.

---

## Problem

### Observed (user, playtest 2026-09-29)
- "Percentage for remaining fuel is not really informative, I'd rather have dV there."
- "The burn gauge for a node should have a different colour for the next-stage burn, red if we are lacking dV
  left in the craft."

### Current state
- **Stage stack.** `StageStack.BuildStageStack` (`sim/Craft/StageStack.cs`) produces a `StageStackRow` per
  stage, highest stage first.
  - `FuelFraction` (from `ComputeFuelFraction`) is Σ amount / Σ max over the stage's feed tanks. It also drives
    the tile fuel bars and the `Dry` icon state.
  - `FlightHud.PositionStageFuelBar` (uGUI) draws a bar next to the burning or next row, with a 40 px `"NN%"`
    label.
- **Burn gauge.** `FlightHud.UpdateBurnBar` draws one vertical 18×160 px bar with a single fill `Image`.
  - It has three states: an active burn (blue, remaining/original), pre-burn (grey, or green at T-0), and idle.
  - `"> STAGE"` is prepended in amber `#FF9933` when `BurnStagingRequired`.
- **Burn capacity is vessel-wide and knows only the active engines.** `BurnEstimate.Compute`
  (`sim/Vessel/BurnEstimate.cs`) takes `_thruster`. That comes from `DemoFreePlaySession.RecomputeThrusterFromActivated`:
  all activated engines, with no feed-section split.
  - `BurnEstimate.Compute` counts propellant with `MixBurnTimeAvailable` in AllVessel mode. Tanks behind a
    decoupler (an upper stage's fuel) therefore count towards the *active* stage.
  - Physics (`PoweredPhysics`) and the editor walk both respect feed sections. So `StageDeltaVCapacity`
    overstates the active stage's Δv on every multi-stage craft.
  - Nothing in flight computes Δv for later stages or a craft total.
- **The editor walk cannot be reused as is.** `EditorStageAnalysis.Analyse` (`sim/Craft/EditorStageAnalysis.cs`)
  walks stages highest first. For each stage it drops the stage's decouplers with their descendants, burns,
  then drains the burned tanks.
  - It reads the part config in three places: `ComputePartMasses`, `StartingResourceMass`, and the RESOURCE loop
    in `BuildSyntheticInventory`. All three assume full tanks.
  - Its ancestry is `EditorAssemblyDraftEntry.ParentEntryId`.
  - Each stage's Δv counts **only that stage's own engines**. The class remark says "activated at or above it",
    which the code does not do.
  - Fuel burned is the whole `Amount` of every feed tank holding a mix resource, **not** ratio-limited. An
    off-ratio tank set therefore counts its leftover as burned.
- **Nothing caches.** `BuildFlightHudSnapshot` runs up to three times a frame (`FlightHud`, `DemoFreePlayHost`,
  `Navball`) and rebuilds the stage stack each time. The session has no staging event. Staging is an inline
  block that fires the stage, calls `Staging.ActivateStage`, calls `World.DecouplerSplit`, then recomputes the
  thruster.

### Corrections to the first draft
1. **"Active-stage Δv = `BurnEstimate.StageDeltaVCapacity`" is false in general**, for the AllVessel reason
   above. Equality holds only for a craft whose tanks all lie in one feed section. This plan replaces the
   gauge's capacity with the feed-section figure instead of asserting the two agree.
2. **"Masses come from the live `ResourceInventory`" is not possible for dry mass.** The inventory holds one
   aggregate `DryMassKg`. `World.DecouplerSplit` divides it between the halves **by part count, not by mass**.
   Per-part dry mass exists only as `CraftAssemblyPart.MassKg`. That split is itself a physics defect. It is
   out of scope here and is filed in known-bugs (Block 6).
3. **"Full craft in flight equals the editor to 1e-6" is doubtful.** The editor takes dry mass from the draft's
   `MassTonnes` or the config `mass`. Flight takes it from `CraftMassEstimate`. The ids also differ (entry id vs
   `PartInstanceId`). The equality test must build both inputs from the **same** part list, not compare the
   editor against a spawned session.

---

## Solution

### A. One stage walk, two sources (sim)
- Extract the walk from `EditorStageAnalysis` into a shared `StageWalk`. It takes:
  - the part list as `CraftAssemblyPart`s, with ancestry via `ParentInstanceId`;
  - a **source** answering, for each part, its dry mass and its tanks (resource, amount, max, flow mode);
  - a **burning-engines rule** per stage.
  - The walk itself is unchanged: highest stage first, decouple-then-burn, then drain.
- The two sources:
  - **Editor:** the part config with full tanks, as today.
  - **Flight:** dry mass is `CraftAssemblyPart.MassKg` of the surviving parts, and tanks are the live
    `ResourceInventory` tanks keyed by `OwnerPartInstanceId`.
- The two burning-engines rules:
  - **Editor:** this stage's own engines. That is today's behaviour and the editor's numbers must not change.
    Correct the class remark to match.
  - **Flight:** the activated engines still attached, plus the engines each later stage lights. A sustainer lit
    two stages ago keeps burning in the rows below it, as it does in physics.
- **Fuel burned is ratio-limited** in both callers. Use the feed-section `MixBurnTimeAvailable` × ṁ, which is
  what `BurnEstimate` and physics already mean by usable propellant. This changes the editor's Δv only for
  off-ratio tank sets. It is a correction, not a regression, and a pinned before/after test shows balanced
  stock craft are unchanged. **This is a decision for approval:** the alternative is to keep the editor's
  whole-tank rule behind the seam and accept that the VAB and the flight HUD disagree for off-ratio craft.
- Vacuum Isp, ṁ-weighted across groups, as both use today. Atmospheric Δv is out of scope.

### B. Flight stage analysis (sim)
- `FlightStageAnalysis` runs the shared walk for the primary vessel and returns rows
  (stage, Δv, burn time) and the craft total.
  - It uses the flight source and the flight rule.
  - Stages already fired (stage > `CurrentStage`) are skipped.
  - The first row is the **active stage**: the activated engines on their current feed sections.
- The burn gauge's capacity comes from the active row, not `BurnEstimate.StageDeltaVCapacity`.
- `BurnEstimate.Compute` keeps its duration and countdown maths. Its AllVessel capacity is replaced by the
  feed-section capacity, so `BurnStagingRequired` and warp-to-node (which also calls it) agree with the gauge.
- **Cache on the session.** Recompute when the key changes, where the key is:
  - `CurrentStage`;
  - the vessel's part count;
  - the activated-set count;
  - total propellant rounded to 0.1 % of the craft total.
  Recompute at most every 0.25 s while engines burn. The three per-frame snapshot callers read the cache. Reuse
  the row list, with no allocation per frame.

### C. Stage stack shows Δv (HUD)
- `StageStackRow` gains `DeltaVMetresPerSecond`. `FuelFraction` stays, because it drives the tile bars and the
  `Dry` icon.
- The stage fuel bar still fills by fraction. Its label becomes `"NNN m/s"` (at 10 km/s or more, `"12.3 km/s"`),
  and it is widened from 40 px to fit.
- The stack header shows the craft total: `"Σ NNNN m/s"`.
- Label that the figures are vacuum Δv (a short "vac" suffix on the total).

### D. Staged burn gauge (HUD)
- The snapshot gains `BurnActiveStageDeltaV` and `CraftTotalDeltaV`.
- The single fill becomes three stacked `Image` bands, laid out by anchors within the existing bar and scaled
  to the node's Δv (or to the original Δv during a burn):
  - **Active:** min(node, active stage), drawn in today's colour for the state.
  - **Later stages:** min(node, total) − active, drawn amber `#FF9933`, matching `"> STAGE"`.
  - **Short:** node − total when positive, drawn red.
- During a burn, the bands are derived again from the *remaining* node Δv and the live analysis. The amber band
  shrinks as the active stage burns, and moves into the active band after staging.
- `"> STAGE"` stays. The orphaned `_burnBarStagingLabel` (always `""` today) becomes a red `"SHORT n m/s"` line,
  shown when the node needs more than the total.

---

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/StageWalk.cs` | New | Shared walk with mass/tank source and burning-engines rule |
| `sim/Craft/EditorStageAnalysis.cs` | Modify | Becomes the editor source + rule over `StageWalk`; remark corrected |
| `sim/Craft/FlightStageAnalysis.cs` | New | Live-inventory source, cumulative-engines rule, skip fired stages |
| `sim/Vessel/BurnEstimate.cs` | Modify | Feed-section capacity instead of AllVessel |
| `sim/Craft/StageStack.cs` | Modify | `StageStackRow.DeltaVMetresPerSecond` |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | `BurnActiveStageDeltaV`, `CraftTotalDeltaV` |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Cache the analysis; fill rows, snapshot and burn estimate from it |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Δv label and total; three-band gauge; SHORT line |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Spawn a craft in circular orbit; add a node |
| `tests/Periapsis.Sim.Tests/StageWalkTests.cs` | New | Synthetic parts, no install needed |
| `tests/Periapsis.Sim.Tests/FlightStageAnalysisTests.cs` | New | See Verification |
| `tests/Periapsis.Sim.Tests/EditorStageAnalysisTests.cs` | Modify | Add an exact before/after pin; existing tests unchanged |
| `docs/plans/known-bugs.md` | Modify | File the part-count dry-mass split in `DecouplerSplit` |

---

## Implementation Order
1. **Pin the editor.** Add a test that records today's exact per-stage Δv for the two decoupler craft in the
   existing tests, plus one synthetic craft that needs no install. This runs *before* any refactor.
2. Extract `StageWalk` and move the editor onto it. The pins, and every existing editor test, stay green.
3. Switch fuel to ratio-limited, with an off-ratio test showing the correction. Balanced pins are unchanged.
4. `FlightStageAnalysis` and its tests. Move `BurnEstimate` to feed-section capacity. Run the plugin sync.
5. Session cache, `StageStackRow`, the snapshot fields, and the estimate wired from the cache.
6. HUD: the Δv label and total, the three-band gauge, and the SHORT line.
7. Harness orbit spawn and node, then the in-Editor verification.

---

## Verification

**Unit (sim):**
- The editor pins are unchanged to 1e-9 after the refactor, and balanced craft are unchanged after the
  ratio-limited switch.
- An off-ratio tank set gives the rocket-equation Δv on the mix-limited mass, computed by hand in the test from
  declared amounts, densities and Isp.
- Flight on full tanks with the same part list equals the editor to 1e-6.
- After draining half of the active stage's feed tanks, its Δv equals Isp·g₀·ln(m₀/m₁). m₀ and m₁ are summed
  independently from `MassKg` and tank amounts.
- After decoupling, the dropped stage has no row and the remaining rows equal a fresh analysis of the upper
  stack.
- A sustainer lit in stage 2 contributes to stage 1's row in flight but not in the editor.
- The craft total equals the sum of the rows.
- An engine with no reachable tank gives 0 Δv without an exception.
- Two-stage craft: `BurnEstimate` capacity equals the active row, and is strictly less than the old AllVessel
  figure. This is the regression the correction is about.

**In Editor (harness and a look at the screen):**

| Check | Expected (known independently) |
|---|---|
| Two-stage craft on pad | Each stage's m/s equals the VAB's stage figures for the same craft (within 1 m/s); header total = VAB total |
| In orbit, node < active stage Δv | Gauge all active colour, no amber, no SHORT |
| Node between active and total | Amber band = node − active; "> STAGE" shown |
| Node > total | Red band = node − total; "SHORT n m/s" with that n |
| Burn the node through staging | Amber shrinks during the burn and becomes active after staging; row Δv falls steadily and matches the rocket equation at a sampled point |
| Profiler during a burn | No per-frame GC from the analysis (recompute ≤ 4 Hz) |

**Regression:** the existing editor staging UI numbers, the tile fuel bars and the `Dry` icon, warp-to-node,
and the whole sim test suite stay green (report passed/total).

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Refactor changes the VAB numbers | Medium | Exact pins written before the refactor; range tests alone are too loose |
| Ratio-limited fuel changes VAB Δv for off-ratio craft | Low | Deliberate correction, flagged for approval; balanced craft pinned unchanged |
| Flight dry mass (`MassKg`) ≠ physics mass after a split (part-count share) | Medium | HUD uses per-part masses (the correct figure); physics defect filed separately |
| `BurnEstimate` change alters warp-to-node lead time | Low | It becomes consistent with physics; check warp-to-node in the Editor |
| Editor tests silently pass without the install | Medium | New tests use synthetic parts where possible; report which ran |
| No crossfeed/fuel-line model | Low | Same as physics today; the walk inherits any future feed model |
| Label width at large Δv | Low | km/s format; widen the label |

## Future Enhancements
1. Atmospheric Δv at the current altitude/pressure (needs the full Isp curve, not just keys 0 and 1).
2. Per-stage burn time and TWR in the stage stack.
3. Align the editor with the flight's cumulative-engines rule (sustainers), as an explicit VAB change.

---

## Outcome (as shipped)

Delivered: the shared `StageWalk`, `FlightStageAnalysis`, per-stage Δv on the stage stack and a Σ total, the
staged burn bar (active / later / short bands, `SHORT` line), and the feed-section burn estimate. Sim suite green
(1295/1295 at the last run). Findings from playtesting that changed the design:

- **`CraftAssemblyPart.MassKg` in flight is the spawn-time WET mass** (dry + loaded propellant). The live tanks
  carry the propellant too, so summing `MassKg` counted it twice and understated Δv (~200 m/s on a flown craft).
  Flight dry mass now comes from the catalogue. The "per-part masses are the correct figure" line in the
  risk table above was wrong for that reason.
- **Saved vessels lost tank owners.** `FlightSave` neither wrote nor read `OwnerPartInstanceId`, and
  `World.SplitInventory` dropped it, so after a load every feed section looked empty and the analysis read 0.
  Both now keep it; saves written before this have no owners until the craft is relaunched.
- **Cumulative-engines rule, revised.** A stage counts its own engines whether or not they are lit (nothing is
  lit on the pad), plus engines from higher stages that are lit and still attached; a lit engine from an
  already-fired stage keeps its own row so the burning stage does not vanish. Decoupled engines are filtered out
  of later stages inside the walk, and mixed feed sections use a flow-weighted combined mix.
- **Burn bar.** The staging cue and the active band both come from the analysis (`ActiveStageDeltaV`, which skips
  burnt-out rows) so they cannot disagree. While burning, the active/later split is frozen and only re-taken on a
  staging event or a node edit, because remaining node Δv (thrust-integrated) and stage Δv (rocket equation)
  never fall by exactly the same amount. 100% of the bar is the node's original Δv.
- **Burn duration is staged.** `FlightStageAnalysis.BurnDurationSeconds` runs each stage's own rocket equation, and
  the HUD countdown, burn-start time and warp stop all use it; the countdown keeps running through the burn.
- **Also fixed on this branch** (found while testing): the map-view camera pivoted ~1,400 km off the craft (the
  focus point's metre offset was not scaled by `WorldScale.Factor`), and Manoeuvre hold rolled the craft as well
  as pointing the nose (now shortest-arc, roll untouched).

Not done: Block 7 (harness orbit spawn and node helpers), the recorded in-Editor table, and the profiler GC
check were replaced by hand playtesting. Vacuum Isp only; no atmospheric Δv (see Future Enhancements).
