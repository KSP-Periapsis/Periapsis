# 435 - Smooth manoeuvre-node dragging, held burn bar, transfer patch arcs, closest approach, hyperbolic nodes

**Status:** DONE (2026-10-20). Godot head and shared `sim/` (Unity frozen). Branch `435-node-drag-rate`. Builds on plans 385 (drag cadence), 413 (handles), 416 (targeting), 384 (patches), 331 (map), 386 (landing aids), 367 (`PerfLog`).

## Problem (owner)

1. Dragging a manoeuvre node's Δv handle updates the planned orbit at about 1 fps, on a simple circularisation node in a home orbit (no target, no encounter), on a 240 fps desktop: a gate, not a cost.
2. Cutting the throttle near the end of a burn sends the burn bar and arc back to the top.
3. A stray `Pe` marker floats away from the planned transfer's lines; the path home after the Mun escape is cut short.
4. The home body's own solar orbit is drawn as a long straight line through it in its local view.
5. Closest-approach (CA) markers: shown for a body target the path will enter; measured to the centre; only for the current orbit.
6. A manoeuvre node cannot be placed on a hyperbolic (flyby or encounter) path in a moon's sphere of influence (owner: it worked once the vessel was captured).

## Findings

1. **Drag.** `OrbitLineQuery.DragBudgetMs` (plan 385) was set only while a node was retimed along its path (`ManoeuvreEditor.Retiming`). A Δv-handle drag is `ManoeuvrePanel` setting the plan's Δv every frame, which never counted as a drag: full 200-sample rebuilds on the old 200 ms throttle. Worse, `DemoFreePlaySession.LandingAids` recomputed the whole landing prediction (a terrain walk of the current path and of the path after every node) on **every frame the plan changed**: 190 ms a call on this laptop, 18 to 28 ms a frame averaged over the harness run (`map.landing` in `PERIAPSIS_FRAME_PROF=1`), 60 to 100 ms where the path reaches the ground. That is the 1 fps. Closest approach (cached, current orbit, no target) and encounter markers (inside the rebuild) were not the cost. After the handle fix the preview also paced itself by the cost of the last *full* rebuild (the smoothed cost carried over from 200 samples), so it still skipped frames.
2. **Burn bar.** `TrackBurnExecution` ended the burn on a throttle cut (`BurnExecution.End`, accumulated Δv cleared); the HUD then read the node's reduced Δv as a fresh burn's full Δv, so the bar jumped to its top, and thrust again recaptured the reduced Δv as the "original".
3. **Patch arcs.** A captured patch (apoapsis inside the sphere) was sampled for half a period from its entry. The post-escape patch about the home body is entered far from apoapsis: its periapsis is 28 000 s (more than half a period) past the end of the arc, and `PatchGeometry.TryPeriapsis` still reported it, so the `Pe` marker sat on the conic off the end of the drawn line. The "missing line" is the same cut-short arc: the marker was on the conic, the line stopped before it (`Plan435Tests`, 256 and 2048 samples alike; the burn draws 256).
4. **Solar orbit.** `BodyOrbitAlpha` drew every planet's orbit in the map at every tier.
5. **CA.** `TargetApproaches` is the current orbit's, from the body's centre, and ignores the path's encounters.
6. **Nodes.** `ManoeuvrePlan.TryAddNode` and the session's two placement methods refused anything but a bound ellipse ("Cannot place a node on a non-elliptical orbit"); the refusal reached the log only, so the click did nothing visible. The chain, segments and patches of a hyperbolic node already work (the test builds them).

## Solution

