# 033-manoeuvre-node-editing-task.md — Implementation task

Read `docs/plans/033-manoeuvre-node-editing.md` for full architectural context. Two sections there
matter more than the rest:

- **"The chain, and why nodes need no parent links"** — the central design decision. Nodes store no
  reference to the node they follow; the chain is derived by folding `RailsPropagator.PreviewManoeuvre`
  over the UT-ordered list. Do not add parent links, dependency ids, or re-parenting logic. If you
  find yourself writing orphan handling, you have departed from the plan.
- **"Δv controls: fixed orientation, in the UI"** — the Δv handles are *not* world-space objects at
  the node. That was the superseded first draft.

## Context files to read first

| File | Why |
|---|---|
| `sim/Vessel/ManoeuvrePlan.cs` | The model you are extending. `Preview` currently previews one node from the live vessel — that is the thing to replace |
| `sim/Vessel/RailsPropagator.cs:165-190` | `PreviewManoeuvre` takes a vessel + node and returns the post-burn vessel. **This is the fold primitive** |
| `sim/Vessel/ManoeuvreNode.cs` | Δv components are in the orbital local frame **at burn epoch** |
| `sim/Orbit/OrbitalBasis.cs` | `FromState(positionRelative, velocityRelative)`; radial completes the RH triad |
| `sim/Orbit/ForwardOrbitPath.cs` | `Point` (`Ut`, `Relative`, `AttractorId`) and `Result` (`Current`/`Next`/`Transfer`). Segments are lists of these, not a new mechanism |
| `sim/Presentation/DemoFreePlaySession.cs:503-555` | Session manoeuvre block; `TryAddManoeuvreNode` hardcodes quarter-period |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Async preview cache (`:211-290`), marker creation with the collider destroyed (`:879`), `UpdateNodeMarker` (`:909`) |
| `unity/Assets/Periapsis/Scripts/DisplayScale.cs` | `SimToDisplay`, `ResolveBodyInertial`, `ResolveOrigin` — the projection lines and markers already use |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | `IsMapView` (`:55`), `MapDisplayFactor` (`:238`), map-view input |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs:127-225` | **Click-vs-drag discrimination to reuse** — `RightClickSlopPixels`, armed/dragged flags |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs:701-1010` | Existing manoeuvre panel and ± handlers |

## Conventions

- **Unity scripts are C# 9.** No file-scoped namespaces, no `global using`, no raw strings, no `with`
  on structs. `sim/` and `data/` may use modern C#.
- `sim/` must contain **zero** `UnityEngine` references. Accessors return `Vec3`; conversion happens
  in `unity/`.
- Match surrounding style: XML docs on public members, `// ── Section ──` dividers in the large Unity
  scripts.

## Blocks

### Block 1 — Chained evaluation (`sim/Vessel/ManoeuvrePlan.cs`)

The core of this task.

Replace single-node preview with a chain evaluator: starting from the live vessel, fold
`PreviewManoeuvre` over the UT-ordered node list. Node *i*'s **originating state** is the accumulator
after nodes 0…*i−1*. Expose:

- Per-node originating state (or whatever shape the renderer needs to draw segments).
- Per-node preview **segment**: node *i*'s path from its epoch to node *i+1*'s epoch, or to the
  existing sampling horizon for the last node. Preserve the current `Preview`'s SOI-transition and
  interplanetary two-segment handling — that logic is correct, it just needs to run per node.
- Per-node `OrbitalBasis` at that node's epoch **on the chained trajectory**, not from the live
  vessel's current state.

Nodes remain `(UT, Δv…)` records with no added fields. Deletion and execution need no special
handling — they change the list or the starting vessel, and the fold does the rest. If you are adding
code to "fix up" later nodes on delete, stop and re-read the plan.

Guard the cost: the fold is O(nodes) propagations, so it must be computed once per recompute and
reused, not recomputed per consumer.

### Block 2 — Remaining sim API

`ManoeuvrePlan`:
- Absolute Δv assignment for the selected node (replaces; keep `AdjustSelectedDeltaV` for the buttons).
- Absolute UT assignment, clamped to not precede current UT, preserving UT ordering and keeping
  selection on the moved node. Note `AdjustSelectedTime`'s existing re-find uses float equality across
  four fields — fragile; track node identity directly rather than copying that approach.
- Selection by index; out-of-range rejected or clamped without throwing.
- Reordering (a node dragged past a neighbour) must re-evaluate cleanly, not throw. Allowed by design.

