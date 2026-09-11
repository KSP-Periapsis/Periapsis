# 033-manoeuvre-node-editing.md — Chained manoeuvre plans with fixed-orientation Δv controls

> **Status: PLAN (revision 2).** Companion task doc: `docs/plans/033-manoeuvre-node-editing-task.md`.
> Closes the editing half of `00-project-plan.md` §4.3's `Map view and manoeuvre editing` line.
> The map view itself already exists (plan 013's `M` express-lerp to orbit view,
> `SolarSystemCamera.IsMapView`) and is not in scope.
>
> **Revision 2 supersedes the first draft's world-space six-handle gizmo.** The draft reproduced the
> original game's node gizmo, in which the six Δv handles sit at the node and rotate with the orbital
> frame — so the handle you want is regularly edge-on to the camera, behind the node, or overlapping
> its opposite. That is a known annoyance of the original and there is no reason to inherit it. Δv
> editing moves to a fixed-orientation UI panel; the node in the map keeps placement, retiming,
> selection and its context menu. Revision 2 also brings chained multi-node plans into scope, which
> the draft had deferred.

## Goal

The player can plan a multi-burn mission by direct manipulation. Clicking a point on a trajectory
places a node there — including on a *planned* trajectory produced by an earlier node, so a capture
burn can be planned against the path an ejection burn will produce. Dragging a node slides it along
its trajectory. Δv is tuned with a fixed-orientation control panel whose prograde control is always
in the same place on screen, never rotated away by the camera. Clicking a node offers its actions,
including removal. When an earlier node is deleted or executed, the nodes after it re-anchor onto
whatever trajectory now precedes them, visibly jumping from the planned path to the real one.

## Problem

### Observed symptom

Manoeuvre planning is functionally present but not usable for real mission work:

- **Node placement is not a choice.** `DemoFreePlaySession.TryAddManoeuvreNode`
  (`sim/Presentation/DemoFreePlaySession.cs:510`) hardcodes the burn epoch to
  `vessel.UniversalTime + period * 0.25`. Every node appears a quarter orbit ahead, and the only way
  to move it afterwards is a stepped button.
- **Δv editing is a stepped button column.** `FlightHud.BuildComponentRow`
  (`unity/Assets/Periapsis/Scripts/FlightHud.cs:762`) wires each component to `±1.0` m/s. A 1200 m/s
  ejection burn is 1200 clicks.
- **The node marker is inert.** `OrbitLineRenderer.GetOrCreateNodeMarker` (`:879`) explicitly destroys
  the primitive's collider — "it is a visual-only marker". Nothing on screen can be clicked, so there
  is no selection, no drag and no context menu.
- **Only one node is reachable.** `ManoeuvrePlan` stores an ordered list and exposes
  `SelectNext`/`SelectPrevious`, but `OrbitLineRenderer` renders a single marker and
  `ManoeuvrePlan.Preview` previews only the selected node — **always from the vessel's current
  state**. A second node is therefore not merely unclickable, it is *mis-simulated*: its preview
  ignores the first burn entirely, so the displayed trajectory is one the vessel will never fly.

### Root cause

023d delivered the node *model* and a readout, leaving interaction open. Two structural gaps remain:

1. **No input path.** Nothing converts a mouse position into a node UT or a Δv component.
2. **No chain.** `ManoeuvrePlan.Preview` propagates `vessel` (the live vessel) to the selected node's
   epoch and applies one burn. There is no notion that node 1 is flown from the trajectory node 0
   produced. Without that, multi-node plans cannot be correct, and placing a node on a planned path
   is not expressible at all.

### Why this matters

This is the last unchecked item gating **M4 (Interplanetary)**. An interplanetary mission is
intrinsically multi-burn — eject, correct, capture — and each burn is planned against the trajectory
the previous one produces. Chaining is not a refinement of node editing here; it is the thing that
makes the feature answer the mission it exists for.

## Solution

### The chain, and why nodes need no parent links

A node stays exactly what it is today: `(UniversalTime, ΔvPrograde, ΔvNormal, ΔvRadial)`. It stores
**no reference to the node it follows.** The chain is *derived* by folding the existing
`RailsPropagator.PreviewManoeuvre` — which already takes a vessel and a node and returns the post-burn
vessel — over the UT-ordered node list, starting from the live vessel. Node *i*'s originating state is
the fold's accumulator after nodes 0…*i−1*.

This is the central design decision, and everything the user asked for in the third requirement falls
out of it rather than needing machinery:

- **Delete node *i*.** It leaves the list. The fold now has one fewer element, so every later node
  re-evaluates against the trajectory that remains. Their stored UT and Δv are untouched; their
  *position and orbital basis* change, so they visibly jump onto the new path.