1. `DemoFreePlaySession.ManoeuvreDragActive` (set by `ManoeuvrePanel` on a handle's `DragBegan`, cleared on end or cancel; the harness sets it too). While it is on: `MapView` rebuilds the planned orbit as a drag (48 samples, the preset's budget or a quarter of the frame, whichever is more); `LandingAids` returns what it has (no recomputation) and `MapView` leaves the nodes' landing crosses out; `MapTargetApproaches` is empty. The release recomputes each once. `OrbitLines` tracks the preview's cost apart from the full rebuild's (`_ghostDragCostMs`).
2. A cut throttle pauses the burn (`_burnPaused`, original Δv and accumulated Δv kept, the node's time noted). `PausedBurnValid` holds while the first node is exactly what is left of the original at the same time and at least 1 m/s remains; the HUD keeps `BurnActive`, `BurnRemainingDeltaV` and `BurnOriginalDeltaV`, so the bar and arc keep their fill. Thrust again resumes from the progress; a node moved, re-set or removed, or a burn finished, ends it.
3. `ForwardOrbitPath.TryBuildPatch`: a captured patch's span is at least half a period and reaches its next periapsis.
4. `BodyOrbitAlpha`: a planet's orbit round the star is not drawn in the map when that planet (or the parent of the focused moon) is the view's family body and the tier is not the system's.
5. `MapTargetApproaches` (the map's list): with a node, the planned path's (after the last node), else the current orbit's; none for a body target when that path is already in, or enters, the body's sphere of influence (`PathEntersTargetBody`); `TargetApproachInfo.LabelDistanceMetres` is to the surface for a body. Vessel targets are as before.
6. `ManoeuvrePlan.TryAddNode(..., exitUt)` accepts an escaping orbit up to the time it leaves the sphere of influence (`DemoFreePlaySession.PathExitUt`, the last point of the sampled path); the default placement on a hyperbola is a quarter of the way to the exit. Every refusal of `ManoeuvreEditor.AddNodeAt` is posted as a toast with its reason.

## File Changes Summary

| File | Change |
|------|--------|
| `sim/Presentation/OrbitLines.cs` | Preview cost tracked apart; planet orbit hidden in its local view |
| `sim/Presentation/DemoFreePlaySession.Landing.cs` | `ManoeuvreDragActive`; landing aids held during a drag |
| `sim/Presentation/DemoFreePlaySession.cs` | Paused burn; hyperbolic node placement; surface CA distance on the HUD |
| `sim/Presentation/DemoFreePlaySession.Target.cs` | `MapTargetApproaches`, `LabelDistanceMetres`, encounter test |
| `sim/Vessel/ManoeuvrePlan.cs` | `TryAddNode` on an escaping orbit with an exit time |
| `sim/Orbit/ForwardOrbitPath.cs` | Captured patch arc reaches its periapsis |
| `godot/Scripts/Ui/ManoeuvrePanel.cs`, `Map/MapView.cs`, `MapView.Landing.cs`, `MapView.Target.cs`, `ManoeuvreEditor.cs` | Drag flag, budget, scopes (`map.*`), CA list, refusal toast |
| `godot/Scripts/Map/ManoeuvreCheck.cs`, `MapCheck.Targeting.cs`, `VesselsCheck.Targeting.cs` | Harness: Δv-handle sweep (`PERIAPSIS_DV_DRAG_DIRECT=1`), burn paused and resumed, CA under an encounter |
| `tests/Periapsis.Sim.Tests/Plan435Tests.cs` | Patch arcs, hyperbolic nodes, CA, planet orbit |

## Verification

Harness `manoeuvre` (`-site orbit`, Kerbal X, `PERIAPSIS_HUD=off PERIAPSIS_DV_DRAG_DIRECT=1 PERIAPSIS_NODE_DRAG_ONLY=1 PERIAPSIS_QUALITY=0`, `dvDragSweep`; a 90-frame drag of a circularisation node from 0 to 300 m/s). This laptop shares the machine with other agents, so absolute times move between runs; ratios hold.

| | before | after |
|---|---|---|
| planned-orbit rebuilds in 90 frames | 18 to 22 (every 4th or 5th frame) | 88 to 91 (every frame) |
| map update, mean ms | 17 to 20 | 5 to 9 |
| overlay (markers, landing), mean ms | 13.7 | 0.7 to 0.9 |
| landing prediction per call | 190 ms (every frame of the drag) | none during the drag, once on release |
| rebuild cost, 48 / 200 samples | | 1.1 to 1.5 ms / 4 to 6 ms (escape burn: 1.7 to 2.1 / 5.6 to 7.6) |

`burnbands`: the bar and arc are at the same fill 40 frames after the throttle was cut (remaining 289.6 m/s of 500 both before and after), and continue after the throttle is back. `Plan435Tests`: the transfer's patch home ends at its periapsis (UT 246 989 against 246 905); a hyperbolic path takes a node and builds its chain and is refused after its exit with the reason; 41 of 90 phases of a test ellipse meet the moon's sphere and show no CA; the planet orbit rule.

Not measured here: an owner-machine run, a screenshot of the Mun transfer after the fix, and a tracking-station flow for the node bug (the cause is the refusal itself, tested).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Nodes' landing crosses and CA markers are missing while a handle is held | Low | They return on the release |
| A paused burn is shown until the node changes | Low | `PausedBurnValid` |
| A longer captured patch arc (up to a period) | Low | Same sample count; Pe and Ap are on it |