`DemoFreePlaySession`: arbitrary-epoch placement (keep quarter-period as a separate entry point,
unchanged), pass-throughs, and an execute path that advances the live vessel so the fold re-anchors.

`FlightHudSnapshot`: node count and selected index.

### Block 3 — Sim tests (`tests/Periapsis.Sim.Tests/`)

Cover blocks 1–2 per the plan's unit table. Three carry the weight:

- **Chain correctness** — with two nodes, node 1's originating state equals `PreviewManoeuvre` applied
  to node 0's result, *not* to the live vessel. **This test must fail against the current code.** If it
  passes before your change, it is not testing the chain.
- **Delete / execute re-anchor** — node 1's stored UT and Δv survive unchanged while its originating
  state changes.
- **Basis at chained epoch** — on a circular orbit, the basis a quarter period ahead is rotated 90°
  about the normal. Assert that from **circular-orbit geometry**, not by calling the accessor twice and
  comparing it to itself. A test that recomputes its own expression tests nothing; this project has
  shipped exactly that defect (see `how-to-implement-a-plan.md`).

Sim suite is at **1006 passing**. It must still be, plus yours.

### Block 4 — Resync plugins

Run `unity/sync-plugins.ps1`. Blocks 1–3 touch `sim/` and Unity compiles against the plugin DLLs, not
the source. Do it before block 5 — otherwise block 5 fails with a `CS0103` that has no visible cause.

### Block 5 — Multi-segment rendering (`OrbitLineRenderer.cs`)

- Replace the single `_nodeMarker` with a pool: one marker per node. Each **keeps its collider** (the
  current code destroys it), sits on a dedicated layer so map picking hits nothing else, and knows its
  node index. The selected one is visually distinguished.
- Draw one ghost segment per node from block 1's per-node segments, rather than one line for the
  selected node.
- Add a **burn-direction indicator** at each node: one arrow showing the resultant Δv direction in the
  true orbital frame at that node's epoch, from block 1's basis accessor. Display-only — no collider,
  not draggable. This is the only remaining place a world-space frame error is possible; build it from
  the node-epoch basis, never the live vessel's.
- Marker and arrow sizing must be **pixel-constant** — reuse the existing camera-distance width logic,
  because map view changes `WorldScale.Factor`.

Keep feeding the existing `Task` + cache + interval path. Do not recompute synchronously per frame.

### Block 6 — Map interaction (`unity/Assets/Periapsis/Scripts/ManoeuvreNodeInteraction.cs`, new)

Active only when `SolarSystemCamera.IsMapView`; hidden and consuming no input otherwise.

- **Select** — click a marker.
- **Place** — click a point on *any* rendered segment, including a planned one produced by an earlier
  node. Resolve to the nearest sample; its `Ut` is the new node's epoch, Δv zero, auto-selected.
  Require the ray to pass within a screen-space threshold so empty-space clicks do nothing. When
  segments overlap, prefer the nearest in screen space, tie-breaking toward the selected node's.
- **Retime** — drag a marker along its own segment; write the **absolute** UT.
- **Context menu** — a click (not a drag) on a marker opens a small menu at the cursor with at minimum
  *Delete*. Add *Execute now* / *Warp to node* only if they wire cleanly from existing session calls;
  do not invent new sim behaviour for them.
- **Click vs drag** — reuse `PlacementController`'s slop-pixel discrimination. A press that moves
  beyond the threshold is a drag and must not open the menu.
- **Cancel** — Escape or right-click during a drag restores the pre-drag Δv and UT.

### Block 7 — Δv panel (`unity/Assets/Periapsis/Scripts/ManoeuvreDeltaVPanel.cs`, new)

Fixed-orientation screen-space panel, **invisible when no node is selected**. Camera motion must never
move or reorient it — that is the whole point of the change.

Three axis controls (prograde, normal, radial), each with:
- A horizontal drag for continuous adjustment, writing the **absolute** value via block 2's setter —
  not per-frame accumulation.
- Stepping for precision, reusing the existing incremental path.
- Sensitivity proportional rather than linear in pixels, so one gesture serves a 5 m/s trim and a
  1200 m/s ejection.

The existing `FlightHud` ± rows may either remain as-is or move into this panel — your call, but the
`+` step and a positive drag must move the ghost the same way. Two paths disagreeing on sign is a
defect this project has shipped before (024).

### Block 8 — Camera suppression and HUD

`SolarSystemCamera` must not orbit while a node drag is in progress — expose the interaction's
dragging state (mirror `EditorOffsetGizmo.IsDragging`) and gate the map drag on it.

`FlightHud`: show node index and count ("node 2/3"); readout reflects the absolute Δv being written.

