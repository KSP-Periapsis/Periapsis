# 084-fuel-line-crossfeed.md — Fuel lines feed fuel; boosters drain before the core

**Status:** DONE (2026-10-09). Fuel lines cross-feed (directed, transitive); within a feed set the tanks that drop soonest burn first. Deferred: aiming fuel lines in the editor, `fuelCrossFeed` flags (Future 1-2).
**Branch:** `084-fuel-line-crossfeed`
**Fixes:** a new finding (below); `docs/09` §2.9 item 4 (cross-feed, open).

## Goal

A fuel line moves fuel. An engine can burn the fuel in its own section, and also the fuel in any section that a fuel
line, or a chain of fuel lines, carries into it. Within what an engine can reach, it burns the tanks that drop
soonest first. On a stock asparagus rocket the outermost booster pair runs dry first while the core stays full, the
player drops it, and the next pair takes over. That is the whole point of the design, and today it does not happen.

## Problem

**Observed (live, 2026-10-09, stock `Kerbal X`, plan 083's build).** Stage 7 lights all seven engines. After 20 s at
full throttle:

- every booster engine had burned only its own stack;
- the core engine had burned only its own `Rockomax32` stack (one tank down to 552/1440 LF);
- every booster pair was at the same level;
- `DescribeEngineFeed` shows `feedTanks=6` for every group: each engine reaches only its own decoupler-bounded
  section.

So the six boosters burn out together, and the core has already spent its own fuel lifting them.

**Root cause.**
1. `ActiveEngines.BuildFeedSections` (`sim/Craft/ActiveEngines.cs` ~522) cuts the part tree at decouplers and
   nothing joins sections again. The `fuelLine` parts are present in the assembly, but nothing reads where they
   point.
2. The target is not even carried that far. A fuel line's target lives in the `.craft`'s `PARTDATA { tgt = … }`
   child node, and:
   - `EditorAssemblyDraftCraftLoader` drops `PARTDATA`;
   - `EditorAssemblyDraftCraftWriter` never writes it;
   - `CraftAssemblyPart` has no field for it;
   - flight saves (`FlightSave`) do not persist it.

   Stock craft go install `.craft` → editor draft → written `.craft` → flight (plan 081), so the target is lost at
   the first step.
3. Within a feed set, `ResourceInventory.Drain(name, units, allowedTankIndices)` drains in list order. With
   cross-feed, the core would then burn its own tanks before the boosters'.

**Corpus (throwaway census on this branch, via `KspCorpus`, every `Ships/VAB` and `Ships/SPH` craft):**

- **30** fuel-line parts (`fuelLine_*`, `partName = CompoundPart`, modules `CModuleLinkedMesh` + `CModuleFuelLine`)
  in **13 of 59** files.
- Every one has a `PARTDATA` node whose `tgt` is a bare number. It resolves to another part's `_<id>` part-value
  suffix in **30 of 30** (tested before `persistentId`, so this is not a persistentId match).
- Every fuel line is the `link` child of the tank it is mounted on (**30 of 30**), and that tank is its `srfN`
  parent.
- That gives source = the line's parent and target = `tgt`. The flow direction (source → target) is not in the bytes.
  It is taken from how the part is meant to be used: `[H]`, to be checked against observed play (docs/11).

## Solution

**A. Carry the target end to end.**
- The data layer gets a small read of a part's fuel-line target: the `tgt` of its `PARTDATA` node, or null.
- The editor draft entry carries an optional fuel-line target, as an entry reference resolved at load time from the
  id suffix.
- The writer emits `PARTDATA { tgt = <the target's written id> }` for such entries, so a stock craft survives
  editor → flight.
- `CraftAssembly.Build` sets a new optional `CraftAssemblyPart` field holding the target's part instance id.
- `FlightSave` writes and reads it next to `parent`/`attachLink`, so quicksave/quickload keeps it.
- Docking merges and splits pass it through unchanged. A line whose target is no longer on the vessel is inert.

**B. Directed cross-feed in the feed sections.**
- After the decoupler cut, every fuel line whose source and target are in different sections adds a directed edge
  from the source section to the target section.
- An engine in section T reaches every tank in T and in every section from which T is reachable along those edges
  (transitively).
- `BuildThrusterGroups` groups engines by this reachable set, not by their own section alone. This keeps the plan 024
  invariants: one group per distinct feed set, and the thrust shares still sum to the total.
- Everything else that calls `BuildFeedSections` / `FeedTankIndices` (HUD rows, burn estimates, flight stage
  analysis, "is this group dry") gets cross-feed for free. Check each call site still means "the tanks this engine
  can burn".

**C. Drain what drops soonest first.**
- The feed-restricted `Drain` takes allowed tanks in order of higher tank `Stage` (istg) first, then list order.
  With istg = "dropped at that stage", this burns the outer pair before the inner pairs and the core (the same
  meaning as plan 077 decision 6 and plan 076's EC draw order).
- The vessel-wide drains are unchanged.

**D. Spec.** Add a short `docs/01` §12.6 subsection on the `PARTDATA` `tgt` key, with the census numbers and the
confidence labels above.

**E. Harness.** Add `PeriapsisHarness.FuelLineReport()`:
- each fuel line: source part, target part, and whether both are still aboard;
- each thruster group: its engines and the stages of the tanks in its feed set;
- the LF remaining per tank stage.

Add `PeriapsisHarness.BurnReport(double seconds)`. It uses `SetControls`, **not** `HoldThrottle`: `HoldThrottle` only
reaches the live frame loop, so a `StepSim` burn with it burns nothing. `LaunchClampTest` fell into that trap; fix its
hold step the same way. It steps at full throttle and returns LF per tank stage before and after.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Craft/CraftPart.cs` (or a small helper beside it) | Modify | Read `PARTDATA` `tgt` |
| `sim/Craft/CraftAssembly.cs` | Modify | New optional fuel-line target field on `CraftAssemblyPart`; set in `Build` |
| `sim/Craft/EditorAssemblyDraft*.cs` (entry, loader, writer) | Modify | Carry and write the target |
| `sim/Save/FlightSave.cs` | Modify | Persist the target |
| `sim/Craft/ActiveEngines.cs` | Modify | Directed cross-feed in the feed sets |
| `sim/Resources/ResourceInventory.cs` | Modify | Feed-restricted drain: highest tank stage first |
| `tests/...` | New/Modify | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `FuelLineReport`, `BurnReport`, `LaunchClampTest` throttle fix |
| `docs/01-config-container-format.md` | Modify | §12.6 `PARTDATA tgt` |
| `docs/09-simulation-core.md` | Modify | §2.9 item 4: what is implemented |

## Implementation Order

1. Data read + `CraftAssemblyPart` field + `Build`, with a unit test on a synthetic craft text.
2. Editor draft load/write round trip (synthetic craft text, and every stock craft with a fuel line: the target
   survives load → write → re-parse → `Build`), plus `FlightSave` round trip.
3. Cross-feed in feed sections / thruster groups.
4. Drain order.
5. Harness, spec text, `dotnet test`, sync plugins, live check.

## Verification

| Check | Before | Expected after |
|---|---|---|
| Stock craft with fuel lines whose targets survive editor load → write → `Build` | 0 of 13 files | 13 of 13 (all 30 lines) |
| Kerbal X, 20 s full throttle after stage 7: stage-6 (outer pair) LF fraction vs stage 3 (core) | both burned at their own rate; core 552/1440 in one tank | stage-6 tanks lowest; core stack full or nearly |
| Kerbal X, time to empty the stage-6 tanks | all pairs empty together | stage-6 empties first, the others still hold fuel |
| Craft without fuel lines | — | identical feed sets (existing tests unchanged) |
| Quicksave/quickload mid-flight | — | `FuelLineReport` identical before and after |

Unit tests, asserting against independent facts:
- Two sections, a line from A into B. An engine in B can burn A's tanks; an engine in A cannot burn B's.
- A chain A → B → C. C's engine reaches all three.
- Drain order: with one engine and tanks of stage 6 and stage 3 in its feed, the stage-6 tank empties before the
  stage-3 tank loses anything.
- The thrust shares across groups still sum to the total thrust (the 024 invariant).
- Fuel is conserved: units drained equal mass flow × time / density.

**Live (Unity, MCP + harness):** `LaunchStock("Kerbal X","pad")`, press stage once, then `BurnReport(20)` and
`FuelLineReport()`. Read the numbers against the table. Stage the stage-6 decouplers once their tanks read empty
(`StageSequenceReport(1)`) and confirm fuel is still conserved (plan 083's line).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| The flow direction (source → target) is a `[H]` | Medium | Stated in the spec. The live burn makes a wrong direction obvious: the inner pairs would drain the outer ones |
| Groups merge differently, changing the HUD Δv/burn figures | Medium | Run the full suite. Expected: Δv on asparagus craft rises. Report the before/after for Kerbal X |
| An editor-placed fuel line has no target (our editor cannot aim one) | Low | Inert, as today. Aiming lines in the editor is Future 1 |
| Drain-order change alters single-section craft | Low | Same-stage tanks keep list order, and most stacks share an istg |

## Outcome

- **Live (Unity, MCP), stock `Kerbal X`, stage 7, then `BurnReport(20)`:** LF by tank stage went from 6:1080 5:1080 4:1080 3:4320 to 6:0 5:635 4:1080 3:4320. The outer pair emptied first, the next pair took over, and the core stayed full. Before this plan every booster burned only its own stack and the core burned its own tanks. Consumed mass was 16,940 kg; the expected figure is ~17,140 kg (904 kg/s, with the two outer engines starving at ~13.3 s), about 1% apart. `FuelLineReport` shows six lines resolved, and engine feed sets of 42/18/18/12/12/6/6 tanks. Dropping the empty pair kept LF/Ox summed over all vessels unchanged (plan 083's line). The two dropped lines leave with it.
- **Corpus:** `Build` resolves 30/30 fuel-line targets in 13/59 stock craft. 28/30 survive editor load → write → `Build`. The other 2 are in the two craft the editor cannot open (missing parts, plan 081's exclusion).
- **Found while implementing:** struts carry the same `PARTDATA tgt`. A fuel line is identified by its `CModuleFuelLine` module, so struts are not fuel lines. The dock merge rebuilt parts positionally and would have dropped the target; it now carries it through.
- **Tests:** Sim 1632/1632 (14 new, `FuelLineCrossFeed084Tests.cs`), Data 692/692.
- **Not checked live:** quicksave/quickload of a fuel-line craft (a unit round trip covers `FlightSave`), and the Kerbal X Δv before/after on the HUD.

## Future Enhancements

1. Place and aim fuel lines in the editor.
2. `fuelCrossFeed = False` parts and the docking-port cross-feed toggle.
3. Struts (`strutConnector`, the same `PARTDATA` shape) for rigidity, once joints exist.
