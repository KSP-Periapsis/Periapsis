# 365 - Asparagus fuel flow: priority by separation stage, staging, per-stage dV

**Status:** DONE (2026-10-19). Shared `sim/` and the Godot head (Unity frozen, ADR-017). **Branch:** `365-fuel-flow-asparagus`
**Fixes:** the open item of plan 336 (the stage walk did not model asparagus gains); plan 084's drain priority, which never fired on editor-built craft.

## Owner reports

1. With fuel lines, connected tanks drain at the same rate. In the original the tanks that will be decoupled soonest drain first (outer boosters empty first, feeding the core's engines through the lines), the core's own tanks last.
2. Editor auto-staging: engines fed through fuel lines should all ignite in the first stage, each decoupler pair still getting its own stage, outermost first.
3. Per-stage dV in the editor and in flight must split at each decoupler drop (the first stage reads only the dV until the outer boosters drop), editor and flight agreeing and matching a hand rocket-equation calculation per segment.

## Diagnosis

1. Plan 084 drains "the higher tank `Stage` first", with a tank's stage taken from its part's `istg`. A stock craft stores a separation stage there, but a tank is not in the stage list: an editor-built craft writes `istg = -1` for it and the builder reads that as 0. Every tank had stage 0, so the order was a tie and equal-priority tanks share the draw in proportion to what they hold: the outer, inner and core tanks drained together.
2. `StageWalk` burned a stage's whole feed set to empty in one step with the stage's start mass, and dropped decouplers only between stages. The first row of an asparagus craft therefore carried everything (booster dry mass included) and the decoupler rows read 0. Flight analysis skipped separation-only stages, and the editor row of a decoupler stage held nothing.
3. `EditorStaging` gave every unstaged engine and decoupler a stage of its own in placement order, so the engines of an asparagus craft lit in stages of their own and the decouplers' order followed the placing order.

## Solution

**Flow priority (shared rule).** `ActiveEngines.ComputeDropStages(parts, decouplerNames)`: the stage at which each part is separated is the highest stage number among its own decoupler and the decouplers above it in the tree (-1 when nothing separates it). `BuildThrusterGroups` returns each group's feed set as a `FeedTankSet` (new, `sim/Resources`), a `HashSet<int>` that also carries the separation stage of each tank. It is the same object the flight burn, the stage stack and the stage walk pass on, so no call site changed. `ResourceInventory.Drain(name, units, allowed)` orders the allowed tanks by (separation stage, tank stage) highest first; tanks of one priority keep the plan 086 proportional sharing. `FlightStagingOverview.NextDropGroupFuelFraction` (the stack's fuel bar) reads the same key. A plain `HashSet<int>` behaves as before (the old tests pass untouched).