### Block 9 — Project-plan refresh (`docs/00-project-plan.md`)

Correct **in place**, with evidence and denominators — a number without its denominator is noise, and
corrections state why the earlier claim was wrong rather than silently patching.

| Entry | Correction |
|---|---|
| §7 **M2** | `018b`/`018c`/`018d` listed as remaining; all landed — `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, `EditorAssemblyDraftCraftLoader.cs`, `unity/…/VesselEditor/EditorLaunchUI.cs`, `EditorSaveLoadUI.cs` |
| Plan **031** (`[x]/[ ]`, blocks 5–7 open) | Landed — `FlightSave` extracts inventory, `FlightVesselSnapshot.Inventory` exists, `World.AddVessel` takes `assemblyParts`/`attitude`, `GameSave.CurrentFormatVersion == 2`, `GameSaveRoundTripTests` passes |
| §4.3 (023d/023e "remain") | Both landed — `sim/Vessel/ManoeuvreNode.cs`, `ManoeuvrePlan.cs`, `HohmannPlanner.cs`, plus the HUD panels |
| Plan **032** | Code landed in `46ef964`; keep the in-Editor-verification caveat, drop the unimplemented framing |
| §4.3 map/manoeuvre line | Record 033 against it |

Note the sim suite denominator (1006 before this work).

## Acceptance criteria

**Chain**
- [ ] Node *i*'s originating state is the fold through nodes 0…*i−1*, not the live vessel
- [ ] Chain-correctness test fails against pre-change code and passes after
- [ ] Delete re-anchors later nodes; their UT and Δv are unchanged
- [ ] Execute re-anchors later nodes from the real post-burn state
- [ ] No parent links, dependency ids, or orphan handling were added
- [ ] Per-node segments bounded by the next node's epoch; last runs to the horizon
- [ ] SOI-transition and interplanetary handling preserved per node

**Sim API and tests**
- [ ] Absolute Δv setter replaces rather than accumulates; incremental path unchanged
- [ ] Absolute UT setter clamps, preserves ordering, keeps selection on the moved node
- [ ] Reordering re-evaluates without throwing
- [ ] `SelectIndex` handles out-of-range without throwing
- [ ] Arbitrary-epoch placement lands at the requested UT
- [ ] Basis test asserts a geometry-derived 90°, not a self-recomputation
- [ ] Normal invariant across epochs
- [ ] Full sim suite green (≥1006 + new, 0 failures) — **report the number**
- [ ] `sim/` has zero `UnityEngine` references
- [ ] `unity/sync-plugins.ps1` run after the `sim/` changes

**Unity**
- [ ] Unity scripts compile as C# 9
- [ ] One marker per node, colliders intact, dedicated layer, selected distinguished
- [ ] One ghost segment per node
- [ ] Burn-direction indicator built from the node-epoch basis, display-only, pixel-constant
- [ ] Interaction present only in map view
- [ ] Place works on planned segments, not just the live path
- [ ] Retime writes absolute UT and stays on the segment
- [ ] Context menu on click with Delete; drag does not open it
- [ ] Escape / right-click cancels a drag and restores pre-drag state
- [ ] Δv panel has locked orientation and is hidden with no selection
- [ ] Drag writes absolute values; sign agrees with the `+` step
- [ ] Map camera does not orbit during a node drag
- [ ] HUD shows node index/count

## Stop before committing

Do not commit. Report what you did, what you verified and **how**.

**Do not report a test as passing unless you ran it.** Delegation reports in this project have claimed
verifications that did not exist; a claimed verification is treated as a claim to check, not a result.

Anything visual or in-Editor you cannot verify at all. List those as outstanding for a human rather
than asserting them.

## Known issues (deferred)

- **Vessel orbit line choppy during burns (FPS 250→70-90).** The 20 Hz rebuild throttle on
  `GetOrRebuildVesselPath` reduced the worst cost but the orbit line still feels choppy when the
  engine is firing. Likely causes: (a) `ForwardOrbitPath.Sample` at 2048 samples is still expensive
  even at 20 Hz, (b) the `GetNodeBasisAtEpoch` call in `UpdateNodeMarkersAndArrows` recomputes the
  full chained propagation per node per frame (O(N²)), (c) LineRenderer buffer uploads every frame
  even when the cached path hasn't changed. Investigate reducing sample count during burns, caching
  the basis alongside the chained segments, and skipping LineRenderer uploads when the path is
  unchanged. See `docs/10-presentation-layer.md` §3.2 for the 20 Hz throttle principle.