- **Execute node *i*.** It leaves the list and the live vessel state advances to the real post-burn
  state. The fold for later nodes now starts from reality instead of a prediction. If the burn went
  exactly as planned, nothing moves — the planned path *was* the real path. If it was imperfect, the
  later nodes shift by the error, which is the correct and informative behaviour.

Had nodes stored parent links, both operations would need re-parenting logic, orphan handling, and a
policy for what a node means when its parent vanishes. Deriving the chain makes all of that
unrepresentable.

**Cost.** The fold is O(nodes) rails propagations per recompute. Node counts are small (single
digits), `OrbitLineRenderer` already runs the preview on a `Task` with a cache and a recalculation
interval, and the fold must feed that existing path rather than bypass it.

**Segments.** Preview stops being one path and becomes one path per node: node *i*'s segment runs from
node *i*'s epoch to node *i+1*'s epoch, or out to the existing sampling horizon for the last node.
`ForwardOrbitPath.Result` already carries `Current`/`Next`/`Transfer` and the SOI-transition and
interplanetary handling in `ManoeuvrePlan.Preview`; a chained plan is a list of those results, one per
node, not a new sampling mechanism.

### Placing a node on a planned path

Once segments exist, this is nearly free: the click-to-place hit test resolves against **every**
rendered segment, not only the vessel's live path. The segment that was hit identifies which node the
new node follows, and the sample's `Ut` is its epoch. Because ordering is by UT and the chain is
derived, inserting it into the list is all that is required — no link is recorded.

One consequence worth stating: a node's Δv components are expressed in the orbital basis at its epoch
*on the chained trajectory*. Editing an earlier node therefore changes what a later node's stored
components mean geometrically. This is correct — it is the same property that makes the jump
behaviour work — but it means the later node's *displayed* burn will move when an earlier one is
tuned. That is informative, not a bug, and matches how the original behaves.

### Δv controls: fixed orientation, in the UI

The six Δv controls leave the map and become a panel with **locked orientation** — prograde is always
in the same screen position, regardless of camera, orbit or node. This removes the original's central
annoyance and, as a side effect, removes the largest defect risk the first draft carried: with no
world-space handle axes, there is no opportunity to build them in the wrong frame.

The panel is **invisible when no node is selected** and appears on selection.

Each of the three axes gets a control supporting both coarse and fine input — a horizontal drag for
continuous adjustment plus the existing `±` stepping for precision. Drag writes an **absolute** value
(see the API section); stepping keeps its current incremental behaviour. Sensitivity should be
proportional rather than linear in pixels, so that the same gesture is usable for a 5 m/s trim and a
1200 m/s ejection.

**What is lost, and the compensation.** A fixed-orientation panel cannot show that a normal burn is
out of the orbital plane — the first draft's one argument for world-space handles. The node marker in
the map therefore keeps a single **burn-direction indicator**: one arrow at the node showing the
resultant Δv direction in the true orbital frame, oriented correctly in 3D. It is display-only, not a
drag handle, so it carries none of the interaction awkwardness while restoring the spatial reading.

### What stays on the node in the map

- **Selection** — click to select; the Δv panel appears bound to it.
- **Retiming** — drag the marker along its trajectory; resolves to the nearest sample on the segment
  it belongs to, writing an absolute UT.
- **Context menu** — click opens a small menu at the cursor offering at minimum *Delete*, plus
  *Execute now* / *Warp to node* if they are cheap to wire from existing session calls. Follow
  `PlacementController`'s established right-click discipline (`:127-225`): a press that moves more
  than a few pixels is a drag, not a click, so retiming never accidentally opens the menu.
- **Burn-direction indicator** — described above.

### Sim-side API gaps

`ManoeuvrePlan`'s mutators are all incremental (`AdjustSelectedDeltaV`, `AdjustSelectedTime`), which
suits buttons and is wrong for dragging: a drag knows the absolute value the player is pointing at,
and accumulating per-frame deltas drifts and cannot be cleanly cancelled. Absolute setters are needed
alongside the existing incremental ones — buttons keep working unchanged.