**Stage walk, segmented (`StageBurn`, new; `StageWalk`).** Engines lit at a stage keep burning through the later stages while they are aboard. A segment burns the live groups from the current tank contents, every group drawing from the highest-priority tier of its feed set, event by event (the next tank to run dry), each interval one rocket-equation term with the live groups' Isp and the whole vessel's mass. It ends when the engines are all dry, or when every tank the next stage separates (and an engine group can reach) is empty: the cue to stage. Then the next stage drops its parts and the burn goes on. A decoupler-only stage therefore carries the dV of the burn it continues. Serial craft are unchanged (the engines' own tank is the tank the next decoupler takes away, so the cue is "dry"), and so is every craft whose next decoupler has nothing the engines can reach.

**Callers.** `EditorStageAnalysis` and `FlightStageAnalysis` use the walk as before; `EditorAssemblyDraft.Snapshot` now carries each part's stage (the editor's groups could not order the drain without it); flight rows now include a separation-only stage that has dV to give (burn time from the walk's own mass and flow). The stage stack already merged rows by stage number.

**Editor staging (`EditorStaging.FuelLines.cs`).** For a draft that has a fuel line with a target (nothing else changes): an engine that shares fuel with an already staged engine (one can draw from the other's section, transitively) joins that engine's stage, and a decoupler never joins the stage of such an engine. `ApplyFuelLineStaging` then puts the group's engines in the highest stage they were in (the stages they leave empty are removed), orders the stages that hold only decouplers of the fuel-line sections by how many sections each section's fuel reaches (the outermost first), and moves the engines' stage above them if one sat above. It runs after auto-staging placed something and when the set of fuel lines changed, not on a plain drag of a stage, so a manual arrangement stays. A loaded craft keeps the staging of its file.

## Outcome

**Unit tests** (`FuelFlowAsparagus365Tests`, 8): a synthetic craft (pod, core tank and engine, an inner and an outer symmetric pair of booster tanks with engines on decouplers, four fuel lines outer to inner to core) staged by the editor's own rules in four placement orders: the five engines in one stage, the outer pair's decouplers in the stage below it, the inner pair's below that (3 stages). A craft without lines is staged as before. A flight-style burn (the drain the physics uses, 0.1 s steps) empties the outer pair at 22.6 s while the inner pair and the core are full (hand: 2000 kg / (5 x 17.73 kg/s) = 22.6 s), the inner pair 37.6 s later (2000 / (3 x 17.73) = 37.6 s), the core 56.4 s later. The per-stage dV, editor = flight = hand rocket equation per segment: **665.53 / 1138.38 / 1494.85 m/s** (m0 11200 kg, to 9200, drop 2200 kg, 7000 to 5000, drop 2200 kg, 2800 to 1800), total 3298.76. The Kerbal X from its install file: editor and flight rows agree per row and each row equals ve ln(m0 / (m0 - mdot t)).

Kerbal X (6 fuel lines): rows **s7 302.0, s6 351.5, s5 420.2, s4 3035.2, s2 2553.4** m/s, total 6662.4 (5817.5 before: the boosters' dry mass was carried through the whole burn).

Plan 336's side-tank test now expects two segments by hand (the side tank first, the decoupler stage dropping 600 kg, then the core tank) and its tanks hold the engine's own 0.9 : 1.1 ratio (90 LF, 110 Ox; the old 100 : 120 stranded some fuel, which moved the staging cue by 4 m/s): editor = flight = hand.

`dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1229 passed; Sim 3254 tests, 3253 passed in the full run and the one failure (that 336 test, a hand value I had not yet updated) passes after the change above (28 of 28 in the two affected classes).

**Harness `fuel-flow`** (new, `FuelFlowCheck`; Kerbal X on the pad, full throttle, stage at 1 s, the scenario stages again when the tanks the next stage separates are empty; `-shadow-level 0`, 960x540). Liquid fuel by separation stage, units:

| t (s) | drop 6 (outer pair) | drop 5 | drop 4 | drop 3 (core) |
|---|---|---|---|---|
| 0 | 1080 | 1080 | 1080 | 4320 |
| 12 | 183 | 1080 | 1080 | 4320 |
| 16 | gone | 959 | 1080 | 4320 |
| 28 | | 130 | 1080 | 4320 |
| 32 | | gone | 960 | 4320 |
| 48 | | | 52 | 4320 |
| 52 | | | gone | 4183 |
| 144 | | | | 98 |

Empty at 14.3, 29.9, 48.9 and 146.2 s: the order of the separation stage, every later group full until the earlier one was empty. Before this plan the stage-5 tanks had lost 445 units while the outer pair emptied (plan 084's own live reading).

Other harness runs after the change: `editor-staging` (stage 0 1855.7 m/s unchanged), `editor-links`, `editor-gizmo` (editor and flight stage rows equal: 441.04 m/s at 50 % limit and 25 % fill): `passed`.

## Not done / open

- A stack decoupler's cross-feed through itself is still not modelled (a decoupler cuts a feed section, plan 084).
- A drop tank that holds a propellant its engines never burn in the same ratio (an unmatched LF:Ox fill) can keep a segment from ending at the "empty" cue, so more of the feed set burns in that one stage, as before.