Also needed: arbitrary-epoch placement (the quarter-period default stays as the button's behaviour),
index-addressed selection, the chained evaluator described above, and a per-node accessor for the
orbital basis at that node's epoch **on the chained trajectory** — required by the burn-direction
indicator, and the one remaining place where getting the frame wrong is possible.

### UT reordering — a decision, stated rather than buried

Dragging a node's UT past a neighbour's reorders the chain, which silently changes what both nodes'
stored Δv components mean. Two options: forbid crossing, or allow it and let the chain re-evaluate.

**Chosen: allow it.** It is consistent with the derive-don't-link principle, it is immediately visible
(both nodes move), and it is reversible by dragging back. Forbidding it would need a clamp whose
behaviour at the boundary is its own small design problem. Flagged here because the reinterpretation
is real and a player could be surprised by it.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/ManoeuvrePlan.cs` | Modify | Chained evaluation by folding `PreviewManoeuvre`; per-node segment previews; absolute Δv/UT setters; index selection; per-node basis at chained epoch |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Arbitrary-epoch placement alongside the quarter-period default; pass-throughs; execute-node path feeding the chain |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Node count and selected index for the readout |
| `tests/Periapsis.Sim.Tests/ManoeuvrePlanTests.cs` | Modify or New | Chain correctness, the delete/execute re-anchor invariants, setters, selection, basis |
| `unity/Assets/Periapsis/Scripts/ManoeuvreNodeInteraction.cs` | New | Map-side interaction: hit testing across segments, click-to-place, drag-to-retime, selection, context menu |
| `unity/Assets/Periapsis/Scripts/ManoeuvreDeltaVPanel.cs` | New | Fixed-orientation Δv panel; hidden when nothing is selected |
| `unity/Assets/Periapsis/Scripts/OrbitLineRenderer.cs` | Modify | One marker per node with colliders intact and index carried; one ghost segment per node; burn-direction indicator |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Node index/count; existing ± rows retained as fine control or relocated into the new panel |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | Suppress map-view camera drag during a node drag |
| `docs/00-project-plan.md` | Modify | Refresh stale entries (below) and record 033 |

### Project-plan refresh, folded into this plan

A Stage 1 audit found `00-project-plan.md` materially behind the code — a risk its own register names
as recurring. Correct in place, with evidence:

- **§7 M2** lists `018b`/`018c`/`018d` as remaining; all three landed
  (`sim/Craft/EditorAssemblyDraftCraftWriter.cs`, `EditorAssemblyDraftCraftLoader.cs`,
  `unity/…/VesselEditor/EditorLaunchUI.cs`, `EditorSaveLoadUI.cs`).
- **Plan 031** is `[x]/[ ]` with blocks 5–7 open; they landed — `FlightSave` extracts inventory,
  `FlightVesselSnapshot.Inventory` exists, `World.AddVessel` takes `assemblyParts`/`attitude`,
  `GameSave.CurrentFormatVersion` is 2, `GameSaveRoundTripTests` passes.
- **§4.3** says 023d/023e "remain"; both landed.
- **Plan 032** is `[x]/[ ]` pending in-Editor verification; the code landed in `46ef964`. Keep the
  verification caveat, drop the unimplemented framing.
- Record the sim suite denominator: **1006 passing** before this work.

## Implementation Order

1. **Chained evaluation.** The fold over `PreviewManoeuvre`, per-node segments, and the per-node basis
   accessor. Pure `sim/`, independently testable, and the foundation everything else reads.
2. **Remaining sim API.** Absolute setters, index selection, arbitrary-epoch placement, snapshot
   fields.
3. **Sim tests.** Blocks 1–2, with the invariants in the table below.
4. **`sync-plugins.ps1`.** Blocks 1–3 touch `sim/`; Unity compiles against the plugin DLLs, not the
   source. Run it here, not at the end — the gap otherwise surfaces as an unexplained `CS0103`.
5. **Multi-segment rendering.** One marker per node with colliders and indices; one ghost segment per
   node; burn-direction indicator. Verifiable alone: add two nodes with the existing buttons and see
   two markers and two segments.
6. **Map interaction.** Hit testing across all segments, click-to-place (including on a planned
   segment), drag-to-retime, selection, context menu, drag/click discrimination.
7. **Δv panel.** Fixed-orientation controls, visibility bound to selection, absolute writes.
8. **Camera suppression and HUD.**
9. **Project-plan refresh.**

## Verification

### Unit (sim, delegable)

| Test | Asserts |
|---|---|
| **Chain correctness** | With two nodes, node 1's originating state equals `PreviewManoeuvre` applied to node 0's result — not to the live vessel. This is the test that fails against today's code |
| **Delete re-anchors** | Deleting node 0 leaves node 1's stored UT and Δv unchanged while its originating state becomes the live vessel's |
| **Execute re-anchors** | After executing node 0, node 1's originating state derives from the post-burn vessel; with a burn matching the plan exactly, node 1's evaluated position is unchanged |
| **Segment boundaries** | Node *i*'s segment ends at node *i+1*'s epoch; the last runs to the horizon |
| Absolute Δv setter | Replaces rather than accumulates |
| Absolute UT setter | Clamped to not precede current UT; ordering preserved; selection follows the moved node |
| Reordering | Dragging node 1 before node 0 re-evaluates both without throwing; the chain reflects the new order |
| `SelectIndex` | Out-of-range handled without throwing |
| Arbitrary-epoch placement | Lands at the requested UT, not quarter-period |
| **Basis at chained epoch** | On a circular orbit, the basis a quarter period ahead is rotated 90° about the normal — asserted from **circular-orbit geometry, not by calling the accessor twice**. A test that recomputes its own expression tests nothing; this project has shipped that defect |
| Basis normal invariance | Constant across epochs on one Keplerian orbit |
| Regression | Existing incremental setters unchanged |

Whole sim suite green: **1006 passing** before this work, plus the new tests.

### In-Editor (cannot be delegated — a human must look at the screen)

| Check | Expected — and why it is independently known |
|---|---|
| **Planned-path node is flown, not ignored** | Place node 0 with large prograde Δv, then node 1 on the resulting planned path. Node 1's segment must continue from node 0's path. If node 1's segment springs from the *original* orbit, the chain is not wired |
| **Delete jumps the later node** | Delete node 0; node 1 must visibly jump onto the original orbit and keep its Δv readout |
| **Execute jumps the later node** | Fly through node 0; node 1 re-anchors to the real path |
| **Prograde raises the far side** | Positive prograde on a circular orbit raises the apoapsis 180° away, never the periapsis under the node. Orbital mechanics, not the code, says so — an independent witness |
| **Burn-direction indicator is tangent for a pure prograde burn** | The arrow lies along the orbit line at the node. The line is drawn by separate code, so tangency independently witnesses the frame |
| **Indicator uses burn epoch, not now** | With a node a half orbit ahead, a pure prograde burn's arrow points roughly opposite the vessel's current heading. Catches the one surviving frame risk |
| Δv panel orientation is locked | Rotating the camera does not move or reorient the controls |
| Panel hidden with no selection | Invisible until a node is selected; reappears on reselect |
| Sign agreement | The `+` step and a positive drag move the ghost the same way |
| Placement lands where clicked | Marker appears at the clicked point within a marker width, on the segment clicked |
| Retime slides along the trajectory | Marker tracks the cursor along its own segment and does not leave it |
| Click vs drag discrimination | A small-movement press opens the context menu; a larger one retimes and opens nothing |
| Context menu deletes | Delete removes that node and re-anchors the rest |
| Camera still during a node drag | Map camera does not orbit |
| Flight view untouched | Leaving map view hides markers, panel and menu; flight mouse behaviour unchanged |
| Escape / right-click cancels a drag | Node returns to its pre-drag Δv and UT |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **Chain not actually folded — later nodes still previewed from the live vessel** | **High** | The visible symptom (a planned-path node springing from the wrong orbit) is easy to miss when Δv is small. Both a unit test and an in-Editor check are written specifically for it, and the in-Editor one uses a *large* Δv so the error is unmissable |
| Burn-direction indicator built from the vessel's current state rather than node epoch | Medium | The only remaining world-space frame risk after moving handles to UI. The half-orbit check targets it |
| Editing an earlier node silently moves later nodes | Medium — by design | Correct behaviour, but surprising. Worth a brief on-screen cue if it reads badly in the Editor; noted rather than pre-solved |
| UT reordering reinterprets components | Medium — accepted | Decision recorded above; visible and reversible |
| Fold cost per recompute | Medium | Feed the existing `Task` + cache + interval path in `OrbitLineRenderer`; never recompute synchronously per frame during a drag |
| Hit testing across many segments picks the wrong one | Medium | Prefer the nearest in screen space, tie-break toward the selected node's segment; require a screen-space proximity threshold so empty-space clicks do nothing |
| Context menu and camera drag both on right-click | Medium | Reuse `PlacementController`'s slop-pixel discrimination rather than inventing one |
| Marker colliders interfere with other map picking | Low | Dedicated layer, raycast that layer only |
| Losing the out-of-plane reading with UI handles | Low | Burn-direction indicator restores it |

## Future Enhancements

1. **Snap-to-apsis** when a placement or retime drag comes within a threshold of apoapsis or periapsis.
2. **Intercept markers on planned segments** — closest approach and encounter points, which make 023e's
   Hohmann output checkable by eye.
3. **Node execution autopilot** — burn-time estimate and automatic throttle, using the existing
   `StabilityHoldMode.Manoeuvre`.
4. **Scroll-wheel adjust** on a hovered Δv control, with a modifier for coarse.
5. **Persisting the plan in the save file** — nodes are currently session-only.
